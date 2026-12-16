using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Messaging;
using Crowd.BuildingBlocks.Settings;
using Crowd.BuildingBlocks.Storage;
using Crowd.Gate.Api.Dtos;
using Crowd.Gate.Api.Helpers;
using Crowd.Gate.Api.Services;
using Crowd.Gate.Domain;
using Crowd.Gate.Infrastructure.Redis;
using Crowd.Labeling;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Crowd.Gate.Tests
{
    /// <summary>
    /// Luong vuot link cua GateService (kien truc 3.69 — "bai la bai, link la link"): moi lan vuot la mot bo cau hoi MOI
    /// boc ngau nhien; link chi quyet dinh dich den va nguoi duoc tra tien. Kho Redis va danh muc la ban gia trong bo nho
    /// (khong Redis that); ban gia chep dung luat cua script nop bai: xoa phien → chong trung IP theo (link, ip, cua so)
    /// → ket cuc. Script that duoc kiem o E2E.
    /// </summary>
    public sealed class GateServiceTests
    {
        private const string TraLoiDung = "{\"loai\":{\"labelIds\":[\"cho\"]}}";
        private const string TraLoiSai = "{\"loai\":{\"labelIds\":[\"meo\"]}}";
        private const string TapNhanJson = "{\"modality\":\"text\",\"tools\":[{\"name\":\"loai\",\"kind\":\"classification\",\"classes\":[\"cho\",\"meo\"]}]}";

        private static readonly Guid NguoiThueP = Guid.NewGuid();
        private static readonly Guid ChiA = Guid.NewGuid();
        private static readonly Guid ChiB = Guid.NewGuid();

        private static readonly KhachVangLai Khach = new KhachVangLai
        {
            Ip = "203.0.113.7",
            IpHash = "iphash-khach",
            IpHashNgay = "iphash-khach:2026-12-11",
            ReferrerHost = "example.com",
        };

        // ------------------------------------------------------------------ trượt

        [Fact]
        public async Task Truot_khong_doi_link_va_bao_con_bao_nhieu_lan_thu()
        {
            Moi m = Moi.Tao(soVang: 4, soThat: 10);
            GateSessionResponse p1 = await m.Gate.TaoPhienAsync("linkA", null, Khach, CancellationToken.None);

            SubmitResponse kq = await m.Gate.NopAsync(p1.SessionId, m.TraLoi(p1, dung: false), Khach, CancellationToken.None);

            Assert.False(kq.Passed);
            Assert.Null(kq.RedirectUrl);
            Assert.Equal(1, kq.FailCount);
            Assert.Equal(3, kq.FailLimit);
            Assert.Equal(2, kq.AttemptsLeft);
            Assert.False(kq.Blocked);
            Assert.Null(kq.BlockedUntil);

            // "Lam bai khac": phien moi VAN la link cua chi A, bo cau hoi la bo moi.
            GateSessionResponse p2 = await m.Gate.TaoPhienAsync("linkA", null, Khach, CancellationToken.None);
            Assert.NotEqual(p1.SessionId, p2.SessionId);
            Assert.Equal(m.LinkA.LinkId, m.Kho.Phien[p2.SessionId].LinkId);
            Assert.Equal("linkA", m.Kho.Phien[p2.SessionId].Code);
            Assert.Equal(ChiA, m.Kho.Phien[p2.SessionId].OwnerId);

            // Luot truot duoc ghi cho dung link A.
            Assert.Contains(m.Kho.SuKien, j => j.Contains(m.LinkA.LinkId.ToString("D"), StringComparison.Ordinal) && j.Contains("truotCauVang", StringComparison.Ordinal));
        }

        [Fact]
        public async Task Truot_den_lan_gioi_han_thi_chan_ip_va_khong_mo_duoc_phien_moi()
        {
            Moi m = Moi.Tao(soVang: 4, soThat: 10);
            int gioiHan = m.Setting.SoNguyen(SettingKeys.GateMaxFailsBeforeBlock);
            Assert.Equal(3, gioiHan);

            SubmitResponse? cuoi = null;
            List<int> conLai = new List<int>();
            for (int i = 1; i <= gioiHan; i++)
            {
                GateSessionResponse p = await m.Gate.TaoPhienAsync("linkA", null, Khach, CancellationToken.None);
                cuoi = await m.Gate.NopAsync(p.SessionId, m.TraLoi(p, dung: false), Khach, CancellationToken.None);
                conLai.Add(cuoi.AttemptsLeft ?? -1);
            }

            // 2, 1, 0: hai lan dau con thu, lan thu N chan.
            Assert.Equal(new List<int> { 2, 1, 0 }, conLai);
            Assert.NotNull(cuoi);
            Assert.False(cuoi!.Passed);
            Assert.True(cuoi.Blocked);
            Assert.Equal(gioiHan, cuoi.FailCount);
            Assert.Equal(m.Clock.GetUtcNow() + m.Setting.ThoiGian(SettingKeys.GateBlockDuration), cuoi.BlockedUntil);

            GateException loi = await Assert.ThrowsAsync<GateException>(
                () => m.Gate.TaoPhienAsync("linkA", null, Khach, CancellationToken.None));
            Assert.Equal(403, loi.Status);
            Assert.Equal("ip_bi_chan", loi.Code);
            Assert.True(loi.Extra.ContainsKey("blockedUntil"));
            Assert.True(loi.Extra.ContainsKey("retryAfterSeconds"));

            // IP chan la chan CA cong, khong rieng link nao: link cua chi B cung vao khong duoc.
            GateException loiB = await Assert.ThrowsAsync<GateException>(
                () => m.Gate.TaoPhienAsync("linkB", null, Khach, CancellationToken.None));
            Assert.Equal("ip_bi_chan", loiB.Code);

            // Het thoi gian chan thi vao lai duoc.
            m.Clock.Tien(m.Setting.ThoiGian(SettingKeys.GateBlockDuration) + TimeSpan.FromSeconds(1));
            GateSessionResponse lai = await m.Gate.TaoPhienAsync("linkA", null, Khach, CancellationToken.None);
            Assert.NotEqual(Guid.Empty, lai.SessionId);
        }

        [Fact]
        public async Task Tra_loi_dung_thi_dem_truot_lai_tu_dau()
        {
            // Gioi han 3: truot 2 lan, lan 3 dung, roi truot 1 lan → moi la lan truot thu 1, chua bi chan.
            Moi m = Moi.Tao(soVang: 4, soThat: 10);
            Assert.Equal(3, m.Setting.SoNguyen(SettingKeys.GateMaxFailsBeforeBlock));

            for (int i = 0; i < 2; i++)
            {
                GateSessionResponse t = await m.Gate.TaoPhienAsync("linkA", null, Khach, CancellationToken.None);
                await m.Gate.NopAsync(t.SessionId, m.TraLoi(t, dung: false), Khach, CancellationToken.None);
            }

            GateSessionResponse pd = await m.Gate.TaoPhienAsync("linkA", null, Khach, CancellationToken.None);
            SubmitResponse dat = await m.Gate.NopAsync(pd.SessionId, m.TraLoi(pd, dung: true), Khach, CancellationToken.None);
            Assert.True(dat.Passed);

            GateSessionResponse ps = await m.Gate.TaoPhienAsync("linkA", null, Khach, CancellationToken.None);
            SubmitResponse sau = await m.Gate.NopAsync(ps.SessionId, m.TraLoi(ps, dung: false), Khach, CancellationToken.None);
            Assert.False(sau.Blocked);
            Assert.Equal(1, sau.FailCount);
            Assert.Equal(2, sau.AttemptsLeft);
        }

        [Fact]
        public async Task Phien_sau_khong_phat_lai_cau_cua_phien_truot_khi_du_cau()
        {
            // Nhieu lan truot lien tiep (nang gioi han de khong bi chan): moi phien moi khong trung cau phien vua truot.
            Moi m = Moi.Tao(soVang: 5, soThat: 10);
            m.Setting.Dat(SettingKeys.GateMaxFailsBeforeBlock, 100);

            GateSessionResponse truoc = await m.Gate.TaoPhienAsync("linkA", null, Khach, CancellationToken.None);
            for (int i = 0; i < 40; i++)
            {
                HashSet<Guid> cauTruoc = new HashSet<Guid>(truoc.Questions.Select(q => q.SampleId));
                await m.Gate.NopAsync(truoc.SessionId, m.TraLoi(truoc, dung: false), Khach, CancellationToken.None);

                GateSessionResponse sau = await m.Gate.TaoPhienAsync("linkA", null, Khach, CancellationToken.None);
                Assert.Equal(cauTruoc.Count, sau.Questions.Count);
                Assert.DoesNotContain(sau.Questions, q => cauTruoc.Contains(q.SampleId));
                truoc = sau;
            }
        }

        [Fact]
        public async Task Khong_du_cau_moi_thi_van_phat_cau_cu_khong_lam_khach_ket()
        {
            // Du an chi co dung 1 cau vang + 2 cau that: truot roi khong con cau nao khac → phat lai, khong bao loi.
            Moi m = Moi.Tao(soVang: 1, soThat: 2);
            GateSessionResponse p1 = await m.Gate.TaoPhienAsync("linkA", null, Khach, CancellationToken.None);
            await m.Gate.NopAsync(p1.SessionId, m.TraLoi(p1, dung: false), Khach, CancellationToken.None);

            GateSessionResponse p2 = await m.Gate.TaoPhienAsync("linkA", null, Khach, CancellationToken.None);
            Assert.Equal(3, p2.Questions.Count);
            Assert.Equal(
                p1.Questions.Select(q => q.SampleId).OrderBy(x => x).ToList(),
                p2.Questions.Select(q => q.SampleId).OrderBy(x => x).ToList());

            // Va lam dung thi qua binh thuong.
            SubmitResponse kq = await m.Gate.NopAsync(p2.SessionId, m.TraLoi(p2, dung: true), Khach, CancellationToken.None);
            Assert.True(kq.Passed);
        }

        [Fact]
        public async Task Cau_cu_chi_xuong_cuoi_khi_vua_du_cau_moi_thi_chi_dung_cau_moi()
        {
            // 2 cau vang (can 1) + 4 cau that (can 2): sau khi truot, du cau moi → khong cau nao trung.
            Moi m = Moi.Tao(soVang: 2, soThat: 4);
            m.Setting.Dat(SettingKeys.GateMaxFailsBeforeBlock, 100);
            GateSessionResponse p1 = await m.Gate.TaoPhienAsync("linkA", null, Khach, CancellationToken.None);
            HashSet<Guid> cauTruot = new HashSet<Guid>(p1.Questions.Select(q => q.SampleId));
            await m.Gate.NopAsync(p1.SessionId, m.TraLoi(p1, dung: false), Khach, CancellationToken.None);

            GateSessionResponse p2 = await m.Gate.TaoPhienAsync("linkA", null, Khach, CancellationToken.None);
            Assert.DoesNotContain(p2.Questions, q => cauTruot.Contains(q.SampleId));
        }

        // ------------------------------------------------------------------ đạt, tiền, dedupe

        [Fact]
        public async Task Truot_roi_lam_bai_khac_dat_thi_mo_dich_va_tra_tien_cho_chu_link_ban_dau()
        {
            Moi m = Moi.Tao(soVang: 4, soThat: 10);

            // Khach mo link chi A, truot.
            GateSessionResponse p1 = await m.Gate.TaoPhienAsync("linkA", null, Khach, CancellationToken.None);
            SubmitResponse truot = await m.Gate.NopAsync(p1.SessionId, m.TraLoi(p1, dung: false), Khach, CancellationToken.None);
            Assert.False(truot.Passed);

            // Lam bai khac (cung link A), dat.
            GateSessionResponse p2 = await m.Gate.TaoPhienAsync("linkA", null, Khach, CancellationToken.None);
            SubmitResponse dat = await m.Gate.NopAsync(p2.SessionId, m.TraLoi(p2, dung: true), Khach, CancellationToken.None);

            Assert.True(dat.Passed);
            Assert.NotNull(dat.RedirectUrl);
            Assert.StartsWith("/go/linkA?t=", dat.RedirectUrl, StringComparison.Ordinal);

            // Script nop bai nhan dung link A; hoan tat su kien → tien ve chi A, khong ve chi B.
            Assert.Single(m.Kho.LenhNop);
            Assert.Equal(m.LinkA.LinkId, m.Kho.LenhNop[0].Lenh.LinkId);
            MucSuKien cuoi = m.Kho.HoanTat(0);
            Assert.Equal("tinhTien", cuoi.Row.Outcome);
            Assert.NotNull(cuoi.Click);
            Assert.Equal(ChiA, cuoi.Click!.SharerId);
            Assert.Equal(m.LinkA.LinkId, cuoi.Click.LinkId);
            Assert.NotEqual(ChiB, cuoi.Click.SharerId);
            Assert.Equal(2000, cuoi.Click.SharerAmountVnd);

            // Mo link: dich cua link A.
            string token = TokenTuRedirect(dat.RedirectUrl!);
            string dich = await m.Gate.MoLinkAsync("linkA", token);
            Assert.Equal("https://example.com/bai-bao-x", dich);
        }

        [Fact]
        public async Task Dat_lap_lai_cung_link_cung_ip_trong_cua_so_van_mo_dich_nhung_khong_tra_tien()
        {
            Moi m = Moi.Tao(soVang: 4, soThat: 10);

            GateSessionResponse p1 = await m.Gate.TaoPhienAsync("linkA", null, Khach, CancellationToken.None);
            SubmitResponse dat1 = await m.Gate.NopAsync(p1.SessionId, m.TraLoi(p1, dung: true), Khach, CancellationToken.None);
            Assert.True(dat1.Passed);

            GateSessionResponse p2 = await m.Gate.TaoPhienAsync("linkA", null, Khach, CancellationToken.None);
            SubmitResponse dat2 = await m.Gate.NopAsync(p2.SessionId, m.TraLoi(p2, dung: true), Khach, CancellationToken.None);

            // Van mo duoc dich (passed + token), nhung lan hai khong co tien.
            Assert.True(dat2.Passed);
            Assert.NotNull(dat2.RedirectUrl);
            Assert.Equal("tinhTien", m.Kho.HoanTat(0).Row.Outcome);
            MucSuKien lanHai = m.Kho.HoanTat(1);
            Assert.Equal("trungIp", lanHai.Row.Outcome);
            Assert.Null(lanHai.Click);
            Assert.Equal(0, lanHai.Row.RevenueVnd);

            string token = TokenTuRedirect(dat2.RedirectUrl!);
            Assert.Equal("https://example.com/bai-bao-x", await m.Gate.MoLinkAsync("linkA", token));

            // Link khac cua chi B: khong thuoc cua so cua link A → duoc tinh tien (chong trung tinh theo tung link).
            GateSessionResponse pb = await m.Gate.TaoPhienAsync("linkB", null, Khach, CancellationToken.None);
            await m.Gate.NopAsync(pb.SessionId, m.TraLoi(pb, dung: true), Khach, CancellationToken.None);
            MucSuKien cuaB = m.Kho.HoanTat(2);
            Assert.Equal("tinhTien", cuaB.Row.Outcome);
            Assert.Equal(ChiB, cuaB.Click!.SharerId);

            // Het cua so chong trung (gate.ip_dedupe_window) → link A lai tinh tien.
            m.Clock.Tien(m.Setting.ThoiGian(SettingKeys.GateIpDedupeWindow) + TimeSpan.FromSeconds(1));
            GateSessionResponse p3 = await m.Gate.TaoPhienAsync("linkA", null, Khach, CancellationToken.None);
            await m.Gate.NopAsync(p3.SessionId, m.TraLoi(p3, dung: true), Khach, CancellationToken.None);
            Assert.Equal("tinhTien", m.Kho.HoanTat(3).Row.Outcome);
        }

        [Fact]
        public async Task Trang_cong_van_bao_gioi_han_truot_va_thoi_gian_chan_de_giao_dien_canh_bao_truoc()
        {
            Moi m = Moi.Tao(soVang: 4, soThat: 10);
            GatePageResponse trang = m.Gate.Trang("linkA");
            Assert.Equal(3, trang.MaxFailsBeforeBlock);
            Assert.Equal(86400, trang.BlockSeconds);
        }

        /// <summary>"/go/{code}?t={token}" → token (da giai ma).</summary>
        private static string TokenTuRedirect(string redirectUrl)
        {
            return Uri.UnescapeDataString(redirectUrl.Split("?t=")[1]);
        }

        // ------------------------------------------------------------------ dựng môi trường

        /// <summary>GateService + danh muc gia (hai link cua hai chu khac nhau, mot du an) + kho gia.</summary>
        private sealed class Moi
        {
            private Moi(GateService gate, KhoGia kho, DanhMucGia danhMuc, SettingGia setting, DongHoGia clock, LinkCong linkA)
            {
                Gate = gate;
                Kho = kho;
                DanhMuc = danhMuc;
                Setting = setting;
                Clock = clock;
                LinkA = linkA;
            }

            public GateService Gate { get; }

            public KhoGia Kho { get; }

            public DanhMucGia DanhMuc { get; }

            public SettingGia Setting { get; }

            public DongHoGia Clock { get; }

            public LinkCong LinkA { get; }

            public static Moi Tao(int soVang, int soThat)
            {
                DongHoGia clock = new DongHoGia(DateTimeOffset.UtcNow);
                SettingGia setting = new SettingGia();
                setting.Dat(SettingKeys.GateCountdown, 0);
                KhoGia kho = new KhoGia(clock);
                DanhMucGia danhMuc = new DanhMucGia();

                LinkCong linkA = new LinkCong(Guid.NewGuid(), "linkA", ChiA, "https://example.com/bai-bao-x", null, null, null, null);
                LinkCong linkB = new LinkCong(Guid.NewGuid(), "linkB", ChiB, "https://example.com/bai-bao-y", null, null, null, null);
                danhMuc.ThemLink(linkA);
                danhMuc.ThemLink(linkB);
                danhMuc.ThemDuAn(Guid.NewGuid(), NguoiThueP, soVang, soThat);

                GateOptions opt = new GateOptions
                {
                    TokenSigningKey = new string('k', 48),
                    Turnstile = new TurnstileOptions { Enabled = false },
                };
                IOptions<GateOptions> options = Options.Create(opt);
                TurnstileVerifier turnstile = new TurnstileVerifier(new HttpClient(), options, NullLogger<TurnstileVerifier>.Instance);
                GateService gate = new GateService(
                    danhMuc, kho, new MediaGia(), turnstile, new GateTokenService(options), setting, clock, NullLogger<GateService>.Instance);
                return new Moi(gate, kho, danhMuc, setting, clock, linkA);
            }

            /// <summary>Tra loi het cac cau cua phien: cau vang dung / sai theo <paramref name="dung"/>, cau that tra loi tuy y.</summary>
            public SubmitRequest TraLoi(GateSessionResponse phien, bool dung)
            {
                DuAnPhucVu d = DanhMuc.DuAnDuy;
                Dictionary<Guid, JsonElement> tl = new Dictionary<Guid, JsonElement>();
                foreach (GateQuestion q in phien.Questions)
                {
                    bool laVang = d.DapAnVang.ContainsKey(q.SampleId);
                    tl[q.SampleId] = JsonDocument.Parse(laVang && !dung ? TraLoiSai : TraLoiDung).RootElement.Clone();
                }

                return new SubmitRequest { Answers = tl };
            }
        }

        private sealed class DongHoGia : TimeProvider
        {
            private DateTimeOffset _luc;

            public DongHoGia(DateTimeOffset luc)
            {
                _luc = luc;
            }

            public override DateTimeOffset GetUtcNow()
            {
                return _luc;
            }

            public void Tien(TimeSpan t)
            {
                _luc = _luc + t;
            }
        }

        private sealed class SettingGia : ISettings
        {
            private readonly Dictionary<string, double> _ghiDe = new Dictionary<string, double>();

            public void Dat(string key, double giaTri)
            {
                _ghiDe[key] = giaTri;
            }

            public bool DungSai(string key)
            {
                return SettingCatalog.Lay(key).DefaultValue.GetValue<bool>();
            }

            public int SoNguyen(string key)
            {
                return (int)SoThuc(key);
            }

            public long SoLon(string key)
            {
                return (long)SoThuc(key);
            }

            public double SoThuc(string key)
            {
                double v;
                if (_ghiDe.TryGetValue(key, out v))
                {
                    return v;
                }

                return SettingCatalog.Lay(key).DefaultValue.GetValue<double>();
            }

            public TimeSpan ThoiGian(string key)
            {
                return TimeSpan.FromSeconds(SoThuc(key));
            }

            public string Chuoi(string key)
            {
                return SettingCatalog.Lay(key).DefaultValue.GetValue<string>();
            }
        }

        private sealed class MediaGia : IMediaLinks
        {
            public string TaoLink(MauCanXem mau, NguoiXem nguoi)
            {
                return "https://media.test/x";
            }

            public string TaoLink(MauCanXem mau, NguoiXem nguoi, DateTimeOffset songToi)
            {
                return "https://media.test/x";
            }

            public string? TaoLinkXemTruoc(MauCanXem mau)
            {
                return null;
            }
        }

        /// <summary>Danh muc dung san: link theo ma + mot du an co soVang cau vang va soThat cau that.</summary>
        private sealed class DanhMucGia : ICatalogCong
        {
            private readonly Dictionary<string, LinkCong> _link = new Dictionary<string, LinkCong>(StringComparer.Ordinal);
            private readonly Dictionary<Guid, MauCong> _mau = new Dictionary<Guid, MauCong>();
            private readonly Dictionary<Guid, DuAnPhucVu> _duAn = new Dictionary<Guid, DuAnPhucVu>();

            public DuAnPhucVu DuAnDuy
            {
                get { return _duAn.Values.Single(); }
            }

            public void ThemLink(LinkCong l)
            {
                _link[l.Code] = l;
            }

            public void ThemDuAn(Guid projectId, Guid chuDuAn, int soVang, int soThat)
            {
                LabelSchema tapNhan = LabelSchema.Doc(TapNhanJson);
                List<Guid> cauThat = new List<Guid>();
                Dictionary<Guid, LabelPayload> dapAn = new Dictionary<Guid, LabelPayload>();
                for (int i = 0; i < soVang + soThat; i++)
                {
                    Guid id = Guid.NewGuid();
                    _mau[id] = new MauCong(id, projectId, "text", null, RawJson.Tu("{\"text\":\"cau " + i + "\"}"), RawJson.Tu("{}"), null);
                    if (i < soVang)
                    {
                        dapAn[id] = LabelPayload.Tao(tapNhan, TraLoiDung, null);
                    }
                    else
                    {
                        cauThat.Add(id);
                    }
                }

                DuAnCong duAn = new DuAnCong(projectId, chuDuAn, "text", TapNhanJson, 1000, 300, TrangThaiDuAnCong.Running);
                _duAn[projectId] = new DuAnPhucVu(duAn, new NganSachCong(1000000000, 0), tapNhan, cauThat, dapAn);
            }

            public LinkCong? LayLink(string code)
            {
                LinkCong? l;
                return _link.TryGetValue(code, out l) ? l : null;
            }

            public MauCong? LayMau(Guid id)
            {
                MauCong? m;
                return _mau.TryGetValue(id, out m) ? m : null;
            }

            public DuAnPhucVu? LayDuAn(Guid id)
            {
                DuAnPhucVu? d;
                return _duAn.TryGetValue(id, out d) ? d : null;
            }

            public List<DuAnPhucVu> UngVien(int soCauThat, int soCauVang)
            {
                return _duAn.Values.Where(d => d.CauVang.Count >= soCauVang && d.CauThat.Count > 0).ToList();
            }
        }

        /// <summary>Mot lan goi NopBaiAsync + ket cuc ban gia tinh ra.</summary>
        private sealed class LanNop
        {
            public required LenhNopBai Lenh { get; init; }

            public required string KetCuc { get; init; }

            public required string Nhan { get; init; }
        }

        /// <summary>Kho Redis gia: cung hanh vi voi RedisGateStore (va script nop bai) o nhung cho luat vuot dung toi.</summary>
        private sealed class KhoGia : IKhoGate
        {
            private readonly DongHoGia _clock;
            private readonly Dictionary<string, long> _dem = new Dictionary<string, long>();
            private readonly Dictionary<string, DateTimeOffset> _chan = new Dictionary<string, DateTimeOffset>();
            private readonly Dictionary<string, HashSet<Guid>> _cauTruot = new Dictionary<string, HashSet<Guid>>();
            private readonly Dictionary<string, DateTimeOffset> _ipDaTinh = new Dictionary<string, DateTimeOffset>();
            private readonly HashSet<string> _jti = new HashSet<string>();

            public KhoGia(DongHoGia clock)
            {
                _clock = clock;
            }

            public Dictionary<Guid, PhienVuot> Phien { get; } = new Dictionary<Guid, PhienVuot>();

            public List<string> SuKien { get; } = new List<string>();

            public List<LanNop> LenhNop { get; } = new List<LanNop>();

            /// <summary>Su kien cuoi cua lan nop thu i: muc nhap + ket cuc script → relay hoan tat.</summary>
            public MucSuKien HoanTat(int i)
            {
                LanNop n = LenhNop[i];
                MucSuKien? nhap = JsonSerializer.Deserialize<MucSuKien>(n.Lenh.SuKienJson, CrowdJson.Options);
                Assert.NotNull(nhap);
                return SuKienCong.HoanTat(nhap!, n.KetCuc, n.Nhan);
            }

            public Task LuuPhienAsync(PhienVuot p, TimeSpan ttl)
            {
                Phien[p.SessionId] = p;
                return Task.CompletedTask;
            }

            public Task<PhienVuot?> DocPhienAsync(Guid id)
            {
                PhienVuot? p;
                return Task.FromResult(Phien.TryGetValue(id, out p) ? p : null);
            }

            public Task<bool> XoaPhienAsync(Guid id)
            {
                return Task.FromResult(Phien.Remove(id));
            }

            public Task<bool> DungJtiAsync(string jti)
            {
                return Task.FromResult(_jti.Remove(jti));
            }

            public Task<long> TangLanTruotAsync(string ipHash, TimeSpan cuaSo)
            {
                long n;
                _dem.TryGetValue(ipHash, out n);
                n = n + 1;
                _dem[ipHash] = n;
                return Task.FromResult(n);
            }

            public Task XoaLanTruotAsync(string ipHash)
            {
                _dem.Remove(ipHash);
                return Task.CompletedTask;
            }

            public Task ChanIpAsync(string ipHash, TimeSpan thoiGian)
            {
                _chan[ipHash] = _clock.GetUtcNow() + thoiGian;
                return Task.CompletedTask;
            }

            public Task<TimeSpan?> IpBiChanConAsync(string ipHash)
            {
                DateTimeOffset den;
                if (_chan.TryGetValue(ipHash, out den) && den > _clock.GetUtcNow())
                {
                    return Task.FromResult<TimeSpan?>(den - _clock.GetUtcNow());
                }

                return Task.FromResult<TimeSpan?>(null);
            }

            public Task GhiCauTruotAsync(string ipHash, IReadOnlyCollection<Guid> cau, TimeSpan ttl)
            {
                _cauTruot[ipHash] = new HashSet<Guid>(cau);
                return Task.CompletedTask;
            }

            public Task<HashSet<Guid>> DocCauTruotAsync(string ipHash)
            {
                HashSet<Guid>? ds;
                return Task.FromResult(_cauTruot.TryGetValue(ipHash, out ds) ? new HashSet<Guid>(ds) : new HashSet<Guid>());
            }

            public Task<DemPhatCau> DocDaPhatVaDemMauAsync(Guid projectId, IReadOnlyList<Guid> mau)
            {
                return Task.FromResult(new DemPhatCau(0L, new long[mau.Count]));
            }

            public Task<KetQuaNopRedis> NopBaiAsync(LenhNopBai l)
            {
                if (!Phien.Remove(l.SessionId))
                {
                    return Task.FromResult(new KetQuaNopRedis("da_nop", string.Empty, new List<Guid>()));
                }

                string ketCuc;
                if (l.CauThat.Count == 0)
                {
                    ketCuc = "khongCoCauHoi";
                }
                else if (l.CheDo != CheDoNop.TinhTienDuoc)
                {
                    ketCuc = "tuVuot";
                }
                else
                {
                    // SET NX gate:ip:{link}:{ipNgay} PX cuaSo — chi dat duoc khi chua co khoa con han.
                    string khoa = l.LinkId.ToString("N") + ":" + l.IpHashNgay;
                    DateTimeOffset den;
                    bool conHan = _ipDaTinh.TryGetValue(khoa, out den) && den > _clock.GetUtcNow();
                    if (conHan)
                    {
                        ketCuc = "trungIp";
                    }
                    else
                    {
                        _ipDaTinh[khoa] = _clock.GetUtcNow() + l.CuaSoIp;
                        ketCuc = "tinhTien";
                    }
                }

                string ds = string.Join(",", l.CauThat.Select(x => x.ToString("D")));
                LenhNop.Add(new LanNop { Lenh = l, KetCuc = ketCuc, Nhan = ds });
                _jti.Add(l.Jti);
                return Task.FromResult(new KetQuaNopRedis("ok", ketCuc, l.CauThat.ToList()));
            }

            public Task GhiSuKienAsync(string json)
            {
                SuKien.Add(json);
                return Task.CompletedTask;
            }
        }
    }
}
