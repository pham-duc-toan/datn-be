using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Crowd.Reco.Api.Helpers;
using Crowd.Reco.Api.Services;
using Crowd.Reco.Domain;
using Xunit;

namespace Crowd.Reco.Tests
{
    /// <summary>Tim kiem du an (3.62): dung truy van ES, anh xa dieu kien nguoi tim → bo loc, con tro. Tai lieu index + mapping do project-svc ghi — test o Crowd.Project.Tests.</summary>
    public sealed class TimKiemTests
    {
        private static readonly DateTimeOffset Gio = new DateTimeOffset(2026, 12, 14, 3, 0, 0, TimeSpan.Zero);

        private static LabelerGoiY Nguoi(
            bool xacMinh = false, bool duTuoi = false, int? uyTin = null, IEnumerable<Guid>? loaiTru = null,
            IEnumerable<Guid>? thanhVien = null, IEnumerable<Guid>? chan = null)
        {
            return new LabelerGoiY
            {
                UserId = Guid.Parse("11111111-1111-1111-1111-111111111111"),
                Level = 2,
                Reputation = uyTin,
                IdentityVerified = xacMinh,
                Adult = duTuoi,
                SoThich = new SoThich(),
                LoaiTru = new HashSet<Guid>(loaiTru ?? Array.Empty<Guid>()),
                ThanhVien = new HashSet<Guid>(thanhVien ?? Array.Empty<Guid>()),
                DoanhNghiepChan = new HashSet<Guid>(chan ?? Array.Empty<Guid>()),
            };
        }

        private static string Json(JsonObject o)
        {
            return o.ToJsonString();
        }

        [Fact]
        public void Khong_tu_khoa_thi_khong_co_must_chi_loc()
        {
            JsonObject q = TruyVanTimKiem.Dung(new BoLocTimKiem(), Nguoi(), 20, null, true, Gio);
            JsonObject b = q["query"]!["bool"]!.AsObject();
            Assert.Null(b["must"]);
            Assert.NotNull(q["aggs"]!["domains"]);
            Assert.Equal(20, q["size"]!.GetValue<int>());
        }

        [Fact]
        public void Tu_khoa_co_dau_khop_chinh_xac_khong_dau_cho_go_sai()
        {
            JsonObject q = TruyVanTimKiem.Dung(new BoLocTimKiem { Q = "  gán nhãn y tế " }, Nguoi(), 20, null, false, Gio);
            string s = Json(q);
            Assert.Equal("gán nhãn y tế", q["query"]!["bool"]!["must"]![0]!["bool"]!["should"]![0]!["multi_match"]!["query"]!.GetValue<string>());
            Assert.Contains("name^4", s, StringComparison.Ordinal);
            Assert.Contains("name.ghep^3", s, StringComparison.Ordinal);
            Assert.Contains("name.khong_dau^2", s, StringComparison.Ordinal);
            // Chi nhanh khong dau co fuzziness.
            JsonArray should = q["query"]!["bool"]!["must"]![0]!["bool"]!["should"]!.AsArray();
            Assert.Null(should[0]!["multi_match"]!["fuzziness"]);
            Assert.Equal("AUTO", should[1]!["multi_match"]!["fuzziness"]!.GetValue<string>());
            Assert.Null(q["aggs"]);
        }

        [Fact]
        public void Tu_khoa_qua_dai_bi_cat()
        {
            string dai = new string('a', 500);
            Assert.Equal(TruyVanTimKiem.DoDaiQToiDa, TruyVanTimKiem.Cat(dai).Length);
        }

        [Fact]
        public void Nguoi_chua_xac_minh_va_chua_du_tuoi_khong_thay_du_an_can_xac_minh_hay_nhay_cam()
        {
            string s = Json(TruyVanTimKiem.Dung(new BoLocTimKiem(), Nguoi(), 20, null, false, Gio));
            Assert.Contains("{\"term\":{\"require_verified_identity\":true}}", s, StringComparison.Ordinal);
            Assert.Contains("{\"term\":{\"sensitive_content\":true}}", s, StringComparison.Ordinal);

            string daXacMinh = Json(TruyVanTimKiem.Dung(new BoLocTimKiem(), Nguoi(xacMinh: true, duTuoi: true), 20, null, false, Gio));
            Assert.DoesNotContain("require_verified_identity\":true", daXacMinh, StringComparison.Ordinal);
            Assert.DoesNotContain("sensitive_content\":true", daXacMinh, StringComparison.Ordinal);
        }

