using System;
using System.Threading;
using System.Threading.Tasks;

namespace Crowd.BuildingBlocks.Persistence.Jobs
{
    /// <summary>
    /// Code nghiep vu cua MOT loai viec nen. JobWorker da dat viec sang processing (commit) roi goi XuLyAsync trong
    /// mot scope moi — handler dung DbContext cua scope do, va TU chot viec:
    ///
    ///   - xong          → job.HoanTat(ketQua, ...) + SaveChanges (cung transaction voi du lieu nghiep vu, vd mau moi).
    ///   - loi nghiep vu → nem ViecNenLoiException (hoac tu goi job.Loi + SaveChanges): bao loi ngay, KHONG thu lai.
    ///   - loi ky thuat  → nem exception bat ky: worker thu lai voi gian cach lui dan, het jobs.max_attempts thi failed.
    ///
    /// Chay lai mot viec phai vo hai (ghi de cung khoa file, ma mau co dinh...): worker chet giua chung thi viec duoc
    /// lay lai sau jobs.lease.
    /// </summary>
    public interface IJobHandler
    {
        /// <summary>Gia tri cot kind ma handler nay xu ly.</summary>
        string Kind { get; }

        Task XuLyAsync(BackgroundJob job, CancellationToken ct);

        /// <summary>Viec het luot thu (failed vi loi ky thuat): don thu con lai (vd file ZIP trong kho).</summary>
        Task DonDepKhiHongAsync(BackgroundJob job, CancellationToken ct);
    }

    /// <summary>Loi nghiep vu cua viec nen — ly do hien cho nguoi dung, khong thu lai.</summary>
    public sealed class ViecNenLoiException : Exception
    {
        public ViecNenLoiException(string message)
            : base(message)
        {
        }
    }
}
