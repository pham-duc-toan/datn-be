using System;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Notification.Api.Entities;
using Crowd.Notification.Api.Services;
using Microsoft.Extensions.Configuration;

namespace Crowd.Notification.Tests
{
    /// <summary>Thong bao phat chung luu MOT dong (kien truc 3.55).</summary>
    public sealed class PhatChungTests
    {
        private static readonly DateTimeOffset T = new DateTimeOffset(2026, 12, 8, 3, 20, 0, TimeSpan.Zero);
        private static readonly string[] Admin = new string[] { "admin" };
        private static readonly string[] Labeler = new string[] { "labeler" };
        private static readonly string[] Biz = new string[] { "business" };
        private static readonly string[] HaiVaiTroLap = new string[] { "labeler", "business", "labeler" };
        private static readonly string[] All = new string[] { "all" };
        private static readonly List<Guid> ChiTatCa = new List<Guid> { PhatChung.TatCa };
        private static readonly List<Guid> TatCaVaLabeler = new List<Guid> { PhatChung.TatCa, PhatChung.Labeler };
        private static readonly List<Guid> TatCaVaAdmin = new List<Guid> { PhatChung.TatCa, PhatChung.Admin };
        private static readonly List<Guid> CaBa =new List<Guid> { PhatChung.TatCa, PhatChung.Labeler, PhatChung.Business };

        [Fact]
        public void Ma_danh_rieng_theo_doi_tuong_va_khong_trung_uuid_v7()
        {
            Assert.Equal(PhatChung.TatCa, PhatChung.TheoDoiTuong("all"));
            Assert.Equal(PhatChung.Labeler, PhatChung.TheoDoiTuong("labeler"));
            Assert.Equal(PhatChung.Business, PhatChung.TheoDoiTuong("business"));
            Assert.Null(PhatChung.TheoDoiTuong("nguoi_ngoai_hanh_tinh"));
            Assert.Null(PhatChung.TheoDoiTuong(null));

            // Id nguoi dung that (UUID v7) khong bao gio roi vao ma danh rieng.
            for (int i = 0; i < 1000; i++)
            {
                Assert.False(PhatChung.La(Guid.CreateVersion7()));
            }

            Assert.All(PhatChung.MoiMa, m => Assert.True(PhatChung.La(m)));
        }

        [Fact]
        public void Nguoi_dung_nhan_ma_tat_ca_va_ma_vai_tro_cua_minh()
        {
            // Admin nhan ma TatCa + ma rieng cua admin (viec van hanh cho ca nhom admin — C17).
            Assert.Equal(TatCaVaAdmin, PhatChung.CuaNguoiDung(Admin));
            Assert.Equal(TatCaVaLabeler, PhatChung.CuaNguoiDung(Labeler));
            Assert.Equal(CaBa, PhatChung.CuaNguoiDung(HaiVaiTroLap));
            // "all" trong JWT (khong co that) khong nhan doi ma TatCa.
            Assert.Equal(ChiTatCa, PhatChung.CuaNguoiDung(All));
        }

        [Fact]
        public void Ket_noi_khop_doi_tuong_theo_vai_tro()
        {
            Assert.True(PhatChung.Khop(PhatChung.TatCa, Array.Empty<string>()));
            Assert.True(PhatChung.Khop(PhatChung.Labeler, Labeler));
            Assert.False(PhatChung.Khop(PhatChung.Labeler, Biz));
            Assert.True(PhatChung.Khop(PhatChung.Business, Biz));
            Assert.False(PhatChung.Khop(Guid.NewGuid(), Labeler));
        }