        [Fact]
        public void Du_an_rieng_tu_chi_hien_khi_la_thanh_vien()
        {
            Guid tv = Guid.NewGuid();
            string s = Json(TruyVanTimKiem.Dung(new BoLocTimKiem(), Nguoi(thanhVien: new[] { tv }), 20, null, false, Gio));
            Assert.Contains("{\"term\":{\"is_private\":false}}", s, StringComparison.Ordinal);
            Assert.Contains("{\"ids\":{\"values\":[\"" + tv + "\"]}}", s, StringComparison.Ordinal);

            string ngoai = Json(TruyVanTimKiem.Dung(new BoLocTimKiem(), Nguoi(), 20, null, false, Gio));
            Assert.Contains("{\"bool\":{\"should\":[{\"term\":{\"is_private\":false}}],\"minimum_should_match\":1}}", ngoai, StringComparison.Ordinal);
        }

        [Fact]
        public void Loai_tru_du_an_da_nop_an_va_nguoi_thue_da_chan_va_du_an_cua_minh()
        {
            Guid daNop = Guid.NewGuid();
            Guid chuChan = Guid.NewGuid();
            JsonObject q = TruyVanTimKiem.Dung(new BoLocTimKiem(), Nguoi(loaiTru: new[] { daNop }, chan: new[] { chuChan }), 20, null, false, Gio);
            string mustNot = q["query"]!["bool"]!["must_not"]!.ToJsonString();
            Assert.Contains("\"owner_id\":\"11111111-1111-1111-1111-111111111111\"", mustNot, StringComparison.Ordinal);
            Assert.Contains("{\"ids\":{\"values\":[\"" + daNop + "\"]}}", mustNot, StringComparison.Ordinal);
            Assert.Contains("{\"terms\":{\"owner_id\":[\"" + chuChan + "\"]}}", mustNot, StringComparison.Ordinal);
        }

        [Fact]
        public void Chua_co_uy_tin_thi_bo_du_an_dat_nguong_uy_tin()
        {
            string chuaCo = Json(TruyVanTimKiem.Dung(new BoLocTimKiem(), Nguoi(), 20, null, false, Gio));
            Assert.Contains("{\"exists\":{\"field\":\"min_reputation\"}}", chuaCo, StringComparison.Ordinal);
            string co = Json(TruyVanTimKiem.Dung(new BoLocTimKiem(), Nguoi(uyTin: 70), 20, null, false, Gio));
            Assert.Contains("\"min_reputation\":{\"lte\":70}", co, StringComparison.Ordinal);
            Assert.Contains("\"min_level\":{\"lte\":2}", co, StringComparison.Ordinal);
        }

        [Fact]
        public void Bo_loc_nguoi_dung_chon_thanh_dieu_kien()
        {
            BoLocTimKiem loc = new BoLocTimKiem
            {
                Modality = "image",
                Domain = "y-te",
                Language = "vi",
                Tool = "bbox",
                MinReward = 20000,
                MaxQuestions = 40,
                DeadlineBefore = new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero),
                NoEntranceTest = true,
            };
            string f = TruyVanTimKiem.Dung(loc, Nguoi(), 20, null, false, Gio)["query"]!["bool"]!["filter"]!.ToJsonString();
            Assert.Contains("{\"term\":{\"modality\":\"image\"}}", f, StringComparison.Ordinal);
            Assert.Contains("{\"term\":{\"domains\":\"y-te\"}}", f, StringComparison.Ordinal);
            Assert.Contains("{\"term\":{\"tool_kinds\":\"bbox\"}}", f, StringComparison.Ordinal);
            Assert.Contains("\"reward_vnd\":{\"gte\":20000}", f, StringComparison.Ordinal);
            Assert.Contains("\"question_count\":{\"lte\":40}", f, StringComparison.Ordinal);
            Assert.Contains("\"deadline\":{\"lte\":\"2026-12-31T00:00:00.0000000Z\"}", f, StringComparison.Ordinal);
            Assert.Contains("{\"term\":{\"require_entrance_test\":false}}", f, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("relevance", "_score")]
        [InlineData("reward", "reward_vnd")]
        [InlineData("deadline", "deadline")]
        [InlineData("newest", "published_at")]
        public void Sap_xep_luon_chot_bang_id(string sort, string dau)
        {
            JsonArray s = TruyVanTimKiem.Dung(new BoLocTimKiem { Sort = sort }, Nguoi(), 20, null, false, Gio)["sort"]!.AsArray();
            Assert.Contains(dau, s[0]!.ToJsonString(), StringComparison.Ordinal);
            Assert.Equal("{\"id\":\"asc\"}", s[s.Count - 1]!.ToJsonString());
        }

