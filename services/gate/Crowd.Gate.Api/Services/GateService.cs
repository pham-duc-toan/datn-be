using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Messaging;
using Crowd.BuildingBlocks.Observability;
using Crowd.BuildingBlocks.Security;
using Crowd.BuildingBlocks.Settings;
using Crowd.BuildingBlocks.Storage;
using Crowd.Contracts.Gate;
using Crowd.Gate.Api.Dtos;
using Crowd.Gate.Api.Helpers;
using Crowd.Gate.Domain;
using Crowd.Gate.Infrastructure.ClickHouse;
using Crowd.Gate.Infrastructure.Redis;
using Crowd.Labeling;
using Crowd.Settings;
using Microsoft.Extensions.Logging;

namespace Crowd.Gate.Api.Services
{
    /// <summary>Thong tin khach vang lai cua mot request (controller dung tu HttpContext).</summary>
    public sealed class KhachVangLai
    {
        public required string Ip { get; init; }

        public required string IpHash { get; init; }

        public required string IpHashNgay { get; init; }

        public required string ReferrerHost { get; init; }

        /// <summary>Co token dang nhap thi la userId — de bat chu link tu vuot.</summary>
        public Guid? UserId { get; init; }
    }

    /// <summary>
    /// Trang vuot link (dac ta 2.4, docs 3.6). DUONG NONG: chi doc GateCatalog (bo nho) va
    /// Redis; ket qua (nhan, tien, thong ke) ghi vao Redis Stream va relay day di sau —
    /// khong cho broker hay database trong request. Moi thay doi trang thai cua MOT lan nop dat
    /// cau vang (xoa phien, tran nhan, trung IP, ngan sach, su kien, token) nam trong MOT script
    /// Redis nguyen tu (kien truc 3.54).
    ///
    ///   GET  /g/{code}                    thong tin trang
    ///   POST /g/{code}/sessions           Turnstile + mat khau → bo k cau vang + m cau that
    ///   POST /g/sessions/{id}/submit      cham CHI cau vang → dat: token mot lan / truot: bo moi
    ///   GET  /go/{code}?t=token           GETDEL jti → 302 toi link dich
    /// </summary>
    public sealed class GateService
    {
        private readonly ICatalogCong _catalog;
        private readonly IKhoGate _redis;
        private readonly IMediaLinks _media;
        private readonly TurnstileVerifier _turnstile;
        private readonly GateTokenService _token;
        private readonly ISettings _settings;
        private readonly TimeProvider _clock;
        private readonly ILogger<GateService> _logger;

        public GateService(
            ICatalogCong catalog,
            IKhoGate redis,
            IMediaLinks media,
            TurnstileVerifier turnstile,
            GateTokenService token,
            ISettings settings,
            TimeProvider clock,
            ILogger<GateService> logger)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            if (redis == null)
            {
                throw new ArgumentNullException(nameof(redis));
            }

            if (media == null)
            {
                throw new ArgumentNullException(nameof(media));
            }

            if (turnstile == null)
            {
                throw new ArgumentNullException(nameof(turnstile));
            }

            if (token == null)
            {
                throw new ArgumentNullException(nameof(token));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _catalog = catalog;
            _redis = redis;
            _media = media;
            _turnstile = turnstile;
            _token = token;
            _settings = settings;
            _clock = clock;
            _logger = logger;
        }

        // =====================================================================
        // BUOC 0: THONG TIN TRANG
        // =====================================================================

        public GatePageResponse Trang(string code)
        {
            LinkCong l = LayLinkPhucVu(code);
            return new GatePageResponse
            {
                Code = l.Code,
                RequiresPassword = l.PasswordHash != null,
                CountdownSeconds = (int)Math.Ceiling(_settings.ThoiGian(SettingKeys.GateCountdown).TotalSeconds),
                TurnstileEnabled = _turnstile.BatBuoc,
                TurnstileSiteKey = _turnstile.SiteKey,
                MaxFailsBeforeBlock = _settings.SoNguyen(SettingKeys.GateMaxFailsBeforeBlock),
                BlockSeconds = (int)Math.Ceiling(_settings.ThoiGian(SettingKeys.GateBlockDuration).TotalSeconds),
            };
        }

        // =====================================================================
        // BUOC 1-2: PHAT BO CAU HOI
        // =====================================================================