        [Fact]
        public void Mot_dong_phat_chung_cho_ca_doi_tuong()
        {
            ThongBao t = ThongBao.TaoPhatChung(PhatChung.Labeler, LoaiThongBao.HeThong,
                NoiDungThongBao.ThongBaoHeThong("Bảo trì", "Tạm ngừng 30 phút."), true, T);

            Assert.True(t.LaPhatChung);
            Assert.Equal(PhatChung.Labeler, t.UserId);
            Assert.Equal(EmailState.Pending, t.EmailState);
            Assert.Null(t.EmailCursor);
            Assert.Null(t.ReadAt);
            // Dong dung chung: khong danh dau da doc tren dong (moi nguoi mot con tro rieng).
            Assert.Throws<InvalidOperationException>(() => t.DanhDauDaDoc(T));
            Assert.Throws<ArgumentException>(() => ThongBao.TaoPhatChung(Guid.NewGuid(), LoaiThongBao.HeThong,
                NoiDungThongBao.ThongBaoHeThong("x", "y"), false, T));
        }

        [Fact]
        public void Dot_email_ghi_con_tro_hen_lo_sau_roi_xong()
        {
            ThongBao t = ThongBao.TaoPhatChung(PhatChung.TatCa, LoaiThongBao.HeThong,
                NoiDungThongBao.ThongBaoHeThong("Bảo trì", "x"), true, T);
            Guid nguoiCuoi = Guid.CreateVersion7();

            t.GuiPhatChungTiep(nguoiCuoi, T.AddSeconds(5));
            Assert.Equal(nguoiCuoi, t.EmailCursor);
            Assert.Equal(T.AddSeconds(5), t.EmailNextAt);
            Assert.Equal(EmailState.Pending, t.EmailState);

            t.XongPhatChung(T.AddMinutes(1));
            Assert.Equal(EmailState.Sent, t.EmailState);
            Assert.Equal(T.AddMinutes(1), t.EmailSentAt);
            Assert.Null(t.EmailNextAt);
            Assert.Throws<InvalidOperationException>(() => t.GuiPhatChungTiep(nguoiCuoi, T));

            ThongBao caNhan = ThongBao.Tao(Guid.CreateVersion7(), LoaiThongBao.DuAn, NoiDungThongBao.DuAnDangChay(Guid.NewGuid()), true, T);
            Assert.Throws<InvalidOperationException>(() => caNhan.GuiPhatChungTiep(nguoiCuoi, T));
            Assert.Throws<InvalidOperationException>(() => caNhan.XongPhatChung(T));
        }

        [Fact]
        public void Gioi_han_toc_do_gui_email()
        {
            // 600 email/phut, lo 50 → cho 5 giay; 1 email/phut → cho 1 phut moi email.
            Assert.Equal(TimeSpan.FromSeconds(5), PhatChung.ChoSauLo(50, 600));
            Assert.Equal(TimeSpan.FromMinutes(1), PhatChung.ChoSauLo(1, 1));
            Assert.Equal(TimeSpan.FromMilliseconds(3), PhatChung.ChoSauLo(50, 1000000));
            // Ca lo deu tat email → khong ton han muc, lo sau chay ngay.
            Assert.Equal(TimeSpan.Zero, PhatChung.ChoSauLo(0, 600));
        }

        [Fact]
        public void Con_tro_da_doc_chi_day_len()
        {
            ConTroDaDoc c = ConTroDaDoc.Tao(Guid.CreateVersion7(), T);

            Assert.False(c.DayLen(T.AddMinutes(-5)));
            Assert.Equal(T, c.ReadUpto);
            Assert.True(c.DayLen(T.AddMinutes(5)));
            Assert.Equal(T.AddMinutes(5), c.ReadUpto);

            Assert.True(ConTroDaDoc.DaDoc(T, T));
            Assert.True(ConTroDaDoc.DaDoc(T.AddMinutes(-1), T));
            Assert.False(ConTroDaDoc.DaDoc(T.AddSeconds(1), T));
            // Chua co con tro (chua doc thong bao phat chung nao).
            Assert.False(ConTroDaDoc.DaDoc(T, null));
        }
    }

    /// <summary>Ve WebSocket ky HMAC, khong luu (kien truc 3.55).</summary>
    public sealed class VeRealtimeTests
    {
        private static readonly DateTimeOffset T = new DateTimeOffset(2026, 12, 8, 3, 0, 0, TimeSpan.Zero);
        private static readonly string[] Labeler = new string[] { "labeler" };
        private static readonly string[] HaiVaiTroLap = new string[] { "labeler", "business", "labeler" };
        private static readonly string[] HaiVaiTro = new string[] { "labeler", "business" };
        private static readonly string[] Rac = new string[]
        {
            string.Empty, "khong-hop-le", ".", "abc.", ".abc", "a.b.c", "!!!.@@@", new string('a', VeRealtime.DoDaiToiDa + 1),
        };

