using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Settings;
using Crowd.BuildingBlocks.Storage;
using Crowd.Labeling;
using Crowd.Project.Api.Dtos;
using Crowd.Project.Api.Exceptions;
using Crowd.Project.Api.Helpers;
using Crowd.Project.Domain.Common;
using Crowd.Project.Domain.Datasets;
using Crowd.Project.Domain.EntranceTests;
using Crowd.Project.Domain.Gold;
using Crowd.Project.Domain.Members;
using Crowd.Project.Domain.Projects;
using Crowd.Project.Infrastructure.Persistence;
using Crowd.Settings;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Project.Api.Services
{
    /// <summary>
    /// Bai test dau vao (FL-03): labeler lam dat thi thanh thanh vien du an — du an che do
    /// approval thi thanh DON xin tham gia kem diem, cho chu du an duyet.
    ///
    /// Cau hoi rut NGAU NHIEN tu cau vang muc dich EntranceTest, moi lan mot bo
    /// khac — lam lai khong gap dung bo cu. Dap an KHONG BAO GIO roi server.
    /// </summary>
    public sealed class EntranceTestService
    {
        private readonly ProjectDbContext _db;
        private readonly ProjectAccessService _access;
        private readonly MemberService _members;
        private readonly JoinRequestService _joinRequests;
        private readonly IMediaLinks _media;
        private readonly TimeProvider _clock;
        private readonly ISettings _settings;

        public EntranceTestService(
            ProjectDbContext db,
            ProjectAccessService access,
            MemberService members,
            JoinRequestService joinRequests,
            IMediaLinks media,
            TimeProvider clock,
            ISettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            _settings = settings;

            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (access == null)
            {
                throw new ArgumentNullException(nameof(access));
            }

            if (members == null)
            {
                throw new ArgumentNullException(nameof(members));
            }

            if (joinRequests == null)
            {
                throw new ArgumentNullException(nameof(joinRequests));
            }

            if (media == null)
            {
                throw new ArgumentNullException(nameof(media));
            }


            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            _db = db;
            _access = access;
            _members = members;
            _joinRequests = joinRequests;
            _media = media;
            _clock = clock;
        }

        public async Task<EntranceTestStartResponse> BatDauAsync(Guid projectId, Caller caller, CancellationToken ct)
        {
            LabelingProject duAn = await _access.LayDeXemAsync(projectId, caller, ct);
            duAn.KiemTraChoXinThamGia();

            if (!duAn.RequireEntranceTest)
            {
                throw new RuleViolationException("khong_can_test", "Dự án không yêu cầu bài test — tham gia trực tiếp.");
            }

            Guid userId = caller.LayUserId();
            DateTimeOffset bayGio = _clock.GetUtcNow();

            bool daLaThanhVien = await _db.ProjectMembers.AnyAsync(m => m.ProjectId == projectId && m.UserId == userId, ct);
            if (daLaThanhVien)
            {
                throw new RuleViolationException("da_la_thanh_vien", "Bạn đã là thành viên (hoặc đã bị chặn khỏi) dự án này.");
            }

            // Kiem dieu kien TRUOC khi lam bai: khong de labeler lam xong moi biet khong du cap do.
            // Du an can duyet: them luat cua don (khong co don dang cho, het thoi gian cho sau tu choi).
            if (duAn.Visibility == ProjectVisibility.Approval)
            {
                await _joinRequests.KiemTraDuocGuiDonAsync(duAn, userId, bayGio, ct);
            }
            else
            {
                await _members.KiemDieuKienLabelerAsync(duAn, userId, ct);
            }

            List<EntranceAttempt> cacLan = await _db.EntranceAttempts
                .Where(a => a.ProjectId == projectId && a.UserId == userId)
                .ToListAsync(ct);

            // Lan chua nop, con gio (labeler roi trang giua chung): tra lai DUNG lan do — cung bo cau, cung gio het han,
            // khong tinh them luot.
            EntranceAttempt? dangLam = cacLan.FirstOrDefault(a => a.DangMo(bayGio));
            if (dangLam != null)
            {
                return await TaoBaiAsync(duAn, dangLam, userId, ct);
            }

            List<Guid> kho = await _db.GoldItems
                .Where(g => g.ProjectId == projectId && g.Purpose == GoldPurpose.EntranceTest)
                .Select(g => g.SampleId)
                .ToListAsync(ct);

            List<Guid> cauHoi = RutNgauNhien(kho, duAn.EntranceQuestionCount);

            EntranceAttempt lanMoi = EntranceAttempt.BatDau(projectId, userId, cauHoi, cacLan.Count, false, bayGio, QuyDinhTuSetting.BaiTest(_settings));
            _db.EntranceAttempts.Add(lanMoi);
            await _db.SaveChangesAsync(ct);

            return await TaoBaiAsync(duAn, lanMoi, userId, ct);
        }

        /// <summary>Bo cau hoi cua mot lan lam bai test (lan moi hoac lan dang lam do).</summary>
        private async Task<EntranceTestStartResponse> TaoBaiAsync(LabelingProject duAn, EntranceAttempt lanMoi, Guid userId, CancellationToken ct)
        {
            List<Guid> cauHoi = new List<Guid>(lanMoi.QuestionSampleIds);
            Dictionary<Guid, Sample> mau = await _db.Samples
                .AsNoTracking()
                .Where(s => cauHoi.Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, ct);

            // Bai test khong co API lay lai link → link song bang han bai (tran 1 gio, MediaLinks.TinhHetHan).
            // Cau hoi hien thi giong het mot task that: file (qua media-svc, file goc co Range — FP-03) hoac noi dung
            // (van ban / cap), kem metadata.
            NguoiXem labeler = NguoiXem.Labeler(userId);
            List<EntranceQuestion> ds = new List<EntranceQuestion>();
            foreach (Guid id in lanMoi.QuestionSampleIds)
            {
                Sample? s;
                if (!mau.TryGetValue(id, out s))
                {
                    // Cau khong con doc duoc (bi go giua luc lam do): khong hien, thay vi lam hong ca bai.
                    continue;
                }

                MauCanXem? xem = s.StorageKey == null ? null : MauService.MauXem(s);
                ds.Add(new EntranceQuestion
                {
                    SampleId = id,
                    FileUrl = xem == null ? null : _media.TaoLink(xem, labeler, lanMoi.ExpiresAt),
                    Content = s.Content,
                    Question = s.Question,
                    Metadata = s.Metadata,
                });
            }

            return new EntranceTestStartResponse
            {
                AttemptId = lanMoi.Id,
                ExpiresAt = lanMoi.ExpiresAt,
                LabelSchema = duAn.LabelSchema!.ToRawJson(),
                SchemaVersion = LabelPayload.PhienBanHienTai,
                Questions = ds,
            };
        }

        public async Task<EntranceResultResponse> NopAsync(
            Guid projectId, Guid attemptId, SubmitEntranceTestRequest body, Caller caller, CancellationToken ct)
        {
            if (body == null)
            {
                throw new ArgumentNullException(nameof(body));
            }

            Guid userId = caller.LayUserId();

            // Chi lay lan lam bai CUA CHINH nguoi goi. Lan cua nguoi khac → 404,
            // khong tiet lo attemptId do co ton tai.
            EntranceAttempt? lan = await _db.EntranceAttempts
                .FirstOrDefaultAsync(a => a.Id == attemptId && a.ProjectId == projectId && a.UserId == userId, ct);

            if (lan == null)
            {
                throw new NotFoundException("Không tìm thấy bài test.");
            }

            LabelingProject duAn = await _access.LayDeXemAsync(projectId, caller, ct);

            List<Guid> cauHoi = new List<Guid>(lan.QuestionSampleIds);
            List<GoldItem> vang = await _db.GoldItems
                .AsNoTracking()
                .Where(g => g.ProjectId == projectId && cauHoi.Contains(g.SampleId))
                .ToListAsync(ct);

            Dictionary<Guid, LabelPayload> dapAn = new Dictionary<Guid, LabelPayload>();
            foreach (GoldItem g in vang)
            {
                dapAn[g.SampleId] = g.ExpectedPayload;
            }

            Dictionary<Guid, RawJson> metadataMau = await _db.Samples
                .AsNoTracking()
                .Where(s => cauHoi.Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, s => s.Metadata, ct);

            // Cau tra loi doc theo TAP NHAN cua du an. Sai dinh dang → LabelFormatException
            // → 400, bai test chua bi tinh la da nop. Cau tra loi cho mau ngoai bai → bo qua.
            LabelSchema tapNhan = duAn.LabelSchema!;

            Dictionary<Guid, LabelPayload> traLoi = new Dictionary<Guid, LabelPayload>();
            if (body.Answers != null)
            {
                foreach (EntranceAnswer a in body.Answers)
                {
                    RawJson? md;
                    if (a.SampleId.HasValue && a.Payload.HasValue && metadataMau.TryGetValue(a.SampleId.Value, out md))
                    {
                        traLoi[a.SampleId.Value] = LabelPayload.Tao(tapNhan, a.Payload.Value, SampleMetadata.Tu(md));
                    }
                }
            }

            DateTimeOffset bayGio = _clock.GetUtcNow();
            Dictionary<Guid, SampleMetadata> thongTinMau = new Dictionary<Guid, SampleMetadata>();
            foreach (KeyValuePair<Guid, RawJson> m in metadataMau)
            {
                thongTinMau[m.Key] = SampleMetadata.Tu(m.Value);
            }

            bool dau = lan.Nop(traLoi, dapAn, tapNhan, duAn.EntrancePassPercent, QuyDinhTuSetting.ThongSoChamCua(duAn, _settings).NguongKhop(), thongTinMau, bayGio);

            int soLanDaLam = await _db.EntranceAttempts.CountAsync(a => a.ProjectId == projectId && a.UserId == userId, ct);
            bool vuaThamGia = false;
            Guid? donId = null;

            if (dau && duAn.Visibility == ProjectVisibility.Approval)
            {
                // Du an can duyet: dau thi thanh DON kem diem cho chu du an duyet; luu ket qua bai
                // test va don trong CUNG SaveChanges (LuuDonMoiAsync).
                JoinRequest don = JoinRequest.Tao(projectId, userId, null, lan.Id, lan.ScorePercent, bayGio);
                await _joinRequests.LuuDonMoiAsync(don, duAn, caller, ct);
                donId = don.Id;
            }
            else if (dau)
            {
                // Luu ket qua bai test VA them thanh vien trong CUNG SaveChanges
                // (LuuThanhVienMoiAsync goi SaveChanges cho ca hai).
                ProjectMember moi = ProjectMember.TaoThanhVien(projectId, userId, MemberRole.Labeler, bayGio);
                await _members.LuuThanhVienMoiAsync(moi, Crowd.Contracts.Project.MemberJoinVia.EntranceTest, duAn, caller, ct);
                vuaThamGia = true;
            }
            else
            {
                await _db.SaveChangesAsync(ct);
            }

            return new EntranceResultResponse
            {
                AttemptId = lan.Id,
                ScorePercent = lan.ScorePercent ?? 0,
                PassPercent = duAn.EntrancePassPercent,
                Passed = dau,
                JoinedProject = vuaThamGia,
                JoinRequestId = donId,
                AttemptsLeft = Math.Max(0, _settings.SoNguyen(SettingKeys.EntranceMaxAttempts) - soLanDaLam),
            };
        }

        public async Task<IReadOnlyList<EntranceAttemptResponse>> LichSuAsync(Guid projectId, Caller caller, CancellationToken ct)
        {
            Guid userId = caller.LayUserId();

            List<EntranceAttempt> ds = await _db.EntranceAttempts
                .AsNoTracking()
                .Where(a => a.ProjectId == projectId && a.UserId == userId)
                .OrderByDescending(a => a.StartedAt)
                .ToListAsync(ct);

            List<EntranceAttemptResponse> ketQua = new List<EntranceAttemptResponse>();
            foreach (EntranceAttempt a in ds)
            {
                ketQua.Add(new EntranceAttemptResponse
                {
                    AttemptId = a.Id,
                    StartedAt = a.StartedAt,
                    ExpiresAt = a.ExpiresAt,
                    SubmittedAt = a.SubmittedAt,
                    ScorePercent = a.ScorePercent,
                    Passed = a.Passed,
                });
            }

            return ketQua;
        }

        /// <summary>
        /// Rut n phan tu ngau nhien (Fisher–Yates). Dung RandomNumberGenerator chu
        /// khong dung Random: bo cau hoi khong duoc doan truoc.
        /// </summary>
        private static List<Guid> RutNgauNhien(List<Guid> kho, int n)
        {
            List<Guid> ban = new List<Guid>(kho);

            for (int i = ban.Count - 1; i > 0; i--)
            {
                int j = RandomNumberGenerator.GetInt32(i + 1);
                Guid tam = ban[i];
                ban[i] = ban[j];
                ban[j] = tam;
            }

            return ban.Take(Math.Min(n, ban.Count)).ToList();
        }
    }
}
