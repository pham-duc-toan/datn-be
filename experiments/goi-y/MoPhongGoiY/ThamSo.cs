using System;
using System.Collections.Generic;

namespace MoPhongGoiY
{
    public enum KieuChinhSach
    {
        /// <summary>Tab "Moi nhat": sap theo thoi diem mo, khong ca nhan hoa.</summary>
        MoiNhat,

        /// <summary>G1: MoHinhG1 + ChamDiem + XepLai day du.</summary>
        G1,

        /// <summary>G1 vai ngay dau, ghi dac trung ra file, hoc logistic bang reco_hoc.py, nap lai bang MoHinhHocMay.Doc.</summary>
        Logistic,
    }

    /// <summary>
    /// Moi tham so cua THE GIOI AO nam o day (va CLI ghi de duoc). Khong co so nao duoc chinh de ra "so dep" cho mot chinh sach:
    /// hanh vi an chi dung de gia lap labeler that, moi chinh sach chay tren cung mot the gioi (cung hat).
    /// </summary>
    public sealed class ThamSoMoPhong
    {
        public string Ten { get; set; } = "g1";

        public KieuChinhSach ChinhSach { get; set; } = KieuChinhSach.G1;

        public int Hat { get; set; } = 20261201;

        // ---- the gioi: labeler + du an
        public int SoLabeler { get; set; } = 2000;

        public int SoNgay { get; set; } = 30;

        /// <summary>So du an moi den moi ngay (Poisson).</summary>
        public int DuAnMoiMoiNgay { get; set; } = 100;

        public double VongDoiToiThieuNgay { get; set; } = 3;

        public double VongDoiToiDaNgay { get; set; } = 7;

        /// <summary>So lan mo cho trung binh moi labeler moi ngay.</summary>
        public double PhienTrungBinhMoiNgay { get; set; } = 2.0;

        /// <summary>Do tre cap nhat anh chup du an (reco that: 30 giay).</summary>
        public int PhutMotCuaSo { get; set; } = 15;

        public int TheMoiTrang { get; set; } = 20;

        /// <summary>Xac suat xem tiep the ke sau khi chua bam the hien tai.</summary>
        public double XacSuatXemTiep { get; set; } = 0.93;

        // ---- hanh vi an (logit bat dau = Chan + HeSoHop*(H-0,3) + HeSoTien*nhayTien*ln(tien moi phut/3500) - ViTri*vitri + nhieu)
        public double ChanBatDau { get; set; } = -3.3;

        public double HeSoHop { get; set; } = 6.0;

        public double HeSoTien { get; set; } = 0.6;

        public double HeSoViTri { get; set; } = 0.05;

        public double DoLechNhieuCap { get; set; } = 0.5;

        // ---- bo goi y (cung ten voi ThongSoGoiY)
        public int KhamPhaMoi { get; set; } = 10;

        public long NguongDuAnMoi { get; set; } = 200;

        public double NgayHoiPhucLuotQua { get; set; } = 3;

        // ---- hoc logistic
        public int NgayHocLogistic { get; set; } = 10;

        public List<string> Python { get; set; } = new List<string> { "py", "-3.12" };

        public string KichBanHoc { get; set; } = "hoc_mo_hinh.py";

        public string ThuMucRa { get; set; } = "ket-qua";

        public int SongSongToiDa { get; set; } = 0;
    }
}
