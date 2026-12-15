using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Assistant.Api.Helpers;
using Crowd.Assistant.Api.Services;
using Crowd.BuildingBlocks.Auth.Jwt;

namespace Crowd.Assistant.Api.CongCu
{
    public sealed class KetQuaTimDuAn
    {
        public Guid? Id { get; init; }

        public string? Ten { get; init; }

        /// <summary>Co gia tri khi KHONG chon duoc mot du an (khong thay / nhieu du an / chua biet ten): dua nguyen cho model.</summary>
        public string? ThongBao { get; init; }

        public static KetQuaTimDuAn Mot(Guid id, string? ten)
        {
            return new KetQuaTimDuAn { Id = id, Ten = ten };
        }

        public static KetQuaTimDuAn KhongChon(string thongBao)
        {
            return new KetQuaTimDuAn { ThongBao = thongBao };
        }
    }

    /// <summary>
    /// Doi TEN du an (model khong chep GUID) sang ma bang danh sach du an ma NGUOI GOI xem duoc (ke hoach chatbot muc 4):
    /// khop 0 → bao khong thay; khop nhieu → tra danh sach ten de model hoi lai; khong noi ten ma dang o trang mot du an → dung du an do.
    /// Cach do theo vai: nguoi thue = du an cua minh; labeler = tim kiem cho; admin = danh sach du an cho duyet (trang admin co that).
    /// </summary>
    public static class TimDuAn
    {
        private const int ToiDaTrangDoNguoiThue = 5;
        private const int ToiDaTenGoiY = 5;

        // Model hay dien "dự án này" khi nguoi dung dang o trang du an: coi nhu khong noi ten.
        private static readonly string[] CachNoiDangMo = new string[] { "nay", "du an nay", "cai nay", "hien tai", "dang mo", "du an hien tai", "du an dang mo" };

        public static async Task<KetQuaTimDuAn> GiaiAsync(BoiCanhCongCu b, string? ten, CancellationToken ct)
        {
            string sach = HienThi.BoDau(ten);
            bool khongNoiTen = sach.Length == 0 || Array.IndexOf(CachNoiDangMo, sach) >= 0;
            if (khongNoiTen)
            {
                if (b.Trang.DuAnId.HasValue)
                {
                    return KetQuaTimDuAn.Mot(b.Trang.DuAnId.Value, b.Trang.TenDuAn);
                }

                return KetQuaTimDuAn.KhongChon("Chưa biết nói về dự án nào (người dùng không nêu tên và không đang mở trang của một dự án). Hãy hỏi người dùng tên dự án.");
            }

            List<KeyValuePair<Guid, string>> ungVien = await LayUngVienAsync(b, ten!, ct);
            List<KeyValuePair<Guid, string>> khop = new List<KeyValuePair<Guid, string>>();
            foreach (KeyValuePair<Guid, string> u in ungVien)
            {
                if (HienThi.BoDau(u.Value).Contains(sach, StringComparison.Ordinal))
                {
                    khop.Add(u);
                }
            }

            if (khop.Count == 1)
            {
                return KetQuaTimDuAn.Mot(khop[0].Key, khop[0].Value);
            }

            if (khop.Count > 1)
            {
                // Co ten TRUNG KHOP HOAN TOAN thi chon no (vd "Phân loại ảnh" khop ca "Phân loại ảnh mèo" va dung ten).
                foreach (KeyValuePair<Guid, string> u in khop)
                {
                    if (string.Equals(HienThi.BoDau(u.Value), sach, StringComparison.Ordinal))
                    {
                        return KetQuaTimDuAn.Mot(u.Key, u.Value);
                    }
                }

                return KetQuaTimDuAn.KhongChon("Có " + khop.Count + " dự án có tên giống: " + LietKeTen(khop) + ". Hãy hỏi người dùng muốn nói dự án nào.");
            }

            string goiY = ungVien.Count > 0 && b.Role == CrowdRoles.Labeler ? " Một vài dự án gần giống: " + LietKeTen(ungVien) + "." : string.Empty;
            return KetQuaTimDuAn.KhongChon("Không thấy dự án nào tên \"" + HienThi.CatChu(ten, 60) + "\"." + goiY);
        }

        private static string LietKeTen(List<KeyValuePair<Guid, string>> ds)
        {
            List<string> ten = new List<string>();
            for (int i = 0; i < ds.Count && i < ToiDaTenGoiY; i++)
            {
                ten.Add("\"" + HienThi.CatChu(ds[i].Value, 60) + "\"");
            }

            return string.Join("; ", ten) + (ds.Count > ToiDaTenGoiY ? "; …" : string.Empty);
        }

        private static async Task<List<KeyValuePair<Guid, string>>> LayUngVienAsync(BoiCanhCongCu b, string ten, CancellationToken ct)
        {
            List<KeyValuePair<Guid, string>> kq = new List<KeyValuePair<Guid, string>>();
            if (b.Role == CrowdRoles.Business)
            {
                // Du an cua toi: API khong co bo loc ten → doc toi da vai trang roi loc trong bo nho (so du an cua mot nguoi thue la co han).
                for (int trang = 1; trang <= ToiDaTrangDoNguoiThue; trang++)
                {
                    PhanHoiDichVu ph = await b.GetAsync("/projects?mine=true&pageSize=100&page=" + trang, ct);
                    JsonObject? goc = ph.Ok ? ph.Body as JsonObject : null;
                    JsonArray? items = goc == null ? null : goc["items"] as JsonArray;
                    if (items == null || items.Count == 0)
                    {
                        break;
                    }

                    ThemDuAn(kq, items);
                    JsonNode? tong = goc!["total"];
                    if (tong == null || kq.Count >= tong.GetValue<int>())
                    {
                        break;
                    }
                }

                return kq;
            }

            if (b.Role == CrowdRoles.Admin)
            {
                PhanHoiDichVu ph = await b.GetAsync("/projects/pending-approval", ct);
                JsonArray? ds = ph.Ok ? ph.Body as JsonArray : null;
                if (ds != null)
                {
                    ThemDuAn(kq, ds);
                }

                return kq;
            }

            PhanHoiDichVu tim = await b.GetAsync("/projects/search?pageSize=10&q=" + Uri.EscapeDataString(ten), ct);
            JsonObject? timGoc = tim.Ok ? tim.Body as JsonObject : null;
            JsonArray? timItems = timGoc == null ? null : timGoc["items"] as JsonArray;
            if (timItems != null)
            {
                ThemDuAn(kq, timItems);
            }

            return kq;
        }

        private static void ThemDuAn(List<KeyValuePair<Guid, string>> kq, JsonArray items)
        {
            foreach (JsonNode? n in items)
            {
                JsonObject? o = n as JsonObject;
                if (o == null)
                {
                    continue;
                }

                JsonNode? id = o["id"];
                JsonNode? name = o["name"];
                Guid g;
                if (id != null && name != null && Guid.TryParse(id.GetValue<string>(), out g))
                {
                    kq.Add(new KeyValuePair<Guid, string>(g, name.GetValue<string>()));
                }
            }
        }
    }
}
