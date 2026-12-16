using System;
using System.Collections.Generic;
using System.Linq;
using Crowd.Project.Domain.Common;

namespace Crowd.Project.Domain.Attempts
{
    public enum AttemptState
    {
        /// <summary>Dang lam: giu mot suat, cau tra loi la ban nhap, quay lai / bo qua cau tuy y.</summary>
        InProgress,

        /// <summary>Da nop CA BAI — khong sua duoc nua; cho du an ket thuc de cham.</summary>
        Submitted,

        /// <summary>Het thoi gian giu bai (hoac du an dong thu bai) ma chua nop — bai bi huy, khong tinh vao thu bai.</summary>
        Expired,

        /// <summary>Labeler tu bo bai, roi / bi go khoi du an, tai khoan bi khoa, hoac du an bi huy — bai bi huy, khong tinh vao thu bai. (Bi chan: xem VoidedByOwner.)</summary>
        Cancelled,

        /// <summary>
        /// Chu du an CHAN labeler khi du an chua ket thuc (Dang chay / Tam dung): moi bai cua nguoi do — dang lam LAN da nop —
        /// bi huy, KHONG duoc tinh (khong gui cham, khong so da so, khong thuong). Chua tra tien truoc luc cham nen khong
        /// hoan gi (kien truc 3.68). Khac Cancelled: bai da nop cung bi huy.
        /// </summary>
        VoidedByOwner,
    }

    /// <summary>
    /// AGGREGATE: mot BAI LAM ca du an (docs 3.18). Labeler bat dau → giu mot suat → lam het cac cau
    /// (cau that + cau vang tron, thu tu xao rieng moi bai), duoc quay lai / bo qua, server tu luu
    /// nhap → nop CA BAI mot lan. Du an dong thu bai thi quality-svc cham; ket qua cham la CUOI CUNG
    /// (khong con khieu nai — 12/2026).
    ///
    /// Moi thay doi xay ra khi DANG GIU KHOA DONG (SELECT ... FOR UPDATE) — service lo khoa, entity
    /// lo luat.
    ///
    /// Nhap (cau dang lam do) chi nam o localStorage cua frontend; luc nop ca bai gui len mot lan: cau that vao
    /// annotations, cau vang vao GoldAnswersJson. AnsweredCount chup so cau da tra loi luc nop (identity cong vao
    /// so nhan duoc duyet khi bai dat). Lich su bai dung lai tu chinh cac cot o day (LichSuBai).
    /// </summary>
    public sealed class Attempt
    {
        private List<Guid> _questionOrder;

        private Attempt()
        {
            _questionOrder = new List<Guid>();
        }

        public Guid Id { get; private set; }

        public Guid ProjectId { get; private set; }

        public Guid LabelerId { get; private set; }

        public AttemptState State { get; private set; }

        public DateTimeOffset StartedAt { get; private set; }

        /// <summary>Het han giu bai (khong qua han chot du an). Tam dung du an thi duoc cong bu.</summary>
        public DateTimeOffset ExpiresAt { get; private set; }

        public DateTimeOffset? SubmittedAt { get; private set; }

        /// <summary>Luc ket thuc KHONG nop (het han, bo, bi huy).</summary>
        public DateTimeOffset? EndedAt { get; private set; }

        /// <summary>Thu tu cau hoi cua bai nay (mau that + mau vang kiem tra, da xao).</summary>
        public IReadOnlyList<Guid> QuestionOrder
        {
            get { return _questionOrder; }
        }

        /// <summary>So cau vang trong bai / so cau vang tra loi dung (cham luc nop).</summary>
        public int GoldTotal { get; private set; }

        public int GoldCorrect { get; private set; }

        /// <summary>So cau DA TRA LOI luc nop (ca cau that lan cau vang). null = chua nop.</summary>
        public int? AnsweredCount { get; private set; }

        /// <summary>
        /// Cau tra loi cua CAU VANG luc nop: {"sampleId": {...nhan...}}. Khong vao kho nhan (annotations) —
        /// chi de labeler xem lai bai va admin doi chieu (ho so gian lan). null = chua nop / khong co cau vang.
        /// </summary>
        public string? GoldAnswersJson { get; private set; }