        public async Task<GateSessionResponse> TaoPhienAsync(string code, CreateSessionRequest? body, KhachVangLai khach, CancellationToken ct)
        {
            if (khach == null)
            {
                throw new ArgumentNullException(nameof(khach));
            }

            LinkCong l = LayLinkPhucVu(code);

            // IP dang bi chan: dung ngay, truoc ca mat khau va Turnstile (khong ton tai nguyen).
            await KiemTraChanAsync(khach);

            if (l.PasswordHash != null)
            {
                string? matKhau = body == null ? null : body.Password;
                if (matKhau == null || !MatKhauLink.Kiem(matKhau, l.PasswordHash))
                {
                    throw new GateException(403, "sai_mat_khau", "Mật khẩu link không đúng.");
                }
            }

            // Turnstile TRUOC khi phat bat cu cau nao: bot re tien chet o day, khong ton cau that (VD-L-06).
            if (!await _turnstile.KiemAsync(body == null ? null : body.TurnstileToken, khach.Ip, ct))
            {
                throw new GateException(403, "turnstile_that_bai", "Xác minh chống bot thất bại. Tải lại trang và thử lại.");
            }

            PhienVuot p = TaoPhien(l, khach);
            bool batCong = _settings.DungSai(SettingKeys.GateEnabled);
            if (batCong)
            {
                await ChonCauHoiAsync(p);
            }

            // Cong link dang bat ma khong du an nao phuc vu duoc (het ngan sach, mau du nhan, chi con du an cua chinh
            // chu link...): HET LUOT — khong luu phien, khong bao gio mo link dich (kien truc 3.53). Van ghi luot xem
            // de nguoi chia se thay trong thong ke ly do.
            if (batCong && !p.ProjectId.HasValue)
            {
                await GhiXemAsync(p, l, khach, KetQuaLuot.KhongCoCauHoi);
                throw HetLuot();
            }

            await _redis.LuuPhienAsync(p, _settings.ThoiGian(SettingKeys.GateSessionTtl));
            await GhiXemAsync(p, l, khach, null);
            return await TaoResponseAsync(p);
        }

        /// <summary>Khong du an nao phuc vu duoc: khach khong lay duoc link dich.</summary>
        private static GateException HetLuot()
        {
            return new GateException(409, "het_luot", "Hiện đã hết lượt, vui lòng liên hệ admin.");
        }

        private async Task GhiXemAsync(PhienVuot p, LinkCong l, KhachVangLai khach, KetQuaLuot? kq)
        {
            await GhiAsync(new MucSuKien
            {
                Row = new DongClick
                {
                    ClickId = p.SessionId,
                    At = p.CreatedAt,
                    Kind = "view",
                    Outcome = kq.HasValue ? JsonNamingPolicy.CamelCase.ConvertName(kq.Value.ToString()) : string.Empty,
                    LinkId = l.LinkId,
                    OwnerId = l.OwnerId,
                    CampaignId = l.CampaignId,
                    ProjectId = p.ProjectId,
                    IpHashDay = khach.IpHashNgay,
                    ReferrerHost = khach.ReferrerHost,
                },
            });
        }

        private PhienVuot TaoPhien(LinkCong l, KhachVangLai khach)
        {
            DateTimeOffset bayGio = _clock.GetUtcNow();
            PhienVuot p = new PhienVuot
            {
                SessionId = Guid.CreateVersion7(),
                LinkId = l.LinkId,
                Code = l.Code,
                OwnerId = l.OwnerId,
                CampaignId = l.CampaignId,
                CreatedAt = bayGio,
                AnswerableAt = bayGio + _settings.ThoiGian(SettingKeys.GateCountdown),
                IpHash = khach.IpHash,
                IpHashDay = khach.IpHashNgay,
                ReferrerHost = khach.ReferrerHost,
            };

            return p;
        }

