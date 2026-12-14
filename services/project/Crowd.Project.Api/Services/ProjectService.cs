using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Messaging;
using Crowd.BuildingBlocks.Persistence.Jobs;
using Crowd.BuildingBlocks.Settings;
using Crowd.BuildingBlocks.Storage;
using Crowd.BuildingBlocks.Tags;
using Crowd.Contracts.Project;
using Crowd.Labeling;
using Crowd.Project.Api.Dtos;
using Crowd.Project.Api.Exceptions;
using Crowd.Project.Api.Helpers;
using Crowd.Project.Api.Settings;
using Crowd.Project.Domain.Attempts;
using Crowd.Project.Domain.Collections;
using Crowd.Project.Domain.Common;
using Crowd.Project.Domain.Datasets;
using Crowd.Project.Domain.Gold;
using Crowd.Project.Domain.Members;
using Crowd.Project.Domain.Projects;
using Crowd.Project.Infrastructure.Persistence;
using Crowd.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Crowd.Project.Api.Services
{
    /// <summary>
    /// Tang DIEU PHOI cho du an: nap aggregate → goi MOT phuong thuc domain →
    /// phat event → luu. Khong chua luat nghiep vu; luat nam trong LabelingProject.
    ///
    /// Moi thao tac la MOT SaveChanges: thay doi du an va event trong outbox
    /// commit cung nhau (VD-D-01).
    /// </summary>
    public sealed class ProjectService
    {
        private readonly ProjectDbContext _db;
        private readonly ProjectAccessService _access;
        private readonly ProjectEventPublisher _events;
        private readonly ProjectSagaOptions _saga;
        private readonly TimeProvider _clock;
        private readonly ILogger<ProjectService> _logger;
        private readonly ISettings _settings;
        private readonly ThuBaiService _thuBai;
        private readonly BaiLamRevoker _revoker;
        private readonly YeuCauXemTruoc _xemTruoc;

        private static readonly string[] LyDoDaCoBaiNop = { "da_co_bai_nop" };

        public ProjectService(
            ProjectDbContext db,
            ProjectAccessService access,
            ProjectEventPublisher events,
            IOptions<ProjectSagaOptions> saga,
            TimeProvider clock,
            ILogger<ProjectService> logger,
            ISettings settings,
            ThuBaiService thuBai,
            BaiLamRevoker revoker,
            YeuCauXemTruoc xemTruoc)
        {
            if (xemTruoc == null)
            {
                throw new ArgumentNullException(nameof(xemTruoc));
            }

            _xemTruoc = xemTruoc;

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (thuBai == null)
            {
                throw new ArgumentNullException(nameof(thuBai));
            }

            if (revoker == null)
            {
                throw new ArgumentNullException(nameof(revoker));
            }

            _settings = settings;
            _thuBai = thuBai;
            _revoker = revoker;

            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (access == null)
            {
                throw new ArgumentNullException(nameof(access));
            }

            if (events == null)
            {
                throw new ArgumentNullException(nameof(events));
            }

            if (saga == null)
            {
                throw new ArgumentNullException(nameof(saga));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _db = db;
            _access = access;
            _events = events;
            _saga = saga.Value;
            _clock = clock;
            _logger = logger;
        }

        // =====================================================================
        // TAO VA CAU HINH
        // =====================================================================

        public async Task<ProjectResponse> TaoAsync(CreateProjectRequest body, Caller caller, CancellationToken ct)
        {
            if (body == null)
            {
                throw new ArgumentNullException(nameof(body));
            }

            DateTimeOffset bayGio = _clock.GetUtcNow();
            Guid ownerId = caller.LayUserId();

            LabelingProject duAn = LabelingProject.Tao(
                ownerId,
                body.Name ?? string.Empty,
                body.Description,
                body.Modality ?? string.Empty,
                body.Visibility ?? ProjectVisibility.Public,
                bayGio, QuyDinhTuSetting.DuAn(_settings));

            // Chu du an cung la mot dong trong project_members — nho vay MOT
            // predicate (ProjectAccessService) tra loi duoc moi cau hoi quyen.
            ProjectMember chu = ProjectMember.TaoChuSoHuu(duAn.Id, ownerId, bayGio);

            _db.Projects.Add(duAn);
            _db.ProjectMembers.Add(chu);

            _events.Phat(caller, new MemberAdded
            {
                ProjectId = duAn.Id,
                UserId = ownerId,
                Role = ProjectMemberRole.Owner,
            });

            await _db.SaveChangesAsync(ct);

            return TaoResponse(duAn, caller);
        }

        /// <summary>
        /// PATCH /projects/{id} — sua cau hinh du an THEO NHOM (info, labelSchema, pricing, channels, eligibility,
        /// protection, tags, retention). Body chi mang nhom muon doi; moi nhom goi DUNG ham domain cua no, nen luat
        /// theo trang thai giu nguyen (vd du an Tam dung: sua pricing → 409).
        ///
        /// Mot nhom loi → KHONG luu gi: domain nem loi truoc SaveChanges, request la tat ca hoac khong gi.
        /// Huong dan Markdown cua du an da bo: labeler co cau hoi (label_schema.question / samples.question) va man
        /// luyen tap cong cu.
        /// </summary>
        public async Task<ProjectResponse> CapNhatAsync(Guid id, PatchProjectRequest body, Caller caller, CancellationToken ct)
        {
            if (body == null)
            {
                throw new ArgumentNullException(nameof(body));
            }

            if (KhongCoNhomNao(body))
            {
                throw new InvalidValueException(
                    "khong_co_gi_de_sua",
                    "Cần ít nhất một nhóm cấu hình để sửa (info, labelSchema, pricing, channels, eligibility, protection, tags, retention).");
            }

            LabelingProject duAn = await _access.LayDeQuanLyAsync(id, caller, ct);
            DateTimeOffset bayGio = _clock.GetUtcNow();
            QuyDinhDuAn quyDinh = QuyDinhTuSetting.DuAn(_settings);

            if (body.Info != null)
            {
                ApThongTin(duAn, body.Info, bayGio, quyDinh);
            }

            if (body.LabelSchema.HasValue)
            {
                await ApTapNhanAsync(duAn, body.LabelSchema.Value, bayGio, ct);
            }

            if (body.Pricing != null)
            {
                ApGia(duAn, body.Pricing, bayGio, quyDinh);
            }

            if (body.Channels != null)
            {
                ApKenh(duAn, body.Channels, bayGio);
            }

            if (body.Eligibility != null)
            {
                ApDieuKien(duAn, body.Eligibility, bayGio, quyDinh);
            }

            if (body.Protection != null)
            {
                ApBaoVe(duAn, body.Protection, bayGio);
            }

            if (body.Tags != null)
            {
                duAn.DatNhan(VeMaThe(body.Tags.Domains, "Lĩnh vực"), VeMaThe(body.Tags.Languages, "Ngôn ngữ"), bayGio);
            }

            if (body.Retention != null)
            {
                // Dong y xoa file goc sau khi dong (muc 3.14) — doi duoc ca khi du an da chay.
                duAn.DatXoaFileSauKhiDong(body.Retention.DeleteFilesAfterClose, bayGio);
            }

            await _db.SaveChangesAsync(ct);
            return TaoResponse(duAn, caller);
        }

        private static bool KhongCoNhomNao(PatchProjectRequest b)
        {
            return b.Info == null
                   && !b.LabelSchema.HasValue
                   && b.Pricing == null
                   && b.Channels == null
                   && b.Eligibility == null
                   && b.Protection == null
                   && b.Tags == null
                   && b.Retention == null;
        }

        private static void ApThongTin(LabelingProject duAn, UpdateProjectInfoRequest b, DateTimeOffset luc, QuyDinhDuAn quyDinh)
        {
            // Truong khong gui = giu nguyen (vd chi doi che do tham gia). Gui chuoi rong thi van kiem nhu cu.
            duAn.CapNhatThongTin(
                b.Name ?? duAn.Name,
                b.Description ?? duAn.Description,
                b.Visibility ?? duAn.Visibility,
                luc, quyDinh);
        }

        /// <summary>
        /// Tap nhan: {"tools":[{..., "question": "..."}], "segmentSeconds"?: ...}. "modality" co the bo — lay theo du an;
        /// neu gui thi phai trung. Kiem hinh dang bang JSON Schema roi ngu nghia (Crowd.Labeling.LabelSchema).
        /// </summary>
        private async Task ApTapNhanAsync(LabelingProject duAn, JsonElement body, DateTimeOffset luc, CancellationToken ct)
        {
            if (body.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidValueException("tap_nhan_sai_dinh_dang", "Tập nhãn phải là một object JSON.");
            }

            System.Text.Json.Nodes.JsonObject o = (System.Text.Json.Nodes.JsonObject)System.Text.Json.Nodes.JsonNode.Parse(body.GetRawText())!;
            if (o["modality"] == null)
            {
                o["modality"] = duAn.Modality;
            }

            LabelSchema schema = LabelSchema.Doc(o.ToJsonString());

            // Doi CONG CU sau khi da co cau hoi vang se lam dap an vang tro vao lop / cong cu khong con ton tai —
            // bat xoa cau hoi vang truoc. Chi sua cau hoi cua cong cu thi dap an van dung.
            Guid id = duAn.Id;
            bool coCauVang = await _db.GoldItems.AnyAsync(g => g.ProjectId == id, ct);
            if (coCauVang && !CungCongCu(duAn.LabelSchema, schema))
            {
                throw new RuleViolationException(
                    "da_co_cau_hoi_vang",
                    "Dự án đã có câu hỏi vàng. Xoá câu hỏi vàng trước khi đổi công cụ gán nhãn (chỉ sửa câu hỏi của công cụ thì không cần).");
            }

            duAn.DatLabelSchema(schema, luc);
        }

        /// <summary>Hai tap nhan giong het nhau neu bo cau hoi cua tung cong cu.</summary>
        private static bool CungCongCu(LabelSchema? cu, LabelSchema moi)
        {
            if (cu == null)
            {
                return false;
            }

            return BoPhanChu(cu) == BoPhanChu(moi);
        }

        private static string BoPhanChu(LabelSchema s)
        {
            System.Text.Json.Nodes.JsonObject o = (System.Text.Json.Nodes.JsonObject)System.Text.Json.Nodes.JsonNode.Parse(s.ToRawJson().Json)!;
            foreach (System.Text.Json.Nodes.JsonNode? t in (System.Text.Json.Nodes.JsonArray)o["tools"]!)
            {
                ((System.Text.Json.Nodes.JsonObject)t!).Remove("question");
            }

            return o.ToJsonString();
        }

        private static void ApGia(LabelingProject duAn, PricingRequest b, DateTimeOffset luc, QuyDinhDuAn quyDinh)
        {
            if (b.Deadline == null)
            {
                throw new InvalidValueException("thieu_deadline", "Phải có hạn chót.");
            }

            duAn.DatCauHinhGia(
                b.RewardVnd,
                b.Slots,
                b.Deadline.Value,
                luc, quyDinh);
        }

        /// <summary>
        /// Kenh phan phoi kem ngan sach cong link. Don gia nhan khach vang lai do ADMIN dat (setting
        /// gate.unit_price_vnd): nguoi thue khong gui duoc, chi dat ngan sach.
        /// </summary>
        private void ApKenh(LabelingProject duAn, ChannelsRequest b, DateTimeOffset luc)
        {
            duAn.DatKenhPhanPhoi(
                b.AllowProfessional, b.AllowLinkGateway, b.AllowCollaborative, _settings.SoLon(SettingKeys.GateUnitPriceVnd), b.GateBudgetVnd, luc);
        }

        private static void ApDieuKien(LabelingProject duAn, EligibilityRequest b, DateTimeOffset luc, QuyDinhDuAn quyDinh)
        {
            duAn.DatDieuKienThamGia(
                b.MinLevel,
                b.MinReputation,
                b.RequireEntranceTest,
                b.EntranceQuestionCount,
                b.EntrancePassPercent,
                luc, quyDinh);
        }

        /// <summary>Canh bao noi dung, NDA, yeu cau xac minh (muc 2.9, FP-01, FP-05) — chi khi Nhap.</summary>
        private static void ApBaoVe(LabelingProject duAn, ProtectionRequest b, DateTimeOffset luc)
        {
            duAn.DatBaoVe(b.SensitiveContent, b.ContentWarning, b.NdaRequired, b.NdaText, b.RequireVerifiedIdentity, luc);
        }

        // =====================================================================
        // DOC
        // =====================================================================

        /// <summary>
        /// Worker: xoa file trong kho cua cac du an da dong qua project.closed_data_retention ma nguoi thue
        /// DA DONG Y. Mau trong database giu nguyen (lich su, nhan, ket qua); chi file goc bi xoa — link xem
        /// mau sau do tra 404. Tra so du an da xoa.
        /// </summary>
        public async Task<int> XoaFileDuAnDaDongAsync(IObjectStorage kho, CancellationToken ct)
        {
            if (kho == null)
            {
                throw new ArgumentNullException(nameof(kho));
            }

            TimeSpan hanGiu = _settings.ThoiGian(SettingKeys.ProjectClosedDataRetention);
            if (hanGiu <= TimeSpan.Zero)
            {
                return 0;
            }

            DateTimeOffset bayGio = _clock.GetUtcNow();
            DateTimeOffset moc = bayGio - hanGiu;
            List<LabelingProject> ds = await _db.Projects
                .Where(p => p.DeleteFilesAfterClose && p.FilesPurgedAt == null && p.ClosedAt != null && p.ClosedAt < moc
                    && (p.Status == ProjectStatus.Completed || p.Status == ProjectStatus.Cancelled))
                .Take(20)
                .ToListAsync(ct);

            int n = 0;
            foreach (LabelingProject p in ds)
            {
                if (!p.DenHanXoaFile(hanGiu, bayGio))
                {
                    continue;
                }

                int soFile = await kho.XoaTheoTienToAsync(p.Id + "/", ct);
                p.DanhDauDaXoaFile(bayGio);
                await _db.SaveChangesAsync(ct);
                _logger.LogInformation("Xoa {SoFile} file cua du an da dong {ProjectId} (nguoi thue dong y)", soFile, p.Id);
                n++;
            }

            return n;
        }

        /// <summary>
        /// Nhan du an la MA THE cua danh muc admin (MaThe) — goi y khop theo ma voi ho so ky nang. Chu tu do cung doi
        /// ve ma ("Y tế" → "y-te") de client cu van gui duoc.
        /// </summary>
        private static List<string>? VeMaThe(IReadOnlyList<string>? ds, string ten)
        {
            if (ds == null)
            {
                return null;
            }

            List<string> kq = new List<string>();
            foreach (string? muc in ds)
            {
                string ma = MaThe.TuChu(muc);
                if (ma.Length == 0)
                {
                    throw new InvalidValueException("nhan_khong_hop_le", ten + ": “" + muc + "” không phải thẻ hợp lệ.");
                }

                kq.Add(ma);
            }

            return kq;
        }

        /// <summary>
        /// tag.merged: doi ma the cu sang ma moi o moi du an dang gan. KHONG SaveChanges — consumer luu mot lan.
        /// </summary>
        // Thay ma the ngay trong CSDL (Q12): da co ma moi thi chi bo ma cu, chua co thi thay tai cho. xmin (khoa lac quan)
        // tu doi theo UPDATE nen nguoi dang sua du an cung luc van bi bao xung dot dung nhu cu.
        // Moi cau UPDATE di vong change tracker (SaveChanges khong thay) nen TU chen cac du an bi doi vao hang doi dong bo tim kiem
        // (search_sync_queue, 3.62) trong CUNG cau lenh: CTE `d` giu id du an vua UPDATE → INSERT ... ON CONFLICT vao hang doi.
        // Ket qua tra ve = so dong hang doi = so du an da doi.
        /// <summary>Cau SQL tho gop the linh vuc (public de test chay tren Postgres that).</summary>
        public const string GopLinhVucSql =
            "WITH d AS (UPDATE projects SET domains = CASE WHEN domains @> ARRAY[{1}]::text[] "
            + "THEN array_remove(domains, {0}) ELSE array_replace(domains, {0}, {1}) END "
            + "WHERE domains @> ARRAY[{0}]::text[] RETURNING id) "
            + HangDoiTimKiem.HauToChenTuCteD;

        /// <summary>Cau SQL tho gop the ngon ngu.</summary>
        public const string GopNgonNguSql =
            "WITH d AS (UPDATE projects SET languages = CASE WHEN languages @> ARRAY[{1}]::text[] "
            + "THEN array_remove(languages, {0}) ELSE array_replace(languages, {0}, {1}) END "
            + "WHERE languages @> ARRAY[{0}]::text[] RETURNING id) "
            + HangDoiTimKiem.HauToChenTuCteD;

        /// <summary>
        /// tag.merged: doi ma the trong nhan du an — MOT cau UPDATE trong CSDL (Q12), khong nap moi du an vao bo nho.
        /// Chay trong transaction cua consumer (IdempotencyGuard). Tra so du an da doi.
        /// </summary>
        public async Task<int> GopTheAsync(string loai, string maCu, string maMoi, CancellationToken ct)
        {
            if (string.Equals(maCu, maMoi, StringComparison.Ordinal))
            {
                return 0;
            }

            if (loai == MaThe.NgonNgu)
            {
                return await _db.Database.ExecuteSqlRawAsync(GopNgonNguSql, new object[] { maCu, maMoi }, ct);
            }

            if (loai == MaThe.LinhVuc)
            {
                return await _db.Database.ExecuteSqlRawAsync(GopLinhVucSql, new object[] { maCu, maMoi }, ct);
            }

            return 0;
        }

        public async Task<ProjectResponse> ChiTietAsync(Guid id, Caller caller, CancellationToken ct)
        {
            LabelingProject duAn = await _access.LayDeXemAsync(id, caller, ct);
            if (!ProjectAccessService.LaChu(duAn, caller))
            {
                return TaoResponse(duAn, caller);
            }

            // Huy luc Tam dung con can "chua co bai nop" (DamBaoChuaCoBaiNopAsync) — chi dem khi luat trang thai da cho huy.
            int daNop = duAn.ChanHuy() == null && duAn.Status == ProjectStatus.Paused
                ? await _db.Attempts.CountAsync(a => a.ProjectId == duAn.Id && a.State == AttemptState.Submitted, ct)
                : 0;
            return TaoResponse(duAn, caller, QuyenCuaChu(duAn, daNop, _clock.GetUtcNow()));
        }

        /// <summary>
        /// Khoi `can` cho giao dien: MOI muc goi dung ham Chan... ma lenh tuong ung dung (cung chuoi hanh dong de cau
        /// thong bao giong het). Test QuyenThaoTacTests doi chieu co ⇔ lenh o moi trang thai.
        /// </summary>
        public static ProjectCanResponse QuyenCuaChu(LabelingProject p, int soBaiDaNop, DateTimeOffset luc)
        {
            if (p == null)
            {
                throw new ArgumentNullException(nameof(p));
            }

            RuleViolationException? huy = p.ChanHuy();
            if (huy == null && soBaiDaNop > 0)
            {
                huy = new RuleViolationException(
                    LyDoDaCoBaiNop[0],
                    "Đã có " + soBaiDaNop + " bài nộp — không huỷ được. Bấm \"Kết thúc sớm\" để chấm và trả thưởng cho người đạt.");
            }

            return new ProjectCanResponse
            {
                EditInfo = ThaoTac(p.ChanSuaCauHinh("sửa thông tin")),
                EditSchema = ThaoTac(p.ChanSuaCauHinh("đổi tập nhãn")),
                EditPricing = ThaoTac(p.ChanSuaCauHinh("đổi cấu hình giá")),
                EditChannels = ThaoTac(p.ChanSuaCauHinh("đổi kênh phân phối")),
                EditEligibility = ThaoTac(p.ChanSuaCauHinh("đổi điều kiện tham gia")),
                EditProtection = ThaoTac(p.ChanSuaCauHinh("đổi cấu hình bảo vệ")),
                Upload = ThaoTac(p.ChanSuaCauHinh("nạp thêm dữ liệu")),
                EditGold = ThaoTac(p.ChanSuaCauHoiVang()),
                Publish = ThaoTac(p.ChanSuaCauHinh("publish")),
                WithdrawSubmission = ThaoTac(p.ChanRutGuiDuyet()),
                EditTags = ThaoTac(p.ChanDoiNhan()),
                EditRetention = ThaoTac(p.ChanDatXoaFile()),
                Pause = ThaoTac(p.ChanTamDung()),
                Resume = ThaoTac(p.ChanTiepTuc(luc)),
                FinishEarly = ThaoTac(p.ChanKetThucSom()),
                Cancel = ThaoTac(huy),
                Delete = ThaoTac(p.ChanXoa()),
                AddMembers = ThaoTac(p.ChanThemThanhVien()),
                BlockMember = ThaoTac(p.ChanChanThanhVien()),
            };
        }

        private static ThaoTacResponse ThaoTac(RuleViolationException? loi)
        {
            return loi == null
                ? new ThaoTacResponse { Allowed = true }
                : new ThaoTacResponse { Allowed = false, Code = loi.Code, Reason = loi.Message };
        }

        /// <summary>
        /// Danh sach du an nguoi goi XEM DUOC — cung predicate voi ChiTietAsync.
        /// chiCuaToi = chi du an minh la thanh vien (trang "Du an cua toi").
        /// </summary>
        public async Task<PagedResponse<ProjectListItem>> DanhSachAsync(
            Caller caller,
            ProjectStatus? status,
            string? modality,
            bool chiCuaToi,
            int page,
            int pageSize,
            CancellationToken ct)
        {
            ChuanHoaTrang(ref page, ref pageSize);

            IQueryable<LabelingProject> q = _access.XemDuoc(caller).AsNoTracking();

            if (chiCuaToi && caller.UserId != null)
            {
                Guid uid = caller.UserId.Value;
                q = q.Where(p => _db.ProjectMembers.Any(m => m.ProjectId == p.Id && m.UserId == uid));
            }

            if (status.HasValue)
            {
                ProjectStatus s = status.Value;
                q = q.Where(p => p.Status == s);
            }

            if (!string.IsNullOrEmpty(modality))
            {
                string m = modality;
                q = q.Where(p => p.Modality == m);
            }

            int tong = await q.CountAsync(ct);

            List<LabelingProject> trang = await q
                .OrderByDescending(p => p.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(ct);

            List<ProjectListItem> items = new List<ProjectListItem>();
            foreach (LabelingProject p in trang)
            {
                items.Add(TaoListItem(p, caller, QuyDinhTuSetting.ThongSoChamCua(p, _settings)));
            }

            return new PagedResponse<ProjectListItem>
            {
                Items = items,
                Page = page,
                PageSize = pageSize,
                Total = tong,
            };
        }

        public async Task<ReadinessResponse> KiemTraSanSangAsync(Guid id, Caller caller, CancellationToken ct)
        {
            LabelingProject duAn = await _access.LayDeQuanLyAsync(id, caller, ct);

            int soMau = await DemMauAsync(id, ct);
            int soCauThat = await DemCauThatAsync(id, ct);
            int soVangTest = await DemVangAsync(id, Crowd.Project.Domain.Gold.GoldPurpose.EntranceTest, ct);
            int soVangKiemTra = await DemVangAsync(id, Crowd.Project.Domain.Gold.GoldPurpose.QualityCheck, ct);
            bool dangXuLy = await CoDuLieuDangXuLyAsync(id, ct);

            int phi = _settings.SoNguyen(SettingKeys.FeePlatformPercent);
            QuyDinhDuAn quyDinh = QuyDinhTuSetting.DuAn(_settings);
            IReadOnlyList<string> thieu = duAn.NhungGiConThieu(
                soCauThat, soVangTest, dangXuLy, quyDinh, CongCuChoCongLink(), _clock.GetUtcNow());

            return new ReadinessResponse
            {
                Ready = thieu.Count == 0,
                Missing = thieu,
                ToolsMissingQuestion = duAn.LabelSchema == null ? new List<string>() : duAn.LabelSchema.CongCuThieuCauHoi(),
                Warnings = LabelingProject.CanhBao(duAn.LabelSchema),
                SampleCount = soMau,
                QuestionCount = soCauThat,
                QualityGoldCount = soVangKiemTra,
                EntranceGoldCount = soVangTest,
                PlatformFeePercent = phi,
                GateUnitPriceVnd = _settings.SoLon(SettingKeys.GateUnitPriceVnd),
                GateQuestionsPerSession = _settings.SoNguyen(SettingKeys.GateGoldPerSession) + _settings.SoNguyen(SettingKeys.GateRealPerSession),
                PlatformFeePerPassVnd = LabelingProject.TinhPhiVnd(duAn.RewardVnd, phi),
                EstimatedCostVnd = duAn.ChiPhiUocTinhVnd(phi),
                Limits = new ProjectLimits
                {
                    MinSlots = quyDinh.SoSuatToiThieu,
                    MaxSlots = quyDinh.SoSuatToiDa,
                    MaxDurationDays = quyDinh.HanChotToiDaNgay,
                    MaxQuestions = quyDinh.SoCauToiDa,
                    MinRewardVnd = quyDinh.ThuongToiThieu,
                },
            };
        }

        // =====================================================================
        // VONG DOI — SAGA PUBLISH (docs 3.4)
        // =====================================================================

        /// <summary>
        /// Nhap → Cho ky quy, phat project.publish_requested cho ledger.
        /// Dev chua co ledger (Saga:BoQuaKyQuy) thi di tiep luon sang Cho duyet.
        /// </summary>
        public async Task<ProjectResponse> YeuCauPublishAsync(Guid id, Caller caller, CancellationToken ct)
        {
            LabelingProject duAn = await _access.LayDeQuanLyAsync(id, caller, ct);
            DateTimeOffset bayGio = _clock.GetUtcNow();

            // Xac minh danh tinh (CCCD, kien truc 3.50) + xac thuc email (FC-01): doc claim cua access token (identity
            // cap) — khong giu ban sao. Chi kiem khi CHU DU AN tu publish; admin publish ho thi bo qua.
            // Vua duoc duyet / vua xac thuc ma token cu chua co claim: client lam moi token roi goi lai.
            bool chuTuPublish = caller.UserId != null && caller.UserId.Value == duAn.OwnerId;
            if (chuTuPublish && !caller.DaXacMinhDanhTinh)
            {
                throw new RuleViolationException(
                    "chua_xac_minh_danh_tinh",
                    "Bạn chưa xác minh danh tính. Gửi ảnh CCCD ở mục Xác minh danh tính và chờ admin duyệt trước khi publish. Vừa được duyệt thì làm mới token (đăng nhập lại).");
            }

            if (chuTuPublish && !caller.DaXacThucEmail)
            {
                throw new RuleViolationException(
                    "chua_xac_thuc_email",
                    "Chưa xác thực email — bấm link trong email trước khi publish dự án. Vừa xác thực xong thì làm mới token (đăng nhập lại).");
            }

            int soCauThat = await DemCauThatAsync(id, ct);
            int soVangTest = await DemVangAsync(id, Crowd.Project.Domain.Gold.GoldPurpose.EntranceTest, ct);

            bool dangXuLy = await CoDuLieuDangXuLyAsync(id, ct);

            IReadOnlyList<string> congCuSai = duAn.CongCuKhongHopCongLink(CongCuChoCongLink());
            if (congCuSai.Count > 0)
            {
                throw new RuleViolationException(
                    "cong_cu_khong_hop_cong_link",
                    "Cổng link chỉ cho công cụ làm nhanh (" + string.Join(", ", CongCuChoCongLink()) + "). Tắt cổng link hoặc bỏ công cụ: "
                    + string.Join(", ", congCuSai) + ".");
            }

            // Chot don gia cong link theo setting hien hanh (admin co the da doi tu luc nguoi thue bat kenh).
            duAn.GhimGiaCongLink(_settings.SoLon(SettingKeys.GateUnitPriceVnd), bayGio);

            duAn.YeuCauPublish(
                soCauThat, soVangTest, _settings.SoNguyen(SettingKeys.FeePlatformPercent), dangXuLy, QuyDinhTuSetting.DuAn(_settings),
                CongCuChoCongLink(), bayGio);

            if (_saga.BoQuaKyQuy)
            {
                _logger.LogWarning(
                    "Saga:BoQuaKyQuy = true — du an {ProjectId} coi nhu da ky quy, KHONG hoi ledger. Chi dung o dev.",
                    duAn.Id);

                duAn.XacNhanDaKyQuy(bayGio);
                await TuDuyetNeuBatAsync(duAn, caller, ct);
            }
            else
            {
                _events.Phat(caller, new ProjectPublishRequested
                {
                    ProjectId = duAn.Id,
                    SubmissionRound = duAn.SubmissionRound,
                    OwnerId = duAn.OwnerId,
                    EscrowAmountVnd = duAn.ChiPhiUocTinhVnd(duAn.PlatformFeePercent),
                    ProjectName = duAn.Name,
                });
            }

            await _db.SaveChangesAsync(ct);
            return TaoResponse(duAn, caller);
        }

        /// <summary>Danh sach cho admin duyet, moi nhat truoc (mac dinh moi danh sach).</summary>
        public async Task<IReadOnlyList<ProjectResponse>> DanhSachChoDuyetAsync(Caller caller, CancellationToken ct)
        {
            List<LabelingProject> ds = await _db.Projects
                .AsNoTracking()
                .Where(p => p.Status == ProjectStatus.PendingApproval)
                .OrderByDescending(p => p.SubmittedForApprovalAt)
                .Take(200)
                .ToListAsync(ct);

            List<ProjectResponse> ketQua = new List<ProjectResponse>();
            foreach (LabelingProject p in ds)
            {
                ketQua.Add(TaoResponse(p, caller));
            }

            return ketQua;
        }

        /// <summary>Admin duyet: Cho duyet → Dang chay, phat project.published.</summary>
        /// <summary>
        /// Setting project.auto_approve bat: du an vua ky quy xong (PendingApproval) duoc
        /// duyet ngay, nguoi duyet la HE THONG. Goi tu consumer escrow.reserved (va duong
        /// dev BoQuaKyQuy). KHONG SaveChanges — noi goi lo.
        /// </summary>
        public async Task<bool> TuDuyetNeuBatAsync(LabelingProject duAn, Caller caller, CancellationToken ct)
        {
            if (duAn == null)
            {
                throw new ArgumentNullException(nameof(duAn));
            }

            if (!_settings.DungSai(SettingKeys.ProjectAutoApprove) || duAn.Status != ProjectStatus.PendingApproval)
            {
                return false;
            }

            duAn.Duyet(_clock.GetUtcNow());
            MoDotThuBai(duAn);
            int soMau = await DemMauAsync(duAn.Id, ct);
            _events.Phat(caller, TaoProjectPublished(duAn, soMau));
            await _xemTruoc.PhatAsync(duAn, caller, ct);
            _logger.LogInformation("Du an {ProjectId} tu duyet (project.auto_approve)", duAn.Id);
            return true;
        }

        public async Task<ProjectResponse> DuyetAsync(Guid id, Caller caller, CancellationToken ct)
        {
            LabelingProject duAn = await LayTheoIdAsync(id, ct);

            duAn.Duyet(_clock.GetUtcNow());
            MoDotThuBai(duAn);

            int soMau = await DemMauAsync(id, ct);
            _events.Phat(caller, TaoProjectPublished(duAn, soMau));
            await _xemTruoc.PhatAsync(duAn, caller, ct);

            await _db.SaveChangesAsync(ct);
            return TaoResponse(duAn, caller);
        }

        /// <summary>
        /// Du an vua duoc duyet (Dang chay): mo DOT THU BAI. Khong gioi han nguoi lam (kien truc 3.38) — thu bai dong
        /// khi het han chot hoac chu du an ket thuc som.
        /// </summary>
        private void MoDotThuBai(LabelingProject duAn)
        {
            _db.CollectionRounds.Add(CollectionRound.Mo(duAn.Id, _clock.GetUtcNow()));
        }

        /// <summary>
        /// Admin tu choi (C15): du an VE NHAP kem ly do (nguoi thue sua roi gui duyet lai), ledger hoan ky quy cua lan gui nay
        /// qua project.returned_to_draft. Khong phat project.cancelled (cac noi khac hieu la dong han).
        /// </summary>
        public async Task<ProjectResponse> TuChoiDuyetAsync(Guid id, string? lyDo, Caller caller, CancellationToken ct)
        {
            LabelingProject duAn = await LayTheoIdAsync(id, ct);
            int lan = duAn.SubmissionRound;
            duAn.TuChoiDuyet(lyDo ?? string.Empty, _clock.GetUtcNow());

            PhatVeNhap(duAn, lan, ProjectReturnedToDraft.ByAdminRejected, caller);

            await _db.SaveChangesAsync(ct);
            return TaoResponse(duAn, caller);
        }

        /// <summary>
        /// Nguoi thue bam "Huy gui duyet" (C16): Cho ky quy / Cho duyet → Nhap, ledger hoan ky quy (neu da giu). Khong thong
        /// bao (chinh ho vua bam — giao dien hien thong bao nhanh). Tach khoi "Huy du an" (dong han) de nut va luat khong lan.
        /// Dang Cho duyet ma admin vua duyet thi mot trong hai thua (xmin) → 409, tai lai trang.
        /// </summary>
        public async Task<ProjectResponse> RutGuiDuyetAsync(Guid id, Caller caller, CancellationToken ct)
        {
            LabelingProject duAn = await _access.LayDeQuanLyAsync(id, caller, ct);
            int lan = duAn.SubmissionRound;
            duAn.RutGuiDuyet(_clock.GetUtcNow());

            PhatVeNhap(duAn, lan, ProjectReturnedToDraft.ByOwnerWithdrew, caller);

            await _db.SaveChangesAsync(ct);
            return TaoResponse(duAn, caller, QuyenCuaChu(duAn, 0, _clock.GetUtcNow()));
        }

        // ---- Tam dung / tiep tuc / ket thuc som / huy: cham ca du an LAN dot thu bai ----
        //
        // THU TU KHOA: dot thu bai (project_collections) TRUOC, roi moi doi du an — cung thu tu voi bat dau / nop
        // bai (khoa dot → bai → mau). Nguoc thu tu thi nop bai cuoi (giu dot, cho projects khi dong thu bai) va
        // tam dung (giu projects, cho dot) co the cho nhau vong tron.

        public async Task<ProjectResponse> TamDungAsync(Guid id, Caller caller, CancellationToken ct)
        {
            LabelingProject duAn = await _access.LayDeQuanLyAsync(id, caller, ct);
            DateTimeOffset bayGio = _clock.GetUtcNow();

            var tx = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                CollectionRound? dot = await LamBaiQueries.KhoaDotAsync(_db, id, ct);
                duAn.TamDung(bayGio);
                if (dot != null)
                {
                    // Bai dang lam KHONG bi huy: luu nhap van duoc, chi chua nop / bat dau moi duoc. Chay tiep thi
                    // thoi gian tam dung duoc cong bu cho moi bai dang lam.
                    dot.GhiTamDung(bayGio);
                }

                // gate-svc nghe de ngung phuc vu trang vuot link cua du an.
                _events.Phat(caller, new ProjectPaused { ProjectId = duAn.Id });

                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return TaoResponse(duAn, caller);
            }
            finally
            {
                await tx.DisposeAsync();
            }
        }

        public async Task<ProjectResponse> TiepTucAsync(Guid id, Caller caller, CancellationToken ct)
        {
            LabelingProject duAn = await _access.LayDeQuanLyAsync(id, caller, ct);
            DateTimeOffset bayGio = _clock.GetUtcNow();

            var tx = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                CollectionRound? dot = await LamBaiQueries.KhoaDotAsync(_db, id, ct);
                duAn.TiepTuc(bayGio);
                if (dot != null)
                {
                    // Cong bu thoi gian tam dung cho bai dang lam (khong qua han chot).
                    TimeSpan daDung = dot.TiepTuc(bayGio);
                    if (daDung > TimeSpan.Zero && duAn.Deadline.HasValue)
                    {
                        List<Attempt> dangLam = await LamBaiQueries.KhoaBaiDangLamAsync(_db, id, null, ct);
                        foreach (Attempt a in dangLam)
                        {
                            a.CongBuThoiGian(daDung, duAn.Deadline.Value);
                        }
                    }
                }

                _events.Phat(caller, new ProjectResumed { ProjectId = duAn.Id });

                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return TaoResponse(duAn, caller);
            }
            finally
            {
                await tx.DisposeAsync();
            }
        }

        /// <summary>
        /// "Ket thuc som": dong thu bai NGAY trong cung transaction — du an sang Dang cham, bai dang lam do bi het
        /// han, quality-svc cham voi so bai da nop (project.collection_finished). Truoc khi gop phai phat
        /// project.finish_requested cho task-svc roi cho task-svc phat nguoc lai.
        /// </summary>
        public async Task<ProjectResponse> KetThucSomAsync(Guid id, Caller caller, CancellationToken ct)
        {
            LabelingProject duAn = await _access.LayDeQuanLyAsync(id, caller, ct);
            DateTimeOffset bayGio = _clock.GetUtcNow();

            var tx = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                CollectionRound? dot = await LamBaiQueries.KhoaDotAsync(_db, id, ct);
                duAn.YeuCauKetThucSom(bayGio);
                if (dot == null)
                {
                    throw new RuleViolationException("du_an_chua_san_sang", "Dự án chưa có đợt thu bài.");
                }

                await _thuBai.DongThuBaiAsync(dot, "ket_thuc_som", bayGio, caller, ct);

                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return TaoResponse(duAn, caller);
            }
            finally
            {
                await tx.DisposeAsync();
            }
        }

        /// <summary>
        /// "Xoa du an" cua nguoi thue — hai cach tuy du an, nguoi thue thay nhu nhau (204, du an bien mat):
        ///   - du an nhap (hoac da huy chua tung publish): xoa HAN dong du an (khoa ngoai CASCADE don mau, cau vang, thanh
        ///     vien, loi moi...) roi don file trong kho theo tien to "{projectId}/". Khong co ky quy / bai lam nao de mat;
        ///   - du an da ket thuc (Hoan thanh / Da huy sau khi publish): chi AN voi chu du an (kien truc 3.36), du lieu giu nguyen.
        /// Du an chua ket thuc → 409 khong_the_xoa_du_an.
        /// </summary>
        public async Task XoaAsync(Guid id, IObjectStorage kho, Caller caller, CancellationToken ct)
        {
            if (kho == null)
            {
                throw new ArgumentNullException(nameof(kho));
            }

            LabelingProject duAn = await _access.LayDeQuanLyAsync(id, caller, ct);
            if (!duAn.XoaHanDuoc())
            {
                duAn.AnVoiChu(_clock.GetUtcNow());
                await _db.SaveChangesAsync(ct);
                _logger.LogInformation("Chu du an da xoa (an) du an da ket thuc {ProjectId}", id);
                return;
            }

            _db.Projects.Remove(duAn);
            await _db.SaveChangesAsync(ct);

            try
            {
                int soFile = await kho.XoaTheoTienToAsync(id + "/", ct);
                _logger.LogInformation("Da xoa du an nhap {ProjectId} cung {SoFile} file", id, soFile);
            }
            catch (Exception ex)
            {
                // Dong du an da mat; file mo coi chi ton cho, khong chan nguoi dung.
                _logger.LogWarning(ex, "Khong don het file cua du an da xoa {ProjectId}", id);
            }
        }

        public async Task<ProjectResponse> HuyAsync(Guid id, string? lyDo, Caller caller, CancellationToken ct)
        {
            LabelingProject duAn = await _access.LayDeQuanLyAsync(id, caller, ct);
            DateTimeOffset bayGio = _clock.GetUtcNow();

            var tx = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                // Khoa dot: khong ai nop chen vao giua luc dem bai nop va luc huy.
                CollectionRound? dot = await LamBaiQueries.KhoaDotAsync(_db, id, ct);
                if (dot != null)
                {
                    await DamBaoChuaCoBaiNopAsync(duAn, ct);
                }

                duAn.Huy(lyDo, bayGio);

                // Bai dang lam do bi huy theo du an (truoc day task-svc lam khi nhan project.cancelled).
                await _revoker.ThuHoiAsync(id, null, bayGio, ct);

                PhatDaHuy(duAn, caller);

                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return TaoResponse(duAn, caller);
            }
            finally
            {
                await tx.DisposeAsync();
            }
        }

        /// <summary>
        /// Huy mot du an DA CHAY — ngay sau do ledger tra TOAN BO ky quy ve nguoi thue — chi khi CHUA CO BAI
        /// NAO NOP. Con bai nop thi phai "Ket thuc som" de cham va tra thuong — khong ai lam khong cong. Dem truc
        /// tiep trong cung database (truoc day hoi task-svc qua HTTP va phai cho task-svc nhan project.paused).
        /// </summary>
        private async Task DamBaoChuaCoBaiNopAsync(LabelingProject duAn, CancellationToken ct)
        {
            DateTimeOffset bayGio = _clock.GetUtcNow();
            int daNop = await _db.Attempts.CountAsync(a => a.ProjectId == duAn.Id && a.State == AttemptState.Submitted, ct);
            if (daNop > 0)
            {
                int dangLam = await _db.Attempts.CountAsync(
                    a => a.ProjectId == duAn.Id && a.State == AttemptState.InProgress && a.ExpiresAt > bayGio, ct);
                throw new ChuaTheDongDuAnException(
                    "Đã có " + daNop + " bài nộp — không huỷ được. Bấm \"Kết thúc sớm\" để chấm và trả thưởng cho người đạt.",
                    new
                    {
                        reasons = LyDoDaCoBaiNop,
                        inProgressCount = dangLam,
                        submittedCount = daNop,
                    });
            }
        }

        /// <summary>
        /// Worker goi dinh ky: dua moi du an cho duyet qua han VE NHAP (compensation cua saga, C15/C16: khong dong du an,
        /// ledger hoan ky quy, nguoi thue sua roi gui lai). Ten ham giu nguyen. Moi du an mot SaveChanges rieng — mot du an loi khong keo cac
        /// du an khac.
        /// </summary>
        public async Task<int> HuyCacDuAnQuaHanAsync(CancellationToken ct)
        {
            DateTimeOffset bayGio = _clock.GetUtcNow();
            DateTimeOffset moc = bayGio - _settings.ThoiGian(SettingKeys.ProjectApprovalTimeout);

            List<Guid> ids = await _db.Projects
                .Where(p => p.Status == ProjectStatus.PendingApproval && p.SubmittedForApprovalAt <= moc)
                .Select(p => p.Id)
                .Take(100)
                .ToListAsync(ct);

            int soDaHuy = 0;
            TimeSpan hanChoDuyet = _settings.ThoiGian(SettingKeys.ProjectApprovalTimeout);

            foreach (Guid id in ids)
            {
                _db.ChangeTracker.Clear();

                LabelingProject? duAn = await _db.Projects.FirstOrDefaultAsync(p => p.Id == id, ct);
                if (duAn == null || !duAn.DaQuaHanChoDuyet(hanChoDuyet, bayGio))
                {
                    continue;
                }

                int lan = duAn.SubmissionRound;
                duAn.HuyDoQuaHanChoDuyet(hanChoDuyet, bayGio);
                PhatVeNhap(duAn, lan, ProjectReturnedToDraft.ByApprovalExpired, Caller.HeThong(Guid.CreateVersion7(), null));

                try
                {
                    await _db.SaveChangesAsync(ct);
                    soDaHuy = soDaHuy + 1;
                }
                catch (DbUpdateConcurrencyException)
                {
                    // Admin vua duyet dung luc nay — admin thang, bo qua.
                    _logger.LogInformation("Du an {ProjectId} vua doi trang thai, bo qua huy qua han", id);
                }
            }

            return soDaHuy;
        }

        /// <summary>Loai cong cu khach vang lai lam duoc o cong link (setting gate.allowed_tools).</summary>
        private HashSet<string> CongCuChoCongLink()
        {
            return _settings.Chuoi(SettingKeys.GateAllowedTools)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToHashSet(StringComparer.Ordinal);
        }

        // =====================================================================
        // Ham dung chung (cung duoc consumer dung)
        // =====================================================================

        public static ProjectPublished TaoProjectPublished(LabelingProject duAn, int soMau)
        {
            if (duAn == null)
            {
                throw new ArgumentNullException(nameof(duAn));
            }

            if (duAn.LabelSchema == null || duAn.Deadline == null)
            {
                throw new InvalidOperationException("Du an dang chay phai co tap nhan va deadline.");
            }

            return new ProjectPublished
            {
                ProjectId = duAn.Id,
                OwnerId = duAn.OwnerId,
                Modality = duAn.Modality,
                LabelSchema = duAn.LabelSchema.ToRawJson(),
                RewardVnd = duAn.RewardVnd,
                PlatformFeeVnd = LabelingProject.TinhPhiVnd(duAn.RewardVnd, duAn.PlatformFeePercent),
                Slots = duAn.Slots,
                PassThresholdPercent = duAn.PassThresholdPercent,
                FillSlotsMinPercent = duAn.FillSlotsMinPercent,
                QuestionCount = duAn.QuestionCount,
                Deadline = duAn.Deadline.Value,
                AllowProfessional = duAn.AllowProfessional,
                AllowLinkGateway = duAn.AllowLinkGateway,
                AllowCollaborative = duAn.AllowCollaborative,
                GateUnitPriceVnd = duAn.AllowLinkGateway ? duAn.GateUnitPriceVnd : null,
                GatePlatformFeeVnd = duAn.AllowLinkGateway ? LabelingProject.TinhPhiVnd(duAn.GateUnitPriceVnd, duAn.PlatformFeePercent) : null,
                GateBudgetVnd = duAn.AllowLinkGateway ? duAn.GateBudgetVnd : null,
                IsPrivate = duAn.Visibility == ProjectVisibility.Private,
                MinLevel = duAn.MinLevel,
                MinReputation = duAn.MinReputation,
                RequireEntranceTest = duAn.RequireEntranceTest,
                SampleCount = soMau,
                SensitiveContent = duAn.SensitiveContent,
            };
        }

        /// <summary>project.returned_to_draft cua lan gui <paramref name="lan"/> (lan dang bi rut ve — truoc khi publish lai tang).</summary>
        private void PhatVeNhap(LabelingProject duAn, int lan, string boi, Caller caller)
        {
            _events.Phat(caller, new ProjectReturnedToDraft
            {
                ProjectId = duAn.Id,
                OwnerId = duAn.OwnerId,
                SubmissionRound = lan,
                By = boi,
                Reason = duAn.StatusReason,
            });
        }

        private void PhatDaHuy(LabelingProject duAn, Caller caller)
        {
            _events.Phat(caller, new ProjectCancelled
            {
                ProjectId = duAn.Id,
                OwnerId = duAn.OwnerId,
                WasEscrowed = duAn.WasEscrowed,
                Reason = duAn.StatusReason,
            });
        }

        /// <summary>Cac loai cong cu cua tap nhan (khong lap) — "dang gan nhan" hien o cho du an.</summary>
        public static IReadOnlyList<string> LoaiCongCu(LabelingProject p)
        {
            List<string> ds = new List<string>();
            if (p == null || p.LabelSchema == null)
            {
                return ds;
            }

            foreach (ToolDefinition t in p.LabelSchema.Tools)
            {
                if (!ds.Contains(t.Kind))
                {
                    ds.Add(t.Kind);
                }
            }

            return ds;
        }

        private async Task<LabelingProject> LayTheoIdAsync(Guid id, CancellationToken ct)
        {
            LabelingProject? duAn = await _db.Projects.FirstOrDefaultAsync(p => p.Id == id, ct);
            if (duAn == null)
            {
                throw new NotFoundException("Không tìm thấy dự án.");
            }

            return duAn;
        }

        /// <summary>Con file / ZIP anh dang xep hang / dang xu ly — chua biet het so mau.</summary>
        private async Task<bool> CoDuLieuDangXuLyAsync(Guid projectId, CancellationToken ct)
        {
            bool mau = await _db.Samples.IgnoreQueryFilters().AnyAsync(
                s => s.ProjectId == projectId && (s.IngestState == TrangThaiNap.ChoXuLy || s.IngestState == TrangThaiNap.DangXuLy),
                ct);
            if (mau)
            {
                return true;
            }

            return await _db.Jobs.AnyAsync(
                z => z.ProjectId == projectId && z.Kind == ViecZip.Loai
                     && (z.State == TrangThaiViec.ChoXuLy || z.State == TrangThaiViec.DangXuLy),
                ct);
        }

        private Task<int> DemMauAsync(Guid projectId, CancellationToken ct)
        {
            return _db.Samples.CountAsync(s => s.ProjectId == projectId, ct);
        }

        private Task<int> DemVangAsync(Guid projectId, Crowd.Project.Domain.Gold.GoldPurpose mucDich, CancellationToken ct)
        {
            return _db.GoldItems.CountAsync(g => g.ProjectId == projectId && g.Purpose == mucDich, ct);
        }

        /// <summary>So cau THAT: mau khong phai cau vang (ca vang bai test lan vang kiem tra) — moi labeler lam het.</summary>
        public Task<int> DemCauThatAsync(Guid projectId, CancellationToken ct)
        {
            return _db.Samples.CountAsync(
                s => s.ProjectId == projectId && !_db.GoldItems.Any(g => g.ProjectId == projectId && g.SampleId == s.Id),
                ct);
        }

        /// <summary>
        /// Mot dong cua danh sach du an (GET /projects va cho du an GET /projects/market).
        /// thongSoCham: cach cham dang co hieu luc cua du an nay (QuyDinhTuSetting.ThongSoChamCua) — du an Nhap hien muc
        /// setting luc nay, du an da dang hien muc da chot (kien truc 3.70).
        /// </summary>
        public static ProjectListItem TaoListItem(LabelingProject p, Caller caller, ThongSoCham thongSoCham)
        {
            if (p == null)
            {
                throw new ArgumentNullException(nameof(p));
            }

            if (caller == null)
            {
                throw new ArgumentNullException(nameof(caller));
            }

            if (thongSoCham == null)
            {
                throw new ArgumentNullException(nameof(thongSoCham));
            }

            return new ProjectListItem
            {
                Id = p.Id,
                Name = p.Name,
                Modality = p.Modality,
                Status = p.Status,
                Visibility = p.Visibility,
                RewardVnd = p.RewardVnd,
                Slots = p.Slots,
                PassThresholdPercent = thongSoCham.NguongDatPhanTram,
                QuestionCount = p.QuestionCount,
                ToolKinds = LoaiCongCu(p),
                Deadline = p.Deadline,
                RequireEntranceTest = p.RequireEntranceTest,
                IsOwner = caller.UserId != null && p.OwnerId == caller.UserId.Value,
                SensitiveContent = p.SensitiveContent,
                ConsentRequired = p.CanDongYCaNhan(),
                RequireVerifiedIdentity = p.RequireVerifiedIdentity,
                Domains = p.Domains,
                Languages = p.Languages,
            };
        }

        public static void ChuanHoaTrang(ref int page, ref int pageSize)
        {
            if (page < 1)
            {
                page = 1;
            }

            if (pageSize < 1 || pageSize > 100)
            {
                pageSize = 20;
            }
        }

        /// <summary>Phan hoi chi tiet du an; cach cham theo ThongSoChamCua (Nhap: setting luc nay; da dang: muc da chot).</summary>
        private ProjectResponse TaoResponse(LabelingProject p, Caller caller)
        {
            return TaoResponse(p, caller, null);
        }

        private ProjectResponse TaoResponse(LabelingProject p, Caller caller, ProjectCanResponse? can)
        {
            return TaoResponse(p, caller, can, QuyDinhTuSetting.ThongSoChamCua(p, _settings));
        }

        public static ProjectResponse TaoResponse(LabelingProject p, Caller caller, ProjectCanResponse? can, ThongSoCham thongSoCham)
        {
            if (p == null)
            {
                throw new ArgumentNullException(nameof(p));
            }

            if (thongSoCham == null)
            {
                throw new ArgumentNullException(nameof(thongSoCham));
            }

            bool laChu = ProjectAccessService.LaChu(p, caller);

            return new ProjectResponse
            {
                Id = p.Id,
                Name = p.Name,
                Description = p.Description,
                Modality = p.Modality,
                Status = p.Status,
                Visibility = p.Visibility,
                LabelSchema = p.LabelSchema == null ? null : p.LabelSchema.ToRawJson(),
                RewardVnd = p.RewardVnd,
                Slots = p.Slots,
                PassThresholdPercent = thongSoCham.NguongDatPhanTram,
                FillSlotsMinPercent = thongSoCham.SanLapSuatPhanTram,
                QuestionCount = p.QuestionCount,
                ToolKinds = LoaiCongCu(p),
                GateUnitPriceVnd = p.GateUnitPriceVnd,
                GateBudgetVnd = laChu ? p.GateBudgetVnd : 0,
                FinishRequestedAt = p.FinishRequestedAt,
                GradingStartedAt = p.GradingStartedAt,
                ClosedAt = p.ClosedAt,
                Deadline = p.Deadline,
                AllowProfessional = p.AllowProfessional,
                AllowLinkGateway = p.AllowLinkGateway,
                AllowCollaborative = p.AllowCollaborative,
                MinLevel = p.MinLevel,
                MinReputation = p.MinReputation,
                RequireEntranceTest = p.RequireEntranceTest,
                EntranceQuestionCount = p.EntranceQuestionCount,
                EntrancePassPercent = p.EntrancePassPercent,
                PublishedAt = p.PublishedAt,
                IsOwner = caller.UserId != null && p.OwnerId == caller.UserId.Value,
                SensitiveContent = p.SensitiveContent,
                ContentWarning = p.ContentWarning,
                NdaRequired = p.NdaRequired,
                NdaVersion = p.NdaVersion,
                RequireVerifiedIdentity = p.RequireVerifiedIdentity,
                ConsentRequired = p.CanDongYCaNhan(),
                PreviewBlockedReason = p.LyDoKhongChoXemTruoc(),
                Domains = p.Domains,
                Languages = p.Languages,
                DeleteFilesAfterClose = laChu && p.DeleteFilesAfterClose,
                FilesPurgedAt = laChu ? p.FilesPurgedAt : null,
                HiddenByOwnerAt = caller.IsAdmin ? p.HiddenByOwnerAt : null,

                OwnerId = laChu ? p.OwnerId : null,
                EscrowVnd = laChu && p.PlatformFeePercent > 0 ? p.ChiPhiUocTinhVnd(p.PlatformFeePercent) : null,
                PlatformFeePercent = laChu && p.PlatformFeePercent > 0 ? p.PlatformFeePercent : null,
                StatusReason = laChu ? p.StatusReason : null,
                ReturnedBy = laChu ? p.ReturnedBy : null,
                SubmissionRound = laChu ? p.SubmissionRound : null,
                CreatedAt = laChu ? p.CreatedAt : null,
                UpdatedAt = laChu ? p.UpdatedAt : null,
                Can = laChu ? can : null,
            };
        }
    }
}
