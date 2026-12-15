using System;
using System.Collections.Generic;

namespace Crowd.Assistant.Api.KienThuc
{
    /// <summary>Kien thuc cua mot vai (mot file KienThuc/{business,labeler,admin}.json) — ke hoach chatbot muc 3.2.</summary>
    public sealed class KienThucVai
    {
        public string Vai { get; set; } = string.Empty;

        public string TongQuan { get; set; } = string.Empty;

        /// <summary>Danh sach trang cua vai. QUY UOC: muc DAU TIEN la trang tong quan (trang chu cua vai) — cau hoi mau mac dinh lay o do.</summary>
        public List<KienThucTrang> Trang { get; set; } = new List<KienThucTrang>();

        /// <summary>Trang tong quan cua vai (muc dau tien).</summary>
        public KienThucTrang TrangTongQuan
        {
            get { return Trang[0]; }
        }

        public KienThucTrang? TimTheoMa(string? ma)
        {
            if (ma == null)
            {
                return null;
            }

            foreach (KienThucTrang t in Trang)
            {
                if (string.Equals(t.Ma, ma, StringComparison.Ordinal))
                {
                    return t;
                }
            }

            return null;
        }
    }

    /// <summary>Mot trang cua FE: trang nay de lam gi, luat nghiep vu, cac tab, cau hoi mau.</summary>
    public sealed class KienThucTrang
    {
        /// <summary>Gia tri enum cua mo_trang / xem_huong_dan_trang (chu thuong, gach duoi).</summary>
        public string Ma { get; set; } = string.Empty;

        /// <summary>Mau khop duong dan (bo query); {id} khop mot GUID, vd "/du-an/{id}".</summary>
        public string DuongDan { get; set; } = string.Empty;

        public string Ten { get; set; } = string.Empty;

        public string NoiDung { get; set; } = string.Empty;

        /// <summary>Gia tri ?tab= → mo ta tab do. Rong = trang khong co tab.</summary>
        public Dictionary<string, string> Tab { get; set; } = new Dictionary<string, string>();

        /// <summary>null = trang khong gan voi mot doi tuong cu the.</summary>
        public KienThucDoiTuong? DoiTuong { get; set; }

        /// <summary>"du_an" neu {id} cua trang la ma mot du an: mo_trang dung ten du an de dung duong dan. null = khong.</summary>
        public string? LoaiDoiTuong { get; set; }

        public List<string> CongCuUuTien { get; set; } = new List<string>();

        public List<string> CauHoiMau { get; set; } = new List<string>();

        public bool CoId
        {
            get { return DuongDan.Contains("{id}", StringComparison.Ordinal); }
        }
    }

    /// <summary>API doc doi tuong dang mo (GET, bang token nguoi dung) va cac truong lay ra de dua vao loi dan.</summary>
    public sealed class KienThucDoiTuong
    {
        /// <summary>Dang "GET /projects/{id}".</summary>
        public string Api { get; set; } = string.Empty;

        public List<KienThucTruong> Truong { get; set; } = new List<KienThucTruong>();
    }

    public sealed class KienThucTruong
    {
        /// <summary>Ten thuoc tinh trong JSON tra ve (khong phan biet hoa thuong).</summary>
        public string Ten { get; set; } = string.Empty;

        /// <summary>Nhan tieng Viet dua vao loi dan.</summary>
        public string Nhan { get; set; } = string.Empty;

        /// <summary>chu | so | tien | ngay | trang_thai_du_an | trang_thai_bai_lam | trang_thai_khac.</summary>
        public string Kieu { get; set; } = "chu";
    }

    /// <summary>File kien thuc sai cau truc: dung khoi dong, thong bao ro file va cho sai.</summary>
    public sealed class KienThucException : Exception
    {
        public KienThucException(string message)
            : base(message)
        {
        }
    }
}