        /// <summary>
        /// Chon du an (ngau nhien trong cac du an con ngan sach) va k cau vang + m cau that.
        /// Mau da nhan du gate.max_labels_per_sample nhan cong link thi khong phat nua (loc MEM — tran
        /// CUNG chot luc nop trong script). "Con ngan sach" = tran − tong da phat, ca hai doc cung MOT
        /// lan MGET voi bo dem nhan (kien truc 3.54).
        /// Bo du an cua CHINH chu link (tai khoan vua nguoi thue vua labeler): khong ai duoc
        /// nhan tien vuot link tu ky quy minh nap — neu khong, tien nap (khong rut duoc) se
        /// thanh tien thu nhap (rut duoc) chi qua mot vong traffic.
        /// Moi phien la MOT BO MOI boc ngau nhien — link chi quyet dinh dich den va nguoi duoc tra tien, khong quyet dinh bai
        /// (kien truc 3.69). Khong phat lai cau cua phien TRUOT gan nhat cua IP nay (doc MOT khoa Redis nho): cau cu chi bi
        /// dung lai khi bo cau hoi qua nho, khong du cau moi — khach khong bao gio bi ket.
        /// </summary>
        private async Task ChonCauHoiAsync(PhienVuot p)
        {
            int soVang = _settings.SoNguyen(SettingKeys.GateGoldPerSession);
            int soThat = _settings.SoNguyen(SettingKeys.GateRealPerSession);
            int tran = _settings.SoNguyen(SettingKeys.GateMaxLabelsPerSample);
            HashSet<Guid> cauCu = await _redis.DocCauTruotAsync(p.IpHash);

            foreach (DuAnPhucVu d in _catalog.UngVien(soThat, soVang))
            {
                if (d.DuAn.OwnerId == p.OwnerId)
                {
                    continue;
                }

                // Lay du ung vien (gap bon, cong them so cau cu co the lot vao) roi loc theo bo dem Redis — mot lan MGET.
                // Boc ngau nhien k phan tu, KHONG xao ca danh sach: du an co hang tram nghin mau thi xao moi request la
                // O(n log n) tren duong nong. Cau cu xuong cuoi danh sach: chi duoc dung khi khong du cau moi.
                List<Guid> ungVien = LuatCongLink.UuTienCauMoi(BocNgauNhien(d.CauThat, (soThat * 4) + cauCu.Count), cauCu);
                DemPhatCau doc = await _redis.DocDaPhatVaDemMauAsync(d.DuAn.ProjectId, ungVien);

                // Bo dem tien chua khoi tao (Redis vua mat du lieu, GateCatalog dang cho) hoac khong du tien mot luot.
                long chiPhi = LuatCongLink.ChiPhiMotLuot(soThat, d.DuAn.UnitPriceVnd, d.DuAn.PlatformFeeVnd);
                if (!doc.DaPhatVnd.HasValue || d.TranVnd - doc.DaPhatVnd.Value < chiPhi)
                {
                    continue;
                }

                long[] dem = doc.DemNhan;
                List<Guid> that = new List<Guid>();
                for (int i = 0; i < ungVien.Count && that.Count < soThat; i++)
                {
                    if (dem[i] < tran)
                    {
                        that.Add(ungVien[i]);
                    }
                }

                if (that.Count == 0)
                {
                    continue;
                }

                p.ProjectId = d.DuAn.ProjectId;
                p.RealIds = that;
                p.GoldIds = LuatCongLink.UuTienCauMoi(BocNgauNhien(d.CauVang, soVang + cauCu.Count), cauCu).Take(soVang).ToList();
                return;
            }
        }

        /// <summary>k phan tu KHAC NHAU boc ngau nhien tu ds (O(k) ky vong khi k nho so voi ds; k ≥ ds thi lay het).</summary>
        public static List<Guid> BocNgauNhien(List<Guid> ds, int k)
        {
            if (k >= ds.Count)
            {
                return ds.OrderBy(x => Random.Shared.Next()).ToList();
            }

            if (k * 2 > ds.Count)
            {
                return ds.OrderBy(x => Random.Shared.Next()).Take(k).ToList();
            }

            HashSet<int> daChon = new HashSet<int>();
            List<Guid> kq = new List<Guid>(k);
            while (kq.Count < k)
            {
                int i = Random.Shared.Next(ds.Count);
                if (daChon.Add(i))
                {
                    kq.Add(ds[i]);
                }
            }

            return kq;
        }

