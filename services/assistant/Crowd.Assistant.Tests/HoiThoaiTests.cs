using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Assistant.Api.Dtos;
using Crowd.Assistant.Api.Exceptions;
using Crowd.Assistant.Api.Services;
using Crowd.Testing;

namespace Crowd.Assistant.Tests
{
    /// <summary>Kiem dau vao — thuan, khong can Postgres.</summary>
    public sealed class KiemDauVaoTests
    {
        [Fact]
        public void Cau_hoi_rong_hoac_chi_khoang_trang_la_cau_hoi_rong()
        {
            Assert.Equal("cau_hoi_rong", Assert.Throws<AssistantException>(() => HoiThoaiService.KiemCauHoi(null)).Code);
            Assert.Equal("cau_hoi_rong", Assert.Throws<AssistantException>(() => HoiThoaiService.KiemCauHoi("")).Code);
            Assert.Equal("cau_hoi_rong", Assert.Throws<AssistantException>(() => HoiThoaiService.KiemCauHoi("  \n\t ")).Code);
        }

        [Fact]
        public void Cau_hoi_toi_da_1000_ky_tu()
        {
            Assert.Equal(1000, HoiThoaiService.KiemCauHoi(new string('a', 1000)).Length);
            AssistantException loi = Assert.Throws<AssistantException>(() => HoiThoaiService.KiemCauHoi(new string('a', 1001)));
            Assert.Equal("cau_hoi_qua_dai", loi.Code);
            Assert.Equal(400, loi.Status);
        }

        [Fact]
        public void Cau_hoi_duoc_cat_khoang_trang_hai_dau()
        {
            Assert.Equal("so du", HoiThoaiService.KiemCauHoi("  so du \n"));
        }

        [Fact]
        public void Trang_phai_bat_dau_bang_gach_cheo_va_khong_qua_300_ky_tu()
        {
            Assert.Equal("/vi", HoiThoaiService.KiemTrang("/vi"));
            Assert.Equal("/admin/cai-dat?group=Cổng%20link", HoiThoaiService.KiemTrang("/admin/cai-dat?group=Cổng%20link"));
            Assert.Equal(300, HoiThoaiService.KiemTrang("/" + new string('a', 299)).Length);

            foreach (string? sai in new string?[] { null, "", "vi", "https://x.test/", "\\vi", "/" + new string('a', 300) })
            {
                AssistantException loi = Assert.Throws<AssistantException>(() => HoiThoaiService.KiemTrang(sai));
                Assert.Equal("trang_khong_hop_le", loi.Code);
                Assert.Equal(400, loi.Status);
            }
        }
    }

    /// <summary>Cuoc tro chuyen + tin nhan + giu luot + chong gui trung tren Postgres THAT (can DATN_TEST_PG, khong co thi bo qua).</summary>
    public sealed class HoiThoaiTests
    {
        private static readonly int[] SeqMoi = new int[] { 3, 4, 5, 6 };
        private static readonly int[] SeqCu = new int[] { 1, 2 };

        [PostgresFact]
        public async Task Tao_cuoc_gui_mot_cau_tra_ve_cap_hoi_dap_va_dat_tieu_de()
        {
            await using (MoiTruongTest m = await MoiTruongTest.TaoAsync())
            {
                Guid cuoc = await m.TaoCuocAsync(m.NguoiA, "labeler");
                Guid cid = Guid.NewGuid();

                CapHoiDapDto kq = await m.GuiAsync(m.NguoiA, cuoc, cid, "  Số dư\ncủa tôi   bao nhiêu?  ");

                Assert.Equal("user", kq.Question.Sender);
                Assert.Equal(1, kq.Question.Seq);
                Assert.Equal("Số dư\ncủa tôi   bao nhiêu?", kq.Question.Text);
                Assert.Equal("assistant", kq.Reply.Sender);
                Assert.Equal(2, kq.Reply.Seq);
                Assert.Equal("tra loi 1", kq.Reply.Text);
                Assert.Empty(kq.Reply.Actions);

                DanhSachCuocDto ds = await m.ChayAsync(s => s.LietKeCuocAsync(m.NguoiA, null, null, CancellationToken.None));
                Assert.Single(ds.Items);
                Assert.Equal("Số dư của tôi bao nhiêu?", ds.Items[0].Title);
                Assert.Null(ds.NextCursor);

                // Giu luot da duoc tha, cuoc ghi dung cac cot chong gui trung.
                Assert.Equal(0, await m.DemAsync("SELECT count(*) FROM conversations WHERE busy_until IS NOT NULL"));
                Assert.Equal(2, await m.DemAsync("SELECT last_seq FROM conversations"));
                Assert.Equal(1, await m.DemAsync("SELECT last_question_seq FROM conversations"));
                Assert.Equal(2, await m.DemAsync("SELECT last_reply_seq FROM conversations"));
                Assert.Equal(cid.ToString(), (await m.ScalarAsync("SELECT last_client_message_id FROM conversations"))!.ToString());
            }
        }