        private static VeRealtime Moi()
        {
            return new VeRealtime(RandomNumberGenerator.GetBytes(32));
        }

        [Fact]
        public void Ve_dung_tra_nguoi_dung_vai_tro_va_han()
        {
            VeRealtime k = Moi();
            Guid u = Guid.CreateVersion7();
            string ve = k.Ky(u, HaiVaiTroLap, T.AddSeconds(30));

            NoiDungVe? nd = k.Doc(ve, T);
            Assert.NotNull(nd);
            Assert.Equal(u, nd!.UserId);
            Assert.Equal(HaiVaiTro, nd.VaiTro);
            Assert.Equal(T.AddSeconds(30), nd.HetHan);
            // Khong luu gi: doc lai van duoc trong han (danh doi da chap nhan).
            Assert.NotNull(k.Doc(ve, T.AddSeconds(29)));
            // Chi ky tu, an toan trong query string.
            Assert.DoesNotContain("+", ve, StringComparison.Ordinal);
            Assert.DoesNotContain("/", ve, StringComparison.Ordinal);
            Assert.DoesNotContain("=", ve, StringComparison.Ordinal);
        }

        [Fact]
        public void Het_han_thi_tu_choi()
        {
            VeRealtime k = Moi();
            string ve = k.Ky(Guid.CreateVersion7(), Labeler, T.AddSeconds(30));

            Assert.Null(k.Doc(ve, T.AddSeconds(30)));
            Assert.Null(k.Doc(ve, T.AddMinutes(5)));
        }

        [Fact]
        public void Sua_noi_dung_de_doi_nguoi_dung_thi_chu_ky_khong_khop()
        {
            VeRealtime k = Moi();
            string ve = k.Ky(Guid.CreateVersion7(), Labeler, T.AddSeconds(30));
            string chuKy = ve.Substring(ve.IndexOf('.', StringComparison.Ordinal));

            // Ke xau tu dung phan than cho nguoi khac va giu nguyen chu ky cu.
            string thanGia = System.Buffers.Text.Base64Url.EncodeToString(Encoding.UTF8.GetBytes(
                "{\"u\":\"" + Guid.CreateVersion7() + "\",\"r\":[\"business\"],\"e\":" + T.AddHours(1).ToUnixTimeMilliseconds() + "}"));
            Assert.Null(k.Doc(thanGia + chuKy, T));

            // Ky bang khoa khac (pod cau hinh sai / ke xau tu ky).
            Assert.Null(Moi().Doc(ve, T));
        }

        [Fact]
        public void Rac_va_dinh_dang_sai_thi_null_khong_nem()
        {
            VeRealtime k = Moi();
            Assert.Null(k.Doc(null, T));
            foreach (string r in Rac)
            {
                Assert.Null(k.Doc(r, T));
            }
        }

        [Fact]
        public void Khoa_ngan_hoac_thieu_thi_dung_khoi_dong()
        {
            Assert.Throws<ArgumentException>(() => new VeRealtime(new byte[16]));

            IConfiguration thieu = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
            Assert.Throws<InvalidOperationException>(() => VeRealtime.TuCauHinh(thieu));

            IConfiguration ngan = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                { VeRealtime.MucCauHinh, Convert.ToBase64String(new byte[16]) },
            }).Build();
            Assert.Throws<InvalidOperationException>(() => VeRealtime.TuCauHinh(ngan));