        /// <summary>
        /// Cau vang labeler lam DUNG luc nop (cham ngay luc nop, cung luat bai test dau vao) — de labeler xem lai bai
        /// sau khi cham biet cau vang nao dung / sai ma khong lo dap an vang (kien truc 3.45). null = bai nop truoc khi
        /// co cot nay (doc lai thi cham lai theo nguong hien tai) / chua nop.
        /// </summary>
        public List<Guid>? GoldCorrectSampleIds { get; private set; }

        public string? ClientIp { get; private set; }

        public string? DeviceId { get; private set; }

        // ---- Ket qua cham (project.graded) ----

        public int? ComparableCount { get; private set; }

        public int? MatchedCount { get; private set; }

        public int? AgreementPercent { get; private set; }

        /// <summary>null = chua cham.</summary>
        public bool? Passed { get; private set; }

        /// <summary>
        /// Duoc tra thuong (10/2026): so suat n = so nguoi DUOC THUONG — n bai DAT giong da so nhat (quality-svc chon, 3.38).
        /// Bai dat nop muon hon van "dat" (nhan vao ket qua) nhung het suat thuong. Du an bat lap suat trong thi
        /// bai CHUA dat cung co the duoc thuong (suat con trong, quality-svc chon). null = chua cham.
        /// </summary>
        public bool? Rewarded { get; private set; }

        public DateTimeOffset? GradedAt { get; private set; }

        public bool DangLam
        {
            get { return State == AttemptState.InProgress; }
        }

        /// <summary>Ket qua cuoi: dat chat luong (ket qua cham la cuoi cung, khong con khieu nai). Tien thuong xem DuocThuong.</summary>
        public bool DatCuoiCung
        {
            get { return Passed == true; }
        }

        /// <summary>Duoc tra thuong (trong n suat; du an bat lap suat trong thi bai chua dat cung co the duoc thuong).</summary>
        public bool DuocThuong
        {
            get { return Rewarded == true; }
        }

        /// <param name="cauHoi">Mau that + mau vang kiem tra, DA XAO theo thu tu rieng cua bai nay.</param>
        /// <param name="hetHan">Luc het han giu bai (service da cat theo han chot du an).</param>
        public static Attempt BatDau(Guid projectId, Guid labelerId, IReadOnlyList<Guid> cauHoi, DateTimeOffset luc, DateTimeOffset hetHan)
        {
            if (cauHoi == null)
            {
                throw new ArgumentNullException(nameof(cauHoi));
            }

            if (cauHoi.Count == 0)
            {
                throw new RuleViolationException("du_an_chua_co_cau_hoi", "Dự án chưa có câu hỏi nào.");
            }

            if (hetHan <= luc)
            {
                throw new RuleViolationException("da_qua_deadline", "Dự án đã quá hạn chót.");
            }

            Attempt a = new Attempt();
            a.Id = Guid.CreateVersion7();
            a.ProjectId = projectId;
            a.LabelerId = labelerId;
            a.State = AttemptState.InProgress;
            a.StartedAt = luc;
            a.ExpiresAt = hetHan;
            a._questionOrder = new List<Guid>(cauHoi);
            return a;
        }

        public bool CoCauHoi(Guid sampleId)
        {
            return _questionOrder.Contains(sampleId);
        }

        /// <summary>Con lam (luu nhap / nop) duoc khong — dang lam va chua het han.</summary>
        public void KiemConLamDuoc(DateTimeOffset luc)
        {
            if (State == AttemptState.Submitted)
            {
                throw new RuleViolationException("bai_da_nop", "Bài đã nộp, không sửa được nữa.");
            }

            if (State == AttemptState.VoidedByOwner)
            {
                throw new RuleViolationException(
                    "bai_bi_huy_do_chan", "Bạn đã bị chủ dự án chặn khỏi dự án này — bài làm đã bị huỷ và không được tính.");
            }

            if (State != AttemptState.InProgress)
            {
                throw new RuleViolationException("bai_da_ket_thuc", "Bài làm đã kết thúc (" + State + ").");
            }

            if (luc >= ExpiresAt)
            {
                throw new RuleViolationException("bai_da_het_han", "Đã hết thời gian giữ bài.");
            }
        }

