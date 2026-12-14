using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Crowd.Labeling;
using Crowd.Project.Domain.Collections;
using Crowd.Project.Domain.Common;
using Crowd.Project.Domain.Projects;
using Crowd.Project.Infrastructure.Persistence;
using Crowd.Project.Infrastructure.Search;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Crowd.Project.Tests
{
    /// <summary>
    /// Tai lieu index tim kiem + viec phat hien du an can dong bo (kien truc 3.62) — THUAN, khong ES, khong database:
    /// dung dung truong theo mapping (khong con est_minutes), chi du an DANG NHAN BAI moi co tai lieu (cong thuc cot accepting cua
    /// v_reco_projects), ChangeTracker thay du an / dot thu bai Added / Modified / Deleted.
    /// </summary>
    public sealed class TaiLieuTimKiemTests
    {
        internal static readonly DateTimeOffset Luc = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
        private static readonly DateTimeOffset BayGio = Luc.AddDays(1);
        private static readonly string[] KindMongDoi = { "classification", "bbox" };
        private static readonly string[] CauHoiMongDoi = { "Ảnh chụp bộ phận nào?", "Khoanh vùng tổn thương." };
        private static readonly string[] LopMongDoi = { "phoi", "tim", "gan" };

        /// <summary>Du an dang chay: 2 cong cu (phan loai + khung), linh vuc y-te, ngon ngu vi, han chot sau Luc 30 ngay.</summary>
        internal static LabelingProject DangChay(ProjectVisibility hienThi = ProjectVisibility.Public, string? moTa = "mo ta ngan", string linhVuc = "y-te")
        {
            LabelingProject p = LabelingProject.Tao(Guid.NewGuid(), "Gán nhãn ảnh y tế", moTa, Modalities.Image, hienThi, Luc, QuyDinhMau.DuAn);
            p.DatLabelSchema(
                LabelSchema.Doc(
                    "{\"modality\":\"image\",\"tools\":["
                    + "{\"name\":\"loai\",\"kind\":\"classification\",\"question\":\"Ảnh chụp bộ phận nào?\",\"classes\":[\"phoi\",\"tim\"]},"
                    + "{\"name\":\"khung\",\"kind\":\"bbox\",\"question\":\"Khoanh vùng tổn thương.\",\"classes\":[\"tim\",\"gan\"]}]}"),
                Luc);
            p.DatCauHinhGia(100000, 5, Luc.AddDays(30), Luc, QuyDinhMau.DuAn);
            p.DatNhan(new List<string> { linhVuc }, new List<string> { "vi" }, Luc);
            p.YeuCauPublish(100, 0, 30, false, QuyDinhMau.DuAn, null, Luc);
            p.XacNhanDaKyQuy(Luc);
            p.Duyet(Luc);
            return p;
        }

        internal static CollectionRound Dot(LabelingProject p)
        {
            return CollectionRound.Mo(p.Id, Luc);
        }

        [Fact]
        public void Tai_lieu_du_truong_theo_mapping_va_khong_con_est_minutes()
        {
            LabelingProject p = DangChay();
            TaiLieuTimKiem? t = TaiLieuTimKiem.Dung(p, Dot(p), BayGio);

            Assert.NotNull(t);
            JsonObject o = t!.Nguon;
            Assert.Equal(p.Id, t.Id);
            Assert.Equal(p.Id.ToString(), o["id"]!.GetValue<string>());
            Assert.Equal("Gán nhãn ảnh y tế", o["name"]!.GetValue<string>());
            Assert.Equal("Gán nhãn ảnh y tế", o["name_goi_y"]!.GetValue<string>());
            Assert.Equal("image", o["modality"]!.GetValue<string>());
            Assert.Equal(100000, o["reward_vnd"]!.GetValue<long>());
            Assert.Equal(5, o["slots"]!.GetValue<int>());
            Assert.Equal(100, o["question_count"]!.GetValue<int>());
            Assert.Equal(p.OwnerId.ToString(), o["owner_id"]!.GetValue<string>());
            Assert.False(o["is_private"]!.GetValue<bool>());
            Assert.Equal("y-te", o["domains"]![0]!.GetValue<string>());
            Assert.Equal("vi", o["languages"]![0]!.GetValue<string>());
            Assert.NotNull(o["deadline"]);
            Assert.Equal(Luc.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture), o["published_at"]!.GetValue<string>());

            // tool_kinds / tool_questions / class_names rut tu label_schema (khong trung).
            Assert.Equal(KindMongDoi, o["tool_kinds"]!.AsArray().Select(x => x!.GetValue<string>()).ToArray());
            Assert.Equal(CauHoiMongDoi, o["tool_questions"]!.AsArray().Select(x => x!.GetValue<string>()).ToArray());
            Assert.Equal(LopMongDoi, o["class_names"]!.AsArray().Select(x => x!.GetValue<string>()).ToArray());

            Assert.False(o.ContainsKey("est_minutes"));
        }

        [Fact]
        public void Tai_lieu_co_dung_cac_truong_cua_mapping_khong_thua_khong_thieu()
        {
            JsonNode mapping = JsonNode.Parse(EsGhiTimKiem.Mapping)!;
            Assert.Equal("strict", mapping["mappings"]!["dynamic"]!.GetValue<string>());
            HashSet<string> truongMapping = new HashSet<string>(mapping["mappings"]!["properties"]!.AsObject().Select(x => x.Key));

            LabelingProject p = DangChay();
            HashSet<string> truongTaiLieu = new HashSet<string>(TaiLieuTimKiem.Dung(p, Dot(p), BayGio)!.Nguon.Select(x => x.Key));

            Assert.Equal(truongMapping, truongTaiLieu);
            Assert.DoesNotContain("est_minutes", truongMapping);
            Assert.Equal("projects_v2", EsGhiTimKiem.ChiMucHienTai);
        }

        [Fact]
        public void Du_an_rieng_tu_danh_dau_is_private()
        {
            LabelingProject p = DangChay(ProjectVisibility.Private);
            Assert.True(TaiLieuTimKiem.Dung(p, Dot(p), BayGio)!.Nguon["is_private"]!.GetValue<bool>());
        }

        [Fact]
        public void Mo_ta_cat_300_ky_tu_nhu_view()
        {
            string dai = new string('a', 500);
            Assert.Equal(300, TaiLieuTimKiem.CatMoTa(dai).Length);
            Assert.Equal("ngan", TaiLieuTimKiem.CatMoTa("ngan"));
            Assert.Equal(string.Empty, TaiLieuTimKiem.CatMoTa(null));

            // Cat theo KY TU (code point): 299 chu + mot ky tu hai don vi UTF-16 o vi tri 300 → giu nguyen, khong cat doi cap thay the.
            string emoji = new string('a', 299) + "😀" + "bbb";
            string cat = TaiLieuTimKiem.CatMoTa(emoji);
            Assert.EndsWith("😀", cat, StringComparison.Ordinal);
            Assert.Equal(301, cat.Length);
        }

        [Fact]
        public void Mo_ta_trong_tai_lieu_da_cat()
        {
            LabelingProject p = DangChay(moTa: new string('b', 450));
            Assert.Equal(300, TaiLieuTimKiem.Dung(p, Dot(p), BayGio)!.Nguon["description"]!.GetValue<string>().Length);
        }

        [Fact]
        public void Chi_du_an_dang_nhan_bai_moi_co_tai_lieu()
        {
            LabelingProject p = DangChay();
            CollectionRound dot = Dot(p);
            Assert.NotNull(TaiLieuTimKiem.Dung(p, dot, BayGio));

            // Khong co dot thu bai.
            Assert.Null(TaiLieuTimKiem.Dung(p, null, BayGio));

            // Dot da dong (het han / ket thuc som).
            CollectionRound daDong = Dot(p);
            daDong.DongThuBai("het_han");
            Assert.Null(TaiLieuTimKiem.Dung(p, daDong, BayGio));

            // Qua han chot ma worker chua kip dong dot.
            Assert.Null(TaiLieuTimKiem.Dung(p, dot, Luc.AddDays(31)));

            // Tam dung.
            LabelingProject tamDung = DangChay();
            tamDung.TamDung(Luc);
            Assert.Null(TaiLieuTimKiem.Dung(tamDung, Dot(tamDung), BayGio));

            // Chua duyet (Nhap).
            LabelingProject nhap = LabelingProject.Tao(Guid.NewGuid(), "Nhap", null, Modalities.Image, ProjectVisibility.Public, Luc, QuyDinhMau.DuAn);
            Assert.Null(TaiLieuTimKiem.Dung(nhap, null, BayGio));
        }

        [Fact]
        public void Khong_han_chot_van_dang_nhan_bai()
        {
            LabelingProject p = LabelingProject.Tao(Guid.NewGuid(), "Khong han", null, Modalities.Image, ProjectVisibility.Public, Luc, QuyDinhMau.DuAn);
            p.DatLabelSchema(LabelingProjectTests.PhanLoaiAnh("a", "b"), Luc);
            p.DatCauHinhGia(100000, 5, Luc.AddDays(30), Luc, QuyDinhMau.DuAn);
            p.YeuCauPublish(100, 0, 30, false, QuyDinhMau.DuAn, null, Luc);
            p.XacNhanDaKyQuy(Luc);
            p.Duyet(Luc);

            // Cot deadline cho phep null (view v_reco_projects xu ly); domain luc tao luon dat han nen dat thang qua setter rieng.
            typeof(LabelingProject).GetProperty(nameof(LabelingProject.Deadline))!.SetValue(p, null);

            TaiLieuTimKiem? t = TaiLieuTimKiem.Dung(p, Dot(p), Luc.AddDays(400));
            Assert.NotNull(t);
            Assert.Null(t!.Nguon["deadline"]);
        }

        // ------------------------------------------------------------------ du an can dong bo (ChangeTracker)

        private static ProjectDbContext DbKhongKetNoi()
        {
            return new ProjectDbContext(new DbContextOptionsBuilder<ProjectDbContext>().UseNpgsql("Host=localhost;Database=khong_ket_noi").Options);
        }

        [Fact]
        public void Du_an_them_moi_va_dot_thu_bai_them_moi_vao_danh_sach_can_dong_bo()
        {
            using (ProjectDbContext db = DbKhongKetNoi())
            {
                LabelingProject a = DangChay();
                LabelingProject b = DangChay();
                db.Projects.Add(a);
                db.CollectionRounds.Add(Dot(b));

                IReadOnlyList<Guid> ids = db.DuAnCanDongBoTimKiem();
                Assert.Equal(2, ids.Count);
                Assert.Contains(a.Id, ids);
                Assert.Contains(b.Id, ids);
            }
        }

        [Fact]
        public void Du_an_hoac_dot_sua_va_xoa_vao_danh_sach_con_entity_khong_doi_thi_khong()
        {
            using (ProjectDbContext db = DbKhongKetNoi())
            {
                LabelingProject sua = DangChay();
                LabelingProject xoa = DangChay();
                LabelingProject khongDoi = DangChay();
                LabelingProject chiDoiDot = DangChay();
                CollectionRound dotChiDoi = Dot(chiDoiDot);
                db.Projects.Attach(sua);
                db.Projects.Attach(xoa);
                db.Projects.Attach(khongDoi);
                db.Projects.Attach(chiDoiDot);
                db.CollectionRounds.Attach(dotChiDoi);

                Assert.Empty(db.DuAnCanDongBoTimKiem());

                sua.TamDung(BayGio);
                db.Projects.Remove(xoa);
                dotChiDoi.DongThuBai("ket_thuc_som");

                IReadOnlyList<Guid> ids = db.DuAnCanDongBoTimKiem();
                Assert.Equal(3, ids.Count);
                Assert.Contains(sua.Id, ids);
                Assert.Contains(xoa.Id, ids);
                Assert.Contains(chiDoiDot.Id, ids);
                Assert.DoesNotContain(khongDoi.Id, ids);
            }
        }
    }
}
