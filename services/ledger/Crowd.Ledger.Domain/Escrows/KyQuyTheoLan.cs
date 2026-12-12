using System;
using System.Collections.Generic;

namespace Crowd.Ledger.Domain.Escrows
{
    /// <summary>Viec ledger phai lam khi nhan yeu cau ky quy (project.publish_requested) cua mot lan gui duyet.</summary>
    public enum ViecKhiYeuCauKyQuy
    {
        /// <summary>Giu tien lan nay (hoac phat escrow.rejected neu thieu tien).</summary>
        Giu,

        /// <summary>
        /// Bo qua, khong phat event nao: lan nay da co dong (event giao lai, hoac "bia mo" do project.returned_to_draft toi
        /// truoc) hoac du an da gui lai lan MOI HON (yeu cau cu toi muon).
        /// </summary>
        BoQua,

        /// <summary>Con ky quy dang giu cua lan CU HON (project.returned_to_draft cua lan do chua toi): tra no ve vi truoc, roi Giu.</summary>
        TraLanCuRoiGiu,

        /// <summary>Lan cu da duoc duyet / da dong ma van co lan moi gui toi — khong hop le, nem loi de nguoi xem.</summary>
        LanCuDaDuyet,
    }

    /// <summary>Viec ledger phai lam khi nhan project.returned_to_draft cua mot lan gui duyet.</summary>
    public enum ViecKhiVeNhap
    {
        /// <summary>Chua co dong nao cua lan nay: ghi "bia mo" Returned de yeu cau ky quy toi sau bi bo qua.</summary>
        GhiBiaMo,

        /// <summary>Dong cua lan nay dang giu tien: tra het ve vi, dong chuyen Returned.</summary>
        HoanVeNhap,

        /// <summary>Da Returned (event giao lai / yeu cau lan sau da tra truoc): khong lam gi.</summary>
        BoQua,

        /// <summary>Da duyet / da dong (Closing, Closed hoac da chot dieu khoan): khong the ve Nhap — bo qua kem canh bao.</summary>
        BoQuaCanhBao,
    }

    /// <summary>
    /// Luat ky quy theo (du an, lan gui duyet) — ham THUAN, khong database, de test dung o MOI thu tu event toi
    /// (kien truc 3.71). MoneyFlowService chi nap cac dong ky quy cua du an roi lam theo quyet dinh o day.
    ///
    /// Bat bien: moi du an co TOI DA MOT dong ky quy "dang hieu luc" (State khac Returned) — database cung chan bang chi muc
    /// duy nhat mot phan. project-svc chi gui lai (lan N+1) SAU KHI lan N da ve Nhap, nen khi yeu cau lan N+1 toi ma lan N con
    /// Active thi project.returned_to_draft cua lan N chac chan da duoc phat (dang tren duong) → ledger tra lan N ngay.
    /// </summary>
    public static class KyQuyTheoLan
    {
        public static ViecKhiYeuCauKyQuy KhiYeuCau(IReadOnlyCollection<ProjectEscrow> cacDong, int lan)
        {
            if (cacDong == null)
            {
                throw new ArgumentNullException(nameof(cacDong));
            }

            ProjectEscrow? dangHieuLuc = null;
            foreach (ProjectEscrow e in cacDong)
            {
                if (e.SubmissionRound >= lan)
                {
                    return ViecKhiYeuCauKyQuy.BoQua;
                }

                if (e.DangHieuLuc)
                {
                    dangHieuLuc = e;
                }
            }

            if (dangHieuLuc == null)
            {
                return ViecKhiYeuCauKyQuy.Giu;
            }

            return dangHieuLuc.State == EscrowState.Active && !dangHieuLuc.DaCoDieuKhoan
                ? ViecKhiYeuCauKyQuy.TraLanCuRoiGiu
                : ViecKhiYeuCauKyQuy.LanCuDaDuyet;
        }

        /// <param name="dongCuaLan">Dong ky quy cua DUNG lan gui bi rut ve; null = chua co.</param>
        public static ViecKhiVeNhap KhiVeNhap(ProjectEscrow? dongCuaLan)
        {
            if (dongCuaLan == null)
            {
                return ViecKhiVeNhap.GhiBiaMo;
            }

            if (dongCuaLan.State == EscrowState.Returned)
            {
                return ViecKhiVeNhap.BoQua;
            }

            return dongCuaLan.State == EscrowState.Active && !dongCuaLan.DaCoDieuKhoan
                ? ViecKhiVeNhap.HoanVeNhap
                : ViecKhiVeNhap.BoQuaCanhBao;
        }
    }
}
