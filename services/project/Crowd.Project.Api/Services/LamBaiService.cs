using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Persistence;
using Crowd.BuildingBlocks.Settings;
using Crowd.BuildingBlocks.Storage;
using Crowd.Contracts.Tasking;
using Crowd.Labeling;
using Crowd.Project.Api.Dtos;
using Crowd.Project.Api.Exceptions;
using Crowd.Project.Api.Helpers;
using Crowd.Project.Domain.Annotations;
using Crowd.Project.Domain.Attempts;
using Crowd.Project.Domain.Collections;
using Crowd.Project.Domain.Common;
using Crowd.Project.Domain.Datasets;
using Crowd.Project.Domain.Eligibility;
using Crowd.Project.Domain.Gold;
using Crowd.Project.Domain.Members;
using Crowd.Project.Domain.Projects;
using Crowd.Project.Infrastructure.Persistence;
using Crowd.Settings;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Project.Api.Services
{
    /// <summary>
    /// LAM BAI ca du an (docs 3.18):
    ///
    ///   POST /tasks/projects/{id}/attempt          bat dau (giu mot suat) / mo lai bai dang lam
    ///   POST /tasks/attempts/{id}/submit           nop CA BAI (moi cau tra loi trong body): kiem dinh dang, cham cau vang
    ///
    /// Nhap (cau dang lam do) KHONG luu o backend: frontend giu trong localStorage, nop thi gui ca bai mot lan.
    ///
    /// Truoc day day la task-svc, doc BAN SAO du an / mau / cau vang / thanh vien dung tu event. Nay cung
    /// database voi du an nen doc thang bang GOC (projects, project_collections, samples, gold_items,
    /// project_members) — khong con ban sao tre, khong con event den lech thu tu. Nop bai ghi nhan vao
    /// annotations TRONG CUNG transaction (truoc day annotation-svc nhan qua attempt.submitted).
    ///
    /// Moi thao tac ghi la MOT transaction co KHOA DONG. Thu tu khoa: dot thu bai → bai → mau.
    /// </summary>
    public sealed class LamBaiService
    {
        private readonly ProjectDbContext _db;
        private readonly ProjectEventPublisher _events;
        private readonly ProjectAccessService _access;
        private readonly IMediaLinks _media;
        private readonly IdentityClient _identity;
        private readonly ISettings _settings;
        private readonly TimeProvider _clock;

        public LamBaiService(
            ProjectDbContext db,
            ProjectEventPublisher events,
            ProjectAccessService access,
            IMediaLinks media,
            IdentityClient identity,
            ISettings settings,
            TimeProvider clock)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (events == null)
            {
                throw new ArgumentNullException(nameof(events));
            }

            if (access == null)
            {
                throw new ArgumentNullException(nameof(access));
            }

            if (media == null)
            {
                throw new ArgumentNullException(nameof(media));
            }

            if (identity == null)
            {
                throw new ArgumentNullException(nameof(identity));
            }


            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            _db = db;
            _events = events;
            _access = access;
            _media = media;
            _identity = identity;
            _settings = settings;
            _clock = clock;
        }

        // =====================================================================
        // BAT DAU / MO LAI
        // =====================================================================

        /// <summary>
        /// Bat dau lam bai: giu mot suat, nhan CA DE (cau that + cau vang kiem tra, thu tu xao rieng). Dang co
        /// bai do du an nay thi tra LAI bai do (bam hai lan khong ton hai suat). Da nop → 409 da_nop_bai.
        /// </summary>
        public async Task<AttemptResponse> BatDauAsync(Guid projectId, Caller caller, CancellationToken ct)
        {
            Guid labelerId = caller.LayUserId();
            DateTimeOffset bayGio = _clock.GetUtcNow();

            Attempt? cu = await _db.Attempts.AsNoTracking().FirstOrDefaultAsync(
                a => a.ProjectId == projectId && a.LabelerId == labelerId
                     && (a.State == AttemptState.InProgress || a.State == AttemptState.Submitted), ct);

            if (cu != null && cu.State == AttemptState.Submitted)
            {
                throw new RuleViolationException("da_nop_bai", "Bạn đã nộp bài cho dự án này — chờ dự án kết thúc để xem kết quả.");
            }

            if (cu != null && cu.ExpiresAt > bayGio)
            {
                return await TaoResponseAsync(cu, ct);
            }

            // 1. DIEU KIEN — du an / dot / thanh vien doc thang bang goc; ho so (khoa, cap, uy tin) hoi identity qua
            //    gRPC (3.24). identity khong tra loi → 503: khong kiem duoc thi khong cho mo bai.
            LabelingProject? duAnDoc = await _db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projectId, ct);
            if (duAnDoc == null)
            {
                throw new NotFoundException("Không tìm thấy dự án.");
            }

            CollectionRound? dotDoc = await _db.CollectionRounds.AsNoTracking().FirstOrDefaultAsync(d => d.ProjectId == projectId, ct);
            ProjectMember? thanhVien = await _db.ProjectMembers.AsNoTracking().FirstOrDefaultAsync(m => m.ProjectId == projectId && m.UserId == labelerId, ct);
            NguoiDungTraCuu? nguoi = await _identity.LayAsync(labelerId, ct);
            if (nguoi == null)
            {
                throw new ForbiddenException("tai_khoan_khong_ton_tai", "Không tìm thấy tài khoản của bạn.");
            }

            HoSoNguoiDung hoSo = nguoi.HoSo();
            string? lyDo = EligibilityPolicy.LyDoTuChoi(duAnDoc, dotDoc, thanhVien, hoSo, bayGio);
            if (lyDo != null)
            {
                throw new ForbiddenException(lyDo, EligibilityPolicy.GiaiThich(lyDo, duAnDoc, hoSo));
            }

            var tx = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                // 2. KHOA dot thu bai: dem suat va dong thu bai deu xep hang qua dong nay. Doc LAI du an SAU khoa:
                // tam dung / ket thuc som khoa dong nay truoc khi doi du an, nen ben sau luon thay trang thai moi.
                CollectionRound? dot = await LamBaiQueries.KhoaDotAsync(_db, projectId, ct);
                LabelingProject duAn = await _db.Projects.AsNoTracking().FirstAsync(p => p.Id == projectId, ct);
                if (!CollectionRound.ConNhanBai(duAn, dot, bayGio))
                {
                    throw new RuleViolationException("du_an_khong_nhan_bai", "Dự án không còn nhận bài làm.");
                }

                // Bai cu qua han ma worker chua kip quet: cho het han ngay de lam bai moi.
                if (cu != null)
                {
                    Attempt? khoaCu = await LamBaiQueries.KhoaBaiAsync(_db, cu.Id, ct);
                    if (khoaCu != null)
                    {
                        khoaCu.HetHan(bayGio);
                    }
                }

                // KHONG gioi han nguoi lam (kien truc 3.38): ai du dieu kien cung bat dau duoc toi khi het han chot
                // hoac chu du an ket thuc som. Hai request "bat dau" cung luc cua MOT labeler di toi UNIQUE
                // (project, labeler) ben duoi va nhan lai chinh bai do.

                // 3. DE: moi mau THAT (khong phai cau vang, chua bi loai) + cau vang kiem tra — xao rieng cho bai nay.
                List<Guid> cauThat = await _db.Samples.AsNoTracking()
                    .Where(s => s.ProjectId == projectId && s.ExcludedAt == null
                                && !_db.GoldItems.Any(g => g.ProjectId == projectId && g.SampleId == s.Id))
                    .Select(s => s.Id)
                    .ToListAsync(ct);
                List<Guid> cauVang = await _db.GoldItems.AsNoTracking()
                    .Where(g => g.ProjectId == projectId && g.Purpose == GoldPurpose.QualityCheck)
                    .Select(g => g.SampleId)
                    .ToListAsync(ct);

                List<Guid> de = cauThat.Concat(cauVang).Distinct().OrderBy(x => Random.Shared.Next()).ToList();

                DateTimeOffset hetHan = bayGio + _settings.ThoiGian(SettingKeys.TaskAttemptDuration);
                if (duAn.Deadline.HasValue && duAn.Deadline.Value < hetHan)
                {
                    hetHan = duAn.Deadline.Value;
                }

                Attempt moi = Attempt.BatDau(projectId, labelerId, de, bayGio, hetHan);
                _db.Attempts.Add(moi);
                // Hanh vi "bat dau" cho bo goi y (3.39) — cung transaction voi bai moi.
                _events.Phat(caller, new AttemptStarted
                {
                    AttemptId = moi.Id,
                    ProjectId = projectId,
                    LabelerId = labelerId,
                    StartedAt = bayGio,
                });

                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);

                return await TaoResponseAsync(moi, ct);
            }
            catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex, "ux_attempts_project_labeler_active"))
            {
                // Cung labeler bam "bat dau" hai lan CUNG LUC: UNIQUE (project, labeler) WHERE dang lam / da nop chon
                // ra mot. Ben thua tra lai chinh bai ben thang vua tao.
                await tx.RollbackAsync(ct);
                _db.ChangeTracker.Clear();

                Attempt? benThang = await _db.Attempts.AsNoTracking().FirstOrDefaultAsync(
                    a => a.ProjectId == projectId && a.LabelerId == labelerId && a.State == AttemptState.InProgress, ct);
                if (benThang == null)
                {
                    throw;
                }

                return await TaoResponseAsync(benThang, ct);
            }
            finally
            {
                await tx.DisposeAsync();
            }
        }

        /// <summary>GET /tasks/attempts/{id} — mo lai bai (link xem file moi). Bai cua nguoi khac → 404 (BOLA).</summary>
        public async Task<AttemptResponse> LayAsync(Guid attemptId, Caller caller, CancellationToken ct)
        {
            Attempt a = await LayCuaMinhAsync(attemptId, caller, ct);
            if (a.State == AttemptState.VoidedByOwner)
            {
                // Bi chan thi khong con xem duoc noi dung du an (kien truc 3.68); lich su bai van doc duoc.
                throw new ForbiddenException(
                    "bai_bi_huy_do_chan", "Bạn đã bị chủ dự án chặn khỏi dự án này — bài làm đã bị huỷ và không còn xem được.");
            }

            return await TaoResponseAsync(a, ct);
        }

        /// <summary>
        /// Admin xem mot bai bat ky (ho so gian lan): cau hoi + cau tra loi da nop + tom tat ket qua cham.
        /// Bai dang lam khong co cau tra loi (nhap nam o may labeler). Link file mang ma cua admin.
        /// </summary>
        public async Task<AdminAttemptResponse> LayChoAdminAsync(Guid attemptId, Caller caller, CancellationToken ct)
        {
            Attempt? a = await _db.Attempts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == attemptId, ct);
            if (a == null)
            {
                throw new NotFoundException("Không tìm thấy bài làm.");
            }

            LabelingProject p = await _db.Projects.AsNoTracking().FirstAsync(x => x.Id == a.ProjectId, ct);
            AttemptResponse bai = await TaoResponseAsync(a, ct, NguoiXem.Admin(caller.LayUserId()));
            return new AdminAttemptResponse
            {
                ProjectName = p.Name,
                Summary = TaoTomTat(a, p, SoCauDaLam(a)),
                Attempt = bai,
            };
        }

        // =====================================================================
        // NOP / BO
        // =====================================================================

        /// <summary>
        /// Nop CA BAI. Moi cau da tra loi phai dung dinh dang (Crowd.Labeling: theo tap nhan va metadata mau) —
        /// sai thi 400 bai_chua_hop_le kem danh sach cau, bai van giu de sua. Cau bo trong duoc phep (tinh la
        /// khong giong da so; cau vang bo trong tinh la sai). Cau vang cham ngay bang CUNG luat voi bai test dau
        /// vao; chi so dung / tong di theo bai — khong ai biet cau nao la vang cho toi khi cham.
        ///
        /// Moi cau tra loi di trong body (frontend giu nhap trong localStorage). TRONG MOT transaction: bai thanh
        /// Submitted, cau that vao annotations, cau vang vao attempts.gold_answers, outbox ghi attempt.submitted
        /// (quality-svc). Bai nop nay lam du an du nguoi → dong thu bai ngay trong cung transaction.
        /// </summary>
        public async Task<SubmitAttemptResponse> NopAsync(
            Guid attemptId, SubmitAttemptRequest? body, string? clientIp, string? deviceId, Caller caller, CancellationToken ct)
        {
            // So lieu crowd_attempts_submitted_total{result} (giam sat 1a): ok / rejected (luat tu choi) / error (loi he thong).
            try
            {
                SubmitAttemptResponse ketQua = await NopTrongTransactionAsync(attemptId, body, clientIp, deviceId, caller, ct);
                ProjectMetrics.GhiBaiNop(ProjectMetrics.KetQuaOk);
                return ketQua;
            }
            catch (Exception ex)
            {
                ProjectMetrics.GhiBaiNop(ProjectMetrics.PhanLoaiLoi(ex));
                throw;
            }
        }

        private async Task<SubmitAttemptResponse> NopTrongTransactionAsync(
            Guid attemptId, SubmitAttemptRequest? body, string? clientIp, string? deviceId, Caller caller, CancellationToken ct)
        {
            Guid labelerId = caller.LayUserId();
            DateTimeOffset bayGio = _clock.GetUtcNow();

            // Kiem body TRUOC khi khoa gi: chi giu cau co tra loi; trung cau / khong phai object → 400.
            Dictionary<Guid, string> traLoi = DocCauTraLoi(body);

            Attempt? xem = await _db.Attempts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == attemptId, ct);
            if (xem == null || xem.LabelerId != labelerId)
            {
                throw new NotFoundException("Không tìm thấy bài làm.");
            }

            var tx = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                CollectionRound? dot = await LamBaiQueries.KhoaDotAsync(_db, xem.ProjectId, ct);
                LabelingProject duAn = await _db.Projects.AsNoTracking().FirstAsync(p => p.Id == xem.ProjectId, ct);
                if (dot == null || duAn.LabelSchema == null)
                {
                    throw new RuleViolationException("du_an_chua_san_sang", "Không tìm thấy cấu hình dự án.");
                }

                Attempt? a = await LamBaiQueries.KhoaBaiAsync(_db, attemptId, ct);
                if (a == null)
                {
                    throw new NotFoundException("Không tìm thấy bài làm.");
                }

                a.KiemConLamDuoc(bayGio);

                if (duAn.Status == ProjectStatus.Paused)
                {
                    throw new RuleViolationException("du_an_tam_dung", "Dự án đang tạm dừng — bài vẫn được giữ, nộp lại khi dự án chạy tiếp.");
                }

                if (!CollectionRound.ConNhanBai(duAn, dot, bayGio))
                {
                    throw new RuleViolationException("du_an_khong_nhan_bai", "Dự án không còn nhận bài nộp.");
                }

                LabelSchema tapNhan = duAn.LabelSchema;
                List<Guid> deBai = a.QuestionOrder.ToList();
                Dictionary<Guid, Sample> cauHoi = await _db.Samples.AsNoTracking()
                    .Where(s => s.ProjectId == a.ProjectId && deBai.Contains(s.Id))
                    .ToDictionaryAsync(s => s.Id, ct);
                Dictionary<Guid, GoldItem> vang = await _db.GoldItems.AsNoTracking()
                    .Where(g => g.ProjectId == a.ProjectId && g.Purpose == GoldPurpose.QualityCheck)
                    .ToDictionaryAsync(g => g.SampleId, ct);
                foreach (Guid sampleId in traLoi.Keys)
                {
                    if (!a.CoCauHoi(sampleId))
                    {
                        throw new InvalidValueException("cau_khong_thuoc_bai", "Có câu trả lời không thuộc bài làm này — tải lại trang rồi làm tiếp.");
                    }
                }

                long tongByte = 0;
                foreach (string json in traLoi.Values)
                {
                    tongByte = tongByte + Encoding.UTF8.GetByteCount(json);
                }

                if (tongByte > _settings.SoLon(SettingKeys.TaskAttemptMaxBytes))
                {
                    throw new InvalidValueException("bai_qua_lon", "Toàn bộ câu trả lời vượt giới hạn kích thước một bài.");
                }

                // Cham cau vang theo thong so DA CHOT trong du an (kien truc 3.70), khong theo setting luc nay.
                NguongKhop nguong = duAn.ThongSoChamDaChot().NguongKhop();
                List<InvalidAnswer> cauSai = new List<InvalidAnswer>();
                List<LabelAnnotation> nhanMoi = new List<LabelAnnotation>();
                JsonObject traLoiVang = new JsonObject();
                List<Guid> vangDung = new List<Guid>();
                int soVang = 0;
                int soVangDung = 0;

                for (int i = 0; i < a.QuestionOrder.Count; i++)
                {
                    Guid sampleId = a.QuestionOrder[i];
                    Sample? mau;
                    if (!cauHoi.TryGetValue(sampleId, out mau))
                    {
                        continue;
                    }

                    SampleMetadata thongTinMau = SampleMetadata.Tu(mau.Metadata);
                    LabelPayload? nhan = null;
                    string? x;
                    if (traLoi.TryGetValue(sampleId, out x))
                    {
                        try
                        {
                            nhan = LabelPayload.Tao(tapNhan, x, thongTinMau);
                        }
                        catch (LabelFormatException ex)
                        {
                            cauSai.Add(new InvalidAnswer { Index = i + 1, SampleId = sampleId, Code = ex.Code, Message = ex.Message });
                            continue;
                        }
                    }

                    GoldItem? g;
                    if (vang.TryGetValue(sampleId, out g))
                    {
                        soVang++;
                        if (nhan != null)
                        {
                            traLoiVang[sampleId.ToString()] = JsonNode.Parse(nhan.DataJson);
                            if (nhan.KhopDapAn(tapNhan, g.ExpectedPayload, nguong, thongTinMau))
                            {
                                soVangDung++;
                                vangDung.Add(sampleId);
                            }
                        }

                        continue;
                    }

                    if (nhan != null)
                    {
                        nhanMoi.Add(LabelAnnotation.TaoTuBaiNop(a.Id, a.ProjectId, sampleId, a.LabelerId, nhan));
                    }
                }

                if (cauSai.Count > 0)
                {
                    throw new BaiChuaHopLeException(cauSai);
                }

                a.Nop(soVang, soVangDung, traLoi.Count, traLoiVang.Count == 0 ? null : traLoiVang.ToJsonString(), clientIp, deviceId, bayGio, vangDung);

                // Cau that vao kho nhan (cung transaction).
                _db.Annotations.AddRange(nhanMoi);

                _events.Phat(caller, new AttemptSubmitted
                {
                    AttemptId = a.Id,
                    ProjectId = a.ProjectId,
                    LabelerId = a.LabelerId,
                    AnsweredCount = nhanMoi.Count,
                    GoldTotal = soVang,
                    GoldCorrect = soVangDung,
                    StartedAt = a.StartedAt,
                    SubmittedAt = bayGio,
                    ClientIp = clientIp,
                    DeviceId = deviceId,
                });

                await _db.SaveChangesAsync(ct);

                // Khong con "du suat thi dong thu bai" (3.38) — nop bai khong bao gio dong thu bai.
                await tx.CommitAsync(ct);

                return new SubmitAttemptResponse
                {
                    AttemptId = a.Id,
                    SubmittedAt = bayGio,
                    QuestionCount = a.QuestionOrder.Count,
                    AnsweredCount = traLoi.Count,
                    CollectionFinished = false,
                };
            }
            finally
            {
                await tx.DisposeAsync();
            }
        }

        /// <summary>Labeler tu bo bai (bi huy). Lam lai duoc khi du an con nhan bai.</summary>
        public async Task BoBaiAsync(Guid attemptId, Caller caller, CancellationToken ct)
        {
            Guid labelerId = caller.LayUserId();

            var tx = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                Attempt? a = await LamBaiQueries.KhoaBaiAsync(_db, attemptId, ct);
                if (a == null || a.LabelerId != labelerId)
                {
                    throw new NotFoundException("Không tìm thấy bài làm.");
                }

                if (a.State == AttemptState.Submitted)
                {
                    throw new RuleViolationException("bai_da_nop", "Bài đã nộp, không bỏ được.");
                }

                DateTimeOffset luc = _clock.GetUtcNow();
                if (a.Huy(luc))
                {
                    _events.Phat(caller, new AttemptAbandoned
                    {
                        AttemptId = a.Id,
                        ProjectId = a.ProjectId,
                        LabelerId = a.LabelerId,
                        Reason = "tu_bo",
                        EndedAt = luc,
                    });
                }

                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
            finally
            {
                await tx.DisposeAsync();
            }
        }

        // =====================================================================
        // DOC
        // =====================================================================

        /// <summary>
        /// GET /tasks/me/attempts — moi bai cua toi, moi nhat truoc, kem TEN DU AN (C25, kien truc 3.68). Du an da chan nguoi
        /// goi (hoac khong con) → projectName = null, projectAvailable = false: van GIU dong bai, giao dien hien "Du an nay
        /// khong con ton tai", khong co link vao du an. Ten du an va danh sach du an chan minh lay theo LO (hai truy van cho
        /// toi da 200 bai) — khong hoi tung du an.
        /// </summary>
        public async Task<IReadOnlyList<AttemptSummary>> BaiCuaToiAsync(Caller caller, CancellationToken ct)
        {
            Guid uid = caller.LayUserId();
            List<Attempt> ds = await _db.Attempts.AsNoTracking()
                .Where(a => a.LabelerId == uid)
                .OrderByDescending(a => a.StartedAt)
                .Take(200)
                .ToListAsync(ct);

            List<Guid> duAnIds = ds.Select(a => a.ProjectId).Distinct().ToList();
            HashSet<Guid> biChan = new HashSet<Guid>(await _db.ProjectMembers.AsNoTracking()
                .Where(m => m.UserId == uid && m.State == MemberState.Blocked && duAnIds.Contains(m.ProjectId))
                .Select(m => m.ProjectId)
                .ToListAsync(ct));
            return await TomTatNhieuAsync(ds, biChan, ct);
        }

        /// <summary>GET /tasks/projects/{id}/slots — ai xem du an deu xem duoc. Khong lo so nguoi lam (3.38).</summary>
        public async Task<SlotsResponse> SuatAsync(Guid projectId, Caller caller, CancellationToken ct)
        {
            LabelingProject? duAn = await _db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projectId, ct);
            CollectionRound? dot = await _db.CollectionRounds.AsNoTracking().FirstOrDefaultAsync(d => d.ProjectId == projectId, ct);
            if (duAn == null || dot == null)
            {
                throw new NotFoundException("Dự án chưa chạy.");
            }

            AttemptSummary? cuaToi = null;
            if (caller.UserId != null)
            {
                Guid uid = caller.UserId.Value;
                Attempt? a = await _db.Attempts.AsNoTracking()
                    .Where(x => x.ProjectId == projectId && x.LabelerId == uid)
                    .OrderByDescending(x => x.StartedAt)
                    .FirstOrDefaultAsync(ct);
                if (a != null)
                {
                    cuaToi = TaoTomTat(a, duAn, SoCauDaLam(a));
                }
            }

            return new SlotsResponse
            {
                ProjectId = projectId,
                Slots = duAn.Slots,
                QuestionCount = duAn.QuestionCount,
                RewardVnd = duAn.RewardVnd,
                PassThresholdPercent = duAn.PassThresholdPercent,
                Deadline = duAn.Deadline,
                Phase = dot.GiaiDoan(),
                CollectionFinishedAt = duAn.GradingStartedAt,
                GradedAt = dot.GradedAt,
                Mine = cuaToi,
            };
        }

        /// <summary>GET /tasks/projects/{id}/attempts — chu du an / admin xem moi bai (ket qua cham).</summary>
        public async Task<IReadOnlyList<AttemptSummary>> BaiCuaDuAnAsync(Guid projectId, Caller caller, CancellationToken ct)
        {
            await _access.LayChoChuAsync(projectId, caller, ct);

            List<Attempt> ds = await _db.Attempts.AsNoTracking()
                .Where(a => a.ProjectId == projectId && a.State != AttemptState.Cancelled)
                .OrderByDescending(a => a.StartedAt)
                .Take(1000)
                .ToListAsync(ct);
            return await TomTatNhieuAsync(ds, null, ct);
        }

        /// <summary>Tien do du an (FB-20) — chi chu du an hoac admin.</summary>
        public async Task<ProgressResponse> TienDoAsync(Guid projectId, Caller caller, CancellationToken ct)
        {
            LabelingProject duAn = await _access.LayChoChuAsync(projectId, caller, ct);
            CollectionRound? dot = await _db.CollectionRounds.AsNoTracking().FirstOrDefaultAsync(d => d.ProjectId == projectId, ct);
            if (dot == null)
            {
                throw new NotFoundException("Dự án chưa chạy.");
            }

            // Du an da dong va da don du lieu van hanh: tra ban chup tien do cuoi.
            if (dot.FinalProgressJson != null)
            {
                ProgressResponse? cuoi = JsonSerializer.Deserialize<ProgressResponse>(dot.FinalProgressJson, JsonSerializerOptions.Web);
                if (cuoi != null)
                {
                    return cuoi;
                }
            }

            return await TinhTienDoAsync(duAn, dot, ct);
        }

        /// <summary>Dem tien do tu bang attempts — KHONG kiem quyen (noi goi da kiem).</summary>
        public async Task<ProgressResponse> TinhTienDoAsync(LabelingProject duAn, CollectionRound dot, CancellationToken ct)
        {
            if (duAn == null)
            {
                throw new ArgumentNullException(nameof(duAn));
            }

            if (dot == null)
            {
                throw new ArgumentNullException(nameof(dot));
            }

            Guid id = duAn.Id;
            var dem = await _db.Attempts.AsNoTracking()
                .Where(a => a.ProjectId == id)
                .GroupBy(a => a.State)
                .Select(g => new { State = g.Key, So = g.Count() })
                .ToListAsync(ct);

            int So(AttemptState s)
            {
                foreach (var d in dem)
                {
                    if (d.State == s)
                    {
                        return d.So;
                    }
                }

                return 0;
            }

            int daNop = So(AttemptState.Submitted);

            return new ProgressResponse
            {
                ProjectId = id,
                Slots = duAn.Slots,
                QuestionCount = duAn.QuestionCount,
                InProgress = So(AttemptState.InProgress),
                Submitted = daNop,
                Expired = So(AttemptState.Expired),
                Cancelled = So(AttemptState.Cancelled),
                VoidedByOwner = So(AttemptState.VoidedByOwner),
                Phase = dot.GiaiDoan(),
                FinishReason = dot.FinishReason,
                Deadline = duAn.Deadline,
                CollectionFinishedAt = duAn.GradingStartedAt,
                GradedAt = dot.GradedAt,
                SettledAt = dot.SettledAt,
                PassedCount = dot.PassedCount,
                EstimatedCompletionAt = dot.DaDongThuBai ? duAn.GradingStartedAt : duAn.Deadline,
            };
        }

        // =====================================================================
        // Ham phu tro
        // =====================================================================

        private async Task<Attempt> LayCuaMinhAsync(Guid attemptId, Caller caller, CancellationToken ct)
        {
            Guid uid = caller.LayUserId();
            Attempt? a = await _db.Attempts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == attemptId, ct);
            if (a == null || a.LabelerId != uid)
            {
                throw new NotFoundException("Không tìm thấy bài làm.");
            }

            return a;
        }

        /// <summary>
        /// Body nop bai → {sampleId: json cau tra loi}. Cau data null / thieu = bo trong (khong tinh). Hai dong cung
        /// mot cau hoac data khong phai object → 400.
        /// </summary>
        internal static Dictionary<Guid, string> DocCauTraLoi(SubmitAttemptRequest? body)
        {
            Dictionary<Guid, string> kq = new Dictionary<Guid, string>();
            if (body == null || body.Answers == null)
            {
                return kq;
            }

            foreach (SubmittedAnswer x in body.Answers)
            {
                if (x == null)
                {
                    throw new InvalidValueException("cau_tra_loi_sai_dinh_dang", "Mỗi câu trả lời phải có sampleId.");
                }

                if (kq.ContainsKey(x.SampleId))
                {
                    throw new InvalidValueException("cau_tra_loi_trung", "Câu " + x.SampleId + " được gửi hai lần.");
                }

                bool coTraLoi = x.Data.HasValue && x.Data.Value.ValueKind != JsonValueKind.Null && x.Data.Value.ValueKind != JsonValueKind.Undefined;
                if (!coTraLoi)
                {
                    continue;
                }

                if (x.Data!.Value.ValueKind != JsonValueKind.Object)
                {
                    throw new InvalidValueException("cau_tra_loi_sai_dinh_dang", "Câu trả lời phải là một object JSON.");
                }

                kq[x.SampleId] = x.Data.Value.GetRawText();
            }

            return kq;
        }

        /// <summary>Bai da nop: so chup luc nop. Bai dang lam: backend khong biet (nhap o frontend) → 0.</summary>
        private static int SoCauDaLam(Attempt a)
        {
            return a.AnsweredCount.HasValue ? a.AnsweredCount.Value : 0;
        }

        /// <param name="duAnBiChan">
        /// Du an da chan nguoi xem danh sach (chi GET /tasks/me/attempts truyen); null = khong co khai niem do (chu du an xem
        /// bai cua du an minh).
        /// </param>
        private async Task<IReadOnlyList<AttemptSummary>> TomTatNhieuAsync(List<Attempt> ds, HashSet<Guid>? duAnBiChan, CancellationToken ct)
        {
            List<Guid> duAnIds = ds.Select(a => a.ProjectId).Distinct().ToList();
            Dictionary<Guid, LabelingProject> duAn = await _db.Projects.AsNoTracking()
                .Where(p => duAnIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, ct);

            List<AttemptSummary> kq = new List<AttemptSummary>();
            foreach (Attempt a in ds)
            {
                LabelingProject? p;
                duAn.TryGetValue(a.ProjectId, out p);
                bool biChan = duAnBiChan != null && duAnBiChan.Contains(a.ProjectId);
                kq.Add(TaoTomTat(a, p, biChan, SoCauDaLam(a)));
            }

            return kq;
        }

        /// <summary>
        /// Du an co hien ten / cho vao cho nguoi dang xem bai cua minh khong: khong khi du an da chan nguoi do, hoac khong con
        /// ton tai (C25). Mot cho quyet dinh cho ca ten lan co — giao dien chi doc hai truong nay.
        /// </summary>
        public static bool DuAnKhaDung(LabelingProject? duAn, bool biChan)
        {
            return duAn != null && !biChan;
        }

        private static string Ten<T>(T e)
            where T : struct, Enum
        {
            string s = e.ToString();
            return char.ToLowerInvariant(s[0]) + s.Substring(1);
        }

        private static AttemptSummary TaoTomTat(Attempt a, LabelingProject p, int daLam)
        {
            return TaoTomTat(a, p, false, daLam);
        }

        /// <param name="p">null = du an khong con (dong bai van giu, thuong / nguong ve 0).</param>
        /// <param name="biChan">Du an da chan nguoi xem — ten bi giau, projectAvailable = false.</param>
        public static AttemptSummary TaoTomTat(Attempt a, LabelingProject? p, bool biChan, int daLam)
        {
            bool daCham = a.GradedAt.HasValue;
            bool khaDung = DuAnKhaDung(p, biChan);

            return new AttemptSummary
            {
                AttemptId = a.Id,
                ProjectId = a.ProjectId,
                ProjectName = khaDung ? p!.Name : null,
                ProjectAvailable = khaDung,
                LabelerId = a.LabelerId,
                State = Ten(a.State),
                StartedAt = a.StartedAt,
                ExpiresAt = a.ExpiresAt,
                SubmittedAt = a.SubmittedAt,
                EndedAt = a.EndedAt,
                QuestionCount = a.QuestionOrder.Count,
                AnsweredCount = daLam,
                RewardVnd = p == null ? 0 : p.RewardVnd,
                PassThresholdPercent = p == null ? 0 : p.PassThresholdPercent,
                ComparableCount = a.ComparableCount,
                MatchedCount = a.MatchedCount,
                AgreementPercent = a.AgreementPercent,
                GoldTotal = daCham ? a.GoldTotal : null,
                GoldCorrect = daCham ? a.GoldCorrect : null,
                Passed = a.Passed,
                FinalPassed = daCham ? a.DatCuoiCung : null,
                Rewarded = daCham ? a.DuocThuong : null,
                GradedAt = a.GradedAt,
            };
        }

        /// <summary>
        /// Bai day du cho workspace. Bai dang lam: khong kem cau tra loi (nhap o localStorage cua frontend). Bai da
        /// nop: cau that doc tu annotations, cau vang tu attempts.gold_answers.
        /// </summary>
        private async Task<AttemptResponse> TaoResponseAsync(Attempt a, CancellationToken ct, NguoiXem? nguoiXem = null)
        {
            LabelingProject p = await _db.Projects.AsNoTracking().FirstAsync(x => x.Id == a.ProjectId, ct);
            List<Guid> deBai = a.QuestionOrder.ToList();
            Dictionary<Guid, Sample> cauHoi = await _db.Samples.AsNoTracking()
                .Where(s => s.ProjectId == a.ProjectId && deBai.Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, ct);

            Dictionary<Guid, KeyValuePair<string, DateTimeOffset>> traLoi = new Dictionary<Guid, KeyValuePair<string, DateTimeOffset>>();
            if (a.State == AttemptState.Submitted)
            {
                List<LabelAnnotation> nhan = await _db.Annotations.AsNoTracking()
                    .Where(x => x.ProjectId == a.ProjectId && x.AttemptId == a.Id)
                    .ToListAsync(ct);
                foreach (LabelAnnotation x in nhan)
                {
                    traLoi[x.SampleId] = new KeyValuePair<string, DateTimeOffset>(x.DataJson, a.SubmittedAt!.Value);
                }

                if (a.GoldAnswersJson != null)
                {
                    JsonObject? vang = JsonNode.Parse(a.GoldAnswersJson) as JsonObject;
                    if (vang != null)
                    {
                        foreach (KeyValuePair<string, JsonNode?> cap in vang)
                        {
                            Guid sampleId;
                            if (cap.Value != null && Guid.TryParse(cap.Key, out sampleId))
                            {
                                traLoi[sampleId] = new KeyValuePair<string, DateTimeOffset>(cap.Value.ToJsonString(), a.SubmittedAt!.Value);
                            }
                        }
                    }
                }
            }

            NguoiXem labeler = nguoiXem ?? NguoiXem.Labeler(a.LabelerId);
            Dictionary<Guid, bool> ketQuaVang = await KetQuaCauVangAsync(a, p, cauHoi, traLoi, ct);
            List<AttemptQuestion> ds = new List<AttemptQuestion>();
            for (int i = 0; i < a.QuestionOrder.Count; i++)
            {
                Sample? s;
                if (!cauHoi.TryGetValue(a.QuestionOrder[i], out s))
                {
                    continue;
                }

                // FP-03: file qua media-svc (token ma hoa, het han ngan) — client khong biet khoa MinIO.
                string? fileUrl = null;
                if (s.StorageKey != null)
                {
                    MauCanXem mau = MauService.MauXem(s);
                    fileUrl = _media.TaoLink(mau, labeler);
                }

                KeyValuePair<string, DateTimeOffset> x;
                bool co = traLoi.TryGetValue(s.Id, out x);
                ds.Add(new AttemptQuestion
                {
                    Index = i + 1,
                    SampleId = s.Id,
                    Modality = s.Modality,
                    FileUrl = fileUrl,
                    Content = s.Content,
                    Question = s.Question,
                    Metadata = s.Metadata,
                    Answer = co ? RawJson.Tu(x.Key) : null,
                    AnsweredAt = co ? x.Value : null,
                    GoldCorrect = ketQuaVang.TryGetValue(s.Id, out bool dungVang) ? dungVang : null,
                });
            }

            return new AttemptResponse
            {
                AttemptId = a.Id,
                ProjectId = a.ProjectId,
                State = Ten(a.State),
                StartedAt = a.StartedAt,
                ExpiresAt = a.ExpiresAt,
                SubmittedAt = a.SubmittedAt,
                LabelSchema = p.LabelSchema!.ToRawJson(),
                SchemaVersion = LabelPayload.PhienBanHienTai,
                RewardVnd = p.RewardVnd,
                PassThresholdPercent = p.PassThresholdPercent,
                SensitiveContent = p.SensitiveContent,
                QuestionCount = ds.Count,
                AnsweredCount = SoCauDaLam(a),
                Questions = ds,
            };
        }

        /// <summary>
        /// Dung / sai tung CAU VANG cua bai — CHI sau khi bai duoc cham (truoc do khong ai biet cau nao la vang).
        /// Khong tra dap an vang, chi dung / sai (kien truc 3.45). Cau vang bo trong = sai. Bai nop truoc khi co cot
        /// gold_correct_samples: cham lai theo nguong da chot cua du an tu cau tra loi da luu.
        /// </summary>
        private async Task<Dictionary<Guid, bool>> KetQuaCauVangAsync(
            Attempt a, LabelingProject p, Dictionary<Guid, Sample> cauHoi,
            Dictionary<Guid, KeyValuePair<string, DateTimeOffset>> traLoi, CancellationToken ct)
        {
            Dictionary<Guid, bool> kq = new Dictionary<Guid, bool>();
            if (!a.GradedAt.HasValue || a.GoldTotal == 0)
            {
                return kq;
            }

            List<Guid> deBai = a.QuestionOrder.ToList();
            Dictionary<Guid, GoldItem> vang = await _db.GoldItems.AsNoTracking()
                .Where(g => g.ProjectId == a.ProjectId && g.Purpose == GoldPurpose.QualityCheck && deBai.Contains(g.SampleId))
                .ToDictionaryAsync(g => g.SampleId, ct);

            NguongKhop? nguong = null;
            foreach (GoldItem g in vang.Values)
            {
                if (a.GoldCorrectSampleIds != null)
                {
                    kq[g.SampleId] = a.GoldCorrectSampleIds.Contains(g.SampleId);
                    continue;
                }

                KeyValuePair<string, DateTimeOffset> x;
                Sample? mau;
                if (!traLoi.TryGetValue(g.SampleId, out x) || !cauHoi.TryGetValue(g.SampleId, out mau))
                {
                    kq[g.SampleId] = false;
                    continue;
                }

                if (nguong == null)
                {
                    nguong = p.ThongSoChamDaChot().NguongKhop();
                }

                SampleMetadata thongTinMau = SampleMetadata.Tu(mau.Metadata);
                try
                {
                    LabelPayload nhan = LabelPayload.Tao(p.LabelSchema!, x.Key, thongTinMau);
                    kq[g.SampleId] = nhan.KhopDapAn(p.LabelSchema!, g.ExpectedPayload, nguong, thongTinMau);
                }
                catch (LabelFormatException)
                {
                    kq[g.SampleId] = false;
                }
            }

            return kq;
        }
    }
}