        private async Task<GateSessionResponse> TaoResponseAsync(PhienVuot p)
        {
            List<GateQuestion> cau = new List<GateQuestion>();
            JsonElement? tapNhan = null;

            if (p.ProjectId.HasValue)
            {
                DuAnPhucVu? d = _catalog.LayDuAn(p.ProjectId.Value);
                if (d != null)
                {
                    tapNhan = d.TapNhanJson;
                }

                // Tron vang + that: client khong phan biet duoc cau nao duoc cham.
                foreach (Guid id in p.GoldIds.Concat(p.RealIds).OrderBy(x => Random.Shared.Next()))
                {
                    MauCong? m = _catalog.LayMau(id);
                    if (m == null)
                    {
                        continue;
                    }

                    cau.Add(new GateQuestion
                    {
                        SampleId = m.SampleId,
                        Modality = m.Modality,
                        // Khach vang lai: file goc qua media-svc, token gan ma PHIEN vuot link (FP-03); song bang han phien
                        // (khong co API lay lai link).
                        FileUrl = m.StorageKey == null
                            ? null
                            : _media.TaoLink(
                                new MauCanXem
                                {
                                    SampleId = m.SampleId,
                                    ProjectId = m.ProjectId,
                                    StorageKey = m.StorageKey,
                                    Modality = m.Modality,
                                },
                                NguoiXem.Khach(p.SessionId),
                                p.CreatedAt + _settings.ThoiGian(SettingKeys.GateSessionTtl)),
                        Content = m.Content == null ? null : m.Content.Element(),
                        Question = m.Question,
                        Metadata = m.Metadata.Element(),
                    });
                }
            }

            return new GateSessionResponse
            {
                SessionId = p.SessionId,
                AnswerableAt = p.AnswerableAt,
                ExpiresAt = p.CreatedAt + _settings.ThoiGian(SettingKeys.GateSessionTtl),
                LabelSchema = tapNhan,
                Questions = cau,
            };
        }

        // =====================================================================
        // BUOC 3: CHAM CAU VANG
        // =====================================================================

        public async Task<SubmitResponse> NopAsync(Guid sessionId, SubmitRequest? body, KhachVangLai khach, CancellationToken ct)
        {
            // So lieu crowd_gate_solves_total{result} (giam sat 1a): passed / failed / blocked. Loi khac (phien het han, sai
            // dinh dang...) khong phai ket cuc cua luot vuot nen khong dem.
            try
            {
                SubmitResponse ketQua = await ChamBoCauHoiAsync(sessionId, body, khach, ct);
                GateMetrics.GhiLuotVuot(GateMetrics.PhanLoai(ketQua.Passed, ketQua.Blocked));
                return ketQua;
            }
            catch (GateException ex) when (ex.Code == "ip_bi_chan")
            {
                GateMetrics.GhiLuotVuot(GateMetrics.KetQuaBlocked);
                throw;
            }
        }

