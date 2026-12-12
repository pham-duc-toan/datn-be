using System;
using System.Collections.Generic;
using System.IO;

namespace MoPhongGoiY
{
    /// <summary>
    /// Kho cac luot hien (impression) kem vector dac trung luc tra the — tuong duong bang feed_served + nhan "bat dau trong 24 gio"
    /// o ClickHouse. Ghi file nhi phan cho reco_hoc.py: moi dong = float64 giay | float32 x 21 | uint8 nhan.
    /// </summary>
    public sealed class KhoDacTrung
    {
        public const int SoCot = 21;
        private const int Cum = 1 << 16;

        private readonly List<float[]> _f = new List<float[]>();
        private readonly List<double[]> _t = new List<double[]>();
        private readonly List<byte[]> _y = new List<byte[]>();
        private readonly List<int[]> _truoc = new List<int[]>();

        public int Dem { get; private set; }

        public int Them(double[] x, int viTri, double phut, int truoc)
        {
            int i = Dem;
            int c = i / Cum;
            int o = i % Cum;
            if (c == _f.Count)
            {
                _f.Add(new float[Cum * SoCot]);
                _t.Add(new double[Cum]);
                _y.Add(new byte[Cum]);
                _truoc.Add(new int[Cum]);
            }

            float[] f = _f[c];
            for (int k = 0; k < SoCot; k++)
            {
                f[o * SoCot + k] = (float)x[k];
            }

            f[o * SoCot + 17] = viTri;
            _t[c][o] = phut;
            _y[c][o] = 0;
            _truoc[c][o] = truoc;
            Dem++;
            return i;
        }

        public double Phut(int i)
        {
            return _t[i / Cum][i % Cum];
        }

        public int Truoc(int i)
        {
            return _truoc[i / Cum][i % Cum];
        }

        public void DatNhan(int i)
        {
            _y[i / Cum][i % Cum] = 1;
        }

        public byte Nhan(int i)
        {
            return _y[i / Cum][i % Cum];
        }

        public float Cot(int i, int k)
        {
            return _f[i / Cum][(i % Cum) * SoCot + k];
        }

        /// <summary>Ghi cac dong cua nhan "bat dau" co phut trong (tu, den].</summary>
        public int GhiBatDau(string duongDan, double tuPhut, double denPhut)
        {
            int n = 0;
            using (BinaryWriter w = new BinaryWriter(new BufferedStream(File.Create(duongDan), 1 << 20)))
            {
                for (int i = 0; i < Dem; i++)
                {
                    double t = Phut(i);
                    if (t <= tuPhut || t > denPhut)
                    {
                        continue;
                    }

                    GhiDong(w, i, t * 60.0, Nhan(i));
                    n++;
                }
            }

            return n;
        }

        /// <summary>Ghi cac bai da cham (nhan dat / truot) co luc bat dau trong (tu, den]; dac trung = the hien luc bam bat dau.</summary>
        public int GhiDat(string duongDan, List<DongDat> dat, double tuPhut, double denPhut)
        {
            int n = 0;
            using (BinaryWriter w = new BinaryWriter(new BufferedStream(File.Create(duongDan), 1 << 20)))
            {
                foreach (DongDat d in dat)
                {
                    if (d.BatDauPhut <= tuPhut || d.BatDauPhut > denPhut)
                    {
                        continue;
                    }

                    GhiDong(w, d.Dong, d.BatDauPhut * 60.0, d.Dat ? (byte)1 : (byte)0);
                    n++;
                }
            }

            return n;
        }

        private void GhiDong(BinaryWriter w, int i, double giay, byte nhan)
        {
            w.Write(giay);
            for (int k = 0; k < SoCot; k++)
            {
                w.Write(Cot(i, k));
            }

            w.Write(nhan);
        }
    }

    public sealed class DongDat
    {
        public int Dong { get; set; }

        public double BatDauPhut { get; set; }

        public bool Dat { get; set; }
    }
}
