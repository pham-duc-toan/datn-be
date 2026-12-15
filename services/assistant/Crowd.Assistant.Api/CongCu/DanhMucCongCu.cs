using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using Crowd.Assistant.Api.KienThuc;

namespace Crowd.Assistant.Api.CongCu
{
    /// <summary>
    /// Bo cong cu cua tung vai (ke hoach chatbot muc 4): hai cong cu chung + cong cu doc rieng, toi da 9 mot vai de model nho chon dung.
    /// Cong cu khong thuoc vai thi <see cref="Tim"/> tra null → "khong co cong cu nay", khong goi API.
    /// </summary>
    public sealed class DanhMucCongCu
    {
        public const int ToiDaMotVai = 9;

        private readonly Dictionary<string, List<CongCuDinhNghia>> _theoVai = new Dictionary<string, List<CongCuDinhNghia>>(StringComparer.Ordinal);

        public DanhMucCongCu()
        {
            List<CongCuDinhNghia> tatCa = new List<CongCuDinhNghia>();
            tatCa.AddRange(CongCuChung.DanhSach());
            tatCa.AddRange(CongCuLabeler.DanhSach());
            tatCa.AddRange(CongCuNguoiThue.DanhSach());
            tatCa.AddRange(CongCuAdmin.DanhSach());

            foreach (string vai in KienThucStore.CacVai)
            {
                List<CongCuDinhNghia> ds = new List<CongCuDinhNghia>();
                foreach (CongCuDinhNghia cc in tatCa)
                {
                    if (cc.DungChoVai(vai))
                    {
                        ds.Add(cc);
                    }
                }

                if (ds.Count > ToiDaMotVai)
                {
                    throw new InvalidOperationException("Vai " + vai + " có " + ds.Count + " công cụ, vượt mức " + ToiDaMotVai + ".");
                }

                _theoVai[vai] = ds;
            }
        }

        /// <summary>Ten cong cu hop le theo vai (de KienThucStore kiem congCuUuTien).</summary>
        public IReadOnlyDictionary<string, IReadOnlyCollection<string>> TenTheoVai()
        {
            Dictionary<string, IReadOnlyCollection<string>> kq = new Dictionary<string, IReadOnlyCollection<string>>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, List<CongCuDinhNghia>> kv in _theoVai)
            {
                List<string> ten = new List<string>();
                foreach (CongCuDinhNghia cc in kv.Value)
                {
                    ten.Add(cc.Ten);
                }

                kq[kv.Key] = ten;
            }

            return kq;
        }

        public IReadOnlyList<CongCuDinhNghia> CuaVai(string vai)
        {
            List<CongCuDinhNghia>? ds;
            return _theoVai.TryGetValue(vai, out ds) ? ds : new List<CongCuDinhNghia>();
        }

        /// <summary>Cong cu theo ten, CHI trong bo cua vai. null = khong co (ke ca cong cu cua vai khac).</summary>
        public CongCuDinhNghia? Tim(string vai, string? ten)
        {
            if (ten == null)
            {
                return null;
            }

            foreach (CongCuDinhNghia cc in CuaVai(vai))
            {
                if (string.Equals(cc.Ten, ten, StringComparison.Ordinal))
                {
                    return cc;
                }
            }

            return null;
        }

        /// <summary>Mang "tools" gui model (dinh dang OpenAI) cho mot vai.</summary>
        public JsonArray LuocDoChoVai(string vai, KienThucVai kienThuc)
        {
            JsonArray kq = new JsonArray();
            foreach (CongCuDinhNghia cc in CuaVai(vai))
            {
                kq.Add(cc.LuocDo(kienThuc));
            }

            return kq;
        }
    }
}
