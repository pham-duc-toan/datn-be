using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.Json.Nodes;

namespace Crowd.Seeding
{
    /// <summary>
    /// DU LIEU THAT cua kich ban seed: anh, ghi am, van ban lay tu cac bo du lieu cong khai
    /// (TrashNet, Beans, VLSP2020, tieu de bao, binh luan Thegioididong, cap cau tra loi Orca DPO).
    ///
    /// Script du-lieu-that/tai_du_lieu.py tai mot lan, ghi file + danh-muc.json (nhan, kich thuoc,
    /// thoi luong, nguon goc tung mau) va file DUOC COMMIT. Cac file nay NHUNG VAO ASSEMBLY
    /// (EmbeddedResource trong Crowd.Seeding.csproj) nen:
    ///   - seed chay khong can mang (demo khong co Internet van seed duoc);
    ///   - khong phu thuoc thu muc lam viec: container Docker, dotnet test, dotnet run deu doc duoc.
    ///
    /// Nguon va giay phep: du-lieu-that/NGUON-DU-LIEU.md.
    /// </summary>
    public static class DuLieuThat
    {
        private const string TienTo = "du-lieu-that/";

        // THU TU KHAI BAO QUAN TRONG: truong static khoi tao tu tren xuong — DocDanhMuc() can bang ten tai nguyen.
        private static readonly Dictionary<string, string> TenTaiNguyen = LapBangTen();

        private static readonly JsonObject DanhMuc = DocDanhMuc();

        /// <summary>Anh rac thai sinh hoat (TrashNet, MIT) — P1, P4, P8, P10.</summary>
        public static readonly IReadOnlyList<AnhThat> RacThai = DocAnh("trashnet");

        /// <summary>Anh la dau chup ngoai ruong (Beans, MIT) — P2.</summary>
        public static readonly IReadOnlyList<AnhThat> LaDau = DocAnh("beans");

        /// <summary>Anh cho meo bon giong (Oxford-IIIT Pet, CC BY-SA 4.0) — P9.</summary>
        public static readonly IReadOnlyList<AnhThat> ThuCung = DocAnh("pets");

        /// <summary>Tieu de bao dien tu tieng Viet co nhan cam xuc (MIT) — P5, P11.</summary>
        public static readonly IReadOnlyList<VanBanThat> TieuDeBao = DocVanBan("newsTitles");

        /// <summary>Binh luan khach mua dien thoai tren Thegioididong (Apache-2.0) — P3, P12.</summary>
        public static readonly IReadOnlyList<VanBanThat> BinhLuan = DocVanBan("productReviews");

        /// <summary>Ghi am tieng Viet VLSP2020 VinAI 100h (CC BY 4.0) — P6, P13.</summary>
        public static readonly IReadOnlyList<GhiAmThat> GhiAm = DocGhiAm();

        /// <summary>Cap cau tra loi cua mo hinh ngon ngu, ban goc tieng Anh cua Orca DPO — P7, P14.</summary>
        public static readonly IReadOnlyList<CapThat> CapTraLoi = DocCap();

        /// <summary>Doc noi dung mot file du lieu theo duong dan trong danh muc, vd "anh/rac-thai/glass11.jpg".</summary>
        public static byte[] DocTep(string tep)
        {
            if (string.IsNullOrWhiteSpace(tep))
            {
                throw new ArgumentException("duong dan khong duoc rong", nameof(tep));
            }

            string khoa = TienTo + tep.Replace('\\', '/');
            string? ten;
            if (!TenTaiNguyen.TryGetValue(khoa, out ten))
            {
                throw new InvalidOperationException("Khong co file du lieu that '" + khoa + "' trong assembly. Chay du-lieu-that/tai_du_lieu.py.");
            }

            using (Stream? luong = typeof(DuLieuThat).Assembly.GetManifestResourceStream(ten))
            {
                if (luong == null)
                {
                    throw new InvalidOperationException("Khong mo duoc tai nguyen '" + ten + "'.");
                }

                using (MemoryStream bo = new MemoryStream())
                {
                    luong.CopyTo(bo);
                    return bo.ToArray();
                }
            }
        }

        /// <summary>Mot anh theo id trong danh muc (TrashNet: ten file goc "glass11"; Beans: "beans-val-000").</summary>
        public static AnhThat Anh(string id)
        {
            foreach (AnhThat a in RacThai)
            {
                if (a.Id == id)
                {
                    return a;
                }
            }

            foreach (AnhThat a in LaDau)
            {
                if (a.Id == id)
                {
                    return a;
                }
            }

            foreach (AnhThat a in ThuCung)
            {
                if (a.Id == id)
                {
                    return a;
                }
            }

            throw new InvalidOperationException("Danh muc du lieu that khong co anh '" + id + "'.");
        }

        public static VanBanThat VanBan(string id)
        {
            foreach (VanBanThat v in TieuDeBao)
            {
                if (v.Id == id)
                {
                    return v;
                }
            }

            foreach (VanBanThat v in BinhLuan)
            {
                if (v.Id == id)
                {
                    return v;
                }
            }

            throw new InvalidOperationException("Danh muc du lieu that khong co van ban '" + id + "'.");
        }

        public static GhiAmThat BanGhi(string id)
        {
            foreach (GhiAmThat g in GhiAm)
            {
                if (g.Id == id)
                {
                    return g;
                }
            }

            throw new InvalidOperationException("Danh muc du lieu that khong co ban ghi '" + id + "'.");
        }

        public static CapThat Cap(string id)
        {
            foreach (CapThat c in CapTraLoi)
            {
                if (c.Id == id)
                {
                    return c;
                }
            }

            throw new InvalidOperationException("Danh muc du lieu that khong co cap '" + id + "'.");
        }