            IConfiguration saiDinhDang = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                { VeRealtime.MucCauHinh, "khong phai base64 !!!" },
            }).Build();
            Assert.Throws<InvalidOperationException>(() => VeRealtime.TuCauHinh(saiDinhDang));

            IConfiguration dung = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                { VeRealtime.MucCauHinh, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) },
            }).Build();
            VeRealtime k = VeRealtime.TuCauHinh(dung);
            Assert.NotNull(k.Doc(k.Ky(Guid.CreateVersion7(), Array.Empty<string>(), T.AddSeconds(5)), T));
        }
    }

    /// <summary>Day realtime: ca nhan toi dung nguoi; phat chung toi moi ket noi khop vai tro tren instance.</summary>
    public sealed class RealtimeHubTests
    {
        private static readonly string[] Labeler = new string[] { "labeler" };
        private static readonly string[] Biz = new string[] { "business" };
        private static readonly string[] CaHai = new string[] { "labeler", "business" };

        [Fact]
        public async Task Phat_chung_chi_toi_ket_noi_khop_vai_tro()
        {
            RealtimeHub hub = new RealtimeHub();
            WebSocketGia wsLabeler = new WebSocketGia();
            WebSocketGia wsBiz = new WebSocketGia();
            WebSocketGia wsCaHai = new WebSocketGia();
            Guid l = Guid.CreateVersion7();
            Guid b = Guid.CreateVersion7();
            Guid c = Guid.CreateVersion7();
            using (KetNoiRealtime k1 = new KetNoiRealtime(wsLabeler, Labeler))
            using (KetNoiRealtime k2 = new KetNoiRealtime(wsBiz, Biz))
            using (KetNoiRealtime k3 = new KetNoiRealtime(wsCaHai, CaHai))
            {
                hub.Them(l, k1);
                hub.Them(b, k2);
                hub.Them(c, k3);

                Assert.Equal(2, await hub.GuiPhatChungAsync(PhatChung.Labeler, "{\"kind\":\"notification\"}", CancellationToken.None));
                Assert.Single(wsLabeler.DaGui);
                Assert.Empty(wsBiz.DaGui);
                Assert.Single(wsCaHai.DaGui);

                Assert.Equal(3, await hub.GuiPhatChungAsync(PhatChung.TatCa, "{}", CancellationToken.None));

                // Thong bao ca nhan chi toi dung nguoi.
                await hub.GuiAsync(b, "{}", CancellationToken.None);
                Assert.Equal(2, wsBiz.DaGui.Count);
                Assert.Equal(2, wsLabeler.DaGui.Count);
            }
        }

        [Fact]
        public async Task Ket_noi_da_dong_bi_bo_khoi_hub()
        {
            RealtimeHub hub = new RealtimeHub();
            WebSocketGia ws = new WebSocketGia();
            Guid u = Guid.CreateVersion7();
            using (KetNoiRealtime kn = new KetNoiRealtime(ws, Labeler))
            {
                hub.Them(u, kn);
                ws.DongLai();

                Assert.Equal(0, await hub.GuiPhatChungAsync(PhatChung.TatCa, "{}", CancellationToken.None));
                Assert.False(hub.CoKetNoi(u));
                Assert.True(hub.Rong);
            }
        }

        /// <summary>WebSocket gia: ghi lai cac khung da gui.</summary>
        private sealed class WebSocketGia : WebSocket
        {
            private WebSocketState _trangThai = WebSocketState.Open;

            public List<string> DaGui { get; } = new List<string>();

            public void DongLai()
            {
                _trangThai = WebSocketState.Closed;
            }

            public override WebSocketCloseStatus? CloseStatus
            {
                get { return null; }
            }

            public override string? CloseStatusDescription
            {
                get { return null; }
            }

            public override WebSocketState State
            {
                get { return _trangThai; }
            }

            public override string? SubProtocol
            {
                get { return null; }
            }

            public override void Abort()
            {
                _trangThai = WebSocketState.Aborted;
            }

            public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
            {
                _trangThai = WebSocketState.Closed;
                return Task.CompletedTask;
            }

            public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
            {
                _trangThai = WebSocketState.Closed;
                return Task.CompletedTask;
            }

            public override void Dispose()
            {
            }

            public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken)
            {
                DaGui.Add(Encoding.UTF8.GetString(buffer.Array!, buffer.Offset, buffer.Count));
                return Task.CompletedTask;
            }
        }
    }
}