        private async Task<SubmitResponse> ChamBoCauHoiAsync(Guid sessionId, SubmitRequest? body, KhachVangLai khach, CancellationToken ct)
        {
            if (khach == null)
            {
                throw new ArgumentNullException(nameof(khach));
            }

            PhienVuot? p = await _redis.DocPhienAsync(sessionId);
            if (p == null)
            {
                throw new GateException(410, "phien_het_han", "Bộ câu hỏi đã hết hạn hoặc đã nộp. Tải lại trang.");
            }

            await KiemTraChanAsync(khach);

            DateTimeOffset bayGio = _clock.GetUtcNow();
            if (bayGio < p.AnswerableAt)
            {
                throw new GateException(
                    409,
                    "chua_het_dem_nguoc",
                    "Còn " + Math.Ceiling((p.AnswerableAt - bayGio).TotalSeconds) + " giây nữa mới nộp được.");
            }

            LinkCong l = LayLinkPhucVu(p.Code);
            DuAnPhucVu? d = p.ProjectId.HasValue ? _catalog.LayDuAn(p.ProjectId.Value) : null;

            // Du an cua phien roi khoi cong giua luc phat cau va luc nop (bi huy / hoan thanh, admin bo cong cu khoi
            // gate.allowed_tools): khong con dap an vang de cham → het luot, khong mo link dich (3.53).
            if (p.ProjectId.HasValue && d == null)
            {
                if (await _redis.XoaPhienAsync(p.SessionId))
                {
                    await GhiNopAsync(p, l, KetQuaLuot.KhongCoCauHoi, 0, bayGio);
                }

                throw HetLuot();
            }

            // Kiem dinh dang TRUOC khi xoa phien: nhan sai dinh dang thi sua va nop lai duoc.
            Dictionary<Guid, LabelPayload> traLoi = d == null ? new Dictionary<Guid, LabelPayload>() : DocTraLoi(p, d, body);

            if (d != null)
            {
                // Chi cham cau vang CON DUNG DUOC (kien truc 3.54): cau vang bi loai sau luc phat cau khong con dap an
                // trong bo nho — cham no la danh truot oan khach (khoa link, tang dem truot, co the chan IP).
                List<Guid> vangConDung = p.GoldIds.Where(id => d.DapAnVang.ContainsKey(id)).ToList();
                if (vangConDung.Count == 0)
                {
                    // Khong con cau vang nao de kiem: khong phat token (chua chung minh lam that), khong phat, cho lam bo moi.
                    if (!await _redis.XoaPhienAsync(p.SessionId))
                    {
                        throw new GateException(409, "da_nop", "Bộ câu hỏi này vừa được nộp.");
                    }

                    throw new GateException(409, "cau_hoi_doi", "Bộ câu hỏi vừa thay đổi. Tải lại trang để nhận bộ câu hỏi mới.");
                }

                // Cach cham = ban DA CHOT trong du an luc dang (nap vao bo nho cung du an, 3.74) — khong doc setting luc cham.
                NguongKhop nguong = d.DuAn.NguongKhop;
                if (!LuatCongLink.DatCauVang(vangConDung, traLoi, d.DapAnVang, d.TapNhan, nguong))
                {
                    // Xoa phien SAU khi cham (cham la tinh toan thuan): hai request nop cung luc thi mot request thang.
                    if (!await _redis.XoaPhienAsync(p.SessionId))
                    {
                        throw new GateException(409, "da_nop", "Bộ câu hỏi này vừa được nộp.");
                    }

                    await GhiNopAsync(p, l, KetQuaLuot.TruotCauVang, 0, bayGio);
                    return await XuLyTruotAsync(p, l, khach, bayGio);
                }
            }

            // Chi tinh cau con trong bo nho: mau bi loai GIUA luc phat cau va luc nop (kien truc 3.50) khong luu nhan,
            // khong tinh tien.
            List<Guid> cauConHieuLuc = d == null ? new List<Guid>() : p.RealIds.Where(id => _catalog.LayMau(id) != null).ToList();
            bool laChu = khach.UserId.HasValue && khach.UserId.Value == l.OwnerId;
            bool cungIp = l.CreatorIpHash != null && string.Equals(l.CreatorIpHash, p.IpHash, StringComparison.Ordinal);

            // Che do tinh tien — cung thu tu LuatCongLink.PhanLoai: khong cau → tu vuot → trung IP → het ngan sach.
            CheDoNop cheDo = CheDoNop.TinhTienDuoc;
            if (d == null)
            {
                cheDo = CheDoNop.KhongCoDuAn;
            }
            else if (laChu || cungIp)
            {
                // Tu vuot khong "giu cho" IP: khong duoc an mat luot cua khach that.
                cheDo = CheDoNop.TuVuot;
            }

            MucSuKien nhap = new MucSuKien
            {
                Row = TaoDongNop(p, l, string.Empty, 0, bayGio),
                Solved = d == null || cauConHieuLuc.Count == 0 ? null : TaoNhan(p, d, traLoi, bayGio),
                DonGiaVnd = d == null ? 0 : d.DuAn.UnitPriceVnd,
                PhiMoiNhanVnd = d == null ? 0 : d.DuAn.PlatformFeeVnd,
                TraceParent = TraceContext.HienTai(),
            };

            string jti = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
            TimeSpan ttl = _settings.ThoiGian(SettingKeys.GateTokenTtl);
            DateTimeOffset hetHan = bayGio + ttl;

            // MOT script nguyen tu: xoa phien, chot tran nhan moi mau, giu luot IP, tru ngan sach (tong da phat), ghi su
            // kien + token. Redis sap o dau thi hoac co du, hoac khong co gi — khong con "IP da danh dau ma khong co su kien".
            KetQuaNopRedis kq = await _redis.NopBaiAsync(new LenhNopBai
            {
                SessionId = p.SessionId,
                CheDo = cheDo,
                LinkId = l.LinkId,
                IpHashNgay = p.IpHashDay,
                ProjectId = d == null ? null : d.DuAn.ProjectId,
                CauThat = cauConHieuLuc,
                TranNhanMoiMau = _settings.SoNguyen(SettingKeys.GateMaxLabelsPerSample),
                CuaSoIp = _settings.ThoiGian(SettingKeys.GateIpDedupeWindow),
                TranNganSachVnd = d == null ? 0 : d.TranVnd,
                ChiPhiMoiNhanVnd = d == null ? 0 : checked(d.DuAn.UnitPriceVnd + d.DuAn.PlatformFeeVnd),
                Jti = jti,
                HanToken = ttl,
                SuKienJson = JsonSerializer.Serialize(nhap, CrowdJson.Options),
            });

            if (kq.TrangThai == "da_nop")
            {
                throw new GateException(409, "da_nop", "Bộ câu hỏi này vừa được nộp.");
            }

            if (kq.TrangThai == "chua_khoi_tao")
            {
                // Bo dem tien cua du an dang duoc khoi tao lai (Redis vua mat du lieu). Phien con nguyen: nop lai sau.
                throw new GateException(503, "cong_tam_ngung", "Cổng link đang tạm bận. Vui lòng nộp lại sau ít phút.")
                    .Voi("retryAfterSeconds", 30);
            }

            // Da tra loi dung cau vang: dem lan truot cua IP lai tu dau — chi chan IP khi truot LIEN TIEP du so lan.
            if (d != null)
            {
                await _redis.XoaLanTruotAsync(khach.IpHash);
            }

            string token = _token.Tao(jti, l.LinkId, hetHan);

            return new SubmitResponse
            {
                Passed = true,
                RedirectUrl = "/go/" + Uri.EscapeDataString(l.Code) + "?t=" + Uri.EscapeDataString(token),
                RedirectExpiresAt = hetHan,
            };
        }