        [PostgresFact]
        public async Task Tieu_de_la_cau_hoi_dau_cat_60_ky_tu_va_khong_doi_o_cau_sau()
        {
            await using (MoiTruongTest m = await MoiTruongTest.TaoAsync())
            {
                Guid cuoc = await m.TaoCuocAsync(m.NguoiA, "business");
                await m.GuiAsync(m.NguoiA, cuoc, Guid.NewGuid(), new string('x', 100));
                await m.GuiAsync(m.NguoiA, cuoc, Guid.NewGuid(), "Cau thu hai");

                Assert.Equal(new string('x', 60), (await m.ScalarAsync("SELECT title FROM conversations"))!.ToString());
            }
        }

        [PostgresFact]
        public async Task Hai_yeu_cau_cung_luc_chi_mot_cai_duoc_giu_luot_cac_cai_con_lai_409()
        {
            await using (MoiTruongTest m = await MoiTruongTest.TaoAsync())
            {
                Guid cuoc = await m.TaoCuocAsync(m.NguoiA, "labeler");
                TaskCompletionSource<bool> cho = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                m.TraLoi.XuLy = async (lan, yc, ct) =>
                {
                    await cho.Task;
                    return new KetQuaTraLoi { Text = "xong" };
                };

                List<Task<CapHoiDapDto>> viec = new List<Task<CapHoiDapDto>>();
                for (int i = 0; i < 6; i++)
                {
                    viec.Add(m.GuiAsync(m.NguoiA, cuoc, Guid.NewGuid(), "cau " + i));
                }

                // Cho tat ca cac cai bi tu choi (5 cai) xong, cai giu luot dang treo o model.
                List<Task<CapHoiDapDto>> conLai = new List<Task<CapHoiDapDto>>(viec);
                List<AssistantException> biTuChoi = new List<AssistantException>();
                while (biTuChoi.Count < 5)
                {
                    Task<CapHoiDapDto> xong = await Task.WhenAny(conLai);
                    conLai.Remove(xong);
                    Assert.True(xong.IsFaulted, "Chi cai giu luot duoc nhan; cai nay phai bi tu choi");
                    AssistantException loi = Assert.IsType<AssistantException>(xong.Exception!.InnerException);
                    biTuChoi.Add(loi);
                }

                Assert.All(biTuChoi, l =>
                {
                    Assert.Equal(409, l.Status);
                    Assert.Equal("dang_tra_loi", l.Code);
                });

                cho.SetResult(true);
                CapHoiDapDto kq = await conLai.Single();
                Assert.Equal("xong", kq.Reply.Text);
                Assert.Equal(1, m.TraLoi.SoLanGoi);
                Assert.Equal(2, await m.DemAsync("SELECT count(*) FROM messages"));
            }
        }

