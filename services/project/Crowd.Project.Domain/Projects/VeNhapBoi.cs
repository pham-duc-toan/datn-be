namespace Crowd.Project.Domain.Projects
{
    /// <summary>
    /// Ai / cai gi dua du an tu Cho ky quy / Cho duyet ve NHAP (LabelingProject.ReturnedBy, va truong By cua event
    /// project.returned_to_draft — ba gia tri dau). Frontend dua vao do chon cau chu dau trang du an.
    /// </summary>
    public static class VeNhapBoi
    {
        /// <summary>Admin tu choi duyet — StatusReason la ly do admin ghi.</summary>
        public const string AdminTuChoi = "admin_rejected";

        /// <summary>Nguoi thue bam "Huy gui duyet".</summary>
        public const string NguoiThueRut = "owner_withdrew";

        /// <summary>Qua han cho duyet (worker tu dua ve).</summary>
        public const string QuaHanChoDuyet = "approval_expired";

        /// <summary>Ledger khong du tien ky quy (escrow.rejected) — chua giu dong nao, StatusReason la so du thieu.</summary>
        public const string KyQuyBiTuChoi = "escrow_rejected";
    }
}
