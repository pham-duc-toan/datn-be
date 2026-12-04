using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Settings;
using Crowd.Contracts.Gate;
using Crowd.Contracts.Ledger;
using Crowd.Contracts.Link;
using Crowd.Contracts.Payment;
using Crowd.Contracts.Project;
using Crowd.Contracts.Quality;
using Crowd.Contracts.Tasking;
using Crowd.Ledger.Domain.Accounts;
using Crowd.Ledger.Domain.Common;
using Crowd.Ledger.Domain.Escrows;
using Crowd.Ledger.Domain.Holds;
using Crowd.Ledger.Domain.Transfers;
using Crowd.Ledger.Domain.Withdrawals;
using Crowd.Ledger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Crowd.Ledger.Api.Services
{
    /// <summary>
    /// MOI dong tien do event gay ra — docs 3.3 thanh code. Duoc goi tu consumer
    /// (ben trong transaction cua IdempotencyGuard) va tu worker giai phong treo.
    ///
    /// Moi ham: khoa DUNG hang can thiet (ky quy cua du an, tai khoan cua nguoi lien quan,
    /// lenh rut) → doc trang thai / so du neu can quyet dinh → ghi qua LedgerWriter → phat event
    /// qua outbox. Tat ca trong MOT transaction. Khong co khoa toan cuc so cai.
    /// </summary>
    public sealed class MoneyFlowService
    {
        private readonly LedgerDbContext _db;
        private readonly LedgerWriter _writer;
        private readonly LedgerEventPublisher _events;
        private readonly ISettings _settings;
        private readonly TimeProvider _clock;
        private readonly ILogger<MoneyFlowService> _logger;
        private readonly NguonGioiThieu _gioiThieu;

        public MoneyFlowService(
            LedgerDbContext db,
            LedgerWriter writer,
            LedgerEventPublisher events,
            ISettings settings,
            TimeProvider clock,
            NguonGioiThieu gioiThieu,
            ILogger<MoneyFlowService> logger)
        {
            if (gioiThieu == null)
            {
                throw new ArgumentNullException(nameof(gioiThieu));
            }

            _gioiThieu = gioiThieu;

            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (writer == null)
            {
                throw new ArgumentNullException(nameof(writer));
            }

            if (events == null)
            {
                throw new ArgumentNullException(nameof(events));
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

            _db = db;
            _writer = writer;
            _events = events;
            _settings = settings;
            _clock = clock;
            _logger = logger;
        }

        // =====================================================================
        // NAP TIEN (FB-03)
        // =====================================================================

        public async Task NapTienAsync(DepositConfirmed p, CancellationToken ct)
        {
            Posting e = Postings.NapTien(p.IntentId, p.BusinessId, p.AmountVnd, p.Provider, _clock.GetUtcNow());
            bool moi = await _writer.GhiAsync(e, ct);

            if (moi)
            {
                _logger.LogInformation("Nap {Amount}d cho doanh nghiep {BusinessId}", p.AmountVnd, p.BusinessId);
            }
        }

        // =====================================================================
        // SAGA PUBLISH BUOC 2 (docs 3.4)
        // =====================================================================

        /// <summary>
        /// Du tien → giu ky quy + escrow.reserved. Thieu → escrow.rejected kem so
        /// cu the. Thieu tien la KET QUA NGHIEP VU binh thuong, khong phai loi —
        /// khong nem ngoai le (nem thi message quay vong vo ich roi vao DLQ).
        /// </summary>
        public async Task DatKyQuyAsync(ProjectPublishRequested p, Caller caller, CancellationToken ct)
        {
            // Khoa vi doanh nghiep: cac yeu cau ky quy cua CUNG doanh nghiep xep hang (ke ca event
            // giao lai cua cung du an), doanh nghiep khac chay song song.
            await _writer.KhoaTaiKhoanAsync(new List<string> { AccountCodes.BusinessAvailable(p.OwnerId) }, ct);

            if (await _db.Escrows.AnyAsync(x => x.ProjectId == p.ProjectId, ct))
            {
                _logger.LogInformation("Du an {ProjectId} da ky quy tu truoc — bo qua", p.ProjectId);
                return;
            }

            // Doc so du SAU khi khoa vi: khong giao dich nao chen vao giua
            // "doc thay du" va "tru tien" (VD-M-01).
            long kheDung = await _writer.SoDuAsync(AccountCodes.BusinessAvailable(p.OwnerId), ct);

            if (kheDung < p.EscrowAmountVnd)
            {
                _events.Phat(caller, new EscrowRejected
                {
                    ProjectId = p.ProjectId,
                    OwnerId = p.OwnerId,
                    Reason = "So du kha dung " + kheDung + "d, can ky quy " + p.EscrowAmountVnd + "d. Hay nap them tien.",
                });
                return;
            }

            DateTimeOffset bayGio = _clock.GetUtcNow();
            await _writer.GhiAsync(Postings.DatKyQuy(p.ProjectId, p.OwnerId, p.EscrowAmountVnd, bayGio), ct);
            ProjectEscrow kyQuy = ProjectEscrow.Tao(p.ProjectId, p.OwnerId, p.EscrowAmountVnd, bayGio);
            _db.Escrows.Add(kyQuy);

            _events.Phat(caller, new EscrowReserved { ProjectId = p.ProjectId, AmountVnd = p.EscrowAmountVnd });
        }

        /// <summary>
        /// project.published: chot so suat, thuong, phi (chan tra vuot ky quy, VD-M-03) va ngan sach cong
        /// link. Du an bat cong link thi bao gate-svc ngan sach ban dau.
        /// </summary>
        public async Task GhiDieuKhoanAsync(ProjectPublished p, Caller caller, CancellationToken ct)
        {
            ProjectEscrow? e = await _writer.KhoaKyQuyAsync(p.ProjectId, ct);
            if (e != null)
            {
                e.GhiDieuKhoan(p.Slots, p.RewardVnd, p.PlatformFeeVnd, p.AllowLinkGateway, p.GateBudgetVnd ?? 0);
            }
        }

        // =====================================================================
        // CONG LINK (P2)
        // =====================================================================

        /// <summary>
        /// click.validated: ky quy → sharer TREO + nen tang, chi trong phan ngan sach cong link
        /// (khong an vao tien danh cho labeler). Het ngan sach thi KHONG chi — la ket qua nghiep
        /// vu binh thuong (gate phuc vu theo ban sao co do tre), khong nem loi: chi bao lai
        /// ngan sach de gate ngung phuc vu.
        /// </summary>
        public async Task ChiTraCongLinkAsync(ClickValidated c, Caller caller, CancellationToken ct)
        {
            if (_settings.Chuoi(SettingKeys.LedgerGatePayoutMode) == "batched")
            {
                await XepHangCongLinkAsync(c, ct);
                return;
            }

            // Khoa ky quy du an: cac luot cua cung du an xep hang tren ngan sach cong link.
            ProjectEscrow? escrow = await _writer.KhoaKyQuyAsync(c.ProjectId, ct);

            if (await _db.Holds.AnyAsync(h => h.SourceId == c.ClickId && h.Kind == HoldKind.GateClick, ct))
            {
                _logger.LogInformation("Luot {ClickId} da chi tu truoc — bo qua", c.ClickId);
                return;
            }

            if (escrow == null)
            {
                throw new RuleViolationException("chua_ky_quy", "Dự án " + c.ProjectId + " chưa có ký quỹ — không chi được.");
            }

            long tong = checked(c.SharerAmountVnd + c.PlatformAmountVnd);
            if (escrow.NganSachCongConLai() < tong)
            {
                _logger.LogWarning(
                    "Du an {ProjectId} het ngan sach cong link (con {ConLai}d, can {Can}d) — khong chi luot {ClickId}",
                    c.ProjectId, escrow.NganSachCongConLai(), tong, c.ClickId);
                return;
            }

            DateTimeOffset bayGio = _clock.GetUtcNow();
            TimeSpan treo = _settings.ThoiGian(SettingKeys.LedgerHoldDuration);

            await _writer.GhiAsync(Postings.ChiTraCongLink(c.ClickId, c.ProjectId, c.SharerId, c.SharerAmountVnd, c.PlatformAmountVnd, bayGio), ct);
            escrow.TieuChoCongLink(tong);

            FundsHold hold = FundsHold.TaoChoCongLink(HoldKind.GateClick, c.ClickId, c.ProjectId, c.LinkId, c.SharerId, c.SharerAmountVnd, bayGio, treo);
            _db.Holds.Add(hold);
            _events.Phat(caller, new FundsHeld
            {
                HoldId = hold.Id,
                AnnotationId = c.ClickId,
                LabelerId = c.SharerId,
                AmountVnd = c.SharerAmountVnd,
                ReleaseAt = hold.ReleaseAt,
            });

            await ChiHoaHongAsync(c.SharerId, c.SharerAmountVnd, c.PlatformAmountVnd, c.ClickId, c.ProjectId, c.LinkId, treo, bayGio, caller, ct);
        }

        /// <summary>
        /// Che do batched: chi GHI luot vao hang doi — khong khoa tai khoan, khong ghi so. Day la
        /// toan bo viec cua duong nong; GateBatchWorker lo phan con lai.
        /// </summary>
        private async Task XepHangCongLinkAsync(ClickValidated c, CancellationToken ct)
        {
            if (await _db.GateClicks.AnyAsync(x => x.ClickId == c.ClickId, ct)
                || await _db.Holds.AnyAsync(h => h.SourceId == c.ClickId && h.Kind == HoldKind.GateClick, ct))
            {
                return;
            }

            _db.GateClicks.Add(GateClick.Tao(
                c.ClickId, c.LinkId, c.SharerId, c.ProjectId, c.SharerAmountVnd, c.PlatformAmountVnd, c.ValidatedAt, _clock.GetUtcNow()));
        }

        /// <summary>
        /// Gop MOT lo luot cong link dang cho (VD-M-08). Moi du an: nhan luot theo thu tu toi het
        /// ngan sach cong link, MOT posting cho ca lo, MOT khoan treo cho moi (sharer, link).
        /// Goi trong transaction cua worker. Tra ve so luot da xu ly.
        /// </summary>
        public async Task<int> ChiTheoLoAsync(int toiDa, Caller caller, CancellationToken ct)
        {
            // SKIP LOCKED: chay nhieu ban sao ledger thi moi ban gop mot lo khac nhau, khong luot nao chi hai lan.
            List<GateClick> lo = await _db.GateClicks
                .FromSqlRaw("SELECT * FROM gate_clicks WHERE state = 'Queued' ORDER BY received_at LIMIT {0} FOR UPDATE SKIP LOCKED", toiDa)
                .ToListAsync(ct);
            if (lo.Count == 0)
            {
                return 0;
            }

            Guid batchId = Guid.CreateVersion7();
            DateTimeOffset bayGio = _clock.GetUtcNow();
            TimeSpan treo = _settings.ThoiGian(SettingKeys.LedgerHoldDuration);

            // Khoa truoc moi tai khoan se cham, mot luot theo thu tu ma (tranh deadlock voi giao dich khac).
            List<string> taiKhoan = new List<string> { AccountCodes.PlatformFee };
            foreach (GateClick c in lo)
            {
                taiKhoan.Add(AccountCodes.ProjectEscrow(c.ProjectId));
                taiKhoan.Add(AccountCodes.LabelerPending(c.SharerId));
            }

            await _writer.KhoaTaiKhoanAsync(taiKhoan, ct);

            foreach (IGrouping<Guid, GateClick> theoDuAn in lo.GroupBy(x => x.ProjectId).OrderBy(g => g.Key))
            {
                ProjectEscrow? escrow = await _writer.KhoaKyQuyAsync(theoDuAn.Key, ct);
                long conLai = escrow == null ? 0 : escrow.NganSachCongConLai();

                Dictionary<Guid, long> theoSharer = new Dictionary<Guid, long>();
                Dictionary<(Guid, Guid), long[]> theoSharerLink = new Dictionary<(Guid, Guid), long[]>();
                long nenTang = 0;
                long tong = 0;

                foreach (GateClick c in theoDuAn)
                {
                    if (c.TongVnd > conLai - tong)
                    {
                        c.TuChoi(batchId, bayGio);
                        continue;
                    }

                    tong += c.TongVnd;
                    nenTang += c.PlatformAmountVnd;
                    long cu;
                    theoSharer[c.SharerId] = (theoSharer.TryGetValue(c.SharerId, out cu) ? cu : 0) + c.SharerAmountVnd;
                    long[]? sl;
                    if (!theoSharerLink.TryGetValue((c.SharerId, c.LinkId), out sl))
                    {
                        sl = new long[2];
                        theoSharerLink[(c.SharerId, c.LinkId)] = sl;
                    }

                    sl[0] += c.SharerAmountVnd;
                    sl[1] += c.PlatformAmountVnd;
                    c.DaChi(batchId, bayGio);
                }

                if (theoSharer.Count == 0 || escrow == null)
                {
                    continue;
                }

                await _writer.GhiAsync(Postings.ChiTraCongLinkLo(batchId, theoDuAn.Key, theoSharer, nenTang, bayGio), ct);
                escrow.TieuChoCongLink(tong);

                foreach (KeyValuePair<(Guid, Guid), long[]> sl in theoSharerLink)
                {
                    Guid khoaTreo = Guid.CreateVersion7();
                    FundsHold h = FundsHold.TaoChoCongLink(HoldKind.GateClick, khoaTreo, theoDuAn.Key, sl.Key.Item2, sl.Key.Item1, sl.Value[0], bayGio, treo);
                    _db.Holds.Add(h);
                    _events.Phat(caller, new FundsHeld
                    {
                        HoldId = h.Id,
                        AnnotationId = khoaTreo,
                        LabelerId = sl.Key.Item1,
                        AmountVnd = sl.Value[0],
                        ReleaseAt = h.ReleaseAt,
                    });
                    await ChiHoaHongAsync(sl.Key.Item1, sl.Value[0], sl.Value[1], khoaTreo, theoDuAn.Key, sl.Key.Item2, treo, bayGio, caller, ct);
                }
            }

            return lo.Count;
        }

        /// <summary>
        /// FS-08: nguoi gioi thieu huong link.referral_percent doanh thu cong link cua nguoi duoc
        /// moi — LAY TU PHAN NEN TANG, khong tru vao nguoi duoc moi. Chi tra khi nguoi duoc moi
        /// da tu kiem >= link.referral_min_earnings_vnd (VD-L-05: clone tu moi nhau khong co gi).
        /// </summary>
        private async Task ChiHoaHongAsync(
            Guid sharerId, long sharerAmount, long platformAmount, Guid nguon, Guid projectId, Guid linkId,
            TimeSpan treo, DateTimeOffset bayGio, Caller caller, CancellationToken ct)
        {
            int phanTram = _settings.SoNguyen(SettingKeys.LinkReferralPercent);
            if (phanTram <= 0)
            {
                return;
            }

            // Kien truc 3.32: quan he gioi thieu doc thang view v_referrals cua link-svc (khong ban sao). DB link loi →
            // nem ra: ca luot rollback, consumer / lo thu lai (khong bao gio tra thieu hoa hong im lang).
            Guid? nguoiGioiThieu = await _gioiThieu.NguoiGioiThieuAsync(sharerId, ct);
            if (!nguoiGioiThieu.HasValue)
            {
                return;
            }

            Guid referrerId = nguoiGioiThieu.Value;

            // Tong da kiem qua cong link (khoan dang treo + da giai phong, KHONG tinh khoan bi giu
            // lai vi vi pham), CHUA gom luot nay (chua SaveChanges).
            long daKiem = await _db.Holds
                .Where(h => h.LabelerId == sharerId && h.Kind == HoldKind.GateClick && h.State != HoldState.Withheld)
                .SumAsync(h => h.AmountVnd, ct);
            if (daKiem + sharerAmount < _settings.SoLon(SettingKeys.LinkReferralMinEarningsVnd))
            {
                return;
            }

            long hoaHong = Math.Min(sharerAmount * phanTram / 100, platformAmount);
            if (hoaHong <= 0)
            {
                return;
            }

            await _writer.GhiAsync(Postings.HoaHongGioiThieu(nguon, referrerId, hoaHong, bayGio), ct);
            FundsHold h = FundsHold.TaoChoCongLink(HoldKind.Referral, nguon, projectId, linkId, referrerId, hoaHong, bayGio, treo);
            _db.Holds.Add(h);
            _events.Phat(caller, new FundsHeld
            {
                HoldId = h.Id,
                AnnotationId = nguon,
                LabelerId = referrerId,
                AmountVnd = hoaHong,
                ReleaseAt = h.ReleaseAt,
            });
        }

        /// <summary>
        /// link.disabled vi vi pham (WithholdRevenue): moi khoan DANG TREO cua link (doanh thu
        /// sharer va hoa hong gioi thieu) chuyen sang platform:withheld. Khoan da giai phong thi
        /// khong thu hoi — chinh vi vay moi co thoi gian treo.
        /// </summary>
        public async Task GiuDoanhThuLinkAsync(LinkDisabled p, Caller caller, CancellationToken ct)
        {
            if (!p.WithholdRevenue)
            {
                return;
            }

            // Khoa cac khoan dang treo cua link: HoldReleaseWorker (SKIP LOCKED) bo qua chung, khong
            // giai phong mot khoan dang bi giu lai.
            List<FundsHold> ds = await _db.Holds
                .FromSqlRaw("SELECT * FROM holds WHERE link_id = {0} AND state = 'Held' ORDER BY id FOR UPDATE", p.LinkId)
                .ToListAsync(ct);

            DateTimeOffset bayGio = _clock.GetUtcNow();
            long tong = 0;
            foreach (FundsHold h in ds)
            {
                h.GiuLai(bayGio);
                await _writer.GhiAsync(Postings.GiuDoanhThu(h.Id, h.LabelerId, h.AmountVnd, bayGio), ct);
                tong = tong + h.AmountVnd;
            }

            if (ds.Count > 0)
            {
                _logger.LogWarning("Link {LinkId} vi pham: giu lai {So} khoan treo, {Tong}d", p.LinkId, ds.Count, tong);
            }
        }

        // =====================================================================
        // THUONG BAI DAT (docs 3.18, VD-M-15)
        // =====================================================================

        /// <summary>
        /// project.graded: moi bai DUOC THUONG (Rewarded — n bai dat giong da so nhat, quality-svc chon) nhan thuong cua
        /// mot suat — ky quy −(thuong + phi) → labeler +thuong (treo ledger.reward_hold), nen tang +phi; phat
        /// funds.held. Bai truot, va bai dat nhung het suat, khong nhan gi.
        ///
        /// Cac truong hop KHONG DUOC CHI (nem loi → thu lai → DLQ cho nguoi xem, VD-D-06 — khong bao gio
        /// nuot im lang vi day la tien cua nguoi lao dong):
        ///   - du an chua/khong ky quy, chua co dieu khoan (project.published), hoac ky quy da dong;
        ///   - da tra du so suat (VD-M-03);
        ///   - ky quy khong du (LedgerWriter chan bang UPDATE co dieu kien).
        /// </summary>
        public async Task ChiThuongDuAnAsync(ProjectGraded p, Caller caller, CancellationToken ct)
        {
            ProjectEscrow escrow = await KyQuyDeTraAsync(p.ProjectId, ct);

            // Mot giao dich ghi nhieu posting: khoa het tai khoan se cham MOT luot theo thu tu ma.
            List<string> taiKhoan = new List<string> { AccountCodes.ProjectEscrow(p.ProjectId), AccountCodes.PlatformFee };
            foreach (GradedAttempt a in p.Attempts.Where(x => x.Rewarded))
            {
                taiKhoan.Add(AccountCodes.LabelerPending(a.LabelerId));
                taiKhoan.Add(AccountCodes.LabelerAvailable(a.LabelerId));
            }

            await _writer.KhoaTaiKhoanAsync(taiKhoan, ct);

            int daTra = await DemBaiDaTraAsync(p.ProjectId, ct);
            int moi = 0;
            foreach (GradedAttempt a in p.Attempts.Where(x => x.Rewarded).OrderBy(x => x.AttemptId))
            {
                if (await ChiMotBaiAsync(escrow, a.AttemptId, a.LabelerId, daTra + moi, caller, ct))
                {
                    moi++;
                }
            }

            _logger.LogInformation("Du an {ProjectId}: tra thuong {Moi} bai dat (tong {Tong})", p.ProjectId, moi, daTra + moi);
            await DongNeuDaTraDuAsync(escrow, daTra + moi, caller, ct);
        }

        /// <summary>
        /// attempt.appeal_resolved: khieu nai ca bai duoc chap nhan VA con suat (project-svc xet duoi khoa du an —
        /// Rewarded) → tra thuong. Chap nhan ma het suat: bai thanh dat nhung khong co tien.
        /// </summary>
        public async Task ChiThuongKhieuNaiAsync(AttemptAppealResolved p, Caller caller, CancellationToken ct)
        {
            if (!p.Accepted || !p.Rewarded)
            {
                return;
            }

            ProjectEscrow escrow = await KyQuyDeTraAsync(p.ProjectId, ct);
            await _writer.KhoaTaiKhoanAsync(
                new List<string>
                {
                    AccountCodes.ProjectEscrow(p.ProjectId),
                    AccountCodes.PlatformFee,
                    AccountCodes.LabelerPending(p.LabelerId),
                    AccountCodes.LabelerAvailable(p.LabelerId),
                },
                ct);

            int daTra = await DemBaiDaTraAsync(p.ProjectId, ct);
            bool moi = await ChiMotBaiAsync(escrow, p.AttemptId, p.LabelerId, daTra, caller, ct);
            await DongNeuDaTraDuAsync(escrow, moi ? daTra + 1 : daTra, caller, ct);
        }

        /// <summary>
        /// Khoa ky quy cua du an (toi het transaction) roi kiem con tra thuong duoc khong. Moi viec tra
        /// thuong / dong ky quy cua CUNG du an xep hang tren hang nay: dem "so bai da tra" va kiem
        /// so suat khong bi giao dich khac chen ngang (VD-M-03).
        /// </summary>
        private async Task<ProjectEscrow> KyQuyDeTraAsync(Guid projectId, CancellationToken ct)
        {
            ProjectEscrow? escrow = await _writer.KhoaKyQuyAsync(projectId, ct);
            if (escrow == null)
            {
                throw new RuleViolationException("chua_ky_quy", "Dự án " + projectId + " chưa có ký quỹ — không trả thưởng được.");
            }

            if (!escrow.DaCoDieuKhoan)
            {
                // project.published chua toi (queue khac): thu lai sau.
                throw new RuleViolationException("chua_co_dieu_khoan", "Ký quỹ dự án " + projectId + " chưa có điều khoản thưởng.");
            }

            if (escrow.State == EscrowState.Closed)
            {
                throw new RuleViolationException("ky_quy_da_dong", "Ký quỹ dự án " + projectId + " đã trả về doanh nghiệp.");
            }

            return escrow;
        }

        /// <summary>Tra thuong MOT bai. false = bai da duoc tra tu truoc (event giao lai, VD-M-02).</summary>
        private async Task<bool> ChiMotBaiAsync(ProjectEscrow escrow, Guid attemptId, Guid labelerId, int daTra, Caller caller, CancellationToken ct)
        {
            if (await _db.Holds.AnyAsync(h => h.SourceId == attemptId && h.Kind == HoldKind.ProjectReward, ct))
            {
                _logger.LogInformation("Bai {AttemptId} da tra thuong tu truoc — bo qua (VD-M-02)", attemptId);
                return false;
            }

            if (escrow.VuotSoSuat(daTra))
            {
                throw new RuleViolationException(
                    "vuot_so_suat", "Dự án " + escrow.ProjectId + " đã trả " + daTra + " bài = số suất " + escrow.Slots + ".");
            }

            DateTimeOffset bayGio = _clock.GetUtcNow();
            await _writer.GhiAsync(Postings.ChiThuongBaiDat(attemptId, escrow.ProjectId, labelerId, escrow.RewardVnd, escrow.PlatformFeeVnd, bayGio), ct);

            TimeSpan treo = _settings.ThoiGian(SettingKeys.LedgerRewardHold);
            FundsHold hold = FundsHold.TaoChoBaiDat(attemptId, escrow.ProjectId, labelerId, escrow.RewardVnd, bayGio, treo);
            _db.Holds.Add(hold);

            _events.Phat(caller, new FundsHeld
            {
                HoldId = hold.Id,
                AnnotationId = attemptId,
                LabelerId = labelerId,
                AmountVnd = escrow.RewardVnd,
                ReleaseAt = hold.ReleaseAt,
            });

            // ledger.reward_hold = 0 (mac dinh): thuong vao so du kha dung NGAY.
            if (treo <= TimeSpan.Zero)
            {
                await GiaiPhongTreoAsync(hold, caller, ct);
            }

            return true;
        }

        private async Task DongNeuDaTraDuAsync(ProjectEscrow escrow, int soBaiDaTra, Caller caller, CancellationToken ct)
        {
            // Du an da ket thuc, ky quy dang cho tra not bai dat: tra du thi hoan phan con lai.
            if (escrow.DaChiDuDeDong(soBaiDaTra))
            {
                await DongVaHoanKyQuyAsync(escrow, escrow.ClosingIsCancel, caller, ct);
            }
        }

        /// <summary>So bai cua du an da duoc tra thuong — moi bai mot khoan treo (SaveChanges chua chay: cong them so vua tao).</summary>
        private Task<int> DemBaiDaTraAsync(Guid projectId, CancellationToken ct)
        {
            return _db.Holds.CountAsync(h => h.ProjectId == projectId && h.Kind == HoldKind.ProjectReward, ct);
        }

        /// <summary>Worker: giai phong MOT khoan treo den han. Goi trong transaction cua worker.</summary>
        public async Task GiaiPhongTreoAsync(FundsHold h, Caller caller, CancellationToken ct)
        {
            DateTimeOffset bayGio = _clock.GetUtcNow();
            h.GiaiPhong(bayGio);

            await _writer.GhiAsync(Postings.GiaiPhongTreo(h.Id, h.LabelerId, h.AmountVnd, bayGio), ct);

            _events.Phat(caller, new HoldExpired { HoldId = h.Id, LabelerId = h.LabelerId, AmountVnd = h.AmountVnd });
        }

        // =====================================================================
        // KET THUC DU AN
        // =====================================================================

        /// <summary>
        /// Huy / hoan thanh: tra TOAN BO so du ky quy con lai ve doanh nghiep. So du do lay tu CHINH tai
        /// khoan escrow:project (VD-M-10) — khong tinh lai tu thuong x so bai, nen khong the lech voi thuc
        /// te da chi.
        ///
        /// NHUNG chi khi da tra DU soBaiDat (project.completed mang so bai dat cuoi cung, ke ca khieu nai
        /// duoc chap nhan): project.graded / attempt.appeal_resolved va project.completed di cac QUEUE khac
        /// nhau, co the toi SAU. Hoan ngay thi tra thuong toi sau gap ky_quy_da_dong → DLQ, labeler dat ma
        /// khong bao gio duoc tra (TLA+ NC-B-01). Chua du → Closing: van tra cho bai dat, tra du thi hoan
        /// phan con lai. Huy du an chi duoc khi chua co bai nop nao → soBaiDat = 0.
        /// </summary>
        public async Task TraKyQuyAsync(Guid projectId, bool laHuy, int soBaiDat, Caller caller, CancellationToken ct)
        {
            ProjectEscrow? escrow = await _writer.KhoaKyQuyAsync(projectId, ct);
            if (escrow == null || escrow.State != EscrowState.Active)
            {
                // Huy luc con Nhap (chua tung ky quy), dang dong / da dong, hoac event giao lai.
                return;
            }

            int daTra = await DemBaiDaTraAsync(projectId, ct);
            if (daTra < soBaiDat)
            {
                escrow.BatDauDong(soBaiDat, laHuy);
                _logger.LogInformation(
                    "Du an {ProjectId} ket thuc nhung moi tra {DaTra}/{CanTra} bai dat — giu ky quy cho toi khi tra du",
                    projectId, daTra, soBaiDat);
                return;
            }

            await DongVaHoanKyQuyAsync(escrow, laHuy, caller, ct);
        }

        private async Task DongVaHoanKyQuyAsync(ProjectEscrow escrow, bool laHuy, Caller caller, CancellationToken ct)
        {
            Guid projectId = escrow.ProjectId;
            long conLai = await _writer.SoDuAsync(AccountCodes.ProjectEscrow(projectId), ct);
            DateTimeOffset bayGio = _clock.GetUtcNow();

            if (conLai > 0)
            {
                await _writer.GhiAsync(Postings.TraKyQuy(projectId, escrow.OwnerId, conLai, laHuy, bayGio), ct);
            }

            escrow.Dong(bayGio);

            if (laHuy)
            {
                _events.Phat(caller, new RefundIssued { ProjectId = projectId, OwnerId = escrow.OwnerId, AmountVnd = conLai });
            }
            else
            {
                _events.Phat(caller, new EscrowReleased { ProjectId = projectId, OwnerId = escrow.OwnerId, AmountVnd = conLai });
            }
        }

        // =====================================================================
        // KET QUA RUT TIEN tu payment-svc
        // =====================================================================

        public async Task HoanTatRutAsync(PayoutCompleted p, CancellationToken ct)
        {
            Withdrawal? w = await _writer.KhoaLenhRutAsync(p.WithdrawalId, ct);
            if (w == null)
            {
                throw new RuleViolationException("khong_co_lenh_rut", "Không tìm thấy lệnh rút " + p.WithdrawalId);
            }

            if (w.State != WithdrawalState.Requested)
            {
                return;
            }

            DateTimeOffset bayGio = _clock.GetUtcNow();
            w.HoanTat(bayGio);
            await _writer.GhiAsync(Postings.HoanTatRut(w.Id, w.NetVnd, p.Provider, bayGio), ct);
        }

        /// <summary>Cong that bai: chuyen NGUOC — tien ve lai labeler, ke ca thue da giu.</summary>
        public async Task ThatBaiRutAsync(PayoutFailed p, CancellationToken ct)
        {
            Withdrawal? w = await _writer.KhoaLenhRutAsync(p.WithdrawalId, ct);
            if (w == null)
            {
                throw new RuleViolationException("khong_co_lenh_rut", "Không tìm thấy lệnh rút " + p.WithdrawalId);
            }

            if (w.State != WithdrawalState.Requested)
            {
                return;
            }

            DateTimeOffset bayGio = _clock.GetUtcNow();
            w.ThatBai(p.Reason, bayGio);
            await _writer.GhiAsync(Postings.DaoRut(w.Id, w.LabelerId, w.NetVnd, w.TaxVnd, bayGio), ct);
        }
    }
}