        // =====================================================================
        // Doc danh muc
        // =====================================================================

        /// <summary>
        /// Ten tai nguyen nhung (LogicalName "du-lieu-that/%(RecursiveDir)...") → khoa chuan hoa dau "/".
        /// Build tren Windows thi RecursiveDir dung "\", tren Linux (Docker) dung "/".
        /// </summary>
        private static Dictionary<string, string> LapBangTen()
        {
            Dictionary<string, string> bang = new Dictionary<string, string>(StringComparer.Ordinal);
            Assembly goi = typeof(DuLieuThat).Assembly;
            foreach (string ten in goi.GetManifestResourceNames())
            {
                string khoa = ten.Replace('\\', '/');
                if (khoa.StartsWith(TienTo, StringComparison.Ordinal))
                {
                    bang[khoa] = ten;
                }
            }

            return bang;
        }

        private static JsonObject DocDanhMuc()
        {
            byte[] b = DocTep("danh-muc.json");
            JsonNode? goc = JsonNode.Parse(b);
            JsonObject? o = goc as JsonObject;
            if (o == null)
            {
                throw new InvalidOperationException("danh-muc.json khong phai object JSON.");
            }

            return o;
        }

        private static JsonArray Mang(string ten)
        {
            JsonArray? m = DanhMuc[ten] as JsonArray;
            if (m == null)
            {
                throw new InvalidOperationException("danh-muc.json thieu muc '" + ten + "'.");
            }

            return m;
        }

        private static string Chuoi(JsonNode? n, string ten)
        {
            JsonNode? gt = n![ten];
            if (gt == null)
            {
                throw new InvalidOperationException("danh-muc.json: muc thieu truong '" + ten + "'.");
            }

            return gt.GetValue<string>();
        }

        private static List<AnhThat> DocAnh(string ten)
        {
            List<AnhThat> ds = new List<AnhThat>();
            foreach (JsonNode? n in Mang(ten))
            {
                ds.Add(new AnhThat
                {
                    Id = Chuoi(n, "id"),
                    File = Chuoi(n, "file"),
                    Label = Chuoi(n, "label"),
                    Width = n!["width"]!.GetValue<int>(),
                    Height = n["height"]!.GetValue<int>(),
                    Source = Chuoi(n, "source"),
                });
            }

            return ds;
        }

        private static List<VanBanThat> DocVanBan(string ten)
        {
            List<VanBanThat> ds = new List<VanBanThat>();
            foreach (JsonNode? n in Mang(ten))
            {
                JsonNode? sao = n!["rating"];
                ds.Add(new VanBanThat
                {
                    Id = Chuoi(n, "id"),
                    Text = Chuoi(n, "text"),
                    Label = Chuoi(n, "label"),
                    Rating = sao == null ? null : sao.GetValue<int>(),
                    Source = Chuoi(n, "source"),
                });
            }

            return ds;
        }

        private static List<GhiAmThat> DocGhiAm()
        {
            List<GhiAmThat> ds = new List<GhiAmThat>();
            foreach (JsonNode? n in Mang("speech"))
            {
                ds.Add(new GhiAmThat
                {
                    Id = Chuoi(n, "id"),
                    File = Chuoi(n, "file"),
                    Seconds = n!["seconds"]!.GetValue<double>(),
                    Transcript = Chuoi(n, "transcript"),
                    Source = Chuoi(n, "source"),
                });
            }

            return ds;
        }

        private static List<CapThat> DocCap()
        {
            List<CapThat> ds = new List<CapThat>();
            foreach (JsonNode? n in Mang("preferencePairs"))
            {
                ds.Add(new CapThat
                {
                    Id = Chuoi(n, "id"),
                    Question = Chuoi(n, "question"),
                    Chosen = Chuoi(n, "chosen"),
                    Rejected = Chuoi(n, "rejected"),
                    Source = Chuoi(n, "source"),
                });
            }

            return ds;
        }
    }

    // `required` + `init`: gan luc khoi tao va khong doi duoc nua — danh muc la hang so.

    /// <summary>Mot anh that: file JPEG + lop dung (ma lop cua tap nhan seed) + kich thuoc.</summary>
    public sealed class AnhThat
    {
        public required string Id { get; init; }

        /// <summary>Duong dan trong du-lieu-that/, vd "anh/rac-thai/glass11.jpg".</summary>
        public required string File { get; init; }

        public required string Label { get; init; }

        public required int Width { get; init; }

        public required int Height { get; init; }

        /// <summary>Vi tri trong bo du lieu goc — de doi chieu / trich dan.</summary>
        public required string Source { get; init; }
    }

    /// <summary>Mot cau van ban that + nhan cam xuc cua bo du lieu goc (binh luan: suy tu so sao).</summary>
    public sealed class VanBanThat
    {
        public required string Id { get; init; }

        public required string Text { get; init; }

        public required string Label { get; init; }

        /// <summary>So sao 1-5 (chi binh luan san pham).</summary>
        public int? Rating { get; init; }

        public required string Source { get; init; }
    }

    /// <summary>Mot ban ghi am that (WAV 16 kHz mono) + loi chep cua bo du lieu goc.</summary>
    public sealed class GhiAmThat
    {
        public required string Id { get; init; }

        public required string File { get; init; }

        public required double Seconds { get; init; }

        public required string Transcript { get; init; }

        public required string Source { get; init; }
    }

    /// <summary>Mot yeu cau + hai cau tra loi: Chosen la cau bo du lieu danh gia TOT HON.</summary>
    public sealed class CapThat
    {
        public required string Id { get; init; }

        public required string Question { get; init; }

        public required string Chosen { get; init; }

        public required string Rejected { get; init; }

        public required string Source { get; init; }
    }
}
