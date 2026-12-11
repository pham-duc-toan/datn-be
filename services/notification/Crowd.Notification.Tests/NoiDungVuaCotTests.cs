using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Crowd.Notification.Api.Entities;
using Crowd.Notification.Api.Persistence;
using Crowd.Notification.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Crowd.Notification.Tests
{
    /// <summary>
    /// Q10 (tong-hop-dlq 1.1, 1.2): chan tu o nhap — ten du an toi da 150 ky tu (setting project.name_max_length),
    /// ten dang ky toi da 100. Voi gioi han do, MOI mau thong bao / thu (ca ban tieng Anh) phai vua cot; mau them sau
    /// ma lam tran thi test nay do. Suc chua doc tu mo hinh CSDL, khong chep tay.
    /// </summary>
    public sealed class NoiDungVuaCotTests
    {
        private const int TenDuAnToiDa = 150;

        private static readonly DateTimeOffset Luc = new DateTimeOffset(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

        private static readonly string ChuDai = new string('x', TenDuAnToiDa);

        private static int SucChua<T>(string thuocTinh)
        {
            DbContextOptions<NotificationDbContext> tuyChon = new DbContextOptionsBuilder<NotificationDbContext>()
                .UseNpgsql("Host=khong-ket-noi;Database=x")
                .Options;
            using (NotificationDbContext db = new NotificationDbContext(tuyChon))
            {
                IEntityType loai = db.Model.FindEntityType(typeof(T))!;
                return loai.FindProperty(thuocTinh)!.GetMaxLength()!.Value;
            }
        }

        private static object? GiaTriMau(ParameterInfo p)
        {
            Type goc = Nullable.GetUnderlyingType(p.ParameterType) ?? p.ParameterType;
            if (goc == typeof(string))
            {
                // Moi tham so lay do dai TOI DA THAT cua no: chu do he thong dat (ten hang doi, ngay, ma loai) co dinh
                // ngan; tieu de thong bao toan he thong — admin nhap toi da 200 (Announcement.DoDaiTieuDeToiDa); ten
                // nguoi dung toi da 100; moi chu con lai (ten du an, ly do...) lay muc ten du an dai nhat.
                switch (p.Name)
                {
                    case "hangDoi":
                        return new string('q', 64);
                    case "ngay":
                        return "2026-12-11";
                    case "loai":
                    case "khuVuc":
                        return new string('l', 40);
                    case "tieuDe":
                        return new string('t', 200);
                    case "ten":
                        return new string('n', 100);
                    default:
                        return ChuDai;
                }
            }

            if (goc == typeof(Guid))
            {
                return Guid.CreateVersion7();
            }

            if (goc == typeof(int))
            {
                return 1234567;
            }

            if (goc == typeof(long))
            {
                return 9_999_999_999L;
            }

            if (goc == typeof(bool))
            {
                return true;
            }

            if (goc == typeof(DateTimeOffset))
            {
                return Luc;
            }

            throw new InvalidOperationException("Chua co gia tri mau cho kieu " + p.ParameterType);
        }

        private static List<KeyValuePair<string, NoiDung>> MoiMau()
        {
            List<KeyValuePair<string, NoiDung>> ds = new List<KeyValuePair<string, NoiDung>>();
            foreach (MethodInfo m in typeof(NoiDungThongBao).GetMethods(BindingFlags.Public | BindingFlags.Static))
            {
                if (m.ReturnType != typeof(NoiDung))
                {
                    continue;
                }

                object?[] thamSo = m.GetParameters().Select(p => GiaTriMau(p)).ToArray();
                NoiDung nd = (NoiDung)m.Invoke(null, thamSo)!;
                ds.Add(new KeyValuePair<string, NoiDung>(m.Name, nd));
                ds.Add(new KeyValuePair<string, NoiDung>(m.Name + "/en", nd.TheoNgonNgu(NgonNgu.TiengAnh)));
            }

            return ds;
        }

        [Fact]
        public void Moi_mau_vua_cot_voi_ten_du_an_dai_nhat()
        {
            int tieuDe = SucChua<ThongBao>(nameof(ThongBao.Title));
            int tieuDeThu = SucChua<EmailGiaoDich>(nameof(EmailGiaoDich.Subject));
            int link = SucChua<ThongBao>(nameof(ThongBao.Link));
            int noiDung = Math.Min(SucChua<ThongBao>(nameof(ThongBao.Body)), SucChua<EmailGiaoDich>(nameof(EmailGiaoDich.Body)));
            List<KeyValuePair<string, NoiDung>> mau = MoiMau();

            Assert.True(mau.Count >= 40);
            foreach (KeyValuePair<string, NoiDung> m in mau)
            {
                Assert.True(m.Value.TieuDe.Length <= Math.Min(tieuDe, tieuDeThu), m.Key + ": tieu de " + m.Value.TieuDe.Length);
                Assert.True(m.Value.NoiDungChinh.Length <= noiDung, m.Key + ": noi dung " + m.Value.NoiDungChinh.Length);
                Assert.True(m.Value.DuongDan == null || m.Value.DuongDan.Length <= link, m.Key + ": link");
            }
        }

        [Fact]
        public void Thu_moi_ten_du_an_150_ky_tu_vua_tieu_de()
        {
            NoiDung nd = NoiDungThongBao.EmailLoiMoiNguoiMoi(ChuDai, "https://crowd.local/dang-ky", Luc);
            Assert.True(nd.TieuDe.Length <= SucChua<EmailGiaoDich>(nameof(EmailGiaoDich.Subject)));
        }

        [Fact]
        public void Ten_nguoi_nhan_dang_ky_toi_da_vua_cot()
        {
            // Ten hien thi toi da 100 ky tu (dang ky + sua ho so, identity-svc); nguoi chua co tai khoan: de trong.
            Assert.True(100 <= SucChua<EmailGiaoDich>(nameof(EmailGiaoDich.DisplayName)));
        }
    }
}