        [PostgresFact]
        public async Task Giu_luot_het_han_thi_cau_moi_nhan_duoc_va_seq_van_duy_nhat()
        {
            await using (MoiTruongTest m = await MoiTruongTest.TaoAsync())
            {
                Guid cuoc = await m.TaoCuocAsync(m.NguoiA, "labeler");
                TaskCompletionSource<bool> choDauTien = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                TaskCompletionSource<bool> daVaoModel = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                m.TraLoi.XuLy = async (lan, yc, ct) =>
                {
                    if (lan == 1)
                    {
                        daVaoModel.SetResult(true);
                        await choDauTien.Task;
                    }

                    return new KetQuaTraLoi { Text = "tra loi " + lan };
                };

                Task<CapHoiDapDto> dauTien = m.GuiAsync(m.NguoiA, cuoc, Guid.NewGuid(), "cau 1");
                await daVaoModel.Task;

                // Con trong han giu → tu choi.
                m.DongHo.Tang(TimeSpan.FromSeconds(60));
                AssistantException conGiu = await Assert.ThrowsAsync<AssistantException>(() => m.GuiAsync(m.NguoiA, cuoc, Guid.NewGuid(), "cau 2"));
                Assert.Equal("dang_tra_loi", conGiu.Code);

                // Qua 90 giay: luot cu het han, nhan lai duoc.
                m.DongHo.Tang(TimeSpan.FromSeconds(31));
                CapHoiDapDto thu2 = await m.GuiAsync(m.NguoiA, cuoc, Guid.NewGuid(), "cau 2");
                Assert.Equal("tra loi 2", thu2.Reply.Text);

                // Cai treo xong sau do van ghi duoc, khong trung seq, va khong tha nham luot cua cai khac.
                choDauTien.SetResult(true);
                CapHoiDapDto thu1 = await dauTien;
                Assert.Equal("tra loi 1", thu1.Reply.Text);

                Assert.Equal(4, await m.DemAsync("SELECT count(DISTINCT seq) FROM messages"));
                Assert.Equal(4, await m.DemAsync("SELECT count(*) FROM messages"));
                Assert.Equal(0, await m.DemAsync("SELECT count(*) FROM conversations WHERE busy_until IS NOT NULL"));
            }
        }

        [PostgresFact]
        public async Task Gui_trung_clientMessageId_tra_lai_cap_cu_khong_goi_model_va_khong_sinh_tin_moi()
        {
            await using (MoiTruongTest m = await MoiTruongTest.TaoAsync())
            {
                Guid cuoc = await m.TaoCuocAsync(m.NguoiA, "labeler");
                Guid cid = Guid.NewGuid();

                CapHoiDapDto lan1 = await m.GuiAsync(m.NguoiA, cuoc, cid, "so du");
                CapHoiDapDto lan2 = await m.GuiAsync(m.NguoiA, cuoc, cid, "so du");

                Assert.Equal(lan1.Question.Id, lan2.Question.Id);
                Assert.Equal(lan1.Reply.Id, lan2.Reply.Id);
                Assert.Equal(lan1.Reply.Text, lan2.Reply.Text);
                Assert.Equal(1, m.TraLoi.SoLanGoi);
                Assert.Equal(2, await m.DemAsync("SELECT count(*) FROM messages"));
                Assert.Equal(2, await m.DemAsync("SELECT last_seq FROM conversations"));
            }
        }

        [PostgresFact]
        public async Task Model_loi_tra_503_giu_cau_hoi_gui_lai_cung_id_chi_sinh_lai_cau_tra_loi()
        {
            await using (MoiTruongTest m = await MoiTruongTest.TaoAsync())
            {
                Guid cuoc = await m.TaoCuocAsync(m.NguoiA, "admin");
                Guid cid = Guid.NewGuid();
                m.TraLoi.XuLy = (lan, yc, ct) =>
                {
                    if (lan == 1)
                    {
                        throw new LoiTroLyException("loi_model", "Ollama tat");
                    }

                    return Task.FromResult(new KetQuaTraLoi { Text = "tra loi " + lan });
                };

                AssistantException loi = await Assert.ThrowsAsync<AssistantException>(() => m.GuiAsync(m.NguoiA, cuoc, cid, "xin chao"));
                Assert.Equal(503, loi.Status);
                Assert.Equal("tro_ly_ban", loi.Code);

                // Cau hoi da luu, chua co tra loi, luot da tha.
                Assert.Equal(1, await m.DemAsync("SELECT count(*) FROM messages"));
                Assert.Equal(0, await m.DemAsync("SELECT count(*) FROM conversations WHERE busy_until IS NOT NULL"));
                Assert.Equal(0, await m.DemAsync("SELECT count(*) FROM conversations WHERE last_reply_seq IS NOT NULL"));

                CapHoiDapDto kq = await m.GuiAsync(m.NguoiA, cuoc, cid, "xin chao");
                Assert.Equal(1, kq.Question.Seq);
                Assert.Equal(2, kq.Reply.Seq);
                Assert.Equal("tra loi 2", kq.Reply.Text);
                Assert.Equal(2, await m.DemAsync("SELECT count(*) FROM messages"));
                Assert.Equal(2, m.TraLoi.SoLanGoi);
            }
        }

