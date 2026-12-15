using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Crowd.Assistant.Api.KienThuc
{
    /// <summary>
    /// Kien thuc theo vai, nap MOT LAN luc khoi dong vao RAM (ke hoach chatbot 3.2). File sai cau truc → <see cref="KienThucException"/>
    /// co ten file + dong, host dung khoi dong (khong de chay voi kien thuc hong roi tra loi sai).
    /// </summary>
    public sealed class KienThucStore
    {
        public static readonly string[] CacVai = new string[] { "business", "labeler", "admin" };

        private static readonly Regex MaHopLe = new Regex("^[a-z][a-z0-9_]*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly string[] KieuHopLe = new string[] { "chu", "so", "tien", "ngay", "trang_thai_du_an", "trang_thai_bai_lam" };
        private static readonly JsonSerializerOptions DocOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };

        private readonly Dictionary<string, KienThucVai> _theoVai;

        private KienThucStore(Dictionary<string, KienThucVai> theoVai)
        {
            _theoVai = theoVai;
        }

        /// <summary>Kien thuc cua mot vai; vai la (khong phai business / labeler / admin) → null.</summary>
        public KienThucVai? TheoVai(string role)
        {
            KienThucVai? v;
            return _theoVai.TryGetValue(role, out v) ? v : null;
        }

        /// <summary>
        /// Nap ba file {business,labeler,admin}.json trong <paramref name="thuMuc"/>.
        /// <paramref name="congCuTheoVai"/>: ten cong cu hop le cua tung vai, de bat loi go sai trong congCuUuTien ngay luc khoi dong.
        /// </summary>
        public static KienThucStore Nap(string thuMuc, IReadOnlyDictionary<string, IReadOnlyCollection<string>> congCuTheoVai)
        {
            if (thuMuc == null)
            {
                throw new ArgumentNullException(nameof(thuMuc));
            }

            if (congCuTheoVai == null)
            {
                throw new ArgumentNullException(nameof(congCuTheoVai));
            }

            Dictionary<string, KienThucVai> kq = new Dictionary<string, KienThucVai>(StringComparer.Ordinal);
            foreach (string vai in CacVai)
            {
                string tenFile = "KienThuc/" + vai + ".json";
                string duongDan = Path.Combine(thuMuc, vai + ".json");
                if (!File.Exists(duongDan))
                {
                    throw new KienThucException(tenFile + ": không tìm thấy file (tìm ở " + duongDan + ").");
                }

                string text = File.ReadAllText(duongDan, Encoding.UTF8);
                IReadOnlyCollection<string>? congCu;
                if (!congCuTheoVai.TryGetValue(vai, out congCu))
                {
                    congCu = new List<string>();
                }

                kq[vai] = DocVaKiem(tenFile, text, vai, congCu);
            }

            return new KienThucStore(kq);
        }

        /// <summary>Doc + kiem mot file (cong khai de test kiem tung loi, khong can ghi file).</summary>
        public static KienThucVai DocVaKiem(string tenFile, string text, string vaiMongDoi, IReadOnlyCollection<string> congCuHopLe)
        {
            KienThucVai? v;
            try
            {
                v = JsonSerializer.Deserialize<KienThucVai>(text, DocOptions);
            }
            catch (JsonException ex)
            {
                long dong = ex.LineNumber.HasValue ? ex.LineNumber.Value + 1 : 1;
                throw new KienThucException(tenFile + " (dòng " + dong + "): JSON sai cấu trúc — " + ex.Message);
            }

            if (v == null)
            {
                throw new KienThucException(tenFile + " (dòng 1): file rỗng.");
            }

            Kiem(tenFile, text, v, vaiMongDoi, congCuHopLe);
            return v;
        }

        private static void Kiem(string tenFile, string text, KienThucVai v, string vaiMongDoi, IReadOnlyCollection<string> congCuHopLe)
        {
            if (!string.Equals(v.Vai, vaiMongDoi, StringComparison.Ordinal))
            {
                throw Loi(tenFile, text, -1, "\"vai\" phải là \"" + vaiMongDoi + "\" (đang là \"" + v.Vai + "\").");
            }

            if (string.IsNullOrWhiteSpace(v.TongQuan))
            {
                throw Loi(tenFile, text, -1, "thiếu \"tongQuan\".");
            }

            if (v.Trang == null || v.Trang.Count == 0)
            {
                throw Loi(tenFile, text, -1, "\"trang\" phải có ít nhất một trang (trang đầu tiên là trang tổng quan của vai).");
            }

            HashSet<string> maDaCo = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> duongDanDaCo = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < v.Trang.Count; i++)
            {
                KienThucTrang t = v.Trang[i];
                string nhan = "trang[" + i + "]" + (string.IsNullOrEmpty(t.Ma) ? string.Empty : " (ma \"" + t.Ma + "\")");

                if (!MaHopLe.IsMatch(t.Ma))
                {
                    throw Loi(tenFile, text, i, nhan + ": \"ma\" phải là chữ thường + gạch dưới (vd cai_dat).");
                }

                if (!maDaCo.Add(t.Ma))
                {
                    throw Loi(tenFile, text, i, nhan + ": \"ma\" bị trùng.");
                }

                KiemDuongDan(tenFile, text, i, nhan, t, duongDanDaCo);

                if (string.IsNullOrWhiteSpace(t.Ten))
                {
                    throw Loi(tenFile, text, i, nhan + ": thiếu \"ten\".");
                }

                if (string.IsNullOrWhiteSpace(t.NoiDung))
                {
                    throw Loi(tenFile, text, i, nhan + ": thiếu \"noiDung\".");
                }

                if (t.Tab == null)
                {
                    t.Tab = new Dictionary<string, string>();
                }

                foreach (KeyValuePair<string, string> tab in t.Tab)
                {
                    if (string.IsNullOrWhiteSpace(tab.Key) || string.IsNullOrWhiteSpace(tab.Value))
                    {
                        throw Loi(tenFile, text, i, nhan + ": mỗi mục trong \"tab\" phải có tên tab và mô tả không rỗng.");
                    }
                }

                KiemDoiTuong(tenFile, text, i, nhan, t);

                if (t.CongCuUuTien == null)
                {
                    t.CongCuUuTien = new List<string>();
                }

                foreach (string cc in t.CongCuUuTien)
                {
                    if (!Chua(congCuHopLe, cc))
                    {
                        throw Loi(tenFile, text, i, nhan + ": công cụ ưu tiên \"" + cc + "\" không có trong bộ công cụ của vai.");
                    }
                }

                if (t.CauHoiMau == null || t.CauHoiMau.Count < 1 || t.CauHoiMau.Count > 5)
                {
                    throw Loi(tenFile, text, i, nhan + ": \"cauHoiMau\" phải có từ 1 đến 5 câu (nên 2–3).");
                }

                foreach (string c in t.CauHoiMau)
                {
                    if (string.IsNullOrWhiteSpace(c) || c.Length > 120)
                    {
                        throw Loi(tenFile, text, i, nhan + ": câu hỏi mẫu không được rỗng hoặc dài quá 120 ký tự.");
                    }
                }
            }
        }

        private static void KiemDuongDan(string tenFile, string text, int i, string nhan, KienThucTrang t, HashSet<string> daCo)
        {
            if (string.IsNullOrEmpty(t.DuongDan) || t.DuongDan[0] != '/' || t.DuongDan.Contains('?', StringComparison.Ordinal) || t.DuongDan.Contains(' ', StringComparison.Ordinal))
            {
                throw Loi(tenFile, text, i, nhan + ": \"duongDan\" phải bắt đầu bằng / và không có query hay khoảng trắng.");
            }

            if (t.DuongDan.Length > 1 && t.DuongDan.EndsWith('/'))
            {
                throw Loi(tenFile, text, i, nhan + ": \"duongDan\" không được kết thúc bằng /.");
            }

            foreach (string doan in t.DuongDan.Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                if (doan.Contains('{', StringComparison.Ordinal) && !string.Equals(doan, "{id}", StringComparison.Ordinal))
                {
                    throw Loi(tenFile, text, i, nhan + ": chỉ được dùng {id} nguyên một đoạn của đường dẫn.");
                }
            }

            if (!daCo.Add(t.DuongDan))
            {
                throw Loi(tenFile, text, i, nhan + ": \"duongDan\" bị trùng với trang khác.");
            }
        }

        private static void KiemDoiTuong(string tenFile, string text, int i, string nhan, KienThucTrang t)
        {
            if (t.LoaiDoiTuong != null && !string.Equals(t.LoaiDoiTuong, "du_an", StringComparison.Ordinal))
            {
                throw Loi(tenFile, text, i, nhan + ": \"loaiDoiTuong\" chỉ nhận \"du_an\" hoặc bỏ trống.");
            }

            if (t.LoaiDoiTuong != null && !t.CoId)
            {
                throw Loi(tenFile, text, i, nhan + ": có \"loaiDoiTuong\" thì \"duongDan\" phải có {id}.");
            }

            if (t.DoiTuong == null)
            {
                return;
            }

            if (!t.CoId)
            {
                throw Loi(tenFile, text, i, nhan + ": có \"doiTuong\" thì \"duongDan\" phải có {id}.");
            }

            if (t.DoiTuong.Api == null || !t.DoiTuong.Api.StartsWith("GET /", StringComparison.Ordinal) || !t.DoiTuong.Api.Contains("{id}", StringComparison.Ordinal))
            {
                throw Loi(tenFile, text, i, nhan + ": \"doiTuong.api\" phải có dạng \"GET /duong-dan/{id}\".");
            }

            if (t.DoiTuong.Truong == null || t.DoiTuong.Truong.Count == 0)
            {
                throw Loi(tenFile, text, i, nhan + ": \"doiTuong.truong\" phải có ít nhất một trường.");
            }

            foreach (KienThucTruong f in t.DoiTuong.Truong)
            {
                if (string.IsNullOrWhiteSpace(f.Ten) || string.IsNullOrWhiteSpace(f.Nhan))
                {
                    throw Loi(tenFile, text, i, nhan + ": mỗi trường của \"doiTuong\" phải có \"ten\" và \"nhan\".");
                }

                if (Array.IndexOf(KieuHopLe, f.Kieu) < 0)
                {
                    throw Loi(tenFile, text, i, nhan + ": \"kieu\" của trường \"" + f.Ten + "\" phải là một trong: " + string.Join(", ", KieuHopLe) + ".");
                }
            }
        }

        private static bool Chua(IReadOnlyCollection<string> ds, string ten)
        {
            foreach (string s in ds)
            {
                if (string.Equals(s, ten, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>chiSoTrang &lt; 0 = loi cap file (dong 1); nguoc lai = dong cua khoa "ma" thu chiSoTrang + 1.</summary>
        private static KienThucException Loi(string tenFile, string text, int chiSoTrang, string noiDung)
        {
            int dong = chiSoTrang < 0 ? 1 : DongCuaTrang(text, chiSoTrang);
            return new KienThucException(tenFile + " (dòng " + dong + "): " + noiDung);
        }

        private static int DongCuaTrang(string text, int chiSoTrang)
        {
            MatchCollection cacMa = Regex.Matches(text, "\"ma\"\\s*:", RegexOptions.CultureInvariant);
            if (chiSoTrang >= cacMa.Count)
            {
                return 1;
            }

            int viTri = cacMa[chiSoTrang].Index;
            int dong = 1;
            for (int k = 0; k < viTri; k++)
            {
                if (text[k] == '\n')
                {
                    dong++;
                }
            }

            return dong;
        }
    }
}
