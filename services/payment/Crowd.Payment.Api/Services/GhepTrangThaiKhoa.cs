using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Payment.Domain.Payouts;

namespace Crowd.Payment.Api.Services
{
    /// <summary>
    /// Ghep trang thai khoa tai khoan cua nguoi rut vao MOT TRANG lenh chi: mot truy van IN theo cac nguoi rut cua trang
    /// (khong N+1, khong quet bang nguoi dung). Doc khong duoc → trang thai de null, danh sach van tra.
    /// </summary>
    public static class GhepTrangThaiKhoa
    {
        /// <summary>
        /// Tra bang trang thai theo nguoi rut cua trang; null neu khong doc duoc nguon. Trang rong thi khong goi nguon.
        /// </summary>
        public static async Task<IReadOnlyDictionary<Guid, TrangThaiKhoaTaiKhoan>?> LayChoTrangAsync(
            IReadOnlyList<Payout> trang, INguonTrangThaiNguoiDung nguon, CancellationToken ct)
        {
            if (trang == null)
            {
                throw new ArgumentNullException(nameof(trang));
            }

            if (nguon == null)
            {
                throw new ArgumentNullException(nameof(nguon));
            }

            List<Guid> nguoiRut = trang.Select(p => p.LabelerId).Distinct().ToList();
            if (nguoiRut.Count == 0)
            {
                return new Dictionary<Guid, TrangThaiKhoaTaiKhoan>();
            }

            return await nguon.LayAsync(nguoiRut, ct);
        }

        /// <summary>
        /// Trang thai cua mot nguoi rut: bang null (khong doc duoc) hoac nguoi khong co trong view → null (khong ro).
        /// </summary>
        public static TrangThaiKhoaTaiKhoan? Tra(Guid nguoiRut, IReadOnlyDictionary<Guid, TrangThaiKhoaTaiKhoan>? bang)
        {
            if (bang == null)
            {
                return null;
            }

            TrangThaiKhoaTaiKhoan? t;
            if (bang.TryGetValue(nguoiRut, out t))
            {
                return t;
            }

            return null;
        }
    }
}