        [PostgresFact]
        public async Task Cuoc_cua_nguoi_khac_la_404_cho_moi_thao_tac()
        {
            await using (MoiTruongTest m = await MoiTruongTest.TaoAsync())
            {
                Guid cuoc = await m.TaoCuocAsync(m.NguoiA, "labeler");
                await m.GuiAsync(m.NguoiA, cuoc, Guid.NewGuid(), "rieng tu");

                AssistantException gui = await Assert.ThrowsAsync<AssistantException>(() => m.GuiAsync(m.NguoiB, cuoc, Guid.NewGuid(), "xen"));
                Assert.Equal(404, gui.Status);
                Assert.Equal("khong_tim_thay", gui.Code);

                AssistantException doc = await Assert.ThrowsAsync<AssistantException>(
                    () => m.ChayAsync(s => s.LietKeTinAsync(m.NguoiB, cuoc, null, null, CancellationToken.None)));
                Assert.Equal(404, doc.Status);

                AssistantException xoa = await Assert.ThrowsAsync<AssistantException>(
                    () => m.ChayAsync(s => s.XoaCuocAsync(m.NguoiB, cuoc, CancellationToken.None)));
                Assert.Equal(404, xoa.Status);

                // Cuoc khong ton tai cung 404.
                AssistantException khongCo = await Assert.ThrowsAsync<AssistantException>(() => m.GuiAsync(m.NguoiA, Guid.NewGuid(), Guid.NewGuid(), "x"));
                Assert.Equal(404, khongCo.Status);

                // Danh sach cua B khong thay cuoc cua A; cuoc cua A con nguyen sau cac lan thu.
                DanhSachCuocDto ds = await m.ChayAsync(s => s.LietKeCuocAsync(m.NguoiB, null, null, CancellationToken.None));
                Assert.Empty(ds.Items);
                Assert.Equal(2, await m.DemAsync("SELECT count(*) FROM messages"));
                Assert.Equal(1, m.TraLoi.SoLanGoi);
            }
        }

        [PostgresFact]
        public async Task Dau_vao_sai_bi_tu_choi_truoc_khi_cham_cuoc_hoac_model()
        {
            await using (MoiTruongTest m = await MoiTruongTest.TaoAsync())
            {
                Guid cuoc = await m.TaoCuocAsync(m.NguoiA, "labeler");

                AssistantException rong = await Assert.ThrowsAsync<AssistantException>(() => m.GuiAsync(m.NguoiA, cuoc, Guid.NewGuid(), "   "));
                Assert.Equal("cau_hoi_rong", rong.Code);
                AssistantException dai = await Assert.ThrowsAsync<AssistantException>(() => m.GuiAsync(m.NguoiA, cuoc, Guid.NewGuid(), new string('a', 1001)));
                Assert.Equal("cau_hoi_qua_dai", dai.Code);
                AssistantException trang = await Assert.ThrowsAsync<AssistantException>(() => m.GuiAsync(m.NguoiA, cuoc, Guid.NewGuid(), "ok", "vi"));
                Assert.Equal("trang_khong_hop_le", trang.Code);
                AssistantException ma = await Assert.ThrowsAsync<AssistantException>(() => m.GuiAsync(m.NguoiA, cuoc, Guid.Empty, "ok"));
                Assert.Equal("ma_tin_khong_hop_le", ma.Code);

                Assert.Equal(0, m.TraLoi.SoLanGoi);
                Assert.Equal(0, await m.DemAsync("SELECT count(*) FROM messages"));
            }
        }

