using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Settings;
using Crowd.Gate.Domain;
using Crowd.Gate.Infrastructure.Persistence;
using Crowd.Gate.Infrastructure.Redis;
using Crowd.Gate.Infrastructure.Source;
using Crowd.Labeling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Crowd.Gate.Api.Services
{
    /// <summary>Mot du an DANG phuc vu duoc tren trang vuot link (da qua LuatCongLink).</summary>
    public sealed class DuAnPhucVu
    {
        public DuAnPhucVu(
            DuAnCong duAn, NganSachCong nganSach, LabelSchema tapNhan, List<Guid> cauThat, Dictionary<Guid, LabelPayload> dapAnVang)
        {
            DuAn = duAn;
            TranVnd = nganSach.TranVnd;
            DaChiVnd = nganSach.DaChiVnd;
            TapNhan = tapNhan;
            CauThat = cauThat;
            DapAnVang = dapAnVang;
            CauVang = dapAnVang.Keys.ToList();
            using (JsonDocument d = JsonDocument.Parse(duAn.LabelSchemaJson))
            {
                TapNhanJson = d.RootElement.Clone();
            }
        }

        public DuAnCong DuAn { get; }

        /// <summary>
        /// TRAN ngan sach cong link (view v_gate_budgets.cap_vnd, kien truc 3.54). Con lai = tran − tong da phat trong
        /// Redis (gate:issued) — doc o Redis, khong o day, vi moi pod dung chung mot bo dem.
        /// </summary>
        public long TranVnd { get; }

        /// <summary>Ledger da chi (gate_spent_vnd) luc nap — chi de khoi tao lai bo dem khi Redis mat trang.</summary>
        public long DaChiVnd { get; }

        public LabelSchema TapNhan { get; }

        public JsonElement TapNhanJson { get; }

        public List<Guid> CauThat { get; }

        /// <summary>Cau vang CON DUNG DUOC: co dap an va con noi dung trong bo nho (chua bi loai).</summary>
        public List<Guid> CauVang { get; }

        /// <summary>Dap an cau vang — chi dung de cham, KHONG BAO GIO tra ra client.</summary>
        public Dictionary<Guid, LabelPayload> DapAnVang { get; }
    }

    /// <summary>
    /// Bo nho DU LIEU THAM CHIEU cua duong nong: du an phuc vu duoc, mau, dap an vang, tran ngan sach, link dang chay.
    /// Nap THANG tu view v_gate_* cua project / ledger / link (kien truc 3.32 — gate khong giu ban sao trong DB) luc khoi
    /// dong (CatalogWarmup: chua nap xong thi chua nhan request) va moi gate.cache_refresh_interval. Request /g, /go chi
    /// doc o day va Redis — khong cham Postgres, khong goi service nao.
    ///
    /// Mau + cau vang sau publish khong them nen moi du an chi doc MOT lan (giu trong _noiDung); moi vong chi doc lai
    /// phan nho: danh sach du an + trang thai, ngan sach, link, va mau VUA BI LOAI (kien truc 3.50: doc tang dan theo
    /// excluded_at tu view v_gate_excluded, bo khoi _noiDung — ca mau thuong LAN cau vang). Du an roi khoi view (huy /
    /// hoan thanh) → bo khoi bo nho.
    ///
    /// Kien truc 3.54 — tach hai loai du lieu:
    ///   - du lieu THAM CHIEU (o day, RAM moi pod): cac pod lech nhau toi da mot chu ky nap, khong sai tien;
    ///   - TRANG THAI doi theo tung luot (tong tien da phat, so nhan moi mau, IP, phien): o Redis, dung chung moi pod.
    /// Truoc 3.54 ngan sach con lai = so ledger − "da tieu tai cho" (RAM tung pod, xoa ve 0 moi lan nap) → nhieu pod
    /// moi pod tu dem, nap lai thi quen luot dang tren duong → phat vuot. Nay so voi tran, tong da phat o Redis.
    ///
    /// Anh chup BAT BIEN, doi ca khoi (Volatile): request dang doc khong bao gio thay nua cu nua moi. Anh chup cu qua
    /// gate.catalog_max_age (DB nguon loi lien tiep) thi cong TAM NGUNG (QuaCu) — khong phuc vu bang du lieu cu.
    /// </summary>
    public sealed class GateCatalog : IDisposable
    {
        /// <summary>So mau da loai doc toi da moi chu ky nap; con nua thi chu ky sau doc tiep tu moc moi.</summary>
        public const int MauDaLoaiMoiLan = 5000;

        /// <summary>
        /// Doc lui moc mot doan: excluded_at do project-svc dat TRUOC khi commit, giao dich commit cham co the mang moc
        /// nho hon dong da doc. Bo lai mau da bo roi la thao tac idempotent nen doc trung khong sao.
        /// </summary>
        public static readonly TimeSpan DocLuiMauDaLoai = TimeSpan.FromMinutes(1);

        private readonly ILogger<GateCatalog> _logger;
        private readonly TimeProvider _clock;
        private readonly ISettings _settings;
        private readonly RedisGateStore _redis;
        private readonly IServiceScopeFactory _scopeFactory;

        // Chi mot luong nap (warmup roi worker, khong chong nhau) doc / ghi.
        private readonly Dictionary<Guid, NoiDungDuAn> _noiDung = new Dictionary<Guid, NoiDungDuAn>();

        // Du an mat bo dem tien trong Redis ma ledger da chi > 0: luc bat dau cho khoi tao lai.
        private readonly Dictionary<Guid, DateTimeOffset> _choKhoiTao = new Dictionary<Guid, DateTimeOffset>();
        private readonly SemaphoreSlim _khoaNap = new SemaphoreSlim(1, 1);
        private AnhChup _hienTai = AnhChup.Rong;

        // Moc doc mau da loai (excluded_at lon nhat da thay). null = chua nap lan nao.
        private DateTimeOffset? _mocMauDaLoai;

        public GateCatalog(
            ILogger<GateCatalog> logger, TimeProvider clock, ISettings settings, RedisGateStore redis, IServiceScopeFactory scopeFactory)
        {
            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (redis == null)
            {
                throw new ArgumentNullException(nameof(redis));
            }

            if (scopeFactory == null)
            {
                throw new ArgumentNullException(nameof(scopeFactory));
            }

            _logger = logger;
            _clock = clock;
            _settings = settings;
            _redis = redis;
            _scopeFactory = scopeFactory;
        }

        public void Dispose()
        {
            _khoaNap.Dispose();
        }

        /// <summary>Da nap xong it nhat mot lan — truoc do gate chua san sang (/health/ready tra 503).</summary>
        public bool DaNap
        {
            get { return Hien.LanNap.HasValue; }
        }

        /// <summary>
        /// Anh chup cu hon gate.catalog_max_age (kien truc 3.54): DB nguon (project / ledger / link) khong doc duoc lien
        /// tiep nhieu chu ky → cong TAM NGUNG thay vi phat cau da bi loai hay mo link da bi khoa bang du lieu cu.
        /// </summary>
        public bool QuaCu(DateTimeOffset luc)
        {
            DateTimeOffset? lan = Hien.LanNap;
            return !lan.HasValue || luc - lan.Value > _settings.ThoiGian(SettingKeys.GateCatalogMaxAge);
        }

        private AnhChup Hien
        {
            get { return Volatile.Read(ref _hienTai); }
        }

        public LinkCong? LayLink(string code)
        {
            LinkCong? l;
            return Hien.LinkTheoMa.TryGetValue(code, out l) ? l : null;
        }

        /// <summary>Cac link con phuc vu duoc, thu tu ngau nhien (de chon "link khac" cho khach vua truot).</summary>
        public List<LinkCong> LinkDangPhucVu(DateTimeOffset luc)
        {
            List<LinkCong> ds = new List<LinkCong>();
            foreach (LinkCong l in Hien.LinkTheoMa.Values)
            {
                if (l.PhucVuDuoc(luc))
                {
                    ds.Add(l);
                }
            }

            return ds.OrderBy(x => Random.Shared.Next()).ToList();
        }

        public MauCong? LayMau(Guid id)
        {
            MauCong? m;
            return Hien.Mau.TryGetValue(id, out m) ? m : null;
        }

        public DuAnPhucVu? LayDuAn(Guid id)
        {
            DuAnPhucVu? d;
            return Hien.DuAn.TryGetValue(id, out d) ? d : null;
        }

        /// <summary>
        /// Du an co the phuc vu, thu tu ngau nhien (chia deu traffic giua cac du an). Chi loc bang du lieu tham chieu
        /// (trang thai, du cau vang, con cau that, tran ngan sach du mot luot); "con tien khong" (tran − da phat) va
        /// "mau nao con nhan" la trang thai dung chung — GateService doc o Redis.
        /// </summary>
        public List<DuAnPhucVu> UngVien(int soCauThat, int soCauVang)
        {
            List<DuAnPhucVu> ds = new List<DuAnPhucVu>();
            foreach (DuAnPhucVu d in Hien.DuAn.Values)
            {
                if (d.DuAn.Status != TrangThaiDuAnCong.Running || d.CauVang.Count < soCauVang || d.CauThat.Count == 0)
                {
                    continue;
                }

                if (d.TranVnd < LuatCongLink.ChiPhiMotLuot(soCauThat, d.DuAn.UnitPriceVnd, d.DuAn.PlatformFeeVnd))
                {
                    continue;
                }

                ds.Add(d);
            }

            return ds.OrderBy(x => Random.Shared.Next()).ToList();
        }

        /// <summary>Tom tat bo nho (cho /internal/catalog) — KHONG co dap an vang. Ngan sach con lai doc tu Redis.</summary>
        public async Task<TomTatCatalog> TomTatAsync()
        {
            AnhChup a = Hien;
            Dictionary<Guid, long?> daPhat = await _redis.DocDaPhatAsync(a.DuAn.Keys.ToList());
            List<TomTatDuAn> duAn = new List<TomTatDuAn>();
            foreach (DuAnPhucVu d in a.DuAn.Values)
            {
                long? phat;
                daPhat.TryGetValue(d.DuAn.ProjectId, out phat);
                duAn.Add(new TomTatDuAn
                {
                    ProjectId = d.DuAn.ProjectId,
                    Status = d.DuAn.Status.ToString(),
                    RealSamples = d.CauThat.Count,
                    GoldItems = d.CauVang.Count,
                    CapVnd = d.TranVnd,
                    IssuedVnd = phat,
                    BudgetVnd = phat.HasValue ? Math.Max(0, d.TranVnd - phat.Value) : 0,
                });
            }

            DateTimeOffset bayGio = _clock.GetUtcNow();
            return new TomTatCatalog
            {
                Ready = a.LanNap.HasValue,
                Stale = QuaCu(bayGio),
                LoadedAt = a.LanNap,
                Projects = duAn.OrderBy(x => x.ProjectId).ToList(),
                Links = a.LinkTheoMa.Count,
            };
        }

        /// <summary>
        /// Doc lai tu view cua chu du lieu. Loi (DB chu tam khong tra loi, Redis loi) → nem ra, anh chup cu giu nguyen;
        /// qua gate.catalog_max_age ma van loi thi cong tam ngung (QuaCu).
        /// </summary>
        public async Task NapLaiAsync(NguonCongLink nguon, CancellationToken ct)
        {
            if (nguon == null)
            {
                throw new ArgumentNullException(nameof(nguon));
            }

            await _khoaNap.WaitAsync(ct);
            try
            {
                await NapAsync(nguon, ct);
            }
            finally
            {
                _khoaNap.Release();
            }
        }

        private async Task NapAsync(NguonCongLink nguon, CancellationToken ct)
        {
            List<DuAnCong> duAn = await nguon.DocDuAnAsync(ct);
            List<LinkCong> link = await nguon.DocLinkAsync(ct);
            List<Guid> ids = duAn.Select(p => p.ProjectId).ToList();
            Dictionary<Guid, NganSachCong> nganSach = await nguon.DocNganSachAsync(ids, ct);

            // Mau + cau vang: du an moi len cong thi doc mot lan; du an da roi khoi view thi bo.
            HashSet<Guid> conTrongView = new HashSet<Guid>(ids);
            foreach (Guid cu in _noiDung.Keys.Where(k => !conTrongView.Contains(k)).ToList())
            {
                _noiDung.Remove(cu);
            }

            // Lay moc TRUOC khi doc noi dung du an moi: mau bi loai trong luc dang doc se lot vao lan doc tang dan sau.
            DateTimeOffset mocLanNay = _mocMauDaLoai ?? _clock.GetUtcNow();
            await BoMauDaLoaiAsync(nguon, mocLanNay, ct);

            foreach (Guid id in ids)
            {
                if (!_noiDung.ContainsKey(id))
                {
                    NoiDungDuAn nd = await nguon.DocNoiDungAsync(id, ct);
                    _noiDung[id] = nd;
                    _logger.LogInformation("Cong link: nap du an {ProjectId} — {SoMau} mau, {SoVang} cau vang", id, nd.Mau.Count, nd.Vang.Count);
                }
            }

            // Cung setting voi project-svc luc publish (kien truc 3.53): doi setting co hieu luc tu lan nap nay.
            HashSet<string> congCuChoPhep = LuatCongLink.DocCongCuChoPhep(_settings.Chuoi(SettingKeys.GateAllowedTools));
            Dictionary<Guid, DuAnPhucVu> phucVu = new Dictionary<Guid, DuAnPhucVu>();
            Dictionary<Guid, MauCong> mauTheoId = new Dictionary<Guid, MauCong>();
            foreach (DuAnCong d in duAn)
            {
                LabelSchema tapNhan;
                try
                {
                    tapNhan = LabelSchema.Doc(d.LabelSchemaJson);
                }
                catch (LabelFormatException ex)
                {
                    _logger.LogError(ex, "Tap nhan du an {ProjectId} hong — bo qua", d.ProjectId);
                    continue;
                }

                string? lyDo = LuatCongLink.LyDoKhongHoTro(tapNhan, congCuChoPhep);
                if (lyDo != null)
                {
                    _logger.LogDebug("Cong link: bo qua du an {ProjectId} — {LyDo}", d.ProjectId, lyDo);
                    continue;
                }

                NoiDungDuAn noiDung = _noiDung[d.ProjectId];
                HashSet<Guid> coNoiDung = new HashSet<Guid>(noiDung.Mau.Select(m => m.SampleId));

                // Cau vang chi dung duoc khi CON noi dung de hien cho khach (kien truc 3.54): cau vang bi loai thi
                // view v_gate_gold da loc, con day la chot thu hai cho cau bi loai SAU lan doc noi dung.
                Dictionary<Guid, LabelPayload> dapAn = new Dictionary<Guid, LabelPayload>();
                foreach (CauVangCong g in noiDung.Vang)
                {
                    if (coNoiDung.Contains(g.SampleId))
                    {
                        dapAn[g.SampleId] = g.DapAn;
                    }
                }

                List<Guid> cauThat = new List<Guid>();
                foreach (MauCong m in noiDung.Mau)
                {
                    mauTheoId[m.SampleId] = m;
                    if (!dapAn.ContainsKey(m.SampleId))
                    {
                        cauThat.Add(m.SampleId);
                    }
                }

                NganSachCong? ns;
                if (!nganSach.TryGetValue(d.ProjectId, out ns))
                {
                    ns = new NganSachCong(0, 0);
                }

                phucVu[d.ProjectId] = new DuAnPhucVu(d, ns, tapNhan, cauThat, dapAn);
            }

            Dictionary<string, LinkCong> linkTheoMa = new Dictionary<string, LinkCong>(StringComparer.Ordinal);
            foreach (LinkCong l in link)
            {
                linkTheoMa[l.Code] = l;
            }

            // Bo dem tien trong Redis phai co TRUOC khi du an duoc phuc vu (script nop bai tu choi neu chua co).
            await KhoiTaoBoDemTienAsync(phucVu, ct);

            Volatile.Write(ref _hienTai, new AnhChup(phucVu, mauTheoId, linkTheoMa, _clock.GetUtcNow()));
        }

        /// <summary>
        /// Moi du an phuc vu can khoa gate:issued:{du an} trong Redis (tong tien da phat, chi tang). Thieu khoa:
        ///   - ledger chua chi dong nao (du an moi len cong): khoi tao 0;
        ///   - ledger DA chi (Redis vua mat trang du lieu): bo dem cu da mat, cac luot dang tren duong (outbox, broker,
        ///     ledger dang xu ly) chua nam trong so ledger. Cho gate.budget_reseed_wait VA outbox cua gate gui het roi moi
        ///     khoi tao bang so ledger da chi. Trong luc cho du an khong duoc phat cau (bo dem null) — that tien thi
        ///     dung, khong doan.
        /// SET NX: nhieu pod cung khoi tao thi chi mot pod thang, khong pod nao ghi de bo dem dang chay.
        /// </summary>
        private async Task KhoiTaoBoDemTienAsync(Dictionary<Guid, DuAnPhucVu> phucVu, CancellationToken ct)
        {
            List<Guid> ids = phucVu.Keys.ToList();
            foreach (Guid cu in _choKhoiTao.Keys.Where(k => !phucVu.ContainsKey(k)).ToList())
            {
                _choKhoiTao.Remove(cu);
            }

            if (ids.Count == 0)
            {
                return;
            }

            Dictionary<Guid, long?> daPhat = await _redis.DocDaPhatAsync(ids);
            DateTimeOffset bayGio = _clock.GetUtcNow();
            bool? outboxConCho = null;
            foreach (Guid id in ids)
            {
                long? phat;
                if (daPhat.TryGetValue(id, out phat) && phat.HasValue)
                {
                    _choKhoiTao.Remove(id);
                    continue;
                }

                long daChi = phucVu[id].DaChiVnd;
                if (daChi == 0)
                {
                    await _redis.KhoiTaoDaPhatAsync(id, 0);
                    _choKhoiTao.Remove(id);
                    continue;
                }

                DateTimeOffset batDau;
                if (!_choKhoiTao.TryGetValue(id, out batDau))
                {
                    _choKhoiTao[id] = bayGio;
                    _logger.LogWarning(
                        "Cong link: du an {ProjectId} mat bo dem tien da phat trong Redis (ledger da chi {DaChi}d) — tam ngung phat cau, cho cac luot dang tren duong roi khoi tao lai",
                        id, daChi);
                    continue;
                }

                if (bayGio - batDau < _settings.ThoiGian(SettingKeys.GateBudgetReseedWait))
                {
                    continue;
                }

                if (!outboxConCho.HasValue)
                {
                    outboxConCho = await OutboxConChoAsync(ct);
                }

                if (outboxConCho.Value)
                {
                    continue;
                }

                if (await _redis.KhoiTaoDaPhatAsync(id, daChi))
                {
                    _logger.LogWarning("Cong link: khoi tao lai bo dem tien da phat cua du an {ProjectId} = {DaChi}d (so ledger da chi)", id, daChi);
                }

                _choKhoiTao.Remove(id);
            }
        }

        /// <summary>Outbox cua gate con event chua gui (luot tien chua toi ledger)?</summary>
        private async Task<bool> OutboxConChoAsync(CancellationToken ct)
        {
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                GateDbContext db = scope.ServiceProvider.GetRequiredService<GateDbContext>();
                return await db.Outbox.AnyAsync(o => o.PublishedAt == null, ct);
            }
        }

        /// <summary>
        /// Doc mau da loai tu (moc − DocLuiMauDaLoai) va bo khoi noi dung du an da nap — ca danh sach mau LAN danh sach
        /// cau vang (kien truc 3.54: cau vang bi loai khong con phat, khong con dung de cham). Chi du an dang co trong
        /// bo nho moi can bo; du an chua nap thi lan nap dau doc view (da loc excluded_at) — khong co mau da loai.
        /// </summary>
        private async Task BoMauDaLoaiAsync(NguonCongLink nguon, DateTimeOffset moc, CancellationToken ct)
        {
            List<MauDaLoai> ds = await nguon.DocMauDaLoaiAsync(moc - DocLuiMauDaLoai, MauDaLoaiMoiLan, ct);
            DateTimeOffset mocMoi = moc;
            Dictionary<Guid, HashSet<Guid>> theoDuAn = new Dictionary<Guid, HashSet<Guid>>();
            foreach (MauDaLoai m in ds)
            {
                if (m.Luc > mocMoi)
                {
                    mocMoi = m.Luc;
                }

                HashSet<Guid>? tap;
                if (!theoDuAn.TryGetValue(m.ProjectId, out tap))
                {
                    tap = new HashSet<Guid>();
                    theoDuAn[m.ProjectId] = tap;
                }

                tap.Add(m.SampleId);
            }

            foreach (KeyValuePair<Guid, HashSet<Guid>> cap in theoDuAn)
            {
                NoiDungDuAn? nd;
                if (!_noiDung.TryGetValue(cap.Key, out nd))
                {
                    continue;
                }

                int bo = nd.Mau.RemoveAll(x => cap.Value.Contains(x.SampleId));
                int boVang = nd.Vang.RemoveAll(x => cap.Value.Contains(x.SampleId));
                if (bo > 0 || boVang > 0)
                {
                    _logger.LogInformation(
                        "Cong link: bo {SoMau} mau da bi loai khoi du an {ProjectId} (trong do {SoVang} cau vang)", bo, cap.Key, boVang);
                }
            }

            _mocMauDaLoai = mocMoi;
        }

        private sealed class AnhChup
        {
            public static readonly AnhChup Rong = new AnhChup(
                new Dictionary<Guid, DuAnPhucVu>(), new Dictionary<Guid, MauCong>(), new Dictionary<string, LinkCong>(StringComparer.Ordinal), null);

            public AnhChup(Dictionary<Guid, DuAnPhucVu> duAn, Dictionary<Guid, MauCong> mau, Dictionary<string, LinkCong> linkTheoMa, DateTimeOffset? lanNap)
            {
                DuAn = duAn;
                Mau = mau;
                LinkTheoMa = linkTheoMa;
                LanNap = lanNap;
            }

            public Dictionary<Guid, DuAnPhucVu> DuAn { get; }

            public Dictionary<Guid, MauCong> Mau { get; }

            public Dictionary<string, LinkCong> LinkTheoMa { get; }

            /// <summary>null = chua nap lan nao.</summary>
            public DateTimeOffset? LanNap { get; }
        }
    }

    public sealed class TomTatCatalog
    {
        public required bool Ready { get; init; }

        /// <summary>Anh chup cu hon gate.catalog_max_age — cong dang tam ngung.</summary>
        public required bool Stale { get; init; }

        public DateTimeOffset? LoadedAt { get; init; }

        public required IReadOnlyList<TomTatDuAn> Projects { get; init; }

        public required int Links { get; init; }
    }

    public sealed class TomTatDuAn
    {
        public required Guid ProjectId { get; init; }

        public required string Status { get; init; }

        public required int RealSamples { get; init; }

        public required int GoldItems { get; init; }

        /// <summary>Tran ngan sach cong link (ledger).</summary>
        public required long CapVnd { get; init; }

        /// <summary>Tong da phat (Redis gate:issued). null = bo dem chua khoi tao.</summary>
        public long? IssuedVnd { get; init; }

        /// <summary>Con phat duoc = tran − da phat.</summary>
        public required long BudgetVnd { get; init; }
    }
}
