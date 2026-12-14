using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Persistence.Consumers;
using Crowd.BuildingBlocks.Settings;
using Crowd.Contracts.Admin;
using Crowd.Contracts.Ledger;
using Crowd.Ledger.Domain.DoiSoat;
using Crowd.Ledger.Domain.Withdrawals;
using Crowd.Ledger.Infrastructure.ClickHouse;
using Crowd.Ledger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Crowd.Ledger.Api.Services
{
    /// <summary>
    /// JOB DOI SOAT SO CAI (kien truc 3.48). Postgres van la nguon su that; ClickHouse giu BAN SAO lich su va so du
    /// cuoi ngay de doi soat khong quet ca bang transfers tren database phuc vu nguoi dung.
    ///
    ///   Chep      (moi ledger.ch_copy_interval): lan chuyen moi → ban sao. Chong lan 15 giay de lan chuyen ghi xong
    ///             muon (created_at dat truoc luc commit) van duoc chep; trung thi ban sao tu bo.
    ///   Khep ngay (sau nua dem + ledger.reconcile_close_after, theo gio Viet Nam):
    ///             1. bien dong tung tai khoan trong ngay: Postgres vs ban sao — lech thi chep lai ca ngay, van lech
    ///                thi DUNG (khong khep cac ngay sau) va bao doi ky thuat;
    ///             2. so du cuoi ngay = cuoi ngay truoc + vao − ra (tinh tren ClickHouse);
    ///             3. so du Postgres TAI CUOI NGAY (so du hien tai tru phan lich su sau nua dem) cua dung cac tai
    ///                khoan co bien dong trong ngay vs so du cuoi ngay; va khong tai khoan nao am (tru tai khoan cong).
    ///   Toan bo   (moi ledger.reconcile_full_every): so du MOI tai khoan (ke ca tai khoan lau khong giao dich — bat
    ///             truong hop sua thang cot balance) + kiem lai vai ngay cu ngau nhien (bat lich su ngay cu bi sua).
    ///   Tien treo (moi vong): tien nam lau o tai khoan trung gian — lenh rut da duyet qua lau chua co ket qua → event
    ///             withdrawal.payout_overdue MOT LAN moi lenh (notification bao admin, C17; khong con viec tay);
    ///             ky quy con tien cua du an da dong → ops.technical_alert MOT lan moi du an (email doi ky thuat, kien truc 3.74). (Khong con khoan treo thu nhap — kien truc 3.52.)
    ///   Canh bao ky thuat (C12): lech van con sau khi chep lai → ops.reconciliation_alert (email doi ky thuat). Chong bao
    ///             trung BEN o bang reconciliation_alerts: cung mot ngay lech nhac toi da mot lan moi 24 gio.
    ///
    /// Doc Postgres trong MOT transaction REPEATABLE READ READ ONLY cho moi phep so (so du + lich su sau nua dem cung
    /// mot anh chup). So lieu Postgres duoc day theo lo vao bang tam tren ClickHouse roi so bang SQL o do: so tai
    /// khoan len hang trieu cung khong nap het vao RAM cua ledger.
    ///
    /// Nhieu ban sao ledger: moi viec giu mot khoa tu van PHIEN (pg_try_advisory_lock) — ban nao lay duoc thi chay,
    /// ban khac bo qua vong nay. Day la khoa cua JOB, khong dung vao duong ghi tien.
    /// </summary>
    public sealed class DoiSoatSoCaiService
    {
        public const string LoaiNgay = "ngay";
        public const string LoaiToanBo = "toan_bo";
        public const string LoaiTienTreo = "tien_treo";

        private const long KhoaChep = 3_480_001;
        private const long KhoaDoiSoat = 3_480_002;
        private const int LoTaiKhoan = 5000;
        private const int LoDay = 10000;
        private const int ToiDaViecMoiLoai = 200;
        private static readonly TimeSpan ChongLan = TimeSpan.FromSeconds(15);

        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        private readonly string _pg;
        private readonly SoCaiClickStore _kho;
        private readonly ISettings _settings;
        private readonly TimeProvider _clock;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<DoiSoatSoCaiService> _logger;

        // Trang thai trong bo nho cua MOT tien trinh: moc da chep, ca ky thuat da phat (chi de khoi phat lai moi 5 phut — khoi
        // dong lai thi phat lai mot lan, notification-svc chong trung BEN theo CaseKey, kien truc 3.74). Canh bao doi soat
        // (BaoKyThuatAsync) KHONG o day: dedupe ben o bang reconciliation_alerts.
        private readonly HashSet<string> _caDaPhat = new HashSet<string>(StringComparer.Ordinal);
        private DateTimeOffset? _mocChep;
        private bool _daTaoBang;

        public DoiSoatSoCaiService(
            string chuoiKetNoiPostgres,
            SoCaiClickStore kho,
            ISettings settings,
            TimeProvider clock,
            IServiceScopeFactory scopeFactory,
            ILogger<DoiSoatSoCaiService> logger)
        {
            if (string.IsNullOrWhiteSpace(chuoiKetNoiPostgres))
            {
                throw new ArgumentException("Thieu chuoi ket noi Postgres.", nameof(chuoiKetNoiPostgres));
            }

            _pg = chuoiKetNoiPostgres;
            if (kho == null)
            {
                throw new ArgumentNullException(nameof(kho));
            }

            _kho = kho;
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            _settings = settings;
            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            _clock = clock;
            if (scopeFactory == null)
            {
                throw new ArgumentNullException(nameof(scopeFactory));
            }

            _scopeFactory = scopeFactory;
            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _logger = logger;
        }

        // =====================================================================
        // Chep sang ban sao
        // =====================================================================

        /// <summary>Mot vong chep. Tra so lan chuyen da gui sang ban sao (−1 = ban khac dang chep).</summary>
        public async Task<int> ChepAsync(CancellationToken ct)
        {
            await DamBaoBangAsync(ct);
            NpgsqlConnection? khoa = await MoKhoaAsync(KhoaChep, ct);
            if (khoa == null)
            {
                return -1;
            }

            await using (khoa)
            {

                if (!_mocChep.HasValue)
                {
                    _mocChep = await _kho.MocChepAsync(ct) ?? DateTimeOffset.UnixEpoch;
                }

                DateTimeOffset tu = _mocChep.Value == DateTimeOffset.UnixEpoch ? DateTimeOffset.UnixEpoch : _mocChep.Value - ChongLan;
                KetQuaChep kq = await ChepKhoangAsync(tu, null, ct);
                if (kq.LonNhat.HasValue && kq.LonNhat.Value > _mocChep.Value)
                {
                    _mocChep = kq.LonNhat.Value;
                }

                return kq.SoDong;
            }
        }

        private sealed class KetQuaChep
        {
            public int SoDong { get; set; }

            public DateTimeOffset? LonNhat { get; set; }
        }

        /// <summary>Chep moi lan chuyen co created_at trong [tu, den) (den null = toi hien tai), theo trang (created_at, id).</summary>
        private async Task<KetQuaChep> ChepKhoangAsync(DateTimeOffset tu, DateTimeOffset? den, CancellationToken ct)
        {
            int lo = _settings.SoNguyen(SettingKeys.LedgerChCopyBatch);
            DateTimeOffset conTroLuc = tu.ToUniversalTime();
            long conTroId = 0;
            KetQuaChep kq = new KetQuaChep();

            await using (NpgsqlConnection c = new NpgsqlConnection(_pg))
            {
                await c.OpenAsync(ct);
                while (true)
                {
                    List<DongChuyen> trang = new List<DongChuyen>(lo);
                    await using (NpgsqlCommand cmd = new NpgsqlCommand(
                        "SELECT id, type, reference, from_account, to_account, amount, created_at FROM transfers "
                        + "WHERE (created_at, id) > (@c, @i)" + (den.HasValue ? " AND created_at < @den" : string.Empty)
                        + " ORDER BY created_at, id LIMIT @n", c))
                    {
                        cmd.Parameters.AddWithValue("c", conTroLuc);
                        cmd.Parameters.AddWithValue("i", conTroId);
                        cmd.Parameters.AddWithValue("n", lo);
                        if (den.HasValue)
                        {
                            cmd.Parameters.AddWithValue("den", den.Value.ToUniversalTime());
                        }

                        await using (NpgsqlDataReader r = await cmd.ExecuteReaderAsync(ct))
                        {
                            while (await r.ReadAsync(ct))
                            {
                                trang.Add(new DongChuyen
                                {
                                    Id = r.GetInt64(0),
                                    Type = r.GetString(1),
                                    Reference = r.GetString(2),
                                    FromAccount = r.GetString(3),
                                    ToAccount = r.GetString(4),
                                    Amount = r.GetInt64(5),
                                    CreatedAt = r.GetFieldValue<DateTimeOffset>(6),
                                });
                            }
                        }
                    }

                    if (trang.Count == 0)
                    {
                        break;
                    }

                    await _kho.GhiChuyenAsync(trang, ct);
                    kq.SoDong += trang.Count;
                    DongChuyen cuoi = trang[trang.Count - 1];
                    conTroLuc = cuoi.CreatedAt;
                    conTroId = cuoi.Id;
                    kq.LonNhat = cuoi.CreatedAt;
                    if (trang.Count < lo)
                    {
                        break;
                    }
                }
            }

            return kq;
        }

        // =====================================================================
        // Doi soat
        // =====================================================================

        /// <summary>Mot vong doi soat. epToanBo: admin bam "doi chieu toan bo ngay" (khong cho toi lich).</summary>
        public async Task ChayAsync(bool epToanBo, CancellationToken ct)
        {
            await DamBaoBangAsync(ct);
            NpgsqlConnection? khoa = await MoKhoaAsync(KhoaDoiSoat, ct);
            if (khoa == null)
            {
                return;
            }

            await using (khoa)
            {

                DateTimeOffset bayGio = _clock.GetUtcNow();
                DateOnly? daKhep = await _kho.NgayKhepCuoiAsync(ct);
                DateOnly? ngayDau = daKhep.HasValue ? null : await NgayDauTienAsync(ct);
                List<DateOnly> canKhep = NgayDoiSoat.CanKhep(
                    daKhep, ngayDau, bayGio, _settings.ThoiGian(SettingKeys.LedgerReconcileCloseAfter), NgayDoiSoat.SoNgayToiDaMoiLan);

                if (canKhep.Count > 0)
                {
                    // Bat kip ban sao truoc khi so (lan dau / sau khi dung lau, job chep chua kip toi) — tranh phai
                    // chep lai ca ngay. -1 = ban khac dang chep: cu so, buoc so lai se tu chep bu neu thieu.
                    await ChepAsync(ct);
                }

                List<DongDoiSoat> daKhepLanNay = new List<DongDoiSoat>();
                foreach (DateOnly d in canKhep)
                {
                    DongDoiSoat kq = await KhepNgayAsync(d, ct);
                    if (kq.TrangThai == "loi")
                    {
                        break;
                    }

                    daKhepLanNay.Add(kq);
                }

                if (daKhepLanNay.Count > 0)
                {
                    await KiemSoDuCacNgayAsync(daKhepLanNay, ct);
                    await DoiChieuChiTieuAsync(daKhepLanNay[0].Ngay, daKhepLanNay[daKhepLanNay.Count - 1].Ngay, ct);
                    daKhep = daKhepLanNay[daKhepLanNay.Count - 1].Ngay;
                }

                // Yeu cau "doi chieu toan bo" cua admin luu BEN (reconcile_requests): ban nhan lenh HTTP co the khong lay duoc khoa
                // job (ban kia dang chay) — yeu cau van cho o day toi khi mot ban lay duoc khoa va lam xong (kiem-nhieu-ban 5.11).
                DateTimeOffset? yeuCau = await DocYeuCauToanBoAsync(ct);
                if (daKhep.HasValue && (epToanBo || yeuCau.HasValue || await DenHanToanBoAsync(bayGio, ct)))
                {
                    await DoiChieuToanBoAsync(daKhep.Value, ct);
                    if (yeuCau.HasValue)
                    {
                        await XoaYeuCauToanBoAsync(yeuCau.Value, ct);
                    }
                }

                await QuetTienTreoAsync(bayGio, ct);
            }
        }

        /// <summary>
        /// Admin bam "doi chieu toan bo": ghi yeu cau BEN (upsert theo loai — bam nhieu lan chi con lan gan nhat). Job (ban nao lay
        /// duoc khoa) doc thay va lam; xong moi xoa.
        /// </summary>
        public async Task GhiYeuCauToanBoAsync(CancellationToken ct)
        {
            DateTimeOffset bayGio = _clock.GetUtcNow();
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                LedgerDbContext db = scope.ServiceProvider.GetRequiredService<LedgerDbContext>();
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $@"INSERT INTO reconcile_requests (kind, requested_at) VALUES ({YeuCauDoiSoat.ToanBo}, {bayGio})
                       ON CONFLICT (kind) DO UPDATE SET requested_at = EXCLUDED.requested_at",
                    ct);
            }
        }

        /// <summary>Con yeu cau "doi chieu toan bo" chua lam khong (worker rut ngan thoi gian cho khi con).</summary>
        public async Task<bool> CoYeuCauToanBoAsync(CancellationToken ct)
        {
            return (await DocYeuCauToanBoAsync(ct)).HasValue;
        }

        /// <summary>Lan admin bam gan nhat cua yeu cau chua lam (null = khong co).</summary>
        public async Task<DateTimeOffset?> DocYeuCauToanBoAsync(CancellationToken ct)
        {
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                LedgerDbContext db = scope.ServiceProvider.GetRequiredService<LedgerDbContext>();
                return await db.YeuCauDoiSoats.AsNoTracking()
                    .Where(x => x.Kind == YeuCauDoiSoat.ToanBo)
                    .Select(x => (DateTimeOffset?)x.RequestedAt)
                    .FirstOrDefaultAsync(ct);
            }
        }

        /// <summary>Xoa yeu cau chi khi no van la ban da doc: admin bam them luc job dang chay thi yeu cau moi duoc giu.</summary>
        public async Task XoaYeuCauToanBoAsync(DateTimeOffset daDoc, CancellationToken ct)
        {
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                LedgerDbContext db = scope.ServiceProvider.GetRequiredService<LedgerDbContext>();
                await db.YeuCauDoiSoats.Where(x => x.Kind == YeuCauDoiSoat.ToanBo && x.RequestedAt <= daDoc).ExecuteDeleteAsync(ct);
            }
        }

        /// <summary>Buoc 1–2 cua mot ngay. Tra dong ket qua CHUA ghi (tru khi loi — ghi + bao ngay).</summary>
        private async Task<DongDoiSoat> KhepNgayAsync(DateOnly ngay, CancellationToken ct)
        {
            DateTimeOffset a = NgayDoiSoat.BatDau(ngay);
            DateTimeOffset b = NgayDoiSoat.KetThuc(ngay);

            Guid lan = Guid.CreateVersion7();
            long soLanChuyen = await DayBienDongNgayAsync(lan, a, b, ct);
            KetQuaSo so = await _kho.SoBienDongNgayAsync(lan, ngay, ct);
            if (so.SoLech > 0)
            {
                // Ban sao thieu / thua: chep lai ca ngay tu Postgres roi so lai.
                _logger.LogWarning("Doi soat: ngay {Ngay} ban sao lech {So} tai khoan — chep lai ca ngay", ngay, so.SoLech);
                await ChepKhoangAsync(a, b, ct);
                lan = Guid.CreateVersion7();
                soLanChuyen = await DayBienDongNgayAsync(lan, a, b, ct);
                so = await _kho.SoBienDongNgayAsync(lan, ngay, ct);
            }

            if (so.SoLech > 0)
            {
                // Chep lai van lech: ban sao co dong ma so cai khong co (lich su bi xoa?) hoac chep hong. Khong khep
                // cac ngay sau (so du cuoi ngay sau dua tren ngay nay) — vong sau lam lai.
                _logger.LogError("Doi soat: ngay {Ngay} ban sao van lech so cai sau khi chep lai ({So} tai khoan): {Mau}",
                    ngay, so.SoLech, string.Join("; ", so.Mau));
                DongDoiSoat loi = TaoDong(ngay, LoaiNgay, "loi", soLanChuyen, 0, so.SoLech,
                    "Chưa đối soát được ngày này: bản sao lịch sử chưa khớp sổ cái. Đội kỹ thuật đã được báo.",
                    new Dictionary<string, object> { { "banSaoLech", so.Mau } });
                await _kho.GhiKetQuaAsync(loi, ct);

                // Vong sau (5 phut) van ket o ngay nay → goi lai; BaoKyThuatAsync tu chan, nhac toi da mot lan moi 24 gio.
                await BaoKyThuatAsync(ngay, "chep_loi", (int)Math.Min(so.SoLech, int.MaxValue),
                    "Bản sao lịch sử chuyển tiền trên ClickHouse không khớp Postgres ngay cả sau khi chép lại cả ngày ("
                    + so.SoLech + " tài khoản). Ví dụ: " + string.Join("; ", so.Mau.GetRange(0, Math.Min(5, so.Mau.Count))), ct);

                return loi;
            }

            await HetLoiAsync(ngay, "chep_loi", 0, ct);
            long soTaiKhoan = await _kho.DungSoDuNgayAsync(ngay, ct);
            return TaoDong(ngay, LoaiNgay, "khop", soLanChuyen, soTaiKhoan, 0, string.Empty, null);
        }

        /// <summary>
        /// Buoc 3 cho cac ngay vua khep: so du Postgres tai cuoi ngay cuoi cung vs so du theo lich su, cho moi tai
        /// khoan co bien dong trong cac ngay do; tai khoan am. Ket qua gan vao ngay cuoi (cac ngay truoc ghi "khop").
        /// </summary>
        private async Task KiemSoDuCacNgayAsync(List<DongDoiSoat> ngayDaKhep, CancellationToken ct)
        {
            DateOnly tu = ngayDaKhep[0].Ngay;
            DateOnly den = ngayDaKhep[ngayDaKhep.Count - 1].Ngay;
            Guid lan = Guid.CreateVersion7();

            await using (NpgsqlConnection c = await MoAnhChupAsync(ct))
            await using (NpgsqlTransaction tx = await c.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct))
            {
                await DatChiDocAsync(c, tx, ct);
                DateTimeOffset b = NgayDoiSoat.KetThuc(den);
                long? idSau = await IdDauTienTuAsync(c, tx, b, ct);
                await _kho.DocTaiKhoanHoatDongAsync(tu, den, LoTaiKhoan, async codes =>
                {
                    List<SoDuTaiKhoan> soDu = await SoDuTaiCuoiNgayAsync(c, tx, codes, b, idSau, ct);
                    await _kho.GhiPgSoDuAsync(lan, soDu, ct);
                }, ct);
                await tx.CommitAsync(ct);
            }

            KetQuaSo lech = await _kho.SoSoDuAsync(lan, tu, den, ct);
            KetQuaSo am = await _kho.TaiKhoanAmAsync(tu, den, ct);

            for (int i = 0; i < ngayDaKhep.Count; i++)
            {
                DongDoiSoat d = ngayDaKhep[i];
                bool cuoi = i == ngayDaKhep.Count - 1;
                if (cuoi && (lech.SoLech > 0 || am.SoLech > 0))
                {
                    d.TrangThai = "lech";
                    d.SoLech = lech.SoLech + am.SoLech;
                    d.TomTat = TomTatLech(lech.SoLech, am.SoLech);
                    d.ChiTiet = JsonSerializer.Serialize(new Dictionary<string, object> { { "soDuLech", lech.Mau }, { "taiKhoanAm", am.Mau } }, Json);
                }
                else
                {
                    d.TomTat = "Khớp: " + d.SoLanChuyen.ToString("N0", CultureInfo.GetCultureInfo("vi-VN")) + " lần chuyển tiền, "
                               + d.SoTaiKhoan.ToString("N0", CultureInfo.GetCultureInfo("vi-VN")) + " tài khoản có biến động.";
                }

                d.LanChay = _clock.GetUtcNow();
                await _kho.GhiKetQuaAsync(d, ct);
            }

            if (lech.SoLech > 0)
            {
                _logger.LogError("Doi soat: {So} tai khoan so du lech lich su tai cuoi ngay {Ngay}: {Mau}", lech.SoLech, den, string.Join("; ", lech.Mau));
                await BaoKyThuatAsync(den, "so_du_lech", (int)Math.Min(lech.SoLech, int.MaxValue),
                    "Số dư " + lech.SoLech + " tài khoản không bằng tổng tiền vào trừ tiền ra. Ví dụ: " + string.Join("; ", Dau(lech.Mau, 5)), ct);
            }

            if (am.SoLech > 0)
            {
                _logger.LogError("Doi soat: {So} tai khoan am tai cuoi ngay {Ngay}: {Mau}", am.SoLech, den, string.Join("; ", am.Mau));
                await BaoKyThuatAsync(den, "tai_khoan_am", (int)Math.Min(am.SoLech, int.MaxValue),
                    am.SoLech + " tài khoản (không phải tài khoản cổng) có số dư âm. Ví dụ: " + string.Join("; ", Dau(am.Mau, 5)), ct);
            }
        }

        /// <summary>Doi chieu toan bo tai cuoi ngay den + kiem lai vai ngay cu ngau nhien.</summary>
        private async Task DoiChieuToanBoAsync(DateOnly den, CancellationToken ct)
        {
            Guid lan = Guid.CreateVersion7();
            long soTaiKhoan = 0;
            DateOnly? ngayDau;

            await using (NpgsqlConnection c = await MoAnhChupAsync(ct))
            await using (NpgsqlTransaction tx = await c.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct))
            {
                await DatChiDocAsync(c, tx, ct);
                DateTimeOffset b = NgayDoiSoat.KetThuc(den);
                long? idSau = await IdDauTienTuAsync(c, tx, b, ct);
                string sau = string.Empty;
                while (true)
                {
                    List<string> codes = new List<string>(LoTaiKhoan);
                    await using (NpgsqlCommand cmd = new NpgsqlCommand("SELECT code FROM accounts WHERE code > @sau ORDER BY code LIMIT @n", c, tx))
                    {
                        cmd.Parameters.AddWithValue("sau", sau);
                        cmd.Parameters.AddWithValue("n", LoTaiKhoan);
                        await using (NpgsqlDataReader r = await cmd.ExecuteReaderAsync(ct))
                        {
                            while (await r.ReadAsync(ct))
                            {
                                codes.Add(r.GetString(0));
                            }
                        }
                    }

                    if (codes.Count == 0)
                    {
                        break;
                    }

                    List<SoDuTaiKhoan> soDu = await SoDuTaiCuoiNgayAsync(c, tx, codes, b, idSau, ct);
                    await _kho.GhiPgSoDuAsync(lan, soDu, ct);
                    soTaiKhoan += codes.Count;
                    sau = codes[codes.Count - 1];
                    if (codes.Count < LoTaiKhoan)
                    {
                        break;
                    }
                }

                ngayDau = await NgayDauTienAsync(c, tx, ct);
                await tx.CommitAsync(ct);
            }

            KetQuaSo lech = await _kho.SoSoDuAsync(lan, null, den, ct);
            KetQuaSo am = await _kho.TaiKhoanAmAsync(null, den, ct);

            // Ngay cu ngau nhien (khong tinh ngay vua khep — vua so xong).
            List<string> ngaySai = new List<string>();
            List<string> mauSai = new List<string>();
            List<DateOnly> ngayKiem = new List<DateOnly>();
            if (ngayDau.HasValue && ngayDau.Value < den)
            {
                ngayKiem = NgayDoiSoat.ChonNgayKiemLai(ngayDau.Value, den.AddDays(-1),
                    _settings.SoNguyen(SettingKeys.LedgerReconcileSampleDays), unchecked((int)_clock.GetUtcNow().ToUnixTimeSeconds()));
                foreach (DateOnly d in ngayKiem)
                {
                    Guid lanNgay = Guid.CreateVersion7();
                    await DayBienDongNgayAsync(lanNgay, NgayDoiSoat.BatDau(d), NgayDoiSoat.KetThuc(d), ct);
                    KetQuaSo kq = await _kho.KiemLaiNgayAsync(lanNgay, d, ct);
                    if (kq.SoLech > 0)
                    {
                        ngaySai.Add(d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                        mauSai.AddRange(Dau(kq.Mau, 5));
                    }
                }
            }

            long soLech = lech.SoLech + am.SoLech + ngaySai.Count;
            string tomTat;
            if (soLech == 0)
            {
                tomTat = "Khớp: đã đối chiếu " + soTaiKhoan.ToString("N0", CultureInfo.GetCultureInfo("vi-VN"))
                         + " tài khoản và kiểm lại " + ngayKiem.Count + " ngày cũ.";
            }
            else
            {
                tomTat = TomTatLech(lech.SoLech, am.SoLech)
                         + (ngaySai.Count > 0 ? " Lịch sử " + ngaySai.Count + " ngày cũ đã bị thay đổi so với bản sao." : string.Empty);
            }

            DongDoiSoat dong = TaoDong(den, LoaiToanBo, soLech == 0 ? "khop" : "lech", 0, soTaiKhoan, soLech, tomTat,
                new Dictionary<string, object>
                {
                    { "soDuLech", lech.Mau },
                    { "taiKhoanAm", am.Mau },
                    { "ngayKiemLai", ngayKiem.ConvertAll(x => x.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) },
                    { "ngayLichSuBiSua", ngaySai },
                    { "mauLichSuBiSua", mauSai },
                });
            await _kho.GhiKetQuaAsync(dong, ct);
            await HetLoiAsync(den, "so_du_lech", lech.SoLech, ct);
            await HetLoiAsync(den, "tai_khoan_am", am.SoLech, ct);
            await HetLoiAsync(den, "lich_su_bi_sua", ngaySai.Count, ct);

            if (lech.SoLech > 0)
            {
                await BaoKyThuatAsync(den, "so_du_lech", (int)Math.Min(lech.SoLech, int.MaxValue),
                    "Đối chiếu toàn bộ: số dư " + lech.SoLech + " tài khoản không bằng lịch sử. Ví dụ: " + string.Join("; ", Dau(lech.Mau, 5)), ct);
            }

            if (am.SoLech > 0)
            {
                await BaoKyThuatAsync(den, "tai_khoan_am", (int)Math.Min(am.SoLech, int.MaxValue),
                    "Đối chiếu toàn bộ: " + am.SoLech + " tài khoản bị âm. Ví dụ: " + string.Join("; ", Dau(am.Mau, 5)), ct);
            }

            if (ngaySai.Count > 0)
            {
                _logger.LogError("Doi soat: lich su cac ngay {Ngay} khac ban sao: {Mau}", string.Join(", ", ngaySai), string.Join("; ", mauSai));
                await BaoKyThuatAsync(den, "lich_su_bi_sua", ngaySai.Count,
                    "Lịch sử chuyển tiền các ngày " + string.Join(", ", ngaySai) + " trên Postgres khác bản sao đã khép. Ví dụ: "
                    + string.Join("; ", Dau(mauSai, 5)), ct);
            }
        }

        /// <summary>
        /// Bang tong hop chi tieu cua nguoi thue (C30, kien truc 3.74) vs so cai, CHI cho cac ngay vua khep (doc dung khoang
        /// created_at / day cua cac ngay do, khong quet ca bang). Lech = loi ky thuat (ket qua dung ghi tien da dung, chi thong ke
        /// sai) → email doi ky thuat, nhac toi da mot lan moi ngay nhu cac loi doi soat khac; sach thi xoa dong "da bao".
        /// </summary>
        private async Task DoiChieuChiTieuAsync(DateOnly tu, DateOnly den, CancellationToken ct)
        {
            ChiTieuDoiChieu.KetQua kq;
            try
            {
                using (IServiceScope scope = _scopeFactory.CreateScope())
                {
                    LedgerDbContext db = scope.ServiceProvider.GetRequiredService<LedgerDbContext>();
                    kq = await ChiTieuDoiChieu.KiemAsync(db, tu, den, ct);
                }
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                // Phep kiem phu nay loi (khong phai lech) thi khong chan cac buoc doi soat tien con lai; vong sau kiem lai.
                _logger.LogWarning(ex, "Doi soat: chua kiem duoc bang tong hop chi tieu cac ngay {Tu}..{Den}", tu, den);
                return;
            }

            await HetLoiAsync(den, "chi_tieu_lech", kq.SoHangLech, ct);
            if (kq.Khop)
            {
                return;
            }

            _logger.LogError("Doi soat: bang tong hop chi tieu lech so cai cac ngay {Tu}..{Den}: {MoTa}", tu, den, ChiTieuDoiChieu.MoTa(kq));
            await BaoKyThuatAsync(den, "chi_tieu_lech", kq.SoHangLech, ChiTieuDoiChieu.MoTa(kq), ct);
        }

        private async Task<bool> DenHanToanBoAsync(DateTimeOffset bayGio, CancellationToken ct)
        {
            List<DongDoiSoat> gan = await _kho.GanNhatAsync(LoaiToanBo, 1, ct);
            return gan.Count == 0 || gan[0].LanChay + _settings.ThoiGian(SettingKeys.LedgerReconcileFullEvery) <= bayGio;
        }

        // =====================================================================
        // Tien treo o tai khoan trung gian
        // =====================================================================

        private async Task QuetTienTreoAsync(DateTimeOffset bayGio, CancellationToken ct)
        {
            TimeSpan sauRut = _settings.ThoiGian(SettingKeys.LedgerStuckPayoutAfter);
            TimeSpan sauKyQuy = _settings.ThoiGian(SettingKeys.LedgerStuckEscrowAfter);

            // 1. Lenh rut da duyet (tien o payout:in_flight) qua lau chua co ket qua: MOT event moi lenh.
            await BaoLenhRutQuaHanAsync(bayGio, sauRut, ct);

            List<OpsTechnicalAlert> ca = new List<OpsTechnicalAlert>();
            long soRut = 0;
            long tienRut = 0;
            long soKyQuy = 0;
            long tienKyQuy = 0;

            await using (NpgsqlConnection c = new NpgsqlConnection(_pg))
            {
                await c.OpenAsync(ct);

                // Thong ke cho ket qua "tien_treo": tong lenh rut dang qua han (ke ca lenh da bao admin) — di theo
                // ix_withdrawals_dang_chi, chi cham cac lenh da duyet chua chot.
                await using (NpgsqlCommand cmd = new NpgsqlCommand(
                    "SELECT count(*), COALESCE(sum(amount_vnd), 0)::bigint FROM withdrawals "
                    + "WHERE state = 'Requested' AND created_at <= @moc AND COALESCE(reviewed_at, created_at) <= @moc", c))
                {
                    cmd.Parameters.AddWithValue("moc", (bayGio - sauRut).ToUniversalTime());
                    await using (NpgsqlDataReader r = await cmd.ExecuteReaderAsync(ct))
                    {
                        if (await r.ReadAsync(ct))
                        {
                            soRut = r.GetInt64(0);
                            tienRut = r.GetInt64(1);
                        }
                    }
                }

                // 2. Du an da dong ma ky quy van con tien (partial index ix_accounts_ky_quy_con_tien — vai dong).
                await using (NpgsqlCommand cmd = new NpgsqlCommand(
                    "SELECT e.project_id, e.owner_id, a.balance, e.closed_at FROM accounts a "
                    + "JOIN project_escrows e ON a.code = 'escrow:project:' || e.project_id::text "
                    + "WHERE a.code LIKE 'escrow:%' AND a.balance <> 0 AND e.state = 'Closed' AND e.closed_at < @moc "
                    + "ORDER BY e.closed_at LIMIT @n", c))
                {
                    cmd.Parameters.AddWithValue("moc", (bayGio - sauKyQuy).ToUniversalTime());
                    cmd.Parameters.AddWithValue("n", ToiDaViecMoiLoai);
                    await using (NpgsqlDataReader r = await cmd.ExecuteReaderAsync(ct))
                    {
                        while (await r.ReadAsync(ct))
                        {
                            Guid projectId = r.GetGuid(0);
                            long conLai = r.GetInt64(2);
                            soKyQuy++;
                            tienKyQuy += conLai;
                            ca.Add(new OpsTechnicalAlert
                            {
                                CaseKey = "ky_quy_con_tien:" + projectId.ToString("D"),
                                Source = "ledger-svc",
                                Kind = "ky_quy_con_tien",
                                Title = "Dự án đã đóng nhưng ký quỹ còn tiền",
                                Description = "Dự án " + projectId.ToString("D") + " đã đóng lúc " + GioVietNam(r.GetFieldValue<DateTimeOffset>(3))
                                              + " nhưng tài khoản ký quỹ vẫn còn " + CaKyThuat.Tien(conLai) + " chưa trả lại người thuê. "
                                              + "Chỉ xảy ra khi code đóng ký quỹ lỗi hoặc dữ liệu hỏng. Xem lịch sử chuyển tiền của dự án (bảng transfers), "
                                              + "tìm vì sao phần còn lại không được hoàn, rồi hoàn về ví người thuê bằng bút toán sửa.",
                                ProjectId = projectId,
                                UserId = r.GetGuid(1),
                                AmountVnd = conLai,
                                SourceEventType = "ledger.reconciliation",
                            });
                        }
                    }
                }
            }

            List<OpsTechnicalAlert> moi = ca.FindAll(v => !_caDaPhat.Contains(v.CaseKey));
            if (moi.Count > 0)
            {
                foreach (OpsTechnicalAlert v in moi)
                {
                    _logger.LogError("Doi soat: {Kind} — {Mo}", v.Kind, v.Description);
                }

                await PhatAsync(moi, ct);
                foreach (OpsTechnicalAlert v in moi)
                {
                    _caDaPhat.Add(v.CaseKey);
                }
            }

            DateOnly homNay = NgayDoiSoat.CuaThoiDiem(bayGio);
            long tong = soRut + soKyQuy;
            List<string> phan = new List<string>();
            if (soRut > 0)
            {
                phan.Add(soRut + " lệnh rút đã duyệt quá " + SoGio(sauRut) + " chưa chuyển xong (" + CaKyThuat.Tien(tienRut) + ")");
            }

            if (soKyQuy > 0)
            {
                phan.Add(soKyQuy + " dự án đã đóng còn tiền ký quỹ (" + CaKyThuat.Tien(tienKyQuy) + ")");
            }

            await _kho.GhiKetQuaAsync(TaoDong(homNay, LoaiTienTreo, tong == 0 ? "khop" : "lech", 0, 0, tong,
                tong == 0 ? "Không có tiền nằm treo quá hạn." : string.Join("; ", phan) + ".",
                new Dictionary<string, object>
                {
                    { "lenhRutTreo", soRut }, { "tienLenhRutTreo", tienRut },
                    { "kyQuyConTien", soKyQuy }, { "tienKyQuyConTien", tienKyQuy },
                }), ct);
        }

        /// <summary>
        /// C17: lenh rut da duyet qua <paramref name="sauRut"/> chua chuyen → phat withdrawal.payout_overdue, MOT LAN moi lenh.
        /// Danh dau (payout_overdue_notified_at) va event cung nam trong MOT transaction (outbox), nen quet lai bao nhieu
        /// lan cung khong phat lan hai. Doc theo ix_withdrawals_cho_bao_qua_han (lenh da duyet, chua bao), toi da
        /// <see cref="ToiDaViecMoiLoai"/> lenh moi vong — con du thi vong sau (5 phut) lam tiep. Tra so lenh vua bao.
        /// </summary>
        private async Task<int> BaoLenhRutQuaHanAsync(DateTimeOffset bayGio, TimeSpan sauRut, CancellationToken ct)
        {
            DateTimeOffset moc = bayGio - sauRut;
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                LedgerDbContext db = scope.ServiceProvider.GetRequiredService<LedgerDbContext>();
                LedgerEventPublisher events = scope.ServiceProvider.GetRequiredService<LedgerEventPublisher>();
                List<Withdrawal> ds = await db.Withdrawals
                    .Where(w => w.State == WithdrawalState.Requested
                                && w.PayoutOverdueNotifiedAt == null
                                && w.CreatedAt <= moc
                                && (w.ReviewedAt ?? w.CreatedAt) <= moc)
                    .OrderBy(w => w.CreatedAt)
                    .Take(ToiDaViecMoiLoai)
                    .ToListAsync(ct);

                int soBao = 0;
                foreach (Withdrawal w in ds)
                {
                    if (!w.DanhDauDaBaoQuaHanChi(bayGio, sauRut))
                    {
                        continue;
                    }

                    events.Phat(Caller.HeThong(Guid.CreateVersion7(), null), TaoSuKienQuaHan(w));
                    soBao++;
                }

                if (soBao == 0)
                {
                    return 0;
                }

                try
                {
                    await db.SaveChangesAsync(ct);
                }
                catch (DbUpdateConcurrencyException ex)
                {
                    // Admin vua chot mot lenh trong luc quet (xmin doi): ca lo khong luu, vong sau doc lai — lenh da chot
                    // khong con nam trong tap can bao.
                    _logger.LogInformation(ex, "Quet lenh rut qua han: co lenh vua doi trang thai, thu lai vong sau");
                    return 0;
                }

                _logger.LogWarning("Doi soat: {So} lenh rut da duyet qua {Gio} chua chuyen — da bao admin", soBao, SoGio(sauRut));
                return soBao;
            }
        }

        /// <summary>Event "lenh rut qua han chua chuyen" cua mot lenh — hop dong cho notification.</summary>
        public static WithdrawalPayoutOverdue TaoSuKienQuaHan(Withdrawal w)
        {
            if (w == null)
            {
                throw new ArgumentNullException(nameof(w));
            }

            return new WithdrawalPayoutOverdue
            {
                WithdrawalId = w.Id,
                UserId = w.LabelerId,
                AmountVnd = w.AmountVnd,
                ApprovedAt = w.DuyetLuc,
            };
        }

        // =====================================================================
        // Postgres
        // =====================================================================

        /// <summary>Day bien dong tung tai khoan trong [a, b) tu Postgres vao bang tam (lan). Tra so lan chuyen.</summary>
        private async Task<long> DayBienDongNgayAsync(Guid lan, DateTimeOffset a, DateTimeOffset b, CancellationToken ct)
        {
            long soLanChuyen = 0;
            await using (NpgsqlConnection c = await MoAnhChupAsync(ct))
            await using (NpgsqlTransaction tx = await c.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct))
            {
                await DatChiDocAsync(c, tx, ct);
                await using (NpgsqlCommand dem = new NpgsqlCommand("SELECT count(*) FROM transfers WHERE created_at >= @a AND created_at < @b", c, tx))
                {
                    dem.Parameters.AddWithValue("a", a.ToUniversalTime());
                    dem.Parameters.AddWithValue("b", b.ToUniversalTime());
                    soLanChuyen = Convert.ToInt64(await dem.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
                }

                await using (NpgsqlCommand cmd = new NpgsqlCommand(
                    "SELECT code, SUM(vao)::bigint, SUM(ra)::bigint FROM ("
                    + " SELECT to_account AS code, amount AS vao, 0::bigint AS ra FROM transfers WHERE created_at >= @a AND created_at < @b"
                    + " UNION ALL"
                    + " SELECT from_account, 0::bigint, amount FROM transfers WHERE created_at >= @a AND created_at < @b"
                    + ") x GROUP BY code", c, tx))
                {
                    cmd.Parameters.AddWithValue("a", a.ToUniversalTime());
                    cmd.Parameters.AddWithValue("b", b.ToUniversalTime());
                    List<BienDongTaiKhoan> lo = new List<BienDongTaiKhoan>(LoDay);
                    await using (NpgsqlDataReader r = await cmd.ExecuteReaderAsync(ct))
                    {
                        while (await r.ReadAsync(ct))
                        {
                            lo.Add(new BienDongTaiKhoan { Account = r.GetString(0), Vao = r.GetInt64(1), Ra = r.GetInt64(2) });
                            if (lo.Count >= LoDay)
                            {
                                await _kho.GhiPgBienDongAsync(lan, lo, ct);
                                lo = new List<BienDongTaiKhoan>(LoDay);
                            }
                        }
                    }

                    await _kho.GhiPgBienDongAsync(lan, lo, ct);
                }

                await tx.CommitAsync(ct);
            }

            return soLanChuyen;
        }

        /// <summary>
        /// So du TAI THOI DIEM b = so du hien tai − (vao − ra) cua cac lan chuyen tu b. Lan chuyen tu b deu co id ≥
        /// idSau (id nho nhat trong cac lan chuyen tu b) nen loc theo (to_account / from_account, id) — dung index tung
        /// tai khoan, khong quet lich su cua tai khoan lon nhu platform:fee.
        /// </summary>
        private static async Task<List<SoDuTaiKhoan>> SoDuTaiCuoiNgayAsync(
            NpgsqlConnection c, NpgsqlTransaction tx, List<string> codes, DateTimeOffset b, long? idSau, CancellationToken ct)
        {
            string sql = idSau.HasValue
                ? "SELECT a.code, (a.balance"
                  + " - COALESCE((SELECT SUM(t.amount) FROM transfers t WHERE t.to_account = a.code AND t.id >= @id AND t.created_at >= @b), 0)"
                  + " + COALESCE((SELECT SUM(t.amount) FROM transfers t WHERE t.from_account = a.code AND t.id >= @id AND t.created_at >= @b), 0))::bigint"
                  + " FROM accounts a WHERE a.code = ANY(@codes)"
                : "SELECT code, balance FROM accounts WHERE code = ANY(@codes)";

            List<SoDuTaiKhoan> kq = new List<SoDuTaiKhoan>(codes.Count);
            await using (NpgsqlCommand cmd = new NpgsqlCommand(sql, c, tx))
            {
                cmd.Parameters.AddWithValue("codes", codes.ToArray());
                if (idSau.HasValue)
                {
                    cmd.Parameters.AddWithValue("id", idSau.Value);
                    cmd.Parameters.AddWithValue("b", b.ToUniversalTime());
                }

                await using (NpgsqlDataReader r = await cmd.ExecuteReaderAsync(ct))
                {
                    while (await r.ReadAsync(ct))
                    {
                        kq.Add(new SoDuTaiKhoan { Account = r.GetString(0), SoDu = r.GetInt64(1) });
                    }
                }
            }

            return kq;
        }

        private static async Task<long?> IdDauTienTuAsync(NpgsqlConnection c, NpgsqlTransaction tx, DateTimeOffset b, CancellationToken ct)
        {
            await using (NpgsqlCommand cmd = new NpgsqlCommand("SELECT min(id) FROM transfers WHERE created_at >= @b", c, tx))
            {
                cmd.Parameters.AddWithValue("b", b.ToUniversalTime());
                object? v = await cmd.ExecuteScalarAsync(ct);
                return v == null || v is DBNull ? null : Convert.ToInt64(v, CultureInfo.InvariantCulture);
            }
        }

        private async Task<DateOnly?> NgayDauTienAsync(CancellationToken ct)
        {
            await using (NpgsqlConnection c = new NpgsqlConnection(_pg))
            {
                await c.OpenAsync(ct);
                return await NgayDauTienAsync(c, null, ct);
            }
        }

        private static async Task<DateOnly?> NgayDauTienAsync(NpgsqlConnection c, NpgsqlTransaction? tx, CancellationToken ct)
        {
            await using (NpgsqlCommand cmd = new NpgsqlCommand("SELECT min(created_at) FROM transfers", c, tx))
            {
                object? v = await cmd.ExecuteScalarAsync(ct);
                if (v == null || v is DBNull)
                {
                    return null;
                }

                DateTime t = DateTime.SpecifyKind(Convert.ToDateTime(v, CultureInfo.InvariantCulture), DateTimeKind.Utc);
                return NgayDoiSoat.CuaThoiDiem(new DateTimeOffset(t));
            }
        }

        private async Task<NpgsqlConnection> MoAnhChupAsync(CancellationToken ct)
        {
            NpgsqlConnection c = new NpgsqlConnection(_pg);
            await c.OpenAsync(ct);
            return c;
        }

        private static async Task DatChiDocAsync(NpgsqlConnection c, NpgsqlTransaction tx, CancellationToken ct)
        {
            await using (NpgsqlCommand cmd = new NpgsqlCommand("SET TRANSACTION READ ONLY", c, tx))
            {
                await cmd.ExecuteNonQueryAsync(ct);
            }
        }

        /// <summary>Khoa tu van PHIEN cho mot viec cua job. Khong lay duoc → null (ban sao khac dang chay).</summary>
        private async Task<NpgsqlConnection?> MoKhoaAsync(long khoa, CancellationToken ct)
        {
            NpgsqlConnection c = new NpgsqlConnection(_pg);
            await c.OpenAsync(ct);
            await using (NpgsqlCommand cmd = new NpgsqlCommand("SELECT pg_try_advisory_lock(@k)", c))
            {
                cmd.Parameters.AddWithValue("k", khoa);
                object? v = await cmd.ExecuteScalarAsync(ct);
                if (v is bool duoc && duoc)
                {
                    // Dong ket noi = nha khoa (khoa phien).
                    return c;
                }
            }

            await c.DisposeAsync();
            return null;
        }

        private async Task DamBaoBangAsync(CancellationToken ct)
        {
            if (!_daTaoBang)
            {
                await _kho.TaoBangAsync(ct);
                _daTaoBang = true;
            }
        }

        // =====================================================================
        // Phat event
        // =====================================================================

        /// <summary>
        /// Lan kiem nay sach loai loi nay → xoa dong "da bao" (bang reconciliation_alerts): loi tai dien (da sua roi lai
        /// lech) se duoc bao lai ngay, khong phai cho het 24 gio.
        /// </summary>
        private async Task HetLoiAsync(DateOnly ngay, string loai, long soLuong, CancellationToken ct)
        {
            if (soLuong != 0)
            {
                return;
            }

            string khoa = CanhBaoDoiSoat.TaoKhoa(ngay, loai);
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                LedgerDbContext db = scope.ServiceProvider.GetRequiredService<LedgerDbContext>();
                await db.CanhBaoDoiSoats.Where(x => x.Key == khoa).ExecuteDeleteAsync(ct);
            }
        }

        /// <summary>
        /// Canh bao ky thuat (email doi ky thuat). Chong bao trung BEN: dong reconciliation_alerts ghi CUNG transaction voi
        /// outbox, nen khoi dong lai / nhieu ban ledger van chi nhac toi da mot lan moi 24 gio cho cung mot (ngay, loai).
        /// </summary>
        private async Task BaoKyThuatAsync(DateOnly ngay, string loai, int soLuong, string tomTat, CancellationToken ct)
        {
            string khoa = CanhBaoDoiSoat.TaoKhoa(ngay, loai);
            DateTimeOffset bayGio = _clock.GetUtcNow();
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                LedgerDbContext db = scope.ServiceProvider.GetRequiredService<LedgerDbContext>();
                LedgerEventPublisher events = scope.ServiceProvider.GetRequiredService<LedgerEventPublisher>();
                CanhBaoDoiSoat? cu = await db.CanhBaoDoiSoats.FirstOrDefaultAsync(x => x.Key == khoa, ct);
                if (cu == null)
                {
                    db.CanhBaoDoiSoats.Add(CanhBaoDoiSoat.Tao(khoa, bayGio));
                }
                else if (!cu.DaBaoLai(bayGio))
                {
                    return;
                }

                events.Phat(Caller.HeThong(Guid.CreateVersion7(), null), new OpsReconciliationAlert
                {
                    Area = "so_cai",
                    Day = ngay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    Kind = loai,
                    Count = soLuong,
                    Summary = tomTat.Length > 1500 ? tomTat.Substring(0, 1500) : tomTat,
                });
                await db.SaveChangesAsync(ct);
            }
        }

        private async Task PhatAsync<T>(List<T> ds, CancellationToken ct)
            where T : class, Crowd.BuildingBlocks.Messaging.IEventPayload
        {
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                LedgerDbContext db = scope.ServiceProvider.GetRequiredService<LedgerDbContext>();
                LedgerEventPublisher events = scope.ServiceProvider.GetRequiredService<LedgerEventPublisher>();
                Caller heThong = Caller.HeThong(Guid.CreateVersion7(), null);
                foreach (T p in ds)
                {
                    events.Phat(heThong, p);
                }

                await db.SaveChangesAsync(ct);
            }
        }

        // =====================================================================
        // Tien ich
        // =====================================================================

        private DongDoiSoat TaoDong(DateOnly ngay, string loai, string trangThai, long soLanChuyen, long soTaiKhoan, long soLech,
            string tomTat, Dictionary<string, object>? chiTiet)
        {
            return new DongDoiSoat
            {
                Ngay = ngay,
                Loai = loai,
                TrangThai = trangThai,
                SoLanChuyen = soLanChuyen,
                SoTaiKhoan = soTaiKhoan,
                SoLech = soLech,
                TomTat = tomTat,
                ChiTiet = chiTiet == null ? "{}" : JsonSerializer.Serialize(chiTiet, Json),
                LanChay = _clock.GetUtcNow(),
            };
        }

        private static string TomTatLech(long soDuLech, long am)
        {
            List<string> phan = new List<string>();
            if (soDuLech > 0)
            {
                phan.Add(soDuLech + " tài khoản có số dư không khớp lịch sử");
            }

            if (am > 0)
            {
                phan.Add(am + " tài khoản bị âm");
            }

            return "Lệch: " + string.Join(", ", phan) + ". Đội kỹ thuật đã được báo.";
        }

        private static List<string> Dau(List<string> ds, int n)
        {
            return ds.GetRange(0, Math.Min(n, ds.Count));
        }

        private static string GioVietNam(DateTimeOffset luc)
        {
            return luc.ToOffset(NgayDoiSoat.LechVietNam).ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture);
        }

        private static string SoGio(TimeSpan t)
        {
            return t.TotalHours >= 48 ? Math.Round(t.TotalDays) + " ngày" : Math.Round(t.TotalHours) + " giờ";
        }
    }
}