        // =====================================================================
        // TRUOT CAU VANG: dem lan truot theo IP, du so lan thi chan IP — khach van o CUNG link
        // =====================================================================

        /// <summary>IP dang bi chan → khong cho tiep (tao phien lan nop).</summary>
        private async Task KiemTraChanAsync(KhachVangLai khach)
        {
            TimeSpan? con = await _redis.IpBiChanConAsync(khach.IpHash);
            if (con.HasValue && con.Value > TimeSpan.Zero)
            {
                throw new GateException(
                    403,
                    "ip_bi_chan",
                    "Bạn đã trả lời sai quá nhiều lần nên IP của bạn tạm thời bị chặn. Hãy thử lại sau.")
                    .Voi("retryAfterSeconds", (int)Math.Ceiling(con.Value.TotalSeconds))
                    .Voi("blockedUntil", _clock.GetUtcNow() + con.Value);
            }
        }

        /// <summary>
        /// Truot cau vang (kien truc 3.69): link KHONG doi va khong bi khoa — "bai la bai, link la link". Chi tang dem lan
        /// truot cua IP; du gate.max_fails_before_block thi chan IP gate.block_duration. Chua du thi nho cau cua phien vua
        /// truot de phien ke tiep (cung link) khong phat lai dung cau do, va bao con bao nhieu lan thu.
        /// </summary>
        private async Task<SubmitResponse> XuLyTruotAsync(PhienVuot p, LinkCong l, KhachVangLai khach, DateTimeOffset bayGio)
        {
            int gioiHan = _settings.SoNguyen(SettingKeys.GateMaxFailsBeforeBlock);
            TimeSpan khoa = _settings.ThoiGian(SettingKeys.GateBlockDuration);

            long lan = await _redis.TangLanTruotAsync(khach.IpHash, khoa);
            KetQuaTruot kq = LuatCongLink.DanhGiaTruot(lan, gioiHan);

            if (kq.BiChan)
            {
                await _redis.ChanIpAsync(khach.IpHash, khoa);
                _logger.LogWarning("Chan IP {IpHash} {ThoiGian} vi truot cong link {Lan} lan (link {Code})", khach.IpHash, khoa, lan, l.Code);
                return new SubmitResponse
                {
                    Passed = false,
                    FailCount = (int)lan,
                    FailLimit = gioiHan,
                    AttemptsLeft = 0,
                    Blocked = true,
                    BlockedUntil = bayGio + khoa,
                };
            }

            await _redis.GhiCauTruotAsync(khach.IpHash, p.GoldIds.Concat(p.RealIds).ToList(), khoa);
            return new SubmitResponse
            {
                Passed = false,
                FailCount = (int)lan,
                FailLimit = gioiHan,
                AttemptsLeft = kq.ConLanThu,
            };
        }

