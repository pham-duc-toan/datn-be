using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Internal;
using Crowd.BuildingBlocks.Settings;
using Crowd.Contracts.Grpc.Stats;
using Grpc.Core;
using Grpc.Net.ClientFactory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Crowd.Admin.Api.Services
{
    /// <summary>Ket qua mot lan tong hop.</summary>
    public sealed class KetQuaTongHop
    {
        /// <summary>Ngay moi nhat da co trong bang sau lan nay; null = chua co ngay nao (he thong chua co du lieu).</summary>
        public DateOnly? TongHopToi { get; set; }

        /// <summary>Hom qua (gio Viet Nam) — ngay moi nhat co the tong hop.</summary>
        public DateOnly NgayMoiNhat { get; set; }

        public int SoNgayMoi { get; set; }

        /// <summary>true = da tong hop toi hom qua (hoac chua co du lieu nao de tong hop).</summary>
        public bool DaDu { get; set; }

        /// <summary>Mot lan tong hop khac dang chay (ban admin khac / job) — lan nay khong lam gi.</summary>
        public bool DangChay { get; set; }

        /// <summary>Vi sao chua du (loi le cho admin, khong thuat ngu ky thuat); null khi DaDu.</summary>
        public string? LyDo { get; set; }
    }

    /// <summary>
    /// Tong hop thong ke ngay (FM-09, kien truc 3.57): hoi bon service chu du lieu qua gRPC StatsSource cac NGAY DA QUA
    /// chua tong hop, ghi MOT dong moi ngay vao ClickHouse admin.thong_ke_ngay (chi them). Job 00:00 va nut "Tong hop
    /// ngay" deu goi day.
    ///
    ///   1. Khoa tu van Postgres (pg_try_advisory_lock tren admin_db): moi luc chi MOT lan tong hop tren moi ban admin.
    ///   2. Ngay bat dau = ngay sau ngay cuoi da co trong bang; bang rong → ngay SOM NHAT co du lieu o bat ky nguon nao
    ///      (GetCoverage.first_date).
    ///   3. Ngay ket thuc = min(hom qua, ready_through cua moi nguon) — ledger chi tra ngay da khep doi soat.
    ///   4. Hoi theo lo admin.stats_batch_days ngay; bon nguon hoi song song. MOT nguon khong tra loi → khong ghi ngay nao
    ///      cua lo do, dung lai (job thu lai sau admin.stats_retry_interval). Mot ngay chi duoc ghi khi DU bon nguon.
    /// </summary>
    public sealed class TongHopThongKeService
    {
        public const string NguonTaiKhoan = "accounts";
        public const string NguonDuAn = "projects";
        public const string NguonTien = "money";
        public const string NguonGianLan = "fraud";

        /// <summary>Ten client gRPC dang ky trong Program (AddGrpcClient theo ten) — moi nguon mot dia chi.</summary>
        public static readonly string[] CacNguon = new string[] { NguonTaiKhoan, NguonDuAn, NguonTien, NguonGianLan };

        public const string BoiJob = "job";

        private const long KhoaTongHop = 3_570_001;

        private readonly GrpcClientFactory _grpc;
        private readonly ThongKeNgayStore _kho;
        private readonly ISettings _settings;
        private readonly InternalApiOptions _noiBo;
        private readonly string _pg;
        private readonly TimeProvider _clock;
        private readonly ILogger<TongHopThongKeService> _logger;

        public TongHopThongKeService(
            GrpcClientFactory grpc,
            ThongKeNgayStore kho,
            ISettings settings,
            IOptions<InternalApiOptions> noiBo,
            IConfiguration configuration,
            TimeProvider clock,
            ILogger<TongHopThongKeService> logger)
        {
            if (grpc == null)
            {
                throw new ArgumentNullException(nameof(grpc));
            }

            if (kho == null)
            {
                throw new ArgumentNullException(nameof(kho));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (noiBo == null)
            {
                throw new ArgumentNullException(nameof(noiBo));
            }

            if (configuration == null)
            {
                throw new ArgumentNullException(nameof(configuration));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _grpc = grpc;
            _kho = kho;
            _settings = settings;
            _noiBo = noiBo.Value;
            _pg = configuration.GetConnectionString("AdminDb") ?? throw new InvalidOperationException("Thieu ConnectionStrings:AdminDb.");
            _clock = clock;
            _logger = logger;
        }

        /// <summary>Ten nguon de hien cho admin.</summary>
        public static string TenNguon(string nguon)
        {
            if (nguon == NguonTaiKhoan)
            {
                return "tài khoản";
            }

            if (nguon == NguonDuAn)
            {
                return "dự án";
            }

            if (nguon == NguonTien)
            {
                return "tiền";
            }

            if (nguon == NguonGianLan)
            {
                return "gian lận";
            }

            return nguon;
        }

        /// <param name="boi">"job" hoac id admin bam nut.</param>
        public async Task<KetQuaTongHop> TongHopAsync(string boi, CancellationToken ct)
        {
            KetQuaTongHop kq = new KetQuaTongHop();
            kq.NgayMoiNhat = ThongKeNoiBo.HomQua(_clock.GetUtcNow());
            await using (NpgsqlConnection khoa = new NpgsqlConnection(_pg))
            {
                await khoa.OpenAsync(ct);
                if (!await LayKhoaAsync(khoa, ct))
                {
                    kq.TongHopToi = await _kho.NgayCuoiAsync(ct);
                    kq.DangChay = true;
                    kq.LyDo = "Đang có một lượt tổng hợp khác chạy, thử lại sau ít phút.";
                    return kq;
                }

                try
                {
                    await ChayAsync(kq, boi, ct);
                }
                finally
                {
                    await NhaKhoaAsync(khoa);
                }
            }

            return kq;
        }

        private async Task ChayAsync(KetQuaTongHop kq, string boi, CancellationToken ct)
        {
            DateOnly homQua = kq.NgayMoiNhat;
            DateOnly? daToi = await _kho.NgayCuoiAsync(ct);
            kq.TongHopToi = daToi;
            if (daToi.HasValue && daToi.Value >= homQua)
            {
                kq.DaDu = true;
                return;
            }

            // Pham vi du lieu cua tung nguon.
            Dictionary<string, CoverageResponse> phamVi = new Dictionary<string, CoverageResponse>(StringComparer.Ordinal);
            List<Task<CoverageResponse?>> hoi = new List<Task<CoverageResponse?>>();
            foreach (string nguon in CacNguon)
            {
                hoi.Add(PhamViAsync(nguon, ct));
            }

            CoverageResponse?[] traLoi = await Task.WhenAll(hoi);
            for (int i = 0; i < CacNguon.Length; i++)
            {
                if (traLoi[i] == null)
                {
                    kq.LyDo = "Chưa hỏi được số liệu " + TenNguon(CacNguon[i]) + " (dịch vụ chưa trả lời). Hệ thống sẽ tự thử lại.";
                    return;
                }

                phamVi[CacNguon[i]] = traLoi[i]!;
            }

            KeHoachTongHop kh = LapKeHoach(daToi, homQua, phamVi);
            if (kh.ChuaCoDuLieu)
            {
                // Chua nguon nao co du lieu: khong co gi de tong hop.
                kq.DaDu = true;
                return;
            }

            int soNgayMoiLo = Math.Max(1, _settings.SoNguyen(SettingKeys.AdminStatsBatchDays));
            Guid lan = Guid.CreateVersion7();
            for (DateOnly a = kh.Tu; a <= kh.Den; a = a.AddDays(soNgayMoiLo))
            {
                DateOnly b = a.AddDays(soNgayMoiLo - 1);
                if (b > kh.Den)
                {
                    b = kh.Den;
                }

                string? loi = await MotLoAsync(a, b, boi, lan, ct);
                if (loi != null)
                {
                    kq.LyDo = loi;
                    return;
                }

                kq.TongHopToi = b;
                kq.SoNgayMoi = kq.SoNgayMoi + (b.DayNumber - a.DayNumber + 1);
            }

            if (kh.NguonCham != null)
            {
                kq.LyDo = "Số liệu " + TenNguon(kh.NguonCham) + " mới chốt tới hết ngày " + NgayVn(kh.Den)
                    + "; các ngày sau sẽ được tổng hợp khi chốt xong.";
                return;
            }

            kq.DaDu = true;
        }

        /// <summary>Hoi bon nguon cho [a, b], ghi cac ngay do. Tra ly do neu khong ghi duoc (null = da ghi).</summary>
        private async Task<string?> MotLoAsync(DateOnly a, DateOnly b, string boi, Guid lan, CancellationToken ct)
        {
            DailyStatsRequest yeuCau = new DailyStatsRequest { FromDate = ThongKeNoiBo.Ngay(a), ToDate = ThongKeNoiBo.Ngay(b) };
            List<Task<DailyStatsResponse?>> viec = new List<Task<DailyStatsResponse?>>();
            foreach (string nguon in CacNguon)
            {
                viec.Add(SoLieuAsync(nguon, yeuCau, ct));
            }

            DailyStatsResponse?[] ketQua = await Task.WhenAll(viec);
            List<DailyStatsResponse> du = new List<DailyStatsResponse>();
            for (int i = 0; i < CacNguon.Length; i++)
            {
                if (ketQua[i] == null)
                {
                    return "Chưa lấy được số liệu " + TenNguon(CacNguon[i]) + " cho ngày " + NgayVn(a)
                        + (a == b ? string.Empty : " – " + NgayVn(b)) + ". Hệ thống sẽ tự thử lại.";
                }

                du.Add(ketQua[i]!);
            }

            List<DongThongKeNgay> dong = GopNgay(a, b, du, _clock.GetUtcNow(), boi, lan);
            await _kho.GhiAsync(dong, ct);
            _logger.LogInformation("Thong ke ngay: da tong hop {Tu} → {Den} ({So} ngay, boi {Boi})", a, b, dong.Count, boi);
            return null;
        }

        /// <summary>Khoang ngay can tong hop lan nay. Ham thuan — test duoc.</summary>
        public static KeHoachTongHop LapKeHoach(DateOnly? daToi, DateOnly homQua, IReadOnlyDictionary<string, CoverageResponse> phamVi)
        {
            if (phamVi == null)
            {
                throw new ArgumentNullException(nameof(phamVi));
            }

            DateOnly? tu = daToi.HasValue ? daToi.Value.AddDays(1) : null;
            if (!tu.HasValue)
            {
                // Lan dau: ngay som nhat co du lieu o bat ky nguon nao.
                foreach (CoverageResponse p in phamVi.Values)
                {
                    DateOnly d;
                    if (DocNgay(p.FirstDate, out d) && (!tu.HasValue || d < tu.Value))
                    {
                        tu = d;
                    }
                }

                if (!tu.HasValue)
                {
                    return new KeHoachTongHop(true, homQua, homQua, null);
                }
            }

            DateOnly den = homQua;
            string? cham = null;
            foreach (KeyValuePair<string, CoverageResponse> p in phamVi)
            {
                DateOnly d;
                if (!DocNgay(p.Value.ReadyThrough, out d))
                {
                    d = tu.Value.AddDays(-1);
                }

                if (d < den)
                {
                    den = d;
                    cham = p.Key;
                }
            }

            return new KeHoachTongHop(false, tu.Value, den, cham);
        }

        /// <summary>Gop ket qua bon nguon thanh mot dong moi ngay trong [a, b] (ngay khong co so = 0). Ham thuan — test duoc.</summary>
        public static List<DongThongKeNgay> GopNgay(DateOnly a, DateOnly b, IReadOnlyList<DailyStatsResponse> nguon, DateTimeOffset luc, string boi, Guid lan)
        {
            if (nguon == null)
            {
                throw new ArgumentNullException(nameof(nguon));
            }

            Dictionary<DateOnly, Dictionary<string, long>> theoNgay = new Dictionary<DateOnly, Dictionary<string, long>>();
            for (DateOnly d = a; d <= b; d = d.AddDays(1))
            {
                theoNgay[d] = new Dictionary<string, long>(StringComparer.Ordinal);
            }

            foreach (DailyStatsResponse r in nguon)
            {
                foreach (DailyMetric m in r.Metrics)
                {
                    DateOnly d;
                    Dictionary<string, long>? gt;
                    if (!DocNgay(m.Date, out d) || !theoNgay.TryGetValue(d, out gt))
                    {
                        continue;
                    }

                    long cu;
                    gt[m.Metric] = (gt.TryGetValue(m.Metric, out cu) ? cu : 0) + m.Value;
                }
            }

            List<DongThongKeNgay> ds = new List<DongThongKeNgay>();
            for (DateOnly d = a; d <= b; d = d.AddDays(1))
            {
                ds.Add(new DongThongKeNgay(d, theoNgay[d], luc, boi, lan));
            }

            return ds;
        }

        private async Task<CoverageResponse?> PhamViAsync(string nguon, CancellationToken ct)
        {
            try
            {
                StatsSource.StatsSourceClient client = _grpc.CreateClient<StatsSource.StatsSourceClient>(nguon);
                return await client.GetCoverageAsync(new CoverageRequest(), InternalGrpc.Khoa(_noiBo), HetGio(), ct);
            }
            catch (RpcException ex)
            {
                _logger.LogWarning(ex, "Thong ke ngay: nguon {Nguon} khong tra loi pham vi ({Ma})", nguon, ex.StatusCode);
                return null;
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogWarning(ex, "Thong ke ngay: chua cau hinh nguon {Nguon}", nguon);
                return null;
            }
        }

        private async Task<DailyStatsResponse?> SoLieuAsync(string nguon, DailyStatsRequest yeuCau, CancellationToken ct)
        {
            try
            {
                StatsSource.StatsSourceClient client = _grpc.CreateClient<StatsSource.StatsSourceClient>(nguon);
                return await client.GetDailyStatsAsync(yeuCau, InternalGrpc.Khoa(_noiBo), HetGio(), ct);
            }
            catch (RpcException ex)
            {
                _logger.LogWarning(ex, "Thong ke ngay: nguon {Nguon} khong tra so lieu {Tu} → {Den} ({Ma})",
                    nguon, yeuCau.FromDate, yeuCau.ToDate, ex.StatusCode);
                return null;
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogWarning(ex, "Thong ke ngay: chua cau hinh nguon {Nguon}", nguon);
                return null;
            }
        }

        private DateTime HetGio()
        {
            // Mot lo toi da 366 ngay quet chi muc: cho rong hon timeout goi noi bo thuong.
            return DateTime.UtcNow.AddSeconds(Math.Max(30, _noiBo.TimeoutSeconds * 3));
        }

        private static async Task<bool> LayKhoaAsync(NpgsqlConnection c, CancellationToken ct)
        {
            await using (NpgsqlCommand cmd = new NpgsqlCommand("SELECT pg_try_advisory_lock(@k)", c))
            {
                cmd.Parameters.AddWithValue("k", KhoaTongHop);
                object? v = await cmd.ExecuteScalarAsync(ct);
                return v is bool && (bool)v;
            }
        }

        private async Task NhaKhoaAsync(NpgsqlConnection c)
        {
            try
            {
                await using (NpgsqlCommand cmd = new NpgsqlCommand("SELECT pg_advisory_unlock(@k)", c))
                {
                    cmd.Parameters.AddWithValue("k", KhoaTongHop);
                    await cmd.ExecuteScalarAsync(CancellationToken.None);
                }
            }
            catch (NpgsqlException ex)
            {
                // Dong ket noi cung tu nha khoa phien.
                _logger.LogWarning(ex, "Thong ke ngay: khong nha duoc khoa — dong ket noi se nha");
            }
        }

        private static bool DocNgay(string? s, out DateOnly d)
        {
            return DateOnly.TryParseExact(s ?? string.Empty, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d);
        }

        private static string NgayVn(DateOnly d)
        {
            return d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Khoang ngay mot lan tong hop: [Tu, Den]; NguonCham = nguon lam Den som hon hom qua (null = khong).</summary>
    public sealed class KeHoachTongHop
    {
        public KeHoachTongHop(bool chuaCoDuLieu, DateOnly tu, DateOnly den, string? nguonCham)
        {
            ChuaCoDuLieu = chuaCoDuLieu;
            Tu = tu;
            Den = den;
            NguonCham = nguonCham;
        }

        public bool ChuaCoDuLieu { get; }

        public DateOnly Tu { get; }

        public DateOnly Den { get; }

        public string? NguonCham { get; }
    }
}
