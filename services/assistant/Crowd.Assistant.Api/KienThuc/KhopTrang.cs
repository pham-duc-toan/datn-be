using System;
using System.Collections.Generic;

namespace Crowd.Assistant.Api.KienThuc
{
    /// <summary>Ket qua khop duong dan trang (tu FE gui, vd "/du-an/3f2…?tab=thanh-vien") voi file kien thuc cua vai.</summary>
    public sealed class KetQuaKhop
    {
        /// <summary>Trang khop (mau dai nhat thang). null = khong khop / khong thuoc vai.</summary>
        public KienThucTrang? Trang { get; init; }

        /// <summary>Gia tri {id} trong duong dan neu mau co {id}.</summary>
        public Guid? Id { get; init; }

        /// <summary>Duong dan da bo query, vd "/admin/cai-dat".</summary>
        public string DuongDan { get; init; } = string.Empty;

        /// <summary>Cac cap khoa-gia tri tren query, theo thu tu xuat hien (da giai ma).</summary>
        public IReadOnlyList<KeyValuePair<string, string>> Query { get; init; } = new List<KeyValuePair<string, string>>();
    }

    /// <summary>Khop duong dan trang voi mau cua vai: bo query, "{id}" khop mot GUID, mau dai nhat thang (ke hoach chatbot 3.2).</summary>
    public static class KhopTrang
    {
        /// <summary>Trang lay cau hoi mau goi y: trang khop voi <paramref name="page"/>, khong khop (hoac khong gui page) thi trang tong quan cua vai.</summary>
        public static KienThucTrang TrangGoiY(KienThucVai vai, string? page)
        {
            if (vai == null)
            {
                throw new ArgumentNullException(nameof(vai));
            }

            KienThucTrang? trang = string.IsNullOrEmpty(page) ? null : Khop(vai, page).Trang;
            return trang ?? vai.TrangTongQuan;
        }

        public static KetQuaKhop Khop(KienThucVai vai, string? page)
        {
            if (vai == null)
            {
                throw new ArgumentNullException(nameof(vai));
            }

            string duongDan;
            string chuoiQuery;
            TachQuery(page, out duongDan, out chuoiQuery);
            List<KeyValuePair<string, string>> query = DocQuery(chuoiQuery);
            string[] doan = ChiaDoan(duongDan);

            KienThucTrang? tot = null;
            Guid? id = null;
            foreach (KienThucTrang t in vai.Trang)
            {
                Guid? idTrang;
                if (!KhopMau(ChiaDoan(t.DuongDan), doan, out idTrang))
                {
                    continue;
                }

                if (tot == null || t.DuongDan.Length > tot.DuongDan.Length)
                {
                    tot = t;
                    id = idTrang;
                }
            }

            return new KetQuaKhop { Trang = tot, Id = id, DuongDan = duongDan, Query = query };
        }

        /// <summary>
        /// Duong dan noi bo co phai mot trang co that cua vai khong (dung kiem the hanh dong: chi nhan "/..." khong phai "//...",
        /// khong co ky tu la, va khop mot mau trang cua vai).
        /// </summary>
        public static bool LaTrangCuaVai(KienThucVai vai, string? href)
        {
            if (vai == null)
            {
                throw new ArgumentNullException(nameof(vai));
            }

            if (string.IsNullOrEmpty(href) || href[0] != '/' || href.StartsWith("//", StringComparison.Ordinal) || href.Contains('\\', StringComparison.Ordinal))
            {
                return false;
            }

            foreach (char c in href)
            {
                if (char.IsControl(c) || c == ' ')
                {
                    return false;
                }
            }

            KetQuaKhop kq = Khop(vai, href);
            return kq.Trang != null;
        }

        private static void TachQuery(string? page, out string duongDan, out string query)
        {
            string p = page == null ? string.Empty : page;
            int thang = p.IndexOf('#');
            if (thang >= 0)
            {
                p = p.Substring(0, thang);
            }

            int hoi = p.IndexOf('?');
            if (hoi >= 0)
            {
                duongDan = p.Substring(0, hoi);
                query = p.Substring(hoi + 1);
            }
            else
            {
                duongDan = p;
                query = string.Empty;
            }

            if (duongDan.Length > 1)
            {
                duongDan = duongDan.TrimEnd('/');
            }
        }

        private static string[] ChiaDoan(string duongDan)
        {
            return duongDan.Split('/', StringSplitOptions.RemoveEmptyEntries);
        }

        private static bool KhopMau(string[] mau, string[] thuc, out Guid? id)
        {
            id = null;
            if (mau.Length != thuc.Length)
            {
                return false;
            }

            for (int i = 0; i < mau.Length; i++)
            {
                if (string.Equals(mau[i], "{id}", StringComparison.Ordinal))
                {
                    Guid g;
                    if (!Guid.TryParse(thuc[i], out g))
                    {
                        return false;
                    }

                    id = g;
                }
                else if (!string.Equals(mau[i], thuc[i], StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            return true;
        }

        private static List<KeyValuePair<string, string>> DocQuery(string query)
        {
            List<KeyValuePair<string, string>> kq = new List<KeyValuePair<string, string>>();
            if (query.Length == 0)
            {
                return kq;
            }

            foreach (string phan in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                int bang = phan.IndexOf('=');
                string khoa = bang >= 0 ? phan.Substring(0, bang) : phan;
                string giaTri = bang >= 0 ? phan.Substring(bang + 1) : string.Empty;
                kq.Add(new KeyValuePair<string, string>(GiaiMa(khoa), GiaiMa(giaTri)));
            }

            return kq;
        }

        private static string GiaiMa(string s)
        {
            try
            {
                return Uri.UnescapeDataString(s.Replace('+', ' '));
            }
            catch (UriFormatException)
            {
                return s;
            }
        }
    }
}
