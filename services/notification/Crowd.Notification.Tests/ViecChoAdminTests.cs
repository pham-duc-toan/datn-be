using System;
using Crowd.Notification.Api.Entities;
using Crowd.Notification.Api.Services;

namespace Crowd.Notification.Tests
{
    /// <summary>
    /// C17: lenh rut da duyet qua lau chua chuyen → MOT thong bao cho vai tro admin (dong phat chung, moi admin doc chung).
    /// </summary>
    public sealed class ViecChoAdminTests
    {
        private static readonly DateTimeOffset Duyet = new DateTimeOffset(2026, 12, 10, 2, 0, 0, TimeSpan.Zero); // 09:00 gio Viet Nam
        private static readonly DateTimeOffset BayGio = new DateTimeOffset(2026, 12, 11, 3, 0, 0, TimeSpan.Zero);
        private static readonly string[] VaiTroAdmin = new string[] { "admin" };
        private static readonly string[] VaiTroLabeler = new string[] { "labeler" };
        private static readonly string[] VaiTroBusiness = new string[] { "business" };
        private static readonly string[] VaiTroKhongPhaiAdmin = new string[] { "labeler", "business" };

        [Fact]
        public void Noi_dung_theo_loi_nguoi_van_hanh_kem_link_toi_lenh()
        {
            Guid lenh = Guid.CreateVersion7();
            NoiDung nd = NoiDungThongBao.LenhRutQuaHanChuaChuyen(lenh, 5000000, Duyet);

            Assert.Equal("Lệnh rút tiền chưa được chuyển", nd.TieuDe);
            Assert.Equal("Lệnh rút 5.000.000 đ duyệt lúc 09:00 10/12 chưa được chuyển — vào Chi tiền rút.", nd.NoiDungChinh);
            Assert.Equal("/admin/chi-tien?id=" + lenh.ToString("D"), nd.DuongDan);
            Assert.Equal(nd.DuongDan, NoiDungThongBao.LinkChiTienRut(lenh));
        }

        [Fact]
        public void Noi_dung_khong_lo_tu_ky_thuat_cho_admin()
        {
            NoiDung nd = NoiDungThongBao.LenhRutQuaHanChuaChuyen(Guid.CreateVersion7(), 120000, Duyet);
            string chu = (nd.TieuDe + " " + nd.NoiDungChinh).ToLowerInvariant();

            foreach (string cam in new string[] { "-svc", "queue", "dlq", "outbox", "payout", "withdrawal", "ledger", "json", "worker" })
            {
                Assert.DoesNotContain(cam, chu, StringComparison.Ordinal);
            }
        }

        [Fact]
        public void Co_ban_tieng_anh()
        {
            NoiDung nd = NoiDungThongBao.LenhRutQuaHanChuaChuyen(Guid.CreateVersion7(), 5000000, Duyet);

            NoiDung en = nd.TheoNgonNgu(NgonNgu.TiengAnh);
            Assert.Equal("Withdrawal not transferred yet", en.TieuDe);
            Assert.Contains("5,000,000 VND", en.NoiDungChinh, StringComparison.Ordinal);
            Assert.Equal(nd.DuongDan, en.DuongDan);
        }

        [Fact]
        public void Thong_bao_la_mot_dong_phat_chung_cua_admin_co_id_la_id_lenh_va_khong_gui_email()
        {
            Guid lenh = Guid.CreateVersion7();
            ThongBao t = ThongBao.TaoPhatChung(lenh, PhatChung.Admin, LoaiThongBao.HeThong,
                NoiDungThongBao.LenhRutQuaHanChuaChuyen(lenh, 5000000, Duyet), false, BayGio);

            // Id = id lenh: event den lai (hoac hai ban cung nhan) → tim thay dong cu theo id, khong tao dong thu hai.
            Assert.Equal(lenh, t.Id);
            Assert.Equal(PhatChung.Admin, t.UserId);
            Assert.True(t.LaPhatChung);
            Assert.Equal(EmailState.Skipped, t.EmailState);
            Assert.Equal(BayGio, t.CreatedAt);

            // Hai event cung mot lenh cho ra cung mot khoa → trung id.
            ThongBao lan2 = ThongBao.TaoPhatChung(lenh, PhatChung.Admin, LoaiThongBao.HeThong,
                NoiDungThongBao.LenhRutQuaHanChuaChuyen(lenh, 5000000, Duyet), false, BayGio.AddMinutes(5));
            Assert.Equal(t.Id, lan2.Id);
        }

        [Fact]
        public void Admin_thay_dong_phat_chung_nay_con_nguoi_khac_vai_tro_thi_khong()
        {
            Assert.Equal(PhatChung.Admin, PhatChung.TheoDoiTuong("admin"));
            Assert.Equal("admin", PhatChung.VaiTro(PhatChung.Admin));
            Assert.Contains(PhatChung.Admin, PhatChung.CuaNguoiDung(VaiTroAdmin));
            Assert.DoesNotContain(PhatChung.Admin, PhatChung.CuaNguoiDung(VaiTroLabeler));
            Assert.DoesNotContain(PhatChung.Admin, PhatChung.CuaNguoiDung(VaiTroBusiness));

            Assert.True(PhatChung.Khop(PhatChung.Admin, VaiTroAdmin));
            Assert.False(PhatChung.Khop(PhatChung.Admin, VaiTroKhongPhaiAdmin));
            Assert.True(PhatChung.La(PhatChung.Admin));
        }

        [Fact]
        public void Moi_admin_co_con_tro_da_doc_rieng()
        {
            // Hai admin cung thay mot dong; admin A bam doc thi chi con tro cua A day len.
            ThongBao t = ThongBao.TaoPhatChung(Guid.CreateVersion7(), PhatChung.Admin, LoaiThongBao.HeThong,
                NoiDungThongBao.LenhRutQuaHanChuaChuyen(Guid.CreateVersion7(), 100000, Duyet), false, BayGio);
            ConTroDaDoc conTroA = ConTroDaDoc.Tao(Guid.CreateVersion7(), t.CreatedAt);

            Assert.True(ConTroDaDoc.DaDoc(t.CreatedAt, conTroA.ReadUpto));
            Assert.False(ConTroDaDoc.DaDoc(t.CreatedAt, null));
            Assert.Throws<InvalidOperationException>(() => t.DanhDauDaDoc(BayGio));
        }
    }
}
