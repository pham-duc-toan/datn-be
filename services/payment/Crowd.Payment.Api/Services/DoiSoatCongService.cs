using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Persistence.Consumers;
using Crowd.BuildingBlocks.Settings;
using Crowd.Contracts.Admin;
using Crowd.Payment.Domain.Deposits;
using Crowd.Payment.Domain.DoiSoat;
using Crowd.Payment.Domain.Payouts;
using Crowd.Payment.Infrastructure.Persistence;
using Crowd.Payment.Infrastructure.Providers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Crowd.Payment.Api.Services
{
    /// <summary>
    /// JOB DOI SOAT VOI CONG THANH TOAN (kien truc 3.48). Moi ngay (gio Viet Nam) da khep + payment.gateway_reconcile_after,
    /// voi tung cong, so ba ben theo MA LENH:
    ///
    ///   cong (bao cao quyet toan)  ↔  payment (lenh nap / lenh chi thanh cong)  ↔  so cai (view v_chuyen_cong cua ledger)
    ///
    /// Dong chi co o mot ben duoc tra ben kia o ngay khac truoc khi coi la lech (giao dich sat nua dem). Moi dong lech
    /// thanh MOT viec cho admin (manual_action.required, ma viec co dinh — chay lai khong trung). Cong chua co bao cao
    /// tu dong (VNPay / MoMo / ZaloPay chua noi file doi soat, chuyen khoan tay) → chi so payment ↔ so cai.
    ///
    /// Ket qua luu bang gateway_reconciliations (ngay, cong; cong "*" = dong tong cua ngay — ngay da doi soat).
    /// Nhieu ban sao payment: khoa tu van PHIEN, ban nao lay duoc thi chay.
    /// </summary>
    public sealed class DoiSoatCongService
    {
        public const string TatCa = "*";
        private const long KhoaJob = 3_480_011;
        private const int SoNgayToiDaMoiLan = 31;
        private const int ToiDaMauChiTiet = 50;

        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        private static readonly CultureInfo Vn = CultureInfo.GetCultureInfo("vi-VN");

        private readonly string _pgPayment;
        private readonly string _pgSoCai;
        private readonly IReadOnlyList<IBaoCaoQuyetToan> _baoCao;
        private readonly string _congChi;
        private readonly ISettings _settings;
        private readonly TimeProvider _clock;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<DoiSoatCongService> _logger;
        private readonly HashSet<string> _canhBaoDaPhat = new HashSet<string>(StringComparer.Ordinal);

        public DoiSoatCongService(
            string chuoiKetNoiPayment,
            string chuoiKetNoiSoCai,
            IEnumerable<IBaoCaoQuyetToan> baoCao,
            IPaymentProvider congChi,
            ISettings settings,
            TimeProvider clock,
            IServiceScopeFactory scopeFactory,
            ILogger<DoiSoatCongService> logger)
        {
            if (string.IsNullOrWhiteSpace(chuoiKetNoiPayment))
            {
                throw new ArgumentException("Thieu chuoi ket noi payment_db.", nameof(chuoiKetNoiPayment));
            }

            if (string.IsNullOrWhiteSpace(chuoiKetNoiSoCai))
            {
                throw new ArgumentException("Thieu ConnectionStrings:LedgerRead (role payment_reader doc view so cai).", nameof(chuoiKetNoiSoCai));
            }

            if (baoCao == null)
            {
                throw new ArgumentNullException(nameof(baoCao));
            }

            if (congChi == null)
            {
                throw new ArgumentNullException(nameof(congChi));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            if (scopeFactory == null)
            {
                throw new ArgumentNullException(nameof(scopeFactory));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _pgPayment = chuoiKetNoiPayment;
            _pgSoCai = chuoiKetNoiSoCai;
            _baoCao = baoCao.ToList();
            _congChi = congChi.Name;
            _settings = settings;
            _clock = clock;
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        /// <summary>Mot vong: doi soat lai cac ngay admin yeu cau (da xong, khong qua 31 ngay), roi moi ngay moi da du
        /// dieu kien, theo thu tu, toi da 31 ngay.</summary>
        public async Task ChayAsync(IReadOnlyList<DateOnly> ngayLamLai, CancellationToken ct)
        {
            if (ngayLamLai == null)
            {
                throw new ArgumentNullException(nameof(ngayLamLai));
            }

            await using (NpgsqlConnection khoa = new NpgsqlConnection(_pgPayment))
            {
                await khoa.OpenAsync(ct);
                await using (NpgsqlCommand cmd = new NpgsqlCommand("SELECT pg_try_advisory_lock(@k)", khoa))
                {
                    cmd.Parameters.AddWithValue("k", KhoaJob);
                    object? v = await cmd.ExecuteScalarAsync(ct);
                    if (!(v is bool duoc) || !duoc)
                    {
                        return;
                    }
                }

                DateTimeOffset bayGio = _clock.GetUtcNow();
                TimeSpan cho = _settings.ThoiGian(SettingKeys.PaymentGatewayReconcileAfter);
                DateOnly? batDau = await NgayBatDauAsync(ct);
                if (!batDau.HasValue)
                {
                    return;
                }

                // Lam lai chi ngay DA doi soat (< batDau): ngay chua toi luot se duoc lam theo thu tu ben duoi.
                int lamLai = 0;
                foreach (DateOnly n in ngayLamLai)
                {
                    if (n < batDau.Value && lamLai < SoNgayToiDaMoiLan)
                    {
                        _logger.LogInformation("Doi soat voi cong: lam lai ngay {Ngay} theo yeu cau", n);
                        await DoiSoatNgayAsync(n, ct);
                        lamLai++;
                    }
                }

                DateOnly d = batDau.Value;
                int so = 0;
                while (so < SoNgayToiDaMoiLan && DoiChieuCong.KetThuc(d) + cho <= bayGio)
                {
                    await DoiSoatNgayAsync(d, ct);
                    d = d.AddDays(1);
                    so++;
                }
            }
        }

        private async Task<DateOnly?> NgayBatDauAsync(CancellationToken ct)
        {
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                PaymentDbContext db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
                DateOnly? cuoi = await db.DoiSoatCong.AsNoTracking()
                    .Where(x => x.Provider == TatCa)
                    .OrderByDescending(x => x.Day)
                    .Select(x => (DateOnly?)x.Day)
                    .FirstOrDefaultAsync(ct);
                if (cuoi.HasValue)
                {
                    return cuoi.Value.AddDays(1);
                }

                DateTimeOffset? nap = await db.Intents.AsNoTracking().OrderBy(x => x.CreatedAt).Select(x => (DateTimeOffset?)x.CreatedAt).FirstOrDefaultAsync(ct);
                DateTimeOffset? chi = await db.Payouts.AsNoTracking().OrderBy(x => x.CreatedAt).Select(x => (DateTimeOffset?)x.CreatedAt).FirstOrDefaultAsync(ct);
                if (!nap.HasValue && !chi.HasValue)
                {
                    return null;
                }

                DateTimeOffset dau = !nap.HasValue ? chi!.Value : !chi.HasValue ? nap.Value : (nap.Value < chi.Value ? nap.Value : chi.Value);
                return DoiChieuCong.NgayCua(dau);
            }
        }

        // =====================================================================
        // Mot ngay
        // =====================================================================

        private sealed class LenhHeThong
        {
            public GiaoDichDoiChieu GiaoDich { get; set; } = null!;

            public string Provider { get; set; } = string.Empty;

            public Guid NguoiLienQuan { get; set; }

            public string TrangThai { get; set; } = string.Empty;

            public bool ThanhCong { get; set; }
        }

        private sealed class PhatHien
        {
            public string Loai { get; set; } = string.Empty;

            public string Cong { get; set; } = string.Empty;

            public GiaoDichDoiChieu GiaoDich { get; set; } = null!;

            public string TieuDe { get; set; } = string.Empty;

            public string MoTa { get; set; } = string.Empty;

            public Guid? NguoiLienQuan { get; set; }
        }

        private async Task DoiSoatNgayAsync(DateOnly ngay, CancellationToken ct)
        {
            DateTimeOffset a = DoiChieuCong.BatDau(ngay);
            DateTimeOffset b = DoiChieuCong.KetThuc(ngay);

            // B — payment: lenh thanh cong trong ngay.
            List<LenhHeThong> heThong = await LenhThanhCongTrongNgayAsync(a, b, ct);

            // C — so cai: lan chuyen vao / ra tai khoan cong trong ngay.
            List<KeyValuePair<string, GiaoDichDoiChieu>> soCai = await SoCaiTrongNgayAsync(a, b, ct);

            SortedSet<string> cacCong = new SortedSet<string>(StringComparer.Ordinal);
            foreach (LenhHeThong l in heThong)
            {
                cacCong.Add(l.Provider);
            }

            foreach (KeyValuePair<string, GiaoDichDoiChieu> c in soCai)
            {
                cacCong.Add(c.Key);
            }

            foreach (IBaoCaoQuyetToan r in _baoCao)
            {
                cacCong.Add(r.Name);
            }

            List<DoiSoatCongNgay> ketQua = new List<DoiSoatCongNgay>();
            List<PhatHien> phatHien = new List<PhatHien>();
            foreach (string cong in cacCong)
            {
                List<LenhHeThong> b1 = heThong.Where(x => x.Provider == cong).ToList();
                List<GiaoDichDoiChieu> bCong = b1.Select(x => x.GiaoDich).ToList();
                List<GiaoDichDoiChieu> cCong = soCai.Where(x => x.Key == cong).Select(x => x.Value).ToList();
                Dictionary<string, LenhHeThong> theoKhoa = new Dictionary<string, LenhHeThong>(StringComparer.Ordinal);
                foreach (LenhHeThong l in b1)
                {
                    theoKhoa.TryAdd(l.GiaoDich.Khoa, l);
                }

                DoiSoatCongNgay dong = new DoiSoatCongNgay
                {
                    Day = ngay,
                    Provider = cong,
                    SystemCount = bCong.Count,
                    SystemTotalVnd = bCong.Sum(x => x.SoTien),
                    LedgerCount = cCong.Count,
                    LedgerTotalVnd = cCong.Sum(x => x.SoTien),
                    CheckedAt = _clock.GetUtcNow(),
                };

                // ---- payment ↔ so cai ----
                KetQuaHaiBen bc = DoiChieuCong.So(bCong, cCong);
                if (bc.ChiBenTrai.Count > 0)
                {
                    DoiChieuCong.GiaiThichKhacNgay(bc.ChiBenTrai, await SoCaiTheoMaAsync(bc.ChiBenTrai, ct), bc.LechTien, true);
                }

                if (bc.ChiBenPhai.Count > 0)
                {
                    Dictionary<string, LenhHeThong> khacNgay = await LenhTheoMaAsync(bc.ChiBenPhai, ct);
                    DoiChieuCong.GiaiThichKhacNgay(bc.ChiBenPhai, ChiThanhCong(khacNgay), bc.LechTien, false);
                }

                List<PhatHien> lechSoCai = new List<PhatHien>();
                foreach (GiaoDichDoiChieu g in bc.ChiBenTrai)
                {
                    lechSoCai.Add(TaoPhatHien("chua_ghi_so", cong, g, theoKhoa));
                }

                foreach (GiaoDichDoiChieu g in bc.ChiBenPhai)
                {
                    lechSoCai.Add(TaoPhatHien("so_cai_khong_co_lenh", cong, g, theoKhoa));
                }

                foreach (KeyValuePair<GiaoDichDoiChieu, GiaoDichDoiChieu> p in bc.LechTien)
                {
                    lechSoCai.Add(TaoPhatHien("lech_tien_so_cai", cong, p.Key, theoKhoa, p.Value.SoTien));
                }

                dong.LedgerStatus = lechSoCai.Count == 0 ? "khop" : "lech";

                // ---- cong ↔ payment ----
                List<PhatHien> lechCong = new List<PhatHien>();
                IBaoCaoQuyetToan? baoCao = _baoCao.FirstOrDefault(x => x.Name == cong);
                if (baoCao == null)
                {
                    dong.GatewayStatus = "khong_ho_tro";
                }
                else
                {
                    IReadOnlyList<DongQuyetToan> dongCong;
                    try
                    {
                        dongCong = await baoCao.LayAsync(a, b, ct);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.LogError(ex, "Doi soat cong: khong lay duoc bao cao {Cong} ngay {Ngay}", cong, ngay);
                        await BaoKyThuatAsync(ngay, "khong_lay_duoc_bao_cao", 1,
                            "Không lấy được báo cáo quyết toán của cổng " + cong + " ngày " + ngay.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
                            + ": " + ex.Message + ". Job sẽ thử lại; các ngày sau chưa được đối soát.", ct);
                        throw;
                    }

                    List<GiaoDichDoiChieu> aCong = dongCong.Select(TuQuyetToan).ToList();
                    dong.GatewayCount = aCong.Count;
                    dong.GatewayTotalVnd = aCong.Sum(x => x.SoTien);

                    KetQuaHaiBen ab = DoiChieuCong.So(aCong, bCong);
                    Dictionary<string, LenhHeThong> lenhCuaDongCong = new Dictionary<string, LenhHeThong>(StringComparer.Ordinal);
                    if (ab.ChiBenTrai.Count > 0)
                    {
                        lenhCuaDongCong = await LenhTheoMaAsync(ab.ChiBenTrai, ct);
                        DoiChieuCong.GiaiThichKhacNgay(ab.ChiBenTrai, ChiThanhCong(lenhCuaDongCong), ab.LechTien, true);
                    }

                    if (ab.ChiBenPhai.Count > 0)
                    {
                        IReadOnlyList<DongQuyetToan> khacNgay = await baoCao.TraTheoMaAsync(ab.ChiBenPhai.Select(x => x.Ma).ToList(), ct);
                        Dictionary<string, GiaoDichDoiChieu> tuCong = new Dictionary<string, GiaoDichDoiChieu>(StringComparer.Ordinal);
                        foreach (DongQuyetToan q in khacNgay)
                        {
                            GiaoDichDoiChieu g = TuQuyetToan(q);
                            tuCong.TryAdd(g.Khoa, g);
                        }

                        DoiChieuCong.GiaiThichKhacNgay(ab.ChiBenPhai, tuCong, ab.LechTien, false);
                    }

                    foreach (GiaoDichDoiChieu g in ab.ChiBenTrai)
                    {
                        LenhHeThong? l;
                        lenhCuaDongCong.TryGetValue(g.Khoa, out l);
                        lechCong.Add(TaoPhatHien("cong_co_he_thong_khong", cong, g, lenhCuaDongCong, null, l == null ? "không tồn tại" : TenTrangThai(l)));
                    }

                    foreach (GiaoDichDoiChieu g in ab.ChiBenPhai)
                    {
                        lechCong.Add(TaoPhatHien("he_thong_co_cong_khong", cong, g, theoKhoa));
                    }

                    foreach (KeyValuePair<GiaoDichDoiChieu, GiaoDichDoiChieu> p in ab.LechTien)
                    {
                        lechCong.Add(TaoPhatHien("lech_tien_cong", cong, p.Value, theoKhoa, p.Key.SoTien));
                    }

                    dong.GatewayStatus = lechCong.Count == 0 ? "khop" : "lech";
                }

                dong.MismatchCount = lechCong.Count + lechSoCai.Count;
                dong.Summary = TomTat(dong);
                dong.Detail = JsonSerializer.Serialize(new Dictionary<string, object>
                {
                    { "congVaHeThong", lechCong.Take(ToiDaMauChiTiet).Select(x => x.Loai + " " + x.GiaoDich.Chieu + " " + x.GiaoDich.Ma + " " + x.GiaoDich.SoTien).ToList() },
                    { "heThongVaSoCai", lechSoCai.Take(ToiDaMauChiTiet).Select(x => x.Loai + " " + x.GiaoDich.Chieu + " " + x.GiaoDich.Ma + " " + x.GiaoDich.SoTien).ToList() },
                }, Json);
                ketQua.Add(dong);
                phatHien.AddRange(lechCong);
                phatHien.AddRange(lechSoCai);
            }

            DoiSoatCongNgay tong = new DoiSoatCongNgay
            {
                Day = ngay,
                Provider = TatCa,
                GatewayStatus = ketQua.Any(x => x.GatewayStatus == "lech") ? "lech"
                    : ketQua.Any(x => x.GatewayStatus == "khop") ? "khop" : "khong_ho_tro",
                LedgerStatus = ketQua.Any(x => x.LedgerStatus == "lech") ? "lech" : "khop",
                GatewayCount = ketQua.Sum(x => x.GatewayCount),
                GatewayTotalVnd = ketQua.Sum(x => x.GatewayTotalVnd),
                SystemCount = ketQua.Sum(x => x.SystemCount),
                SystemTotalVnd = ketQua.Sum(x => x.SystemTotalVnd),
                LedgerCount = ketQua.Sum(x => x.LedgerCount),
                LedgerTotalVnd = ketQua.Sum(x => x.LedgerTotalVnd),
                MismatchCount = ketQua.Sum(x => x.MismatchCount),
                Detail = "{}",
                CheckedAt = _clock.GetUtcNow(),
            };
            tong.Summary = ketQua.Count == 0 ? "Không có giao dịch qua cổng thanh toán." : TomTat(tong);
            ketQua.Add(tong);

            await LuuAsync(ngay, ketQua, phatHien, ct);
            if (tong.MismatchCount > 0)
            {
                _logger.LogWarning("Doi soat cong ngay {Ngay}: {So} giao dich lech", ngay, tong.MismatchCount);
            }
        }

        private async Task LuuAsync(DateOnly ngay, List<DoiSoatCongNgay> ketQua, List<PhatHien> phatHien, CancellationToken ct)
        {
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                PaymentDbContext db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
                PaymentEventPublisher events = scope.ServiceProvider.GetRequiredService<PaymentEventPublisher>();

                // Ket qua + viec cho admin trong CUNG transaction: luu xong la viec da vao outbox.
                List<DoiSoatCongNgay> cu = await db.DoiSoatCong.Where(x => x.Day == ngay).ToListAsync(ct);
                db.DoiSoatCong.RemoveRange(cu);
                db.DoiSoatCong.AddRange(ketQua);

                Caller heThong = Caller.HeThong(Guid.CreateVersion7(), null);
                foreach (PhatHien p in phatHien)
                {
                    Guid ma = DoiChieuCong.MaViec("doi_soat_cong:" + p.Loai + ":" + p.GiaoDich.Khoa);
                    events.Phat(heThong, new ManualActionRequired
                    {
                        ActionId = ma,
                        Kind = "doi_soat_cong",
                        Title = p.TieuDe,
                        Description = p.MoTa.Length > 1000 ? p.MoTa.Substring(0, 1000) : p.MoTa,
                        UserId = p.NguoiLienQuan,
                        AmountVnd = p.GiaoDich.SoTien,
                        SourceEventType = "payment.gateway_reconciliation",
                        SourceEventId = ma,
                    });
                }

                await db.SaveChangesAsync(ct);
            }
        }

        // =====================================================================
        // Doc ba ben
        // =====================================================================

        private async Task<List<LenhHeThong>> LenhThanhCongTrongNgayAsync(DateTimeOffset a, DateTimeOffset b, CancellationToken ct)
        {
            List<LenhHeThong> kq = new List<LenhHeThong>();
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                PaymentDbContext db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
                var nap = await db.Intents.AsNoTracking()
                    .Where(x => x.Status == PaymentIntentStatus.Succeeded && x.CompletedAt >= a && x.CompletedAt < b)
                    .Select(x => new { x.Id, x.AmountVnd, x.Provider, x.ProviderTxnId, x.BusinessId })
                    .ToListAsync(ct);
                foreach (var x in nap)
                {
                    kq.Add(new LenhHeThong
                    {
                        GiaoDich = new GiaoDichDoiChieu(ChieuTien.Nap, x.Id, x.AmountVnd, x.ProviderTxnId),
                        Provider = x.Provider,
                        NguoiLienQuan = x.BusinessId,
                        TrangThai = PaymentIntentStatus.Succeeded.ToString(),
                        ThanhCong = true,
                    });
                }

                var chi = await db.Payouts.AsNoTracking()
                    .Where(x => x.Status == PayoutStatus.Succeeded && x.CompletedAt >= a && x.CompletedAt < b)
                    .Select(x => new { x.Id, x.NetVnd, x.ProviderTxnId, x.LabelerId })
                    .ToListAsync(ct);
                foreach (var x in chi)
                {
                    kq.Add(new LenhHeThong
                    {
                        GiaoDich = new GiaoDichDoiChieu(ChieuTien.Chi, x.Id, x.NetVnd, x.ProviderTxnId),
                        Provider = _congChi,
                        NguoiLienQuan = x.LabelerId,
                        TrangThai = PayoutStatus.Succeeded.ToString(),
                        ThanhCong = true,
                    });
                }
            }

            return kq;
        }

        /// <summary>Lenh cua he thong theo ma, MOI trang thai, moi ngay (de giai thich dong lech).</summary>
        private async Task<Dictionary<string, LenhHeThong>> LenhTheoMaAsync(List<GiaoDichDoiChieu> ds, CancellationToken ct)
        {
            Dictionary<string, LenhHeThong> kq = new Dictionary<string, LenhHeThong>(StringComparer.Ordinal);
            List<Guid> maNap = ds.Where(x => x.Chieu == ChieuTien.Nap).Select(x => x.Ma).Distinct().ToList();
            List<Guid> maChi = ds.Where(x => x.Chieu == ChieuTien.Chi).Select(x => x.Ma).Distinct().ToList();
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                PaymentDbContext db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
                if (maNap.Count > 0)
                {
                    var nap = await db.Intents.AsNoTracking().Where(x => maNap.Contains(x.Id))
                        .Select(x => new { x.Id, x.AmountVnd, x.Provider, x.ProviderTxnId, x.BusinessId, x.Status })
                        .ToListAsync(ct);
                    foreach (var x in nap)
                    {
                        GiaoDichDoiChieu g = new GiaoDichDoiChieu(ChieuTien.Nap, x.Id, x.AmountVnd, x.ProviderTxnId);
                        kq.TryAdd(g.Khoa, new LenhHeThong
                        {
                            GiaoDich = g,
                            Provider = x.Provider,
                            NguoiLienQuan = x.BusinessId,
                            TrangThai = x.Status.ToString(),
                            ThanhCong = x.Status == PaymentIntentStatus.Succeeded,
                        });
                    }
                }

                if (maChi.Count > 0)
                {
                    var chi = await db.Payouts.AsNoTracking().Where(x => maChi.Contains(x.Id))
                        .Select(x => new { x.Id, x.NetVnd, x.ProviderTxnId, x.LabelerId, x.Status })
                        .ToListAsync(ct);
                    foreach (var x in chi)
                    {
                        GiaoDichDoiChieu g = new GiaoDichDoiChieu(ChieuTien.Chi, x.Id, x.NetVnd, x.ProviderTxnId);
                        kq.TryAdd(g.Khoa, new LenhHeThong
                        {
                            GiaoDich = g,
                            Provider = _congChi,
                            NguoiLienQuan = x.LabelerId,
                            TrangThai = x.Status.ToString(),
                            ThanhCong = x.Status == PayoutStatus.Succeeded,
                        });
                    }
                }
            }

            return kq;
        }

        private static Dictionary<string, GiaoDichDoiChieu> ChiThanhCong(Dictionary<string, LenhHeThong> ds)
        {
            Dictionary<string, GiaoDichDoiChieu> kq = new Dictionary<string, GiaoDichDoiChieu>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, LenhHeThong> p in ds)
            {
                if (p.Value.ThanhCong)
                {
                    kq.Add(p.Key, p.Value.GiaoDich);
                }
            }

            return kq;
        }

        /// <summary>Lan chuyen qua cong trong ngay tu view v_chuyen_cong (role chi doc payment_reader). Key = cong.</summary>
        private async Task<List<KeyValuePair<string, GiaoDichDoiChieu>>> SoCaiTrongNgayAsync(DateTimeOffset a, DateTimeOffset b, CancellationToken ct)
        {
            List<KeyValuePair<string, GiaoDichDoiChieu>> kq = new List<KeyValuePair<string, GiaoDichDoiChieu>>();
            await using (NpgsqlConnection c = new NpgsqlConnection(_pgSoCai))
            {
                await c.OpenAsync(ct);
                await using (NpgsqlCommand cmd = new NpgsqlCommand(
                    "SELECT type, reference, provider, amount FROM v_chuyen_cong WHERE created_at >= @a AND created_at < @b", c))
                {
                    cmd.Parameters.AddWithValue("a", a.ToUniversalTime());
                    cmd.Parameters.AddWithValue("b", b.ToUniversalTime());
                    await using (NpgsqlDataReader r = await cmd.ExecuteReaderAsync(ct))
                    {
                        while (await r.ReadAsync(ct))
                        {
                            GiaoDichDoiChieu? g = TuSoCai(r.GetString(0), r.GetString(1), r.GetInt64(3));
                            if (g != null)
                            {
                                kq.Add(new KeyValuePair<string, GiaoDichDoiChieu>(r.GetString(2), g));
                            }
                        }
                    }
                }
            }

            return kq;
        }

        /// <summary>Lan chuyen qua cong theo ma lenh, moi ngay (index (type, reference) cua so cai).</summary>
        private async Task<Dictionary<string, GiaoDichDoiChieu>> SoCaiTheoMaAsync(List<GiaoDichDoiChieu> ds, CancellationToken ct)
        {
            Dictionary<string, GiaoDichDoiChieu> kq = new Dictionary<string, GiaoDichDoiChieu>(StringComparer.Ordinal);
            string[] napRef = ds.Where(x => x.Chieu == ChieuTien.Nap).Select(x => "deposit:" + x.Ma.ToString("D")).ToArray();
            string[] chiRef = ds.Where(x => x.Chieu == ChieuTien.Chi).Select(x => "withdrawal:" + x.Ma.ToString("D")).ToArray();
            await using (NpgsqlConnection c = new NpgsqlConnection(_pgSoCai))
            {
                await c.OpenAsync(ct);
                await using (NpgsqlCommand cmd = new NpgsqlCommand(
                    "SELECT type, reference, amount FROM v_chuyen_cong WHERE (type = 'Deposit' AND reference = ANY(@nap)) "
                    + "OR (type = 'WithdrawalComplete' AND reference = ANY(@chi))", c))
                {
                    cmd.Parameters.AddWithValue("nap", napRef);
                    cmd.Parameters.AddWithValue("chi", chiRef);
                    await using (NpgsqlDataReader r = await cmd.ExecuteReaderAsync(ct))
                    {
                        while (await r.ReadAsync(ct))
                        {
                            GiaoDichDoiChieu? g = TuSoCai(r.GetString(0), r.GetString(1), r.GetInt64(2));
                            if (g != null)
                            {
                                kq.TryAdd(g.Khoa, g);
                            }
                        }
                    }
                }
            }

            return kq;
        }

        private static GiaoDichDoiChieu? TuSoCai(string type, string reference, long amount)
        {
            int i = reference.IndexOf(':', StringComparison.Ordinal);
            Guid ma;
            if (i < 0 || !Guid.TryParse(reference.AsSpan(i + 1), out ma))
            {
                return null;
            }

            if (type == "Deposit")
            {
                return new GiaoDichDoiChieu(ChieuTien.Nap, ma, amount, null);
            }

            if (type == "WithdrawalComplete")
            {
                return new GiaoDichDoiChieu(ChieuTien.Chi, ma, amount, null);
            }

            return null;
        }

        private static GiaoDichDoiChieu TuQuyetToan(DongQuyetToan q)
        {
            return new GiaoDichDoiChieu(q.Kind == "chi" ? ChieuTien.Chi : ChieuTien.Nap, q.Reference, q.AmountVnd, q.ProviderTxnId);
        }

        // =====================================================================
        // Loi cho admin
        // =====================================================================

        private static PhatHien TaoPhatHien(string loai, string cong, GiaoDichDoiChieu g, Dictionary<string, LenhHeThong> lenh,
            long? soTienBenKia = null, string? trangThaiHeThong = null)
        {
            LenhHeThong? l;
            lenh.TryGetValue(g.Khoa, out l);
            bool nap = g.Chieu == ChieuTien.Nap;
            string ma = (nap ? "lệnh nạp " : "lệnh rút ") + g.Ma.ToString("N").Substring(0, 8).ToUpperInvariant();
            string tien = ViecCanXuLyTay.Tien(g.SoTien);
            string tenCong = "cổng " + cong;
            string tieuDe;
            string moTa;
            switch (loai)
            {
                case "cong_co_he_thong_khong":
                    tieuDe = nap ? "Cổng đã thu tiền nạp nhưng hệ thống chưa ghi nhận" : "Cổng đã chuyển tiền rút nhưng hệ thống chưa ghi nhận";
                    moTa = nap
                        ? "Báo cáo của " + tenCong + " ghi đã thu " + tien + " cho " + ma + ", nhưng hệ thống ghi lệnh này là "
                          + trangThaiHeThong + ". Doanh nghiệp có thể đã trả tiền mà chưa được cộng ví. Đối chiếu trên trang quản lý của cổng, "
                          + "rồi báo đội kỹ thuật cộng tiền cho doanh nghiệp."
                        : "Báo cáo của " + tenCong + " ghi đã chuyển " + tien + " cho " + ma + ", nhưng hệ thống ghi lệnh này là "
                          + trangThaiHeThong + ". Nếu hệ thống trả tiền lại vào ví, người nhận sẽ nhận hai lần — kiểm tra ngay với cổng và đội kỹ thuật.";
                    break;
                case "he_thong_co_cong_khong":
                    tieuDe = nap ? "Hệ thống ghi đã nạp nhưng cổng không có giao dịch" : "Hệ thống ghi đã chuyển tiền rút nhưng cổng không có giao dịch";
                    moTa = nap
                        ? "Hệ thống ghi " + ma + " (" + tien + ") đã thanh toán qua " + tenCong + ", nhưng báo cáo của cổng không có giao dịch này. "
                          + "Ví doanh nghiệp có thể đã được cộng tiền mà cổng không thu. Đối chiếu với cổng trước khi doanh nghiệp dùng số tiền này."
                        : "Hệ thống ghi " + ma + " (" + tien + ") đã chuyển xong qua " + tenCong + ", nhưng báo cáo của cổng không có giao dịch này. "
                          + "Người nhận có thể chưa nhận được tiền. Đối chiếu với cổng.";
                    break;
                case "lech_tien_cong":
                    tieuDe = "Số tiền trên cổng khác số tiền hệ thống ghi";
                    moTa = "Với " + ma + ": " + tenCong + " ghi " + ViecCanXuLyTay.Tien(soTienBenKia ?? 0) + ", hệ thống ghi " + tien
                           + ". Đối chiếu với cổng rồi báo đội kỹ thuật điều chỉnh.";
                    break;
                case "chua_ghi_so":
                    tieuDe = nap ? "Nạp tiền thành công nhưng ví chưa được cộng" : "Rút tiền đã chuyển xong nhưng sổ sách chưa ghi hoàn tất";
                    moTa = nap
                        ? ma + " (" + tien + ") đã thanh toán thành công qua " + tenCong + " nhưng ví doanh nghiệp chưa được cộng tiền. Báo đội kỹ thuật kiểm tra."
                        : ma + " (" + tien + ") đã chuyển xong qua " + tenCong + " nhưng sổ sách chưa ghi hoàn tất. Báo đội kỹ thuật kiểm tra.";
                    break;
                case "so_cai_khong_co_lenh":
                    tieuDe = nap ? "Ví được cộng tiền nạp nhưng không có lệnh nạp thành công" : "Sổ sách ghi đã chuyển tiền rút nhưng không có lệnh chuyển thành công";
                    moTa = nap
                        ? "Ví doanh nghiệp được cộng " + tien + " cho " + ma + " qua " + tenCong + " nhưng không có lệnh nạp thành công tương ứng. Báo đội kỹ thuật kiểm tra."
                        : "Sổ sách ghi đã chuyển " + tien + " cho " + ma + " qua " + tenCong + " nhưng không có lệnh chuyển thành công tương ứng. Báo đội kỹ thuật kiểm tra.";
                    break;
                default:
                    tieuDe = "Số tiền thanh toán khác số tiền ghi sổ";
                    moTa = "Với " + ma + ": số tiền thanh toán qua " + tenCong + " là " + tien + " nhưng sổ sách ghi "
                           + ViecCanXuLyTay.Tien(soTienBenKia ?? 0) + ". Báo đội kỹ thuật kiểm tra.";
                    break;
            }

            return new PhatHien
            {
                Loai = loai,
                Cong = cong,
                GiaoDich = g,
                TieuDe = tieuDe,
                MoTa = moTa,
                NguoiLienQuan = l?.NguoiLienQuan,
            };
        }

        private static string TenTrangThai(LenhHeThong l)
        {
            switch (l.TrangThai)
            {
                case "Pending":
                case "Requested":
                    return "chưa thanh toán xong";
                case "Sending":
                    return "đang chờ kết quả";
                case "Failed":
                    return "thất bại";
                case "Expired":
                    return "hết hạn";
                case "Succeeded":
                    return "thành công ở ngày khác với số tiền khác";
                default:
                    return "chưa hoàn tất";
            }
        }

        private static string TomTat(DoiSoatCongNgay d)
        {
            if (d.MismatchCount > 0)
            {
                return "Lệch " + d.MismatchCount + " giao dịch — đã tạo việc cần xử lý cho admin.";
            }

            string phan = d.SystemCount.ToString("N0", Vn) + " giao dịch (" + ViecCanXuLyTay.Tien(d.SystemTotalVnd) + ")";
            return d.GatewayStatus == "khong_ho_tro"
                ? "Khớp sổ sách: " + phan + ". Cổng chưa có báo cáo đối soát tự động."
                : "Khớp với cổng và sổ sách: " + phan + ".";
        }

        private async Task BaoKyThuatAsync(DateOnly ngay, string loai, int soLuong, string tomTat, CancellationToken ct)
        {
            string khoa = ngay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ":" + loai;
            if (_canhBaoDaPhat.Contains(khoa))
            {
                return;
            }

            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                PaymentDbContext db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
                PaymentEventPublisher events = scope.ServiceProvider.GetRequiredService<PaymentEventPublisher>();
                events.Phat(Caller.HeThong(Guid.CreateVersion7(), null), new OpsReconciliationAlert
                {
                    Area = "cong_thanh_toan",
                    Day = ngay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    Kind = loai,
                    Count = soLuong,
                    Summary = tomTat.Length > 1500 ? tomTat.Substring(0, 1500) : tomTat,
                });
                await db.SaveChangesAsync(ct);
            }

            _canhBaoDaPhat.Add(khoa);
        }
    }
}
