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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Crowd.Payment.Api.Services
{
    /// <summary>
    /// JOB DOI SOAT PAYMENT ↔ SO CAI (kien truc 3.48). Moi ngay (gio Viet Nam) da khep + payment.gateway_reconcile_after,
    /// voi tung kenh tien (vnpay, momo, zalopay, manual_transfer), so hai ben theo MA LENH:
    ///
    ///   payment (lenh nap / lenh chi thanh cong)  ↔  so cai (view v_chuyen_cong cua ledger)
    ///
    /// Bat duoc: tien da thu ma vi chua cong (event mat), vi duoc cong ma khong co lenh thanh cong, lech so tien. Chua so
    /// voi file quyet toan cua cong (VNPay / MoMo / ZaloPay can hop dong merchant de lay file / API doi soat).
    /// Dong chi co o mot ben duoc tra ben kia o ngay khac truoc khi coi la lech (giao dich sat nua dem). Moi dong lech
    /// thanh MOT ca ky thuat (ops.technical_alert → email doi ky thuat, kien truc 3.74; CaseKey co dinh theo giao dich —
    /// chay lai khong gui email thu hai). Lech chi xay ra khi code loi / du lieu hong, khong con trang cho admin.
    ///
    /// Ket qua luu bang gateway_reconciliations (ngay, kenh; kenh "*" = dong tong cua ngay — ngay da doi soat).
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
        private readonly ISettings _settings;
        private readonly TimeProvider _clock;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<DoiSoatCongService> _logger;

        public DoiSoatCongService(
            string chuoiKetNoiPayment,
            string chuoiKetNoiSoCai,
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
            _settings = settings;
            _clock = clock;
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        /// <summary>
        /// Admin bam "doi soat lai ngay X": ghi yeu cau BEN (upsert theo ngay). Job (ban nao lay duoc khoa) doc thay va lam; xong moi
        /// xoa (kiem-nhieu-ban 5.11). Ban nhan lenh khong can giu khoa.
        /// </summary>
        public async Task GhiYeuCauLamLaiAsync(DateOnly ngay, CancellationToken ct)
        {
            DateTimeOffset bayGio = _clock.GetUtcNow();
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                PaymentDbContext db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $@"INSERT INTO gateway_reconcile_requests (day, requested_at) VALUES ({ngay}, {bayGio})
                       ON CONFLICT (day) DO UPDATE SET requested_at = EXCLUDED.requested_at",
                    ct);
            }
        }

        /// <summary>Con yeu cau lam lai chua xu ly khong (worker rut ngan thoi gian cho khi con).</summary>
        public async Task<bool> CoYeuCauLamLaiAsync(CancellationToken ct)
        {
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                PaymentDbContext db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
                return await db.YeuCauDoiSoatCong.AsNoTracking().AnyAsync(ct);
            }
        }

        /// <summary>Cac yeu cau lam lai dang cho, ngay cu nhat truoc, toi da <see cref="SoNgayToiDaMoiLan"/>.</summary>
        public async Task<List<YeuCauDoiSoatCong>> DocYeuCauLamLaiAsync(CancellationToken ct)
        {
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                PaymentDbContext db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
                return await db.YeuCauDoiSoatCong.AsNoTracking().OrderBy(x => x.Day).Take(SoNgayToiDaMoiLan).ToListAsync(ct);
            }
        }

        /// <summary>Xoa yeu cau chi khi no van la ban da doc: admin bam them luc job dang chay thi yeu cau moi duoc giu.</summary>
        public async Task XoaYeuCauLamLaiAsync(YeuCauDoiSoatCong daDoc, CancellationToken ct)
        {
            if (daDoc == null)
            {
                throw new ArgumentNullException(nameof(daDoc));
            }

            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                PaymentDbContext db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
                DateOnly ngay = daDoc.Day;
                DateTimeOffset luc = daDoc.RequestedAt;
                await db.YeuCauDoiSoatCong.Where(x => x.Day == ngay && x.RequestedAt <= luc).ExecuteDeleteAsync(ct);
            }
        }

        /// <summary>Mot vong: doi soat lai cac ngay admin yeu cau (luu ben o gateway_reconcile_requests; da xong, khong qua 31 ngay),
        /// roi moi ngay moi da du dieu kien, theo thu tu, toi da 31 ngay.</summary>
        public async Task ChayAsync(CancellationToken ct)
        {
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

                // Lam lai chi ngay DA doi soat (< batDau): ngay chua toi luot se duoc lam theo thu tu ben duoi. Yeu cau chi xoa SAU khi
                // doi soat xong ngay do (loi giua chung thi vong sau lam lai); yeu cau cho ngay chua toi luot cung xoa vi se duoc lam
                // theo thu tu ben duoi.
                foreach (YeuCauDoiSoatCong y in await DocYeuCauLamLaiAsync(ct))
                {
                    if (y.Day < batDau.Value)
                    {
                        _logger.LogInformation("Doi soat payment ↔ so cai: lam lai ngay {Ngay} theo yeu cau", y.Day);
                        await DoiSoatNgayAsync(y.Day, ct);
                    }

                    await XoaYeuCauLamLaiAsync(y, ct);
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

            public bool ThanhCong { get; set; }
        }

        private sealed class PhatHien
        {
            public string Loai { get; set; } = string.Empty;

            public GiaoDichDoiChieu GiaoDich { get; set; } = null!;

            public string TieuDe { get; set; } = string.Empty;

            public string MoTa { get; set; } = string.Empty;

            public Guid? NguoiLienQuan { get; set; }
        }

        private async Task DoiSoatNgayAsync(DateOnly ngay, CancellationToken ct)
        {
            DateTimeOffset a = DoiChieuCong.BatDau(ngay);
            DateTimeOffset b = DoiChieuCong.KetThuc(ngay);

            // Payment: lenh thanh cong trong ngay.
            List<LenhHeThong> heThong = await LenhThanhCongTrongNgayAsync(a, b, ct);

            // So cai: lan chuyen vao / ra tai khoan cong trong ngay.
            List<KeyValuePair<string, GiaoDichDoiChieu>> soCai = await SoCaiTrongNgayAsync(a, b, ct);

            SortedSet<string> cacKenh = new SortedSet<string>(StringComparer.Ordinal);
            foreach (LenhHeThong l in heThong)
            {
                cacKenh.Add(l.Provider);
            }

            foreach (KeyValuePair<string, GiaoDichDoiChieu> c in soCai)
            {
                cacKenh.Add(c.Key);
            }

            List<DoiSoatCongNgay> ketQua = new List<DoiSoatCongNgay>();
            List<PhatHien> phatHien = new List<PhatHien>();
            foreach (string kenh in cacKenh)
            {
                List<LenhHeThong> cuaKenh = heThong.Where(x => x.Provider == kenh).ToList();
                List<GiaoDichDoiChieu> benPayment = cuaKenh.Select(x => x.GiaoDich).ToList();
                List<GiaoDichDoiChieu> benSoCai = soCai.Where(x => x.Key == kenh).Select(x => x.Value).ToList();
                Dictionary<string, LenhHeThong> theoKhoa = new Dictionary<string, LenhHeThong>(StringComparer.Ordinal);
                foreach (LenhHeThong l in cuaKenh)
                {
                    theoKhoa.TryAdd(l.GiaoDich.Khoa, l);
                }

                DoiSoatCongNgay dong = new DoiSoatCongNgay
                {
                    Day = ngay,
                    Provider = kenh,
                    SystemCount = benPayment.Count,
                    SystemTotalVnd = benPayment.Sum(x => x.SoTien),
                    LedgerCount = benSoCai.Count,
                    LedgerTotalVnd = benSoCai.Sum(x => x.SoTien),
                    CheckedAt = _clock.GetUtcNow(),
                };

                KetQuaHaiBen bc = DoiChieuCong.So(benPayment, benSoCai);
                if (bc.ChiBenTrai.Count > 0)
                {
                    DoiChieuCong.GiaiThichKhacNgay(bc.ChiBenTrai, await SoCaiTheoMaAsync(bc.ChiBenTrai, ct), bc.LechTien, true);
                }

                if (bc.ChiBenPhai.Count > 0)
                {
                    Dictionary<string, LenhHeThong> khacNgay = await LenhTheoMaAsync(bc.ChiBenPhai, ct);
                    DoiChieuCong.GiaiThichKhacNgay(bc.ChiBenPhai, ChiThanhCong(khacNgay), bc.LechTien, false);
                    foreach (KeyValuePair<string, LenhHeThong> p in khacNgay)
                    {
                        theoKhoa.TryAdd(p.Key, p.Value);
                    }
                }

                List<PhatHien> lech = new List<PhatHien>();
                foreach (GiaoDichDoiChieu g in bc.ChiBenTrai)
                {
                    lech.Add(TaoPhatHien("chua_ghi_so", kenh, g, theoKhoa));
                }

                foreach (GiaoDichDoiChieu g in bc.ChiBenPhai)
                {
                    lech.Add(TaoPhatHien("so_cai_khong_co_lenh", kenh, g, theoKhoa));
                }

                foreach (KeyValuePair<GiaoDichDoiChieu, GiaoDichDoiChieu> p in bc.LechTien)
                {
                    lech.Add(TaoPhatHien("lech_tien_so_cai", kenh, p.Key, theoKhoa, p.Value.SoTien));
                }

                dong.LedgerStatus = lech.Count == 0 ? "khop" : "lech";
                dong.MismatchCount = lech.Count;
                dong.Summary = TomTat(dong);
                dong.Detail = JsonSerializer.Serialize(new Dictionary<string, object>
                {
                    { "heThongVaSoCai", lech.Take(ToiDaMauChiTiet).Select(x => x.Loai + " " + x.GiaoDich.Chieu + " " + x.GiaoDich.Ma + " " + x.GiaoDich.SoTien).ToList() },
                }, Json);
                ketQua.Add(dong);
                phatHien.AddRange(lech);
            }

            DoiSoatCongNgay tong = new DoiSoatCongNgay
            {
                Day = ngay,
                Provider = TatCa,
                LedgerStatus = ketQua.Any(x => x.LedgerStatus == "lech") ? "lech" : "khop",
                SystemCount = ketQua.Sum(x => x.SystemCount),
                SystemTotalVnd = ketQua.Sum(x => x.SystemTotalVnd),
                LedgerCount = ketQua.Sum(x => x.LedgerCount),
                LedgerTotalVnd = ketQua.Sum(x => x.LedgerTotalVnd),
                MismatchCount = ketQua.Sum(x => x.MismatchCount),
                Detail = "{}",
                CheckedAt = _clock.GetUtcNow(),
            };
            tong.Summary = ketQua.Count == 0 ? "Không có giao dịch nạp / rút." : TomTat(tong);
            ketQua.Add(tong);

            await LuuAsync(ngay, ketQua, phatHien, ct);
            if (tong.MismatchCount > 0)
            {
                _logger.LogWarning("Doi soat payment ↔ so cai ngay {Ngay}: {So} giao dich lech", ngay, tong.MismatchCount);
            }
        }

        private async Task LuuAsync(DateOnly ngay, List<DoiSoatCongNgay> ketQua, List<PhatHien> phatHien, CancellationToken ct)
        {
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                PaymentDbContext db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
                PaymentEventPublisher events = scope.ServiceProvider.GetRequiredService<PaymentEventPublisher>();

                // Ket qua + ca ky thuat trong CUNG transaction: luu xong la ca da vao outbox.
                List<DoiSoatCongNgay> cu = await db.DoiSoatCong.Where(x => x.Day == ngay).ToListAsync(ct);
                db.DoiSoatCong.RemoveRange(cu);
                db.DoiSoatCong.AddRange(ketQua);

                Caller heThong = Caller.HeThong(Guid.CreateVersion7(), null);
                foreach (PhatHien p in phatHien)
                {
                    string khoaCa = "doi_soat_cong:" + p.Loai + ":" + p.GiaoDich.Khoa;
                    _logger.LogError("Doi soat payment ↔ so cai ngay {Ngay}: {TieuDe} — {MoTa}", ngay, p.TieuDe, p.MoTa);
                    events.Phat(heThong, new OpsTechnicalAlert
                    {
                        CaseKey = khoaCa.Length > 200 ? khoaCa.Substring(0, 200) : khoaCa,
                        Source = "payment-svc",
                        Kind = "doi_soat_cong",
                        Title = p.TieuDe,
                        Description = p.MoTa.Length > 1000 ? p.MoTa.Substring(0, 1000) : p.MoTa,
                        UserId = p.NguoiLienQuan,
                        AmountVnd = p.GiaoDich.SoTien,
                        SourceEventType = "payment.gateway_reconciliation",
                    });
                }

                await db.SaveChangesAsync(ct);
            }
        }

        // =====================================================================
        // Doc hai ben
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
                        ThanhCong = true,
                    });
                }

                var chi = await db.Payouts.AsNoTracking()
                    .Where(x => x.Status == PayoutStatus.Succeeded && x.CompletedAt >= a && x.CompletedAt < b)
                    .Select(x => new { x.Id, x.AmountVnd, x.ProviderTxnId, x.LabelerId })
                    .ToListAsync(ct);
                foreach (var x in chi)
                {
                    kq.Add(new LenhHeThong
                    {
                        GiaoDich = new GiaoDichDoiChieu(ChieuTien.Chi, x.Id, x.AmountVnd, x.ProviderTxnId),
                        Provider = PayoutService.KenhChi,
                        NguoiLienQuan = x.LabelerId,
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
                            ThanhCong = x.Status == PaymentIntentStatus.Succeeded,
                        });
                    }
                }

                if (maChi.Count > 0)
                {
                    var chi = await db.Payouts.AsNoTracking().Where(x => maChi.Contains(x.Id))
                        .Select(x => new { x.Id, x.AmountVnd, x.ProviderTxnId, x.LabelerId, x.Status })
                        .ToListAsync(ct);
                    foreach (var x in chi)
                    {
                        GiaoDichDoiChieu g = new GiaoDichDoiChieu(ChieuTien.Chi, x.Id, x.AmountVnd, x.ProviderTxnId);
                        kq.TryAdd(g.Khoa, new LenhHeThong
                        {
                            GiaoDich = g,
                            Provider = PayoutService.KenhChi,
                            NguoiLienQuan = x.LabelerId,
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

        /// <summary>So lan nap tien co trong so cai theo ma tham chieu ("deposit:{ma lenh}") — chi dung luc khoi dong
        /// khi seed, de cho so cai seed xong truoc vong doi soat dau (xem DoiSoatCongChoSeed).</summary>
        public async Task<int> DemNapTrongSoCaiAsync(IReadOnlyList<string> thamChieu, CancellationToken ct)
        {
            if (thamChieu == null)
            {
                throw new ArgumentNullException(nameof(thamChieu));
            }

            if (thamChieu.Count == 0)
            {
                return 0;
            }

            await using (NpgsqlConnection c = new NpgsqlConnection(_pgSoCai))
            {
                await c.OpenAsync(ct);
                await using (NpgsqlCommand cmd = new NpgsqlCommand(
                    "SELECT count(*) FROM v_chuyen_cong WHERE type = 'Deposit' AND reference = ANY(@r)", c))
                {
                    cmd.Parameters.AddWithValue("r", thamChieu.ToArray());
                    object? v = await cmd.ExecuteScalarAsync(ct);
                    return Convert.ToInt32(v, CultureInfo.InvariantCulture);
                }
            }
        }

        /// <summary>Lan chuyen qua cong trong ngay tu view v_chuyen_cong (role chi doc payment_reader). Key = kenh.</summary>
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

        // =====================================================================
        // Noi dung ca ky thuat
        // =====================================================================

        private static string TenKenh(string kenh)
        {
            switch (kenh)
            {
                case "vnpay":
                    return "VNPay";
                case "momo":
                    return "MoMo";
                case "zalopay":
                    return "ZaloPay";
                case PaymentIntent.ChuyenKhoanThuCong:
                    return "chuyển khoản ngân hàng";
                default:
                    return kenh;
            }
        }

        private static PhatHien TaoPhatHien(string loai, string kenh, GiaoDichDoiChieu g, Dictionary<string, LenhHeThong> lenh,
            long? soTienBenKia = null)
        {
            LenhHeThong? l;
            lenh.TryGetValue(g.Khoa, out l);
            bool nap = g.Chieu == ChieuTien.Nap;
            string ma = (nap ? "lệnh nạp " : "lệnh rút ") + g.Ma.ToString("N").Substring(0, 8).ToUpperInvariant();
            string tien = CaKyThuat.Tien(g.SoTien);
            string qua = "qua " + TenKenh(kenh);
            string tieuDe;
            string moTa;
            switch (loai)
            {
                case "chua_ghi_so":
                    tieuDe = nap ? "Nạp tiền thành công nhưng ví chưa được cộng" : "Rút tiền đã chuyển xong nhưng sổ sách chưa ghi hoàn tất";
                    moTa = nap
                        ? ma + " (" + tien + ") đã thanh toán thành công " + qua + " nhưng ví người thuê chưa được cộng tiền. Kiểm tra event deposit.confirmed và sổ cái."
                        : ma + " (" + tien + ") đã chuyển xong " + qua + " nhưng sổ sách chưa ghi hoàn tất. Kiểm tra event payout.completed và sổ cái.";
                    break;
                case "so_cai_khong_co_lenh":
                    tieuDe = nap ? "Ví được cộng tiền nạp nhưng không có lệnh nạp thành công" : "Sổ sách ghi đã chuyển tiền rút nhưng không có lệnh chuyển thành công";
                    moTa = nap
                        ? "Ví người thuê được cộng " + tien + " cho " + ma + " " + qua + " nhưng không có lệnh nạp thành công tương ứng. Kiểm tra lệnh nạp và bút toán sổ cái."
                        : "Sổ sách ghi đã chuyển " + tien + " cho " + ma + " " + qua + " nhưng không có lệnh chuyển thành công tương ứng. Kiểm tra lệnh rút và bút toán sổ cái.";
                    break;
                default:
                    tieuDe = "Số tiền thanh toán khác số tiền ghi sổ";
                    moTa = "Với " + ma + ": số tiền thanh toán " + qua + " là " + tien + " nhưng sổ sách ghi "
                           + CaKyThuat.Tien(soTienBenKia ?? 0) + ". Đối chiếu bút toán sổ cái với lệnh của payment.";
                    break;
            }

            return new PhatHien
            {
                Loai = loai,
                GiaoDich = g,
                TieuDe = tieuDe,
                MoTa = moTa,
                NguoiLienQuan = l?.NguoiLienQuan,
            };
        }

        private static string TomTat(DoiSoatCongNgay d)
        {
            if (d.MismatchCount > 0)
            {
                return "Lệch " + d.MismatchCount + " giao dịch — đã báo đội kỹ thuật.";
            }

            return "Khớp sổ sách: " + d.SystemCount.ToString("N0", Vn) + " giao dịch (" + CaKyThuat.Tien(d.SystemTotalVnd) + ").";
        }
    }
}