        private static Dictionary<Guid, LabelPayload> DocTraLoi(PhienVuot p, DuAnPhucVu d, SubmitRequest? body)
        {
            Dictionary<Guid, LabelPayload> kq = new Dictionary<Guid, LabelPayload>();
            Dictionary<Guid, JsonElement> answers = body == null || body.Answers == null ? new Dictionary<Guid, JsonElement>() : body.Answers;

            foreach (Guid id in p.GoldIds.Concat(p.RealIds))
            {
                JsonElement e;
                if (!answers.TryGetValue(id, out e))
                {
                    throw new GateException(400, "thieu_cau_tra_loi", "Chưa trả lời hết các câu hỏi.");
                }

                // Kiem bang dung cua cua Crowd.Labeling nhu labeler chuyen nghiep: nhan sai → 400.
                kq[id] = LabelPayload.Tao(d.TapNhan, e, null);
            }

            return kq;
        }

        private GateSolved TaoNhan(PhienVuot p, DuAnPhucVu d, Dictionary<Guid, LabelPayload> traLoi, DateTimeOffset luc)
        {
            List<GateLabel> nhan = new List<GateLabel>();
            foreach (Guid id in p.RealIds)
            {
                MauCong? m = _catalog.LayMau(id);
                if (m == null)
                {
                    continue;
                }

                nhan.Add(new GateLabel
                {
                    SampleId = id,
                    StorageKey = m.StorageKey,
                    SampleContent = m.Content,
                    SampleMetadata = m.Metadata,
                    LabelPayload = traLoi[id],
                });
            }

            return new GateSolved { SessionId = p.SessionId, LinkId = p.LinkId, ProjectId = d.DuAn.ProjectId, Labels = nhan, SolvedAt = luc };
        }

        /// <summary>Luot nop KHONG qua script (truot cau vang, du an roi cong): muc hoan chinh, khong tien, khong nhan.</summary>
        private async Task GhiNopAsync(PhienVuot p, LinkCong l, KetQuaLuot kq, int soNhan, DateTimeOffset luc)
        {
            await GhiAsync(new MucSuKien
            {
                Row = TaoDongNop(p, l, SuKienCong.TenKetCuc(kq), soNhan, luc),
            });
        }

        /// <summary>Dong thong ke cua mot luot nop. ClickId = khoa idempotency o ledger neu luot duoc tinh tien.</summary>
        private static DongClick TaoDongNop(PhienVuot p, LinkCong l, string ketCuc, int soNhan, DateTimeOffset luc)
        {
            return new DongClick
            {
                ClickId = Guid.CreateVersion7(),
                At = luc,
                Kind = "submit",
                Outcome = ketCuc,
                LinkId = l.LinkId,
                OwnerId = l.OwnerId,
                CampaignId = l.CampaignId,
                ProjectId = p.ProjectId,
                LabelCount = soNhan,
                RevenueVnd = 0,
                IpHashDay = p.IpHashDay,
                ReferrerHost = p.ReferrerHost,
            };
        }

        private async Task GhiAsync(MucSuKien m)
        {
            await _redis.GhiSuKienAsync(JsonSerializer.Serialize(m, CrowdJson.Options));
        }

        // =====================================================================
        // BUOC 4: MO LINK DICH
        // =====================================================================

        /// <summary>Token hop le + chua dung → link dich. Token dung roi / het han / sai link → loi.</summary>
        public async Task<string> MoLinkAsync(string code, string? token)
        {
            LinkCong l = LayLinkPhucVu(code);

            string? jti = await _token.KiemAsync(token, l.LinkId);
            if (jti == null)
            {
                throw new GateException(403, "token_khong_hop_le", "Token không hợp lệ hoặc đã hết hạn. Vượt link lại.");
            }

            if (!await _redis.DungJtiAsync(jti))
            {
                throw new GateException(410, "token_da_dung", "Token đã được dùng. Vượt link lại.");
            }

            return l.DestinationUrl;
        }

        private LinkCong LayLinkPhucVu(string code)
        {
            LinkCong? l = string.IsNullOrEmpty(code) || code.Length > 32 ? null : _catalog.LayLink(code);
            if (l == null || !l.PhucVuDuoc(_clock.GetUtcNow()))
            {
                // Chua quet xong, da vo hieu hoa, het han hay khong ton tai: cung mot cau tra loi.
                throw new GateException(404, "link_khong_ton_tai", "Link không tồn tại, đã hết hạn hoặc đã bị vô hiệu hoá.");
            }

            return l;
        }
    }
}