        [PostgresFact]
        public async Task Phan_trang_tin_nhan_theo_seq_cu_den_moi()
        {
            await using (MoiTruongTest m = await MoiTruongTest.TaoAsync())
            {
                Guid cuoc = await m.TaoCuocAsync(m.NguoiA, "labeler");
                for (int i = 1; i <= 3; i++)
                {
                    await m.GuiAsync(m.NguoiA, cuoc, Guid.NewGuid(), "cau " + i);
                    m.DongHo.Tang(TimeSpan.FromSeconds(5));
                }

                DanhSachTinDto moi = await m.ChayAsync(s => s.LietKeTinAsync(m.NguoiA, cuoc, null, 4, CancellationToken.None));
                Assert.Equal(SeqMoi, moi.Items.Select(t => t.Seq).ToArray());
                Assert.True(moi.HasMore);

                DanhSachTinDto cu = await m.ChayAsync(s => s.LietKeTinAsync(m.NguoiA, cuoc, 3, 4, CancellationToken.None));
                Assert.Equal(SeqCu, cu.Items.Select(t => t.Seq).ToArray());
                Assert.False(cu.HasMore);

                DanhSachTinDto tatCa = await m.ChayAsync(s => s.LietKeTinAsync(m.NguoiA, cuoc, null, null, CancellationToken.None));
                Assert.Equal(6, tatCa.Items.Count);
                Assert.False(tatCa.HasMore);
            }
        }

        [PostgresFact]
        public async Task Phan_trang_danh_sach_cuoc_keyset_moi_nhat_truoc_khong_sot_khong_lap_ke_ca_khi_trung_gio()
        {
            await using (MoiTruongTest m = await MoiTruongTest.TaoAsync())
            {
                List<Guid> tao = new List<Guid>();
                // 3 cuoc cung mot thoi diem (phai phan biet bang id), roi 4 cuoc cach nhau 1 phut.
                for (int i = 0; i < 3; i++)
                {
                    tao.Add(await m.TaoCuocAsync(m.NguoiA, "labeler"));
                }

                for (int i = 0; i < 4; i++)
                {
                    m.DongHo.Tang(TimeSpan.FromMinutes(1));
                    tao.Add(await m.TaoCuocAsync(m.NguoiA, "labeler"));
                }

                await m.TaoCuocAsync(m.NguoiB, "labeler");

                List<Guid> thay = new List<Guid>();
                string? conTro = null;
                int soTrang = 0;
                do
                {
                    string? ct = conTro;
                    DanhSachCuocDto trang = await m.ChayAsync(s => s.LietKeCuocAsync(m.NguoiA, ct, 2, CancellationToken.None));
                    Assert.True(trang.Items.Count <= 2);
                    thay.AddRange(trang.Items.Select(c => c.Id));
                    conTro = trang.NextCursor;
                    soTrang++;
                }
                while (conTro != null && soTrang < 10);

                Assert.Equal(4, soTrang);
                Assert.Equal(7, thay.Count);
                Assert.Equal(7, thay.Distinct().Count());
                Assert.Equal(tao.OrderBy(x => x).ToList(), thay.OrderBy(x => x).ToList());

                // Moi nhat truoc: 4 cuoc sau cung (theo thu tu tao dao nguoc) dung dau.
                Assert.Equal(tao.Skip(3).Reverse().ToList(), thay.Take(4).ToList());

                AssistantException xau = await Assert.ThrowsAsync<AssistantException>(
                    () => m.ChayAsync(s => s.LietKeCuocAsync(m.NguoiA, "khong-phai-con-tro", 2, CancellationToken.None)));
                Assert.Equal("con_tro_khong_hop_le", xau.Code);
            }
        }

