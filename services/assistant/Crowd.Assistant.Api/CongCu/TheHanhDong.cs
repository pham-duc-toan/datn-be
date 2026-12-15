using System;
using System.Collections.Generic;
using Crowd.Assistant.Api.Dtos;
using Crowd.Assistant.Api.Helpers;
using Crowd.Assistant.Api.KienThuc;

namespace Crowd.Assistant.Api.CongCu
{
    /// <summary>Dung the hanh dong (nut dan toi trang) tu file kien thuc cua vai: href luon la duong dan noi bo cua mot trang CO THAT.</summary>
    public static class TheHanhDong
    {
        public const int ToiDa = 3;

        /// <summary>
        /// The mo trang <paramref name="ma"/>. Trang co {id} phai co <paramref name="id"/>; tab khong co trong file kien thuc thi bo (khong
        /// dua tab la len URL). Tra null neu trang khong thuoc vai.
        /// </summary>
        public static HanhDongDto? TheTrang(KienThucVai vai, string ma, string? tab = null, Guid? id = null, string? nhan = null)
        {
            if (vai == null)
            {
                throw new ArgumentNullException(nameof(vai));
            }

            KienThucTrang? t = vai.TimTheoMa(ma);
            if (t == null)
            {
                return null;
            }

            string href = t.DuongDan;
            if (t.CoId)
            {
                if (!id.HasValue)
                {
                    return null;
                }

                href = href.Replace("{id}", id.Value.ToString(), StringComparison.Ordinal);
            }

            if (tab != null && t.Tab.ContainsKey(tab))
            {
                href = href + "?tab=" + tab;
            }

            string label = string.IsNullOrWhiteSpace(nhan) ? "Mở " + t.Ten : HienThi.CatChu(nhan, 60);
            return new HanhDongDto { Label = label, Href = href };
        }

        /// <summary>
        /// Gop the: the do model chu y goi (mo_trang) truoc, roi the tu them theo cong cu doc; bo the trung href, bo the href khong phai
        /// trang co that cua vai; toi da <see cref="ToiDa"/>.
        /// </summary>
        public static List<HanhDongDto> Gop(KienThucVai vai, IEnumerable<HanhDongDto> theRo, IEnumerable<HanhDongDto> theTuDong)
        {
            List<HanhDongDto> kq = new List<HanhDongDto>();
            HashSet<string> daCo = new HashSet<string>(StringComparer.Ordinal);
            foreach (IEnumerable<HanhDongDto> nguon in new IEnumerable<HanhDongDto>[] { theRo, theTuDong })
            {
                foreach (HanhDongDto the in nguon)
                {
                    if (kq.Count >= ToiDa)
                    {
                        return kq;
                    }

                    if (!KhopTrang.LaTrangCuaVai(vai, the.Href) || !daCo.Add(the.Href))
                    {
                        continue;
                    }

                    kq.Add(the);
                }
            }

            return kq;
        }
    }
}
