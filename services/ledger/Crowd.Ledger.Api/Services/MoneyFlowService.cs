using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Settings;
using Crowd.Contracts.Gate;
using Crowd.Contracts.Ledger;
using Crowd.Contracts.Payment;
using Crowd.Contracts.Project;
using Crowd.Contracts.Quality;
using Crowd.Contracts.Tasking;
using Crowd.Ledger.Api.Helpers;
using Crowd.Ledger.Domain.Accounts;
using Crowd.Ledger.Domain.Common;
using Crowd.Ledger.Domain.Earnings;
using Crowd.Ledger.Domain.Escrows;
using Crowd.Ledger.Domain.GateClicks;
using Crowd.Ledger.Domain.Transfers;
using Crowd.Ledger.Domain.Withdrawals;
using Crowd.Ledger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Crowd.Ledger.Api.Services
{
    /// <summary>
    /// MOI dong tien do event gay ra — docs 3.3 thanh code. Duoc goi tu consumer
    /// (ben trong transaction cua IdempotencyGuard) va tu worker gop lo cong link.
    /// Kien truc 3.52: khong con treo tien — moi khoan thu vao thang so du kha dung.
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
                _logger.LogInformation("Nap {Amount}d cho nguoi thue {BusinessId}", p.AmountVnd, p.BusinessId);
            }
        }

        // =====================================================================
        // SAGA PUBLISH BUOC 2 (docs 3.4)
        // =====================================================================

        /// <summary>
        /// Du tien → giu ky quy + escrow.reserved. Thieu → escrow.rejected kem so
        /// cu the. Thieu tien la KET QUA NGHIEP VU binh thuong, khong phai loi —
        /// khong nem ngoai le (nem thi message quay vong vo ich roi vao DLQ).
        ///
        /// Ky quy theo (DU AN, LAN GUI DUYET) (kien truc 3.71). Event den o MOI thu tu deu dung:
        ///   - cung lan da co dong (event giao lai, hoac "bia mo" do project.returned_to_draft toi truoc) → bo qua;
        ///   - da co dong cua lan MOI HON (yeu cau cu toi muon) → bo qua: du an da gui lai, lan nay da bi rut;
        ///   - con ky quy dang giu cua lan CU HON → project chi gui lai sau khi lan cu da ve Nhap, nen
        ///     project.returned_to_draft cua lan cu dang tren duong: tra no ve vi truoc roi moi giu tien lan moi
        ///     (cung ket qua, du event kia toi truoc hay sau — toi sau thi thay dong Returned va bo qua).
        /// </summary>
        public async Task DatKyQuyAsync(ProjectPublishRequested p, Caller caller, CancellationToken ct)
        {
            // Khoa vi nguoi thue: cac yeu cau ky quy cua CUNG nguoi thue xep hang (ke ca event
            // giao lai cua cung du an), nguoi thue khac chay song song. project.returned_to_draft cung khoa hang nay truoc.
            await _writer.KhoaTaiKhoanAsync(new List<string> { AccountCodes.BusinessAvailable(p.OwnerId) }, ct);

            // Dong dang hieu luc khoa truoc, roi nap moi dong cua du an (it dong: moi lan gui mot dong) cho luat thuan quyet dinh.
            ProjectEscrow? lanCu = await _writer.KhoaKyQuyAsync(p.ProjectId, ct);
            List<ProjectEscrow> cacDong = await _db.Escrows.Where(x => x.ProjectId == p.ProjectId).ToListAsync(ct);

            ViecKhiYeuCauKyQuy viec = KyQuyTheoLan.KhiYeuCau(cacDong, p.SubmissionRound);
            if (viec == ViecKhiYeuCauKyQuy.BoQua)
            {
                _logger.LogInformation(
                    "Du an {ProjectId} lan gui {Round} da co ky quy (hoac da bi rut / da gui lai) — bo qua", p.ProjectId, p.SubmissionRound);
                return;
            }

            if (viec == ViecKhiYeuCauKyQuy.LanCuDaDuyet)
            {
                throw new RuleViolationException(
                    "ky_quy_lan_cu_dang_chay",
                    "Dự án " + p.ProjectId + " gửi duyệt lần " + p.SubmissionRound + " nhưng ký quỹ lần " + (lanCu == null ? 0 : lanCu.SubmissionRound) + " đã được duyệt / đã đóng.");
            }

            if (viec == ViecKhiYeuCauKyQuy.TraLanCuRoiGiu && lanCu != null)
            {
                _logger.LogInformation(
                    "Du an {ProjectId} gui lai lan {Round}: tra ky quy lan {LanCu} ve vi truoc (project.returned_to_draft dang toi)",
                    p.ProjectId, p.SubmissionRound, lanCu.SubmissionRound);
                await HoanVeNhapAsync(lanCu, caller, ct);
            }

            // Doc so du SAU khi khoa vi (va sau khi tra lan cu): khong giao dich nao chen vao giua
            // "doc thay du" va "tru tien" (VD-M-01).
            long kheDung = await _writer.SoDuAsync(AccountCodes.BusinessAvailable(p.OwnerId), ct);

            if (kheDung < p.EscrowAmountVnd)
            {
                _events.Phat(caller, new EscrowRejected
                {
                    ProjectId = p.ProjectId,
                    SubmissionRound = p.SubmissionRound,
                    OwnerId = p.OwnerId,
                    Reason = "Số dư khả dụng " + HoaDonRenderer.Tien(kheDung) + " đ, cần ký quỹ " + HoaDonRenderer.Tien(p.EscrowAmountVnd) + " đ. Hãy nạp thêm tiền.",
                });
                return;
            }

            DateTimeOffset bayGio = _clock.GetUtcNow();
            await _writer.GhiAsync(Postings.DatKyQuy(p.ProjectId, p.SubmissionRound, p.OwnerId, p.EscrowAmountVnd, bayGio), ct);
            ProjectEscrow kyQuy = ProjectEscrow.Tao(p.ProjectId, p.SubmissionRound, p.OwnerId, p.EscrowAmountVnd, bayGio);
            _db.Escrows.Add(kyQuy);

            _events.Phat(caller, new EscrowReserved { ProjectId = p.ProjectId, SubmissionRound = p.SubmissionRound, AmountVnd = p.EscrowAmountVnd });
        }

        /// <summary>
        /// project.returned_to_draft: du an ve Nhap (admin tu choi / nguoi thue huy gui duyet / qua han) → tra ky quy cua DUNG
        /// lan gui ve vi kha dung. Idempotent va dung o moi thu tu toi:
        ///   - dong cua lan nay dang giu tien (Active) → tra het so du ky quy, dong chuyen Returned;
        ///   - da Returned (event giao lai, hoac yeu cau ky quy lan sau da tra truoc) → khong lam gi;
        ///   - CHUA co dong nao (yeu cau ky quy cua lan nay chua toi) → ghi "bia mo" Returned; yeu cau toi sau bi bo qua
        ///     (DatKyQuyAsync), khong bao gio giu tien cho lan da bi rut;
        ///   - da Closing / Closed (du an da chay roi ket thuc) → khong the ve Nhap: bo qua kem canh bao.
        /// Khong phat RefundIssued: notification bao "da ve Nhap, ky quy da hoan" tu chinh project.returned_to_draft.
        /// </summary>
        public async Task TraVeNhapAsync(ProjectReturnedToDraft p, Caller caller, CancellationToken ct)
        {
            // Cung hang khoa voi DatKyQuyAsync: yeu cau ky quy va viec rut ve Nhap cua cung nguoi thue xep hang.
            await _writer.KhoaTaiKhoanAsync(new List<string> { AccountCodes.BusinessAvailable(p.OwnerId) }, ct);

            ProjectEscrow? e = await _writer.KhoaKyQuyTheoLanAsync(p.ProjectId, p.SubmissionRound, ct);
            switch (KyQuyTheoLan.KhiVeNhap(e))
            {
                case ViecKhiVeNhap.GhiBiaMo:
                    _db.Escrows.Add(ProjectEscrow.TaoDaRut(p.ProjectId, p.SubmissionRound, p.OwnerId, _clock.GetUtcNow()));
                    _logger.LogInformation(
                        "Du an {ProjectId} lan gui {Round} ve Nhap truoc khi ky quy toi — ghi bia mo, yeu cau ky quy se bi bo qua",
                        p.ProjectId, p.SubmissionRound);
                    break;

                case ViecKhiVeNhap.HoanVeNhap:
                    await HoanVeNhapAsync(e!, caller, ct);
                    break;

                case ViecKhiVeNhap.BoQuaCanhBao:
                    _logger.LogWarning(
                        "Du an {ProjectId} lan gui {Round} ve Nhap nhung ky quy da o trang thai {State} — bo qua",
                        p.ProjectId, p.SubmissionRound, e!.State);
                    break;

                default:
                    break;
            }
        }

        /// <summary>
        /// Tra toan bo so du ky quy cua mot lan gui ve vi kha dung nguoi thue (refund:{du an}:{lan}) va dong dong do Returned.
        /// Truoc khi gui duyet nay duoc duyet chua co dong nao ra khoi ky quy, nen so du = so da giu.
        /// </summary>
        private async Task HoanVeNhapAsync(ProjectEscrow e, Caller caller, CancellationToken ct)
        {
            long conLai = await _writer.SoDuAsync(AccountCodes.ProjectEscrow(e.ProjectId), ct);
            DateTimeOffset bayGio = _clock.GetUtcNow();

            if (conLai > 0)
            {
                await _writer.GhiAsync(Postings.TraKyQuy(e.ProjectId, e.SubmissionRound, e.OwnerId, conLai, true, bayGio), ct);
            }

            e.TraVeNhap(bayGio);
            _logger.LogInformation(
                "Du an {ProjectId} ve Nhap: da tra {ConLai}d ky quy lan {Round} ve vi nguoi thue", e.ProjectId, conLai, e.SubmissionRound);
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
        /// click.validated: ky quy → sharer (kha dung) + nen tang, chi trong phan ngan sach cong link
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

            if (await _db.Earnings.AnyAsync(h => h.SourceId == c.ClickId && h.Kind == EarningKind.GateClick, ct))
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

            await _writer.GhiAsync(Postings.ChiTraCongLink(c.ClickId, c.ProjectId, c.SharerId, c.SharerAmountVnd, c.PlatformAmountVnd, bayGio), ct);
            escrow.TieuChoCongLink(tong);

            GhiKhoanThu(Earning.ChoCongLink(EarningKind.GateClick, c.ClickId, c.ProjectId, c.LinkId, c.SharerId, c.SharerAmountVnd, bayGio), caller);

            await ChiHoaHongAsync(c.SharerId, c.SharerAmountVnd, c.PlatformAmountVnd, c.ClickId, c.ProjectId, c.LinkId, bayGio, caller, ct);
        }

        /// <summary>
        /// Che do batched: chi GHI luot vao hang doi — khong khoa tai khoan, khong ghi so. Day la
        /// toan bo viec cua duong nong; GateBatchWorker lo phan con lai.
        /// </summary>
        private async Task XepHangCongLinkAsync(ClickValidated c, CancellationToken ct)
        {
            if (await _db.GateClicks.AnyAsync(x => x.ClickId == c.ClickId, ct)
                || await _db.Earnings.AnyAsync(h => h.SourceId == c.ClickId && h.Kind == EarningKind.GateClick, ct))
            {
                return;
            }

            _db.GateClicks.Add(GateClick.Tao(
                c.ClickId, c.LinkId, c.SharerId, c.ProjectId, c.SharerAmountVnd, c.PlatformAmountVnd, c.ValidatedAt, _clock.GetUtcNow()));
        }

        /// <summary>
        /// Gop MOT lo luot cong link dang cho (VD-M-08). Moi du an: nhan luot theo thu tu toi het
        /// ngan sach cong link, MOT posting cho ca lo, MOT khoan thu cho moi (sharer, link).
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

            // Khoa truoc moi tai khoan se cham, mot luot theo thu tu ma (tranh deadlock voi giao dich khac).
            List<string> taiKhoan = new List<string> { AccountCodes.PlatformFee };
            foreach (GateClick c in lo)
            {
                taiKhoan.Add(AccountCodes.ProjectEscrow(c.ProjectId));
                taiKhoan.Add(AccountCodes.LabelerAvailable(c.SharerId));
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
                    Guid khoa = Guid.CreateVersion7();
                    GhiKhoanThu(Earning.ChoCongLink(EarningKind.GateClick, khoa, theoDuAn.Key, sl.Key.Item2, sl.Key.Item1, sl.Value[0], bayGio), caller);
                    await ChiHoaHongAsync(sl.Key.Item1, sl.Value[0], sl.Value[1], khoa, theoDuAn.Key, sl.Key.Item2, bayGio, caller, ct);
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
            DateTimeOffset bayGio, Caller caller, CancellationToken ct)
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

            // Tong da kiem qua cong link, CHUA gom luot nay (chua SaveChanges).
            long daKiem = await _db.Earnings
                .Where(h => h.LabelerId == sharerId && h.Kind == EarningKind.GateClick)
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
            GhiKhoanThu(Earning.ChoCongLink(EarningKind.Referral, nguon, projectId, linkId, referrerId, hoaHong, bayGio), caller);
        }

        /// <summary>Ghi chi muc khoan thu + bao funds.earned (cung transaction voi lan chuyen tien vao vi kha dung).</summary>
        private void GhiKhoanThu(Earning e, Caller caller)
        {
            _db.Earnings.Add(e);
            _events.Phat(caller, new FundsEarned
            {
                EarningId = e.Id,
                SourceId = e.SourceId,
                Kind = char.ToLowerInvariant(e.Kind.ToString()[0]) + e.Kind.ToString().Substring(1),
                LabelerId = e.LabelerId,
                ProjectId = e.ProjectId,
                AmountVnd = e.AmountVnd,
                EarnedAt = e.EarnedAt,
            });
        }

        // =====================================================================
        // THUONG BAI DAT (docs 3.18, VD-M-15)
        // =====================================================================

        /// <summary>
        /// project.graded: moi bai DUOC THUONG (Rewarded — n bai dat giong da so nhat, quality-svc chon) nhan thuong cua
        /// mot suat — ky quy −(thuong + phi) → labeler +thuong (kha dung ngay), nen tang +phi; phat
        /// funds.earned. Bai truot, va bai dat nhung het suat, khong nhan gi.
        ///
        /// Cac truong hop KHONG DUOC CHI (nem loi → thu lai → DLQ cho nguoi xem, VD-D-06 — khong bao gio
        /// nuot im lang vi day la tien cua nguoi lao dong):
        ///   - du an chua/khong ky quy, chua co dieu khoan (project.published), hoac ky quy da dong;
        ///   - da tra du so suat (VD-M-03);
        ///   - ky quy khong du (LedgerWriter chan bang UPDATE co dieu kien).
        /// </summary>
        public async Task ChiThuongDuAnAsync(ProjectGraded p, Caller caller, CancellationToken ct)
        {
            // Khong bai nao duoc thuong: khong co gi de tra. Cham xong la chot ngay (C20) nen project.completed co the toi TRUOC
            // va da hoan ky quy (so bai dat = 0) — kiem ky quy o day se thanh "ky quy da dong" gia. Hoan ky quy do
            // project.completed lo, ca hai thu tu toi deu dung.
            if (!p.Attempts.Any(x => x.Rewarded))
            {
                _logger.LogInformation("Du an {ProjectId}: khong bai nao duoc thuong — khong tra gi", p.ProjectId);
                return;
            }

            ProjectEscrow escrow = await KyQuyDeTraAsync(p.ProjectId, ct);

            // Mot giao dich ghi nhieu posting: khoa het tai khoan se cham MOT luot theo thu tu ma.
            List<string> taiKhoan = new List<string> { AccountCodes.ProjectEscrow(p.ProjectId), AccountCodes.PlatformFee };
            foreach (GradedAttempt a in p.Attempts.Where(x => x.Rewarded))
            {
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
            LedgerMetrics.GhiTraThuong(LedgerMetrics.KetQuaOk, moi);
            await DongNeuDaTraDuAsync(escrow, daTra + moi, caller, ct);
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
                throw new RuleViolationException("ky_quy_da_dong", "Ký quỹ dự án " + projectId + " đã trả về người thuê.");
            }

            return escrow;
        }

        /// <summary>Tra thuong MOT bai. false = bai da duoc tra tu truoc (event giao lai, VD-M-02).</summary>
        private async Task<bool> ChiMotBaiAsync(ProjectEscrow escrow, Guid attemptId, Guid labelerId, int daTra, Caller caller, CancellationToken ct)
        {
            if (await _db.Earnings.AnyAsync(h => h.SourceId == attemptId && h.Kind == EarningKind.ProjectReward, ct))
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
            GhiKhoanThu(Earning.ChoBaiDat(attemptId, escrow.ProjectId, labelerId, escrow.RewardVnd, bayGio), caller);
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

        /// <summary>So bai cua du an da duoc tra thuong — moi bai mot khoan thu (SaveChanges chua chay: cong them so vua tao).</summary>
        private Task<int> DemBaiDaTraAsync(Guid projectId, CancellationToken ct)
        {
            return _db.Earnings.CountAsync(h => h.ProjectId == projectId && h.Kind == EarningKind.ProjectReward, ct);
        }

        // =====================================================================
        // KET THUC DU AN
        // =====================================================================

        /// <summary>
        /// Huy / hoan thanh: tra TOAN BO so du ky quy con lai ve nguoi thue. So du do lay tu CHINH tai
        /// khoan escrow:project (VD-M-10) — khong tinh lai tu thuong x so bai, nen khong the lech voi thuc
        /// te da chi.
        ///
        /// NHUNG chi khi da tra DU soBaiDat (project.completed mang so bai duoc thuong cuoi cung):
        /// project.graded va project.completed di cac QUEUE khac nhau, nen thuong co the toi SAU. Hoan ngay thi tra thuong toi sau gap ky_quy_da_dong → DLQ, labeler dat ma
        /// khong bao gio duoc tra (TLA+ NC-B-01). Chua du → Closing: van tra cho bai dat, tra du thi hoan
        /// phan con lai. Huy du an chi duoc khi chua co bai nop nao → soBaiDat = 0.
        /// </summary>
        public async Task TraKyQuyAsync(Guid projectId, bool laHuy, int soBaiDat, Caller caller, CancellationToken ct)
        {
            ProjectEscrow? escrow = await _writer.KhoaKyQuyAsync(projectId, ct);
            if (escrow == null || escrow.State != EscrowState.Active)
            {
                // Huy luc con Nhap (chua tung ky quy, hoac ky quy da tra ve khi ve Nhap), dang dong / da dong, hoac event giao lai.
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
                await _writer.GhiAsync(Postings.TraKyQuy(projectId, escrow.SubmissionRound, escrow.OwnerId, conLai, laHuy, bayGio), ct);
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
            await _writer.GhiAsync(Postings.HoanTatRut(w.Id, w.AmountVnd, p.Provider, bayGio), ct);
        }

        /// <summary>Khong chuyen duoc: chuyen NGUOC — tien ve lai labeler.</summary>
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
            await _writer.GhiAsync(Postings.DaoRut(w.Id, w.LabelerId, w.AmountVnd, bayGio), ct);
        }
    }
}
