using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;

namespace Crowd.Reco.Domain
{
    /// <summary>Bo dem (a, b) cua MOT the trong ho so, dung chi so the (tag_dictionary.idx) thay cho (loai, ma).</summary>
    public sealed class DemThe
    {
        public DemThe(double a, double b)
        {
            A = a;
            B = b;
        }

        public double A { get; set; }

        public double B { get; set; }
    }

    /// <summary>Mot thay doi can cong vao ho so: chi so the + trong so (wA, wB).</summary>
    public sealed class CongThe
    {
        public required int ChiSo { get; init; }

        public required double WA { get; init; }

        public required double WB { get; init; }
    }

    /// <summary>
    /// Ho so so thich MOT dong moi labeler (Q5-B, ke-hoach-bo-sung-bao-cao G9): moi the da cham = 10 byte
    ///   [chi so the uint16][a float32][b float32]  (little-endian, xep theo chi so tang dan)
    /// va MOT moc cap nhat cho ca nguoi. Quen dan la phep nhan DEU tren moi the (0,5 ^ (so ngay / chu ky)), nen
    /// mot moc chung cho ket qua y het moi the mot moc rieng (bang cu labeler_affinity).
    /// 1 trieu labeler × ~30 the: ~0,4–0,5 GB thay vi ~30 trieu dong / 4–6 GB.
    /// </summary>
    public static class HoSoNhiPhan
    {
        public const int MoiThe = 10;

        public const int ChiSoToiDa = ushort.MaxValue;

        public static Dictionary<int, DemThe> GiaiMa(byte[]? duLieu)
        {
            Dictionary<int, DemThe> kq = new Dictionary<int, DemThe>();
            if (duLieu == null)
            {
                return kq;
            }

            if (duLieu.Length % MoiThe != 0)
            {
                throw new ArgumentException("Ho so so thich hong: do dai " + duLieu.Length + " khong chia het cho " + MoiThe, nameof(duLieu));
            }

            ReadOnlySpan<byte> s = duLieu;
            for (int i = 0; i < s.Length; i += MoiThe)
            {
                int chiSo = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(i, 2));
                float a = BinaryPrimitives.ReadSingleLittleEndian(s.Slice(i + 2, 4));
                float b = BinaryPrimitives.ReadSingleLittleEndian(s.Slice(i + 6, 4));
                kq[chiSo] = new DemThe(a, b);
            }

            return kq;
        }

        public static byte[] MaHoa(IReadOnlyDictionary<int, DemThe> ds)
        {
            if (ds == null)
            {
                throw new ArgumentNullException(nameof(ds));
            }

            List<int> chiSo = ds.Keys.OrderBy(x => x).ToList();
            byte[] kq = new byte[chiSo.Count * MoiThe];
            Span<byte> s = kq;
            int viTri = 0;
            foreach (int i in chiSo)
            {
                if (i < 0 || i > ChiSoToiDa)
                {
                    throw new ArgumentOutOfRangeException(nameof(ds), "Chi so the " + i + " ngoai khoang uint16.");
                }

                DemThe d = ds[i];
                BinaryPrimitives.WriteUInt16LittleEndian(s.Slice(viTri, 2), (ushort)i);
                BinaryPrimitives.WriteSingleLittleEndian(s.Slice(viTri + 2, 4), (float)Math.Max(0, d.A));
                BinaryPrimitives.WriteSingleLittleEndian(s.Slice(viTri + 6, 4), (float)Math.Max(0, d.B));
                viTri += MoiThe;
            }

            return kq;
        }

        /// <summary>
        /// Quen dan CA ho so toi `luc` roi cong cac thay doi: a = a × 0,5^(ngay/chu ky) + wA (b tuong tu) — dung cong
        /// thuc cua BoDem.Cong. Su kien den tre (luc truoc moc cu) thi khong quen, moc giu nguyen. Tra moc moi.
        /// </summary>
        public static DateTimeOffset Cong(
            Dictionary<int, DemThe> ds, DateTimeOffset capNhatLuc, IEnumerable<CongThe> thayDoi, DateTimeOffset luc, double chuKyNgay)
        {
            if (ds == null)
            {
                throw new ArgumentNullException(nameof(ds));
            }

            if (thayDoi == null)
            {
                throw new ArgumentNullException(nameof(thayDoi));
            }

            double k = BoDem.HeSoQuen(capNhatLuc, luc, chuKyNgay);
            if (k != 1)
            {
                foreach (DemThe d in ds.Values)
                {
                    d.A = d.A * k;
                    d.B = d.B * k;
                }
            }

            foreach (CongThe t in thayDoi)
            {
                DemThe? d;
                if (ds.TryGetValue(t.ChiSo, out d))
                {
                    d.A = d.A + t.WA;
                    d.B = d.B + t.WB;
                }
                else
                {
                    ds[t.ChiSo] = new DemThe(Math.Max(0, t.WA), Math.Max(0, t.WB));
                }
            }

            return luc > capNhatLuc ? luc : capNhatLuc;
        }
    }
}