        [PostgresFact]
        public async Task Xoa_cuoc_xoa_ca_tin_nhan_va_chi_cuoc_do()
        {
            await using (MoiTruongTest m = await MoiTruongTest.TaoAsync())
            {
                Guid a1 = await m.TaoCuocAsync(m.NguoiA, "labeler");
                Guid a2 = await m.TaoCuocAsync(m.NguoiA, "labeler");
                await m.GuiAsync(m.NguoiA, a1, Guid.NewGuid(), "cau 1");
                await m.GuiAsync(m.NguoiA, a2, Guid.NewGuid(), "cau 2");

                await m.ChayAsync(s => s.XoaCuocAsync(m.NguoiA, a1, CancellationToken.None));

                Assert.Equal(0, await m.DemAsync("SELECT count(*) FROM conversations WHERE id = '" + a1 + "'"));
                Assert.Equal(0, await m.DemAsync("SELECT count(*) FROM messages WHERE conversation_id = '" + a1 + "'"));
                Assert.Equal(1, await m.DemAsync("SELECT count(*) FROM conversations WHERE id = '" + a2 + "'"));
                Assert.Equal(2, await m.DemAsync("SELECT count(*) FROM messages WHERE conversation_id = '" + a2 + "'"));

                AssistantException lai = await Assert.ThrowsAsync<AssistantException>(
                    () => m.ChayAsync(s => s.XoaCuocAsync(m.NguoiA, a1, CancellationToken.None)));
                Assert.Equal(404, lai.Status);
            }
        }

        [PostgresFact]
        public async Task Cuoc_bi_xoa_trong_luc_cho_model_thi_khong_ghi_tin_mo_coi_va_tha_luot()
        {
            await using (MoiTruongTest m = await MoiTruongTest.TaoAsync())
            {
                Guid cuoc = await m.TaoCuocAsync(m.NguoiA, "labeler");
                TaskCompletionSource<bool> cho = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                TaskCompletionSource<bool> daVao = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                m.TraLoi.XuLy = async (lan, yc, ct) =>
                {
                    daVao.SetResult(true);
                    await cho.Task;
                    return new KetQuaTraLoi { Text = "xong" };
                };

                Task<CapHoiDapDto> dang = m.GuiAsync(m.NguoiA, cuoc, Guid.NewGuid(), "cau");
                await daVao.Task;
                await m.ChayAsync(s => s.XoaCuocAsync(m.NguoiA, cuoc, CancellationToken.None));
                cho.SetResult(true);

                AssistantException loi = await Assert.ThrowsAsync<AssistantException>(() => dang);
                Assert.Equal(404, loi.Status);
                Assert.Equal(0, await m.DemAsync("SELECT count(*) FROM messages"));
            }
        }

        [PostgresFact]
        public async Task Hanh_dong_va_cong_cu_cua_cau_tra_loi_duoc_luu_va_tra_lai()
        {
            await using (MoiTruongTest m = await MoiTruongTest.TaoAsync())
            {
                Guid cuoc = await m.TaoCuocAsync(m.NguoiA, "labeler");
                m.TraLoi.XuLy = (lan, yc, ct) => Task.FromResult(new KetQuaTraLoi
                {
                    Text = "Ban co the mo trang vi.",
                    Actions = new List<HanhDongDto> { new HanhDongDto { Label = "Mở ví", Href = "/vi" } },
                    ToolsUsed = new List<string> { "xem_so_du" },
                });

                CapHoiDapDto kq = await m.GuiAsync(m.NguoiA, cuoc, Guid.NewGuid(), "so du");
                Assert.Single(kq.Reply.Actions);
                Assert.Equal("Mở ví", kq.Reply.Actions[0].Label);
                Assert.Equal("/vi", kq.Reply.Actions[0].Href);
                Assert.Equal("xem_so_du", (await m.ScalarAsync("SELECT tools_used[1] FROM messages WHERE sender = 'assistant'"))!.ToString());

                DanhSachTinDto ds = await m.ChayAsync(s => s.LietKeTinAsync(m.NguoiA, cuoc, null, null, CancellationToken.None));
                Assert.Equal("/vi", ds.Items[1].Actions[0].Href);
                Assert.Empty(ds.Items[0].Actions);
            }
        }
    }
}
