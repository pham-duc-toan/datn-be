using System;

namespace Crowd.Project.Domain.Search
{
    /// <summary>
    /// Mot dong hang doi dong bo index tim kiem (bang search_sync_queue, kien truc 3.62): "du an nay vua doi, can ghi lai
    /// len Elasticsearch". MOT dong moi du an — doi lien tiep chi tang Version.
    ///
    /// KHONG co khoa ngoai toi projects: du an bi xoa van phai xu ly de xoa tai lieu khoi index.
    /// Dong CHI duoc ghi / doi bang SQL (HangDoiTimKiem) cung transaction voi thay doi nghiep vu — entity nay chi de EF biet
    /// hinh dang bang (migration), khong ai nap / luu no qua change tracker.
    /// </summary>
    public sealed class MucDongBoTimKiem
    {
        private MucDongBoTimKiem()
        {
        }

        public Guid ProjectId { get; private set; }

        /// <summary>Tang moi lan du an doi. Worker ghi xong chi xoa dong neu Version van la ban da doc (khong mat thay doi xay ra trong luc ghi).</summary>
        public long Version { get; private set; }

        public DateTimeOffset ChangedAt { get; private set; }

        /// <summary>So lan ghi loi lien tiep (cum tim kiem sap...). Doi du an lai dat ve 0.</summary>
        public int Attempts { get; private set; }

        /// <summary>null = den han ngay. Worker dat tam vao tuong lai khi nhan dong (han nhan) hoac khi ghi loi (lui dan).</summary>
        public DateTimeOffset? NextAttemptAt { get; private set; }
    }
}