        /// <summary>Nop CA BAI. Cau vang da cham boi service (Crowd.Labeling, cung luat bai test dau vao).</summary>
        /// <param name="soCauDaTraLoi">So cau co cau tra loi (that + vang).</param>
        /// <param name="cauTraLoiVangJson">{"sampleId": nhan} cua cac cau vang da tra loi; null = khong co.</param>
        /// <param name="cauVangDung">Cau vang lam dung; null = khong ghi (giu nhu cu).</param>
        public void Nop(
            int soCauVang, int soCauVangDung, int soCauDaTraLoi, string? cauTraLoiVangJson, string? ip, string? thietBi, DateTimeOffset luc,
            IReadOnlyCollection<Guid>? cauVangDung = null)
        {
            KiemConLamDuoc(luc);

            if (soCauVang < 0 || soCauVangDung < 0 || soCauVangDung > soCauVang)
            {
                throw new ArgumentOutOfRangeException(nameof(soCauVangDung));
            }

            if (soCauDaTraLoi < 0 || soCauDaTraLoi > _questionOrder.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(soCauDaTraLoi));
            }

            State = AttemptState.Submitted;
            SubmittedAt = luc;
            GoldTotal = soCauVang;
            GoldCorrect = soCauVangDung;
            AnsweredCount = soCauDaTraLoi;
            GoldAnswersJson = cauTraLoiVangJson;
            GoldCorrectSampleIds = cauVangDung == null ? null : cauVangDung.ToList();
            ClientIp = ip;
            DeviceId = thietBi;
        }

        /// <summary>Het han giu bai / du an dong thu bai khi chua nop. Bai da ket thuc thi khong lam gi.</summary>
        public bool HetHan(DateTimeOffset luc)
        {
            if (State != AttemptState.InProgress)
            {
                return false;
            }

            State = AttemptState.Expired;
            EndedAt = luc;
            return true;
        }

        /// <summary>Tu bo bai, roi / bi go khoi du an, du an bi huy. Bai da nop thi giu nguyen. (Bi chan: xem HuyDoChuChan.)</summary>
        public bool Huy(DateTimeOffset luc)
        {
            if (State != AttemptState.InProgress)
            {
                return false;
            }

            State = AttemptState.Cancelled;
            EndedAt = luc;
            return true;
        }

        /// <summary>
        /// Chu du an chan labeler luc du an chua ket thuc: huy bai DANG LAM (huyBaiDaNop = false — du an dang cham / da ket
        /// thuc khong goi ham nay) HOAC ca bai DA NOP (huyBaiDaNop = true). Bai da cham (co ket qua) khong bao gio bi huy.
        /// Tra true neu bai vua doi trang thai; bai da huy / het han / bo → false (giao lai khong doi).
        /// Giu nguyen SubmittedAt va cau tra loi: lich su van noi bai da nop luc nao, roi bi huy luc nao.
        /// </summary>
        public bool HuyDoChuChan(bool huyBaiDaNop, DateTimeOffset luc)
        {
            if (GradedAt.HasValue)
            {
                return false;
            }

            bool huyDuoc = State == AttemptState.InProgress || (huyBaiDaNop && State == AttemptState.Submitted);
            if (!huyDuoc)
            {
                return false;
            }

            State = AttemptState.VoidedByOwner;
            EndedAt = luc;
            return true;
        }

        /// <summary>Du an tiep tuc sau tam dung: cong bu thoi gian tam dung (khong qua han chot).</summary>
        public void CongBuThoiGian(TimeSpan them, DateTimeOffset hanChot)
        {
            if (State != AttemptState.InProgress || them <= TimeSpan.Zero)
            {
                return;
            }

            DateTimeOffset moi = ExpiresAt + them;
            ExpiresAt = moi < hanChot ? moi : hanChot;
        }

        /// <summary>project.graded: ghi ket qua. Giao lai cung ket qua → khong doi.</summary>
        /// <param name="duocThuong">Bai chua dat van co the duoc thuong khi du an bat lap suat trong.</param>
        public void GhiKetQua(int soSoDuoc, int soGiong, int phanTram, bool dat, bool duocThuong, DateTimeOffset luc)
        {
            if (State != AttemptState.Submitted)
            {
                throw new RuleViolationException("bai_chua_nop", "Chỉ chấm bài đã nộp.");
            }

            if (GradedAt.HasValue)
            {
                return;
            }

            ComparableCount = soSoDuoc;
            MatchedCount = soGiong;
            AgreementPercent = phanTram;
            Passed = dat;
            Rewarded = duocThuong;
            GradedAt = luc;
        }
    }
}
