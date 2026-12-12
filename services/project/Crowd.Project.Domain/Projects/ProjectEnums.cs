namespace Crowd.Project.Domain.Projects
{
    /// <summary>
    /// Vong doi du an — muc 2.2 dac ta + saga ky quy muc 3.4 docs.
    ///
    ///   Draft ──publish──► PendingEscrow ──escrow.reserved──► PendingApproval ──duyet──► Running ⇄ Paused
    ///     ▲  │                  │                                  │                       │       │
    ///     │  │  escrow.rejected │     admin tu choi / huy gui duyet / qua han cho duyet     ▼       ▼
    ///     ◄──┼──────────────────┴──────────────────────────────────┘               Cancelled ◄── Completed
    ///        └── "Huy du an" (dong han) ────────────────────────────────────────────►  (chi tu Nhap / Tam dung)
    ///
    /// Tu choi / huy gui duyet / qua han cho duyet dua du an VE NHAP (khong con Cancelled) kem hoan ky quy — nguoi thue
    /// sua roi publish lai (lan gui duyet moi, ky quy moi). Xem kien truc 3.71.
    ///
    /// Luu thanh CHUOI trong database, khong phai so thu tu, nen them trang
    /// thai moi vao giua khong lam lech du lieu cu.
    /// </summary>
    public enum ProjectStatus
    {
        /// <summary>Nhap: nguoi thue dang cau hinh. Chi o day moi sua duoc.</summary>
        Draft,

        /// <summary>Da bam publish, cho ledger giu tien ky quy.</summary>
        PendingEscrow,

        /// <summary>Da ky quy, cho admin duyet (FM-02). Qua 72h thi tu huy.</summary>
        PendingApproval,

        /// <summary>Dang chay: labeler tham gia va nhan task.</summary>
        Running,

        /// <summary>Tam dung: ngung cap task, van giu ky quy.</summary>
        Paused,

        Completed,

        Cancelled,

        /// <summary>
        /// Dang cham (docs 3.18): da dong thu bai (het han / ket thuc som), quality-svc cham. Cham xong la chot
        /// ngay → Hoan thanh (khong con khieu nai — 12/2026).
        /// </summary>
        Grading,
    }

    /// <summary>
    /// Ai thay du an va vao bang cach nao. Moi che do deu con hai duong cua chu du an: moi
    /// truc tiep (POST /members, /members/batch) va ma moi (invite-codes).
    /// </summary>
    public enum ProjectVisibility
    {
        /// <summary>Moi labeler du dieu kien deu thay va tu tham gia (join / bai test dau vao).</summary>
        Public,

        /// <summary>Private pool (FP-05): khong hien trong danh sach, chi vao qua loi moi / ma moi.</summary>
        Private,

        /// <summary>
        /// Cong khai nhung CAN DUYET: labeler thay du an, gui don xin tham gia (co bai test thi
        /// lam dat moi thanh don, kem diem); chu du an duyet / tu choi tung don.
        /// </summary>
        Approval,
    }
}
