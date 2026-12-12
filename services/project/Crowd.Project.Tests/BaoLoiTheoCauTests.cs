using System;
using System.Collections.Generic;
using System.Linq;
using Crowd.Labeling;
using Crowd.Project.Api.Services;
using Crowd.Project.Domain.Annotations;
using Crowd.Project.Domain.Common;
using Crowd.Project.Domain.Datasets;
using Crowd.Project.Domain.Reports;
using Crowd.Project.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Crowd.Project.Tests
{
    /// <summary>
    /// Man "cau bi bao loi" gom theo cau (khong lo nguoi bao), cau bi loai khong nam trong ket qua, bo loc tien trinh nap
    /// cua danh sach cau. Phan can database that (GROUP BY chay duoc, upsert bo dem trung) kiem bang E2E; o day kiem
    /// luat thuan + cau truy van dich sang SQL duoc + chi muc co trong model.
    /// </summary>
    public sealed class BaoLoiTheoCauTests
    {
        private static readonly string[] CotChiMucMau = new string[] { "project_id", "sample_id" };
        // EF luu cot INCLUDE bang ten thuoc tinh; migration moi doi sang ten cot (state, created_at, reason).
        private static readonly string[] CotKemChiMucMau = new string[] { "State", "CreatedAt", "Reason" };

        private static ProjectDbContext TaoDb()
        {
            DbContextOptions<ProjectDbContext> options = new DbContextOptionsBuilder<ProjectDbContext>()
                .UseNpgsql("Host=khong-ket-noi;Database=x")
                .Options;
            return new ProjectDbContext(options);
        }

        private static LabelAnnotation Nhan(Guid sampleId)
        {
            LabelPayload p = LabelPayload.Tao(ResultAggregatorTests.TapNhan, "{\"loai\":{\"labelIds\":[\"cho\"]}}", null);
            return LabelAnnotation.TaoTuBaiNop(Guid.NewGuid(), Guid.NewGuid(), sampleId, Guid.NewGuid(), p);
        }

        [Fact]
        public void Cau_da_loai_va_nhan_cua_no_khong_nam_trong_ket_qua()
        {
            Guid a = Guid.NewGuid();
            Guid b = Guid.NewGuid();
            Guid c = Guid.NewGuid();
            List<LabelAnnotation> nhan = new List<LabelAnnotation> { Nhan(a), Nhan(b), Nhan(b), Nhan(c) };

            List<LabelAnnotation> con = AnnotationService.BoNhanCauDaLoai(nhan, new HashSet<Guid> { b });

            Assert.Equal(2, con.Count);
            Assert.DoesNotContain(con, x => x.SampleId == b);
            // Thu tu cac nhan con lai giu nguyen (dau van tay ket qua phu thuoc thu tu).
            Assert.Equal(new Guid[] { a, c }, con.Select(x => x.SampleId).ToArray());
        }

        [Fact]
        public void Khong_cau_nao_bi_loai_thi_giu_nguyen_nhan()
        {
            List<LabelAnnotation> nhan = new List<LabelAnnotation> { Nhan(Guid.NewGuid()), Nhan(Guid.NewGuid()) };
            Assert.Equal(nhan, AnnotationService.BoNhanCauDaLoai(nhan, new HashSet<Guid>()));
        }

        [Theory]
        [InlineData(0, 3, "open")]
        [InlineData(0, 0, "dismissed")]
        [InlineData(2, 0, "excluded")]
        [InlineData(1, 2, "excluded")]
        public void Trang_thai_cua_cau_suy_tu_cac_luot_bao(int soLoai, int soMo, string mongDoi)
        {
            Assert.Equal(mongDoi, BaoLoiService.TrangThaiCuaCau(soLoai, soMo));
        }

        [Theory]
        [InlineData(null, null, "all")]
        [InlineData("", "", "all")]
        [InlineData("ready", null, "ready")]
        [InlineData("FAILED", null, "failed")]
        [InlineData("processing", null, "processing")]
        [InlineData("all", null, "all")]
        [InlineData(null, "san_sang", "ready")]
        [InlineData(null, "loi", "failed")]
        [InlineData(null, "dang_xu_ly", "processing")]
        [InlineData("ready", "loi", "ready")]
        public void Bo_loc_tien_trinh_nap_nhan_ten_moi_va_ten_cu(string? state, string? trangThai, string mongDoi)
        {
            Assert.Equal(mongDoi, MauService.ChuanHoaBoLocTrangThai(state, trangThai));
        }

        [Fact]
        public void Bo_loc_tien_trinh_nap_sai_bi_tu_choi()
        {
            Assert.Equal("trang_thai_khong_hop_le", Assert.Throws<InvalidValueException>(() => MauService.ChuanHoaBoLocTrangThai("nhap", null)).Code);
        }

        [Fact]
        public void Truy_van_gop_theo_cau_dich_duoc_sang_SQL_mot_GROUP_BY()
        {
            using (ProjectDbContext db = TaoDb())
            {
                Guid duAn = Guid.NewGuid();
                IQueryable<NhomCauBaoLoi> nhom = BaoLoiService.NhomTheoCau(db.SampleReports.Where(r => r.ProjectId == duAn))
                    .Where(x => x.SoLoai == 0 && x.SoMo > 0);

                string sql = nhom
                    .OrderBy(x => x.SoLoai == 0 && x.SoMo > 0 ? 0 : 1)
                    .ThenByDescending(x => x.SoLuot)
                    .ThenByDescending(x => x.MoiNhat)
                    .ThenBy(x => x.SampleId)
                    .Skip(20)
                    .Take(20)
                    .ToQueryString();

                Assert.Contains("GROUP BY", sql, StringComparison.Ordinal);
                Assert.Contains("sample_id", sql, StringComparison.Ordinal);
                Assert.Contains("LIMIT", sql, StringComparison.Ordinal);
                // Khong co ten / ma nguoi bao trong ket qua truy van gom.
                Assert.DoesNotContain("labeler_id", sql, StringComparison.Ordinal);

                // Dem va tong luot bao cung dich duoc (khong nem InvalidOperationException).
                Assert.False(string.IsNullOrEmpty(nhom.Select(x => x.SoLuot).ToQueryString()));
            }
        }

        [Fact]
        public void Model_co_chi_muc_cho_man_cau_bi_bao_va_cau_da_loai()
        {
            using (ProjectDbContext db = TaoDb())
            {
                IModel model = db.GetService<IDesignTimeModel>().Model;

                IEntityType bao = model.FindEntityType(typeof(SampleReport))!;
                IIndex mau = bao.GetIndexes().Single(i => i.GetDatabaseName() == "ix_sample_reports_mau");
                Assert.Equal(CotChiMucMau, mau.Properties.Select(p => p.GetColumnName()).ToArray());
                Assert.Equal(CotKemChiMucMau, ((string[])mau.FindAnnotation("Npgsql:IndexInclude")!.Value!));

                IEntityType cau = model.FindEntityType(typeof(Sample))!;
                IIndex daLoai = cau.GetIndexes().Single(i => i.GetDatabaseName() == "ix_samples_da_loai");
                Assert.Equal("excluded_at IS NOT NULL", daLoai.GetFilter());

                IEntityType dem = model.FindEntityType(typeof(DemFileTrung))!;
                Assert.Equal("ingest_duplicate_counters", dem.GetTableName());
                Assert.Equal("project_id", dem.FindPrimaryKey()!.Properties.Single().GetColumnName());
            }
        }
    }
}