        [Fact]
        public void Con_tro_viet_roi_doc_lai_giu_nguyen_va_chuoi_rac_thi_null()
        {
            TruyVanTimKiem.ConTroTim c = new TruyVanTimKiem.ConTroTim { ViTri = 40, SauCung = new JsonArray(12.5, 1765000000000, "abc") };
            TruyVanTimKiem.ConTroTim? lai = TruyVanTimKiem.ConTroTim.Doc(c.Viet());
            Assert.NotNull(lai);
            Assert.Equal(40, lai!.ViTri);
            Assert.Equal("[12.5,1765000000000,\"abc\"]", lai.SauCung!.ToJsonString());
            Assert.Null(TruyVanTimKiem.ConTroTim.Doc("!!rac!!"));
            Assert.Null(TruyVanTimKiem.ConTroTim.Doc(null));
        }

        [Fact]
        public void Diem_ca_nhan_chi_nhan_nhe_toi_da_15_phan_tram()
        {
            Assert.Equal(11.5, TimKiemService.DiemCuoi(10, 5, 5), 9);
            Assert.Equal(8.5, TimKiemService.DiemCuoi(10, 0, 5), 9);
            Assert.Equal(10, TimKiemService.DiemCuoi(10, 0, 0), 9);
            // Lien quan cao hon 35 % thi ca nhan khong lat duoc thu tu.
            Assert.True(TimKiemService.DiemCuoi(13.6, 0, 5) > TimKiemService.DiemCuoi(10, 5, 5));
        }

        [Fact]
        public void Goi_y_dung_bool_prefix_va_toi_da_8()
        {
            JsonObject q = TruyVanTimKiem.GoiY("gan nh", Nguoi(), Gio);
            Assert.Equal(8, q["size"]!.GetValue<int>());
            Assert.Equal("bool_prefix", q["query"]!["bool"]!["must"]![0]!["multi_match"]!["type"]!.GetValue<string>());
            Assert.NotNull(q["query"]!["bool"]!["must_not"]);
        }

        [Fact]
        public void Loc_han_chot_trong_truy_van_khong_han_hoac_han_con_o_tuong_lai()
        {
            JsonArray filter = TruyVanTimKiem.Dung(new BoLocTimKiem(), Nguoi(), 20, null, false, Gio)["query"]!["bool"]!["filter"]!.AsArray();
            string han = filter[0]!.ToJsonString();
            Assert.Contains("{\"must_not\":[{\"exists\":{\"field\":\"deadline\"}}]}", han, StringComparison.Ordinal);
            Assert.Contains("{\"range\":{\"deadline\":{\"gt\":\"2026-12-14T03:00:00.0000000Z\"}}}", han, StringComparison.Ordinal);
            Assert.Contains("\"minimum_should_match\":1", han, StringComparison.Ordinal);

            // Goi y khi dang go cung loc han chot.
            string goiY = TruyVanTimKiem.GoiY("gan", Nguoi(), Gio)["query"]!["bool"]!["filter"]!.ToJsonString();
            Assert.Contains("\"deadline\":{\"gt\":\"2026-12-14T03:00:00.0000000Z\"}", goiY, StringComparison.Ordinal);
        }

        [Fact]
        public void Loc_so_cau_toi_da_chi_khi_co_chon_va_khong_con_loc_theo_phut()
        {
            string khong = Json(TruyVanTimKiem.Dung(new BoLocTimKiem(), Nguoi(), 20, null, false, Gio));
            Assert.DoesNotContain("question_count", khong, StringComparison.Ordinal);
            Assert.DoesNotContain("est_minutes", khong, StringComparison.Ordinal);

            string co = Json(TruyVanTimKiem.Dung(new BoLocTimKiem { MaxQuestions = 25 }, Nguoi(), 20, null, false, Gio));
            Assert.Contains("{\"range\":{\"question_count\":{\"lte\":25}}}", co, StringComparison.Ordinal);
        }
    }
}
