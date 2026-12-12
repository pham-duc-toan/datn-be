using System;

namespace Crowd.Project.Domain.Datasets
{
    /// <summary>
    /// Bo dem so FILE bi bo qua vi TRUNG noi dung (va cau hoi) voi mot cau da co cua du an (bang
    /// ingest_duplicate_counters, mot dong moi du an). File trung khong de lai cau nao — dong cau bi xoa, file tren kho
    /// cung xoa — nen day la cho DUY NHAT con dau vet de man Du lieu bao "bo qua 3 file trung". Chi cong don, khong tru.
    /// Khong nam trong bang du an: du an dung khoa lac quan (xmin), moi file trung ma cap nhat dong du an se lam chu du an
    /// dang sua gap xung dot.
    /// </summary>
    public sealed class DemFileTrung
    {
        private DemFileTrung()
        {
        }

        public Guid ProjectId { get; private set; }

        public int SkippedCount { get; private set; }

        public DateTimeOffset UpdatedAt { get; private set; }
    }
}
