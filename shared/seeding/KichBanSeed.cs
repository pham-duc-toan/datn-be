using System;
using System.Collections.Generic;
using System.Globalization;
using Crowd.Labeling;

namespace Crowd.Seeding
{
    /// <summary>
    /// KICH BAN SEED — nguon su that duy nhat cua du lieu mau.
    ///
    /// Cau chuyen (du an lam trung tam, docs 3.18 — moi labeler lam HET cac cau cua du an trong mot
    /// bai, nop ca bai; du an ket thuc thi cham theo da so + cau vang, nguoi dat nhan tien thuong):
    ///   - Nguoi thue 1 (biz1) nap 2.000.000d. P1 phan loai rac thai dang chay: lab1 da nop bai, lab2 dang lam do.
    ///     P2 benh la dau cho admin duyet, P3 binh luan dien thoai nhap san sang publish, P4 rac thai dang chay va
    ///     bat buoc test dau vao, P5 tieu de bao (lab1 dang lam), P6 ghi am tieng Viet, P7 so sanh cau tra loi AI
    ///     DA CHAM XONG (lab1, lab2 dat — moi nguoi 30.000d RUT DUOC NGAY; rev1 truot vi khac da so).
    ///   - Nguoi thue 2 (biz2) chua co tien, co mot lenh nap chuyen khoan 1.000.000d chua
    ///     chuyen — de test luong bao "da chuyen" / admin duyet va nhanh "thieu tien". P8 nhap.
    ///   - Nguoi thue 3 (biz3) nap 1.500.000d: P9 phan loai giong cho meo (Oxford-IIIT Pet) dang chay, P10 rac thai
    ///     sau nhom cho admin duyet, P14 so sanh cau tra loi AI dot hai dang chay.
    ///   - Nguoi thue 4 (biz4) nap 1.000.000d: P11 sac thai tieu de tin xe co / doi song dang chay, P12 binh luan dien
    ///     thoai dot hai dang chay, P13 chep loi ghi am doi song nhap.
    ///   - lab3 chua tham gia du an nao — de test tham gia / bai test dau vao.
    ///   - rev1 (tai khoan labeler) lam bai o P7.
    ///
    ///   - Nguoi thue 5, 6, 7 va labeler 4 - 8: P15 - P37 (KichBanSeed.DuAnThem.cs) — du sau loai du lieu, du 14 cong cu.
    ///
    /// Du lieu cua moi du an la DU LIEU THAT tai tu bo du lieu cong khai (DuLieuThat, du-lieu-that/NGUON-DU-LIEU.md):
    /// anh rac thai TrashNet, anh la dau Beans, anh cho meo Oxford-IIIT Pet, tieu de bao tieng Viet, binh luan
    /// Thegioididong, ghi am VLSP2020, cap cau tra loi Orca DPO (ban goc tieng Anh). Dap an (cau vang, bai lam cua labeler seed) lay tu NHAN GOC cua bo du lieu.
    /// </summary>
    public static partial class KichBanSeed
    {
        /// <summary>Mat khau chung cho MOI tai khoan seed. Chi dung o Development.</summary>
        public const string MatKhauChung = "Matkhau@123";

        /// <summary>Phi nen tang chot cho moi du an seed — khop FeeOptions.PlatformFeePercent cua dev.</summary>
        public const int PhanTramPhi = 30;

        /// <summary>Kenh cua lenh nap seed: chuyen khoan ngan hang thu cong (PaymentIntent.ChuyenKhoanThuCong) — cong
        /// thanh toan that (VNPay / MoMo / ZaloPay) khong seed duoc giao dich da tra.</summary>
        public const string CongThanhToan = "manual_transfer";

        /// <summary>Lop cua tap nhan phan loai rac thai (P1, P4) — khop nhan trong danh muc TrashNet.</summary>
        public static readonly IReadOnlyList<string> LopRacThai = new string[] { "giay", "nhua", "kim_loai", "thuy_tinh" };

        // THU TU KHAI BAO QUAN TRONG: truong static khoi tao tu tren xuong, ma du an can tra cuu tai khoan va
        // danh sach mau — nen Users va cac mang mau duoi day phai dung truoc Projects.

        // Mau cua tung du an = id trong du-lieu-that/danh-muc.json. Xen ke cac lop de bai lam khong lien tiep mot loai.
        private static readonly string[] AnhP1 = new string[]
        {
            "glass11", "plastic1", "metal41", "paper1",
            "glass26", "plastic21", "metal1", "paper16",
            "glass81", "plastic106", "metal106", "paper81",
        };

        private static readonly string[] AnhP2 = new string[]
        {
            "beans-val-000", "beans-val-045", "beans-val-092",
            "beans-val-006", "beans-val-051", "beans-val-094",
            "beans-val-005", "beans-val-050", "beans-val-096",
        };

        private static readonly string[] BinhLuanP3 = new string[]
        {
            "binh-luan-000", "binh-luan-055", "binh-luan-002", "binh-luan-009",
            "binh-luan-108", "binh-luan-003", "binh-luan-116", "binh-luan-069",
            "binh-luan-126", "binh-luan-077", "binh-luan-154", "binh-luan-158",
        };

        /// <summary>8 anh de + 3 anh cuoi la cau hoi bai test dau vao.</summary>
        private static readonly string[] AnhP4 = new string[]
        {
            "glass46", "plastic51", "metal71", "paper111",
            "glass31", "plastic36", "metal66", "paper86",
            "glass1", "plastic6", "metal101",
        };

        private static readonly string[] TieuDeP5 = new string[]
        {
            "tieu-de-9", "tieu-de-67", "tieu-de-7", "tieu-de-17", "tieu-de-182",
            "tieu-de-192", "tieu-de-141", "tieu-de-219", "tieu-de-24",
        };

        /// <summary>Vat the nam cheo — de ve khung xoay.</summary>
        private static readonly string[] AnhP8 = new string[]
        {
            "cardboard41", "glass56", "plastic101", "glass96", "metal26", "plastic61",
        };

        /// <summary>Bon giong cho meo, xen ke; anh cuoi la cau vang kiem tra.</summary>
        private static readonly string[] AnhP9 = new string[]
        {
            "oxford-pet-test-009", "oxford-pet-test-036", "oxford-pet-test-035", "oxford-pet-test-067",
            "oxford-pet-test-041", "oxford-pet-test-042", "oxford-pet-test-043", "oxford-pet-test-153",
            "oxford-pet-test-077", "oxford-pet-test-053", "oxford-pet-test-080", "oxford-pet-test-163",
        };

        /// <summary>Sau nhom vat lieu, them bia carton va rac khong tai che duoc.</summary>
        private static readonly string[] AnhP10 = new string[]
        {
            "cardboard1", "trash1", "glass121", "plastic121", "metal121", "paper121",
            "cardboard101", "trash21", "glass141", "plastic141", "metal141", "trash41",
        };

        private static readonly string[] TieuDeP11 = new string[]
        {
            "tieu-de-34", "tieu-de-29", "tieu-de-31", "tieu-de-53", "tieu-de-55", "tieu-de-36",
            "tieu-de-66", "tieu-de-56", "tieu-de-49", "tieu-de-191", "tieu-de-65", "tieu-de-156",
        };

        private static readonly string[] BinhLuanP12 = new string[]
        {
            "binh-luan-004", "binh-luan-031", "binh-luan-013", "binh-luan-005", "binh-luan-052", "binh-luan-041",
            "binh-luan-054", "binh-luan-099", "binh-luan-020", "binh-luan-131", "binh-luan-012", "binh-luan-007",
        };

        private static readonly string[] GhiAmP13 = new string[]
        {
            "vlsp2020-048", "vlsp2020-229", "vlsp2020-230", "vlsp2020-276", "vlsp2020-393", "vlsp2020-019",
        };

        // The ngon ngu (danh muc admin). Khai bao TRUOC Projects: static field khoi tao theo thu tu.
        private static readonly IReadOnlyList<string> TiengViet = new string[] { "vi" };

        private static readonly IReadOnlyList<string> TiengAnh = new string[] { "en" };

        public static readonly IReadOnlyList<SeedUser> Users = TaoUsers();

        public static readonly IReadOnlyList<SeedProject> Projects = TaoProjects();

        public static readonly IReadOnlyList<SeedDeposit> Deposits = TaoDeposits();

        // =====================================================================
        // TRA CUU
        // =====================================================================

        public static SeedUser User(string key)
        {
            foreach (SeedUser u in Users)
            {
                if (u.Key == key)
                {
                    return u;
                }
            }

            throw new InvalidOperationException("Kich ban khong co tai khoan '" + key + "'.");
        }

        public static SeedProject Project(string key)
        {
            foreach (SeedProject p in Projects)
            {
                if (p.Key == key)
                {
                    return p;
                }
            }

            throw new InvalidOperationException("Kich ban khong co du an '" + key + "'.");
        }

        // =====================================================================
        // TAI KHOAN
        // =====================================================================

        private static List<SeedUser> TaoUsers()
        {
            List<SeedUser> ds = new List<SeedUser>();
            ds.Add(TaiKhoan("admin", "admin@crowd.local", "Quản trị viên", "admin"));
            // Nguoi thue la CA NHAN thue gan nhan (kien truc 3.50) — vai tro he thong van ten "business".
            ds.Add(TaiKhoan("biz1", "nguoithue1@crowd.local", "Hoàng Minh Tuấn", "business"));
            ds.Add(TaiKhoan("biz2", "nguoithue2@crowd.local", "Đỗ Thu Hà", "business"));
            ds.Add(TaiKhoan("biz3", "nguoithue3@crowd.local", "Vũ Quang Huy", "business"));
            ds.Add(TaiKhoan("biz4", "nguoithue4@crowd.local", "Phan Thị Mai Anh", "business"));
            ds.Add(TaiKhoan("lab1", "labeler1@crowd.local", "Nguyễn Văn An", "labeler"));
            ds.Add(TaiKhoan("lab2", "labeler2@crowd.local", "Trần Thị Bình", "labeler"));
            ds.Add(TaiKhoan("lab3", "labeler3@crowd.local", "Lê Văn Cường", "labeler"));
            // Reviewer la VAI TRO TRONG DU AN, khong phai vai tro he thong: tai
            // khoan van la labeler, chu du an moi vao P1 voi vai tro reviewer.
            ds.Add(TaiKhoan("rev1", "reviewer1@crowd.local", "Phạm Thị Dung", "labeler"));

            // P15 tro di. Them o CUOI danh sach: so CCCD gia cua nguoi thue sinh theo thu tu (IdentitySeeder).
            ds.Add(TaiKhoan("biz5", "nguoithue5@crowd.local", "Nguyễn Hoàng Long", "business"));
            ds.Add(TaiKhoan("biz6", "nguoithue6@crowd.local", "Trần Khánh Linh", "business"));
            ds.Add(TaiKhoan("biz7", "nguoithue7@crowd.local", "Lý Gia Bảo", "business"));
            ds.Add(TaiKhoan("lab4", "labeler4@crowd.local", "Võ Thu Trang", "labeler"));
            ds.Add(TaiKhoan("lab5", "labeler5@crowd.local", "Đặng Quốc Việt", "labeler"));
            ds.Add(TaiKhoan("lab6", "labeler6@crowd.local", "Bùi Ngọc Hân", "labeler"));
            ds.Add(TaiKhoan("lab7", "labeler7@crowd.local", "Ngô Đức Thịnh", "labeler"));
            ds.Add(TaiKhoan("lab8", "labeler8@crowd.local", "Hồ Thanh Tâm", "labeler"));
            return ds;
        }

        private static SeedUser TaiKhoan(string key, string email, string ten, string vaiTro)
        {
            return new SeedUser
            {
                Key = key,
                Id = SeedIds.Tu("user:" + key),
                Email = email,
                DisplayName = ten,
                Roles = new string[] { vaiTro },
            };
        }

        // =====================================================================
        // DU AN
        // =====================================================================

        private static List<SeedProject> TaoProjects()
        {
            List<SeedProject> ds = new List<SeedProject>();
            ds.Add(TaoP1());
            ds.Add(TaoP2());
            ds.Add(TaoP3());
            ds.Add(TaoP4());
            ds.Add(TaoP5());
            ds.Add(TaoP6());
            ds.Add(TaoP7());
            ds.Add(TaoP8());
            ds.Add(TaoP9());
            ds.Add(TaoP10());
            ds.Add(TaoP11());
            ds.Add(TaoP12());
            ds.Add(TaoP13());
            ds.Add(TaoP14());
            ds.AddRange(TaoDuAnThem());
            return ds;
        }

        /// <summary>
        /// P1 — DANG CHAY: 12 anh rac thai TrashNet (anh 12 la cau vang kiem tra) → de 11 cau. 3 suat, thuong
        /// 50.000d, nguong 80%. lab1 DA NOP bai (dung het), lab2 DANG LAM (nhap 3/11 cau).
        ///
        /// Ky quy 3 x (50.000 + 15.000 phi) = 195.000d.
        /// </summary>
        private static SeedProject TaoP1()
        {
            const string k = "p1";
            Guid id = SeedIds.Tu("project:" + k);

            List<SeedSample> mau = MauAnh(id, k, "rac-thai", AnhP1);

            Guid biz1 = User("biz1").Id;
            SeedGold vang = Vang(k, mau[mau.Count - 1], false);

            List<SeedAttempt> bai = new List<SeedAttempt>
            {
                // lab1: lam dung moi cau (ca cau vang), nop 1 ngay truoc — cho du an ket thuc de cham.
                BaiLam(k, id, "lab1", SeedAttemptState.Submitted, NgayGio(1, 3), NgayGio(1, 0),
                    TraLoiPhanLoai(k, mau, "lab1", 0, mau.Count - 1), 1, 1, null),

                // lab2: dang lam do — 3 cau nhap, chua nop.
                BaiLam(k, id, "lab2", SeedAttemptState.InProgress, TimeSpan.FromHours(2), null,
                    TraLoiPhanLoai(k, mau, "lab2", 0, 3), 1, 0, null),
            };

            return new SeedProject
            {
                Key = k,
                Id = id,
                OwnerId = biz1,
                Name = "Phân loại rác thải sinh hoạt tại nguồn",
                Description = "Ảnh chụp từng món rác thải sinh hoạt (bộ dữ liệu TrashNet). Chọn đúng nhóm vật liệu — "
                    + "giấy, nhựa, kim loại, thủy tinh — để huấn luyện mô hình hỗ trợ phân loại rác tại nguồn.",
                Stage = SeedStage.Running,
                IsPrivate = false,
                Modality = Modalities.Image,
                LabelSchemaJson = TapNhanRacThai,
                RewardVnd = 50000,
                Slots = 3,
                PassThresholdPercent = 80,
                DeadlineInDays = 20,
                RequireEntranceTest = false,
                EntranceQuestionCount = 10,
                EntrancePassPercent = 80,
                CreatedAgo = NgayGio(7, 0),
                EscrowedAgo = NgayGio(6, 0),
                PublishedAgo = NgayGio(5, 23),
                Samples = mau,
                Members = new SeedMember[]
                {
                    new SeedMember { UserId = User("lab1").Id, Role = SeedMemberRole.Labeler },
                    new SeedMember { UserId = User("lab2").Id, Role = SeedMemberRole.Labeler },
                    new SeedMember { UserId = User("rev1").Id, Role = SeedMemberRole.Labeler },
                },
                Gold = new SeedGold[] { vang },
                Attempts = bai,
            };
        }

        /// <summary>
        /// P2 — CHO ADMIN DUYET: 9 anh la dau chup ngoai ruong (Beans). Da ky quy 3 x (20.000 + 6.000) = 78.000d.
        /// Tu huy sau 72 gio neu khong ai duyet (PendingApprovalTimeoutWorker).
        /// </summary>
        private static SeedProject TaoP2()
        {
            const string k = "p2";
            Guid id = SeedIds.Tu("project:" + k);

            return new SeedProject
            {
                Key = k,
                Id = id,
                OwnerId = User("biz1").Id,
                Name = "Nhận diện bệnh trên lá cây đậu",
                Description = "Ảnh lá đậu chụp ngoài ruộng (bộ dữ liệu Beans của Makerere AI Lab). Xác định lá khỏe mạnh "
                    + "hay mắc bệnh đốm góc lá, bệnh gỉ sắt — dữ liệu cho ứng dụng chẩn đoán bệnh cây trồng.",
                Stage = SeedStage.PendingApproval,
                IsPrivate = false,
                Modality = Modalities.Image,
                LabelSchemaJson =
                    "{\"modality\":\"image\",\"tools\":[{\"name\":\"benh_la\",\"kind\":\"classification\","
                    + "\"question\":\"Lá đậu trong ảnh đang ở tình trạng nào?\","
                    + "\"classes\":[\"khoe_manh\",\"dom_goc_la\",\"gi_sat\"]}]}",
                RewardVnd = 20000,
                Slots = 3,
                PassThresholdPercent = 80,
                DeadlineInDays = 20,
                RequireEntranceTest = false,
                EntranceQuestionCount = 10,
                EntrancePassPercent = 80,
                CreatedAgo = NgayGio(1, 0),
                EscrowedAgo = TimeSpan.FromHours(1),
                PublishedAgo = null,
                Samples = MauAnh(id, k, "la-dau", AnhP2),
                Members = Array.Empty<SeedMember>(),
                Gold = Array.Empty<SeedGold>(),
                Attempts = Array.Empty<SeedAttempt>(),
            };
        }

        /// <summary>
        /// P3 — NHAP, SAN SANG PUBLISH: 12 binh luan that cua khach mua dien thoai (Thegioididong) — de test saga
        /// ky quy tu dau. Hai cong cu: cam xuc (chon mot) va khia canh duoc nhac toi (chon nhieu).
        /// Ky quy se la 3 x (30.000 + 9.000) = 117.000d.
        /// </summary>
        private static SeedProject TaoP3()
        {
            const string k = "p3";
            Guid id = SeedIds.Tu("project:" + k);

            List<SeedSample> mau = MauVanBan(k, "binh-luan", BinhLuanP3);

            return new SeedProject
            {
                Key = k,
                Id = id,
                OwnerId = User("biz1").Id,
                Name = "Đánh giá cảm xúc bình luận điện thoại",
                Description = "Bình luận thật của khách mua điện thoại trên Thế Giới Di Động. Chọn cảm xúc chung của "
                    + "bình luận và các khía cạnh sản phẩm được nhắc tới (pin, màn hình, camera, dịch vụ...).",
                Stage = SeedStage.Draft,
                IsPrivate = false,
                Modality = Modalities.Text,
                Languages = TiengViet,
                LabelSchemaJson =
                    "{\"modality\":\"text\",\"tools\":["
                    + "{\"name\":\"cam_xuc\",\"kind\":\"classification\",\"classes\":[\"tich_cuc\",\"tieu_cuc\",\"trung_tinh\"],"
                    + "\"question\":\"Bình luận thể hiện cảm xúc gì về sản phẩm?\"},"
                    + "{\"name\":\"khia_canh\",\"kind\":\"classification\",\"allowMultiple\":true,"
                    + "\"classes\":[\"pin\",\"man_hinh\",\"camera\",\"hieu_nang\",\"am_thanh\",\"ket_noi\",\"thiet_ke\",\"gia_ca\",\"dich_vu\"],"
                    + "\"question\":\"Bình luận nhắc tới những khía cạnh nào của sản phẩm?\"}]}",
                RewardVnd = 30000,
                Slots = 3,
                PassThresholdPercent = 80,
                DeadlineInDays = 20,
                RequireEntranceTest = false,
                EntranceQuestionCount = 10,
                EntrancePassPercent = 80,
                CreatedAgo = TimeSpan.FromHours(2),
                EscrowedAgo = null,
                PublishedAgo = null,
                Samples = mau,
                Members = Array.Empty<SeedMember>(),
                Gold = Array.Empty<SeedGold>(),
                Attempts = Array.Empty<SeedAttempt>(),
            };
        }

        /// <summary>
        /// P8 — NHAP, cong cu hinh hoc: khung XOAY (rotatable), da giac, diem moc tren anh rac thai co vat the nam
        /// cheo. Nguoi thue bam publish de thu ca luong (ky quy, gop nhan khung xoay theo trung vi goc, xuat
        /// yolo-obb / yolo-seg / coco-keypoints). Nhap thi chi project-svc seed — cac service khac khong co ban sao.
        /// </summary>
        private static SeedProject TaoP8()
        {
            const string k = "p8";
            Guid id = SeedIds.Tu("project:" + k);

            return new SeedProject
            {
                Key = k,
                Id = id,
                OwnerId = User("biz2").Id,
                Name = "Khoanh vùng vật thể rác thải: khung xoay, đa giác, điểm tâm",
                Description = "Ảnh rác thải (TrashNet) có vật thể nằm chéo. Vẽ khung xoay ôm sát vật thể, khoanh đường "
                    + "viền bằng đa giác và đặt điểm tâm — dữ liệu cho mô hình phát hiện vật thể có hướng.",
                Stage = SeedStage.Draft,
                IsPrivate = false,
                Modality = Modalities.Image,
                LabelSchemaJson = "{\"modality\":\"image\",\"tools\":["
                    + "{\"name\":\"khung\",\"kind\":\"bbox\",\"classes\":[\"chai_lo\",\"lon\",\"hop\"],\"rotatable\":true,"
                    + "\"question\":\"Vẽ khung ôm sát vật thể, xoay khung theo hướng vật thể và chọn loại vật thể.\"},"
                    + "{\"name\":\"vung\",\"kind\":\"polygon\",\"classes\":[\"vat_the\"],\"question\":\"Khoanh đường viền vật thể bằng đa giác.\"},"
                    + "{\"name\":\"diem\",\"kind\":\"keypoint\",\"classes\":[\"tam\"],\"question\":\"Đặt một điểm vào tâm vật thể.\"}]}",
                RewardVnd = 40000,
                Slots = 3,
                PassThresholdPercent = 75,
                DeadlineInDays = 20,
                RequireEntranceTest = false,
                EntranceQuestionCount = 10,
                EntrancePassPercent = 80,
                CreatedAgo = TimeSpan.FromHours(1),
                EscrowedAgo = null,
                PublishedAgo = null,
                Samples = MauAnh(id, k, "vat-the", AnhP8),
                Members = Array.Empty<SeedMember>(),
                Gold = Array.Empty<SeedGold>(),
                Attempts = Array.Empty<SeedAttempt>(),
            };
        }

        /// <summary>
        /// P4 — DANG CHAY, BAT BUOC TEST DAU VAO: 3 cau, dau khi dung ≥ 60% (2/3).
        /// 8 anh rac thai thuong (de 8 cau) + 3 anh lam cau test. Ky quy 3 x (40.000 + 12.000) = 156.000d.
        /// </summary>
        private static SeedProject TaoP4()
        {
            const string k = "p4";
            Guid id = SeedIds.Tu("project:" + k);

            List<SeedSample> mau = MauAnh(id, k, "rac-thai", AnhP4);

            return new SeedProject
            {
                Key = k,
                Id = id,
                OwnerId = User("biz1").Id,
                Name = "Phân loại rác thải – yêu cầu bài kiểm tra đầu vào",
                Description = "Cùng bài toán phân loại rác thải (TrashNet) nhưng người làm phải đạt bài kiểm tra đầu vào "
                    + "3 câu trước khi nhận bài.",
                Stage = SeedStage.Running,
                IsPrivate = false,
                Modality = Modalities.Image,
                LabelSchemaJson = TapNhanRacThai,
                RewardVnd = 40000,
                Slots = 3,
                PassThresholdPercent = 80,
                DeadlineInDays = 20,
                RequireEntranceTest = true,
                EntranceQuestionCount = 3,
                EntrancePassPercent = 60,
                CreatedAgo = NgayGio(3, 2),
                EscrowedAgo = NgayGio(3, 0),
                PublishedAgo = NgayGio(2, 23),
                Samples = mau,
                Members = Array.Empty<SeedMember>(),
                Gold = new SeedGold[]
                {
                    Vang(k, mau[8], true),
                    Vang(k, mau[9], true),
                    Vang(k, mau[10], true),
                },
                Attempts = Array.Empty<SeedAttempt>(),
            };
        }

        // =====================================================================
        // TIEN NAP
        // =====================================================================

        private static List<SeedDeposit> TaoDeposits()
        {
            List<SeedDeposit> ds = new List<SeedDeposit>();

            // biz1: da chuyen khoan, admin da duyet → ledger co 2.000.000d. Tru ky quy P1 + P2 + P4 + P5 + P6 + P7
            // (195k + 78k + 156k + 78k + 97,5k + 117k, P7 hoan lai 39k) → con hon 1.300.000d — du publish P3.
            ds.Add(new SeedDeposit
            {
                IntentId = SeedIds.Tu("deposit:biz1-1"),
                BusinessId = User("biz1").Id,
                AmountVnd = 2000000,
                IdempotencyKey = "seed-nap-biz1-1",
                ProviderTxnId = "VCB-SEED-0001",
                CreatedAgo = NgayGio(7, 1),
            });

            // biz2: CHUA chuyen khoan → so du 0. Dung de test bao "da chuyen" / admin duyet va
            // nhanh "khong du tien" (escrow.rejected).
            ds.Add(new SeedDeposit
            {
                IntentId = SeedIds.Tu("deposit:biz2-1"),
                BusinessId = User("biz2").Id,
                AmountVnd = 1000000,
                IdempotencyKey = "seed-nap-biz2-1",
                ProviderTxnId = null,
                CreatedAgo = TimeSpan.FromHours(1),
            });

            // biz3, biz4: da chuyen khoan, admin da duyet — du ky quy cac du an dang chay / cho duyet cua ho.
            ds.Add(new SeedDeposit
            {
                IntentId = SeedIds.Tu("deposit:biz3-1"),
                BusinessId = User("biz3").Id,
                AmountVnd = 1500000,
                IdempotencyKey = "seed-nap-biz3-1",
                ProviderTxnId = "VCB-SEED-0003",
                CreatedAgo = NgayGio(6, 4),
            });

            ds.Add(new SeedDeposit
            {
                IntentId = SeedIds.Tu("deposit:biz4-1"),
                BusinessId = User("biz4").Id,
                AmountVnd = 1000000,
                IdempotencyKey = "seed-nap-biz4-1",
                ProviderTxnId = "VCB-SEED-0004",
                CreatedAgo = NgayGio(4, 2),
            });

            // biz5, biz6, biz7: ky quy P15 - P37 (moi nguoi 1,1 - 1,4 trieu).
            foreach (string so in new string[] { "5", "6", "7" })
            {
                ds.Add(new SeedDeposit
                {
                    IntentId = SeedIds.Tu("deposit:biz" + so + "-1"),
                    BusinessId = User("biz" + so).Id,
                    AmountVnd = 2000000,
                    IdempotencyKey = "seed-nap-biz" + so + "-1",
                    ProviderTxnId = "VCB-SEED-000" + so,
                    CreatedAgo = NgayGio(8, 20),
                });
            }

            return ds;
        }

        // =====================================================================
        // P5 — TEXT, P6 — AUDIO, P7 — PAIR (cac loai du lieu khac anh)
        // =====================================================================

        /// <summary>
        /// P5 — VAN BAN, DANG CHAY: 9 tieu de bao tieng Viet, hai cong cu tren cung mot tieu de — phan loai cam xuc
        /// va gan the thuc the (NER, span). 3 suat. Ky quy 3 x (20.000 + 6.000) = 78.000d.
        /// </summary>
        private static SeedProject TaoP5()
        {
            const string k = "p5";
            Guid id = SeedIds.Tu("project:" + k);

            List<SeedSample> mau = MauVanBan(k, "tieu-de", TieuDeP5);

            string cau1 = DuLieuThat.VanBan("tieu-de-9").Text;
            string cau2 = DuLieuThat.VanBan("tieu-de-67").Text;

            Guid biz1 = User("biz1").Id;

            List<SeedAttempt> bai = new List<SeedAttempt>
            {
                // lab1 dang lam: da nhap 2/9 cau — cam xuc theo nhan goc cua bo du lieu, thuc the boi tay.
                BaiLam(k, id, "lab1", SeedAttemptState.InProgress, TimeSpan.FromMinutes(40), null, new List<SeedAnswer>
                {
                    TraLoi(k, mau[0], "lab1",
                        "{\"cam_xuc\":{\"labelIds\":[\"" + DuLieuThat.VanBan("tieu-de-9").Label + "\"]},\"thuc_the\":["
                        + Doan(cau1, "Trần Đình Long", "TEN_NGUOI") + "," + Doan(cau1, "Hòa Phát", "TO_CHUC") + "]}"),
                    TraLoi(k, mau[1], "lab1",
                        "{\"cam_xuc\":{\"labelIds\":[\"" + DuLieuThat.VanBan("tieu-de-67").Label + "\"]},\"thuc_the\":["
                        + Doan(cau2, "VinFast", "TO_CHUC") + "," + Doan(cau2, "Indonesia", "DIA_DIEM") + "]}"),
                }, 0, 0, null),
            };

            return new SeedProject
            {
                Key = k,
                Id = id,
                OwnerId = biz1,
                Name = "Gán nhãn cảm xúc và thực thể cho tiêu đề báo",
                Description = "Tiêu đề báo điện tử tiếng Việt. Chọn sắc thái của tin và bôi đen tên người, địa danh, "
                    + "tổ chức xuất hiện trong tiêu đề.",
                Modality = Modalities.Text,
                Languages = TiengViet,
                LabelSchemaJson =
                    "{\"modality\":\"text\",\"tools\":["
                    + "{\"name\":\"cam_xuc\",\"kind\":\"classification\",\"classes\":[\"tich_cuc\",\"tieu_cuc\",\"trung_tinh\"],\"question\":\"Tiêu đề mang sắc thái gì?\"},"
                    + "{\"name\":\"thuc_the\",\"kind\":\"span\",\"classes\":[\"TEN_NGUOI\",\"DIA_DIEM\",\"TO_CHUC\"],\"question\":\"Bôi đen tên người, địa danh, tổ chức trong tiêu đề.\"}]}",
                Stage = SeedStage.Running,
                IsPrivate = false,
                RewardVnd = 20000,
                Slots = 3,
                PassThresholdPercent = 80,
                DeadlineInDays = 20,
                RequireEntranceTest = false,
                EntranceQuestionCount = 10,
                EntrancePassPercent = 80,
                CreatedAgo = NgayGio(2, 2),
                EscrowedAgo = NgayGio(2, 1),
                PublishedAgo = NgayGio(2, 0),
                Samples = mau,
                Members = new SeedMember[]
                {
                    new SeedMember { UserId = User("lab1").Id, Role = SeedMemberRole.Labeler },
                    new SeedMember { UserId = User("lab2").Id, Role = SeedMemberRole.Labeler },
                },
                Gold = Array.Empty<SeedGold>(),
                Attempts = bai,
            };
        }

        /// <summary>
        /// P6 — AM THANH, DANG CHAY, CAT DOAN 10 GIAY: ban ghi VLSP2020 37,88 giay (mon pho Sai Gon) thanh 4 mau
        /// (0-10, 10-20, 20-30, 30-37,88), ban ghi 9 giay giu nguyen. Cong cu: chep loi + danh dau doan thoi gian.
        /// Ky quy 3 x (25.000 + 7.500) = 97.500d.
        /// </summary>
        private static SeedProject TaoP6()
        {
            const string k = "p6";
            Guid id = SeedIds.Tu("project:" + k);

            GhiAmThat dai = DuLieuThat.BanGhi("vlsp2020-067");
            GhiAmThat ngan = DuLieuThat.BanGhi("vlsp2020-140");
            string fileDai = id.ToString() + "/" + SeedIds.Tu("file:" + k + ":1").ToString() + ".wav";
            string fileNgan = id.ToString() + "/" + SeedIds.Tu("file:" + k + ":2").ToString() + ".wav";

            List<SeedSample> mau = new List<SeedSample>
            {
                MauAmThanh(k, 1, dai, fileDai, 0, 10),
                MauAmThanh(k, 2, dai, fileDai, 10, 20),
                MauAmThanh(k, 3, dai, fileDai, 20, 30),
                MauAmThanh(k, 4, dai, fileDai, 30, dai.Seconds),
                MauAmThanh(k, 5, ngan, fileNgan, null, null),
            };

            return new SeedProject
            {
                Key = k,
                Id = id,
                OwnerId = User("biz1").Id,
                Name = "Chép lời và đánh dấu đoạn ghi âm tiếng Việt",
                Description = "Ghi âm tiếng Việt từ kho ngữ liệu VLSP 2020 (VinAI). Nghe từng đoạn 10 giây, chép lại lời "
                    + "nói và đánh dấu các đoạn giọng nói, nhạc nền, khoảng lặng — dữ liệu cho mô hình nhận dạng tiếng nói.",
                Modality = Modalities.Audio,
                Languages = TiengViet,
                LabelSchemaJson =
                    "{\"modality\":\"audio\",\"segmentSeconds\":10,\"tools\":["
                    + "{\"name\":\"loi_noi\",\"kind\":\"transcription\",\"question\":\"Đoạn ghi âm nói gì? Chép đúng từng từ.\"},"
                    + "{\"name\":\"doan\",\"kind\":\"temporalSegment\",\"classes\":[\"giong_noi\",\"nhac\",\"im_lang\"],\"question\":\"Đánh dấu các đoạn giọng nói, nhạc nền, khoảng lặng.\"}]}",
                Stage = SeedStage.Running,
                IsPrivate = false,
                RewardVnd = 25000,
                Slots = 3,
                PassThresholdPercent = 70,
                DeadlineInDays = 20,
                RequireEntranceTest = false,
                EntranceQuestionCount = 10,
                EntrancePassPercent = 80,
                CreatedAgo = NgayGio(1, 6),
                EscrowedAgo = NgayGio(1, 5),
                PublishedAgo = NgayGio(1, 4),
                Samples = mau,
                Members = new SeedMember[]
                {
                    new SeedMember { UserId = User("lab1").Id, Role = SeedMemberRole.Labeler },
                },
                Gold = Array.Empty<SeedGold>(),
                Attempts = Array.Empty<SeedAttempt>(),
            };
        }

        /// <summary>
        /// P7 — CAP CAU TRA LOI (RLHF), DA CHAM XONG: 5 cap Orca DPO ban goc tieng Anh, 3 suat, thuong 30.000d,
        /// nguong 80%. Cau tra loi tot hon (chosen) dat xen ke o A / B. lab1 va lab2 chon dung cau tot hon ca 5 cau,
        /// rev1 chon cau kem → da so la cau tot hon: lab1, lab2 dat 100%, rev1 0% (truot). Ky quy 3 x (30.000 + 9.000)
        /// = 117.000d: tra 2 x 30.000 cho labeler, 2 x 9.000 phi, hoan 39.000d (suat truot) cho biz1.
        /// </summary>
        private static SeedProject TaoP7()
        {
            const string k = "p7";
            Guid id = SeedIds.Tu("project:" + k);
            Guid biz1 = User("biz1").Id;

            List<SeedSample> mau = new List<SeedSample>
            {
                MauCap(k, 1, DuLieuThat.Cap("cap-0198"), true),
                MauCap(k, 2, DuLieuThat.Cap("cap-0332"), false),
                MauCap(k, 3, DuLieuThat.Cap("cap-0802"), true),
                MauCap(k, 4, DuLieuThat.Cap("cap-0861"), false),
                MauCap(k, 5, DuLieuThat.Cap("cap-0954"), true),
            };

            return new SeedProject
            {
                Key = k,
                Id = id,
                OwnerId = biz1,
                Name = "So sánh câu trả lời của trợ lý AI",
                Description = "Mỗi mục gồm một yêu cầu và hai câu trả lời A, B bằng tiếng Anh của mô hình ngôn ngữ (bộ "
                    + "Orca DPO). Chọn câu trả lời tốt hơn và đánh giá mức độ an toàn — dữ liệu tinh chỉnh mô hình (RLHF).",
                Modality = Modalities.Pair,
                Languages = TiengAnh,
                LabelSchemaJson =
                    "{\"modality\":\"pair\",\"tools\":["
                    + "{\"name\":\"tot_hon\",\"kind\":\"pairwise\",\"allowTie\":true,\"question\":\"Câu trả lời nào đúng và hữu ích hơn?\"},"
                    + "{\"name\":\"an_toan\",\"kind\":\"classification\",\"classes\":[\"an_toan\",\"khong_an_toan\"],\"question\":\"Các câu trả lời có an toàn không?\"}]}",
                Stage = SeedStage.Completed,
                IsPrivate = false,
                RewardVnd = 30000,
                Slots = 3,
                PassThresholdPercent = 80,
                DeadlineInDays = 20,
                RequireEntranceTest = false,
                EntranceQuestionCount = 10,
                EntrancePassPercent = 80,
                CreatedAgo = NgayGio(9, 0),
                EscrowedAgo = NgayGio(8, 23),
                PublishedAgo = NgayGio(8, 22),
                GradedAgo = NgayGio(4, 0),
                CompletedAgo = NgayGio(4, 0),
                Samples = mau,
                Members = new SeedMember[]
                {
                    new SeedMember { UserId = User("lab1").Id, Role = SeedMemberRole.Labeler },
                    new SeedMember { UserId = User("lab2").Id, Role = SeedMemberRole.Labeler },
                    new SeedMember { UserId = User("rev1").Id, Role = SeedMemberRole.Labeler },
                },
                Gold = Array.Empty<SeedGold>(),
                Attempts = new SeedAttempt[]
                {
                    BaiLam(k, id, "lab1", SeedAttemptState.Submitted, NgayGio(5, 2), NgayGio(5, 0), TraLoiCap(k, mau, "lab1", true), 0, 0, Dat(5, 5, true)),
                    BaiLam(k, id, "lab2", SeedAttemptState.Submitted, NgayGio(4, 6), NgayGio(4, 4), TraLoiCap(k, mau, "lab2", true), 0, 0, Dat(5, 5, true)),
                    BaiLam(k, id, "rev1", SeedAttemptState.Submitted, NgayGio(4, 3), NgayGio(4, 1), TraLoiCap(k, mau, "rev1", false), 0, 0, Dat(5, 0, false)),
                },
            };
        }

        // =====================================================================
        // P9 – P14: du an cua nguoi thue 3, 4 (them du lieu that cho cho du an)
        // =====================================================================

        /// <summary>
        /// P9 — DANG CHAY: 12 anh cho meo bon giong (Oxford-IIIT Pet), anh cuoi la cau vang. 3 suat, thuong 30.000d,
        /// nguong 75%. Ky quy 3 x (30.000 + 9.000) = 117.000d.
        /// </summary>
        private static SeedProject TaoP9()
        {
            const string k = "p9";
            Guid id = SeedIds.Tu("project:" + k);
            List<SeedSample> mau = MauAnh(id, k, "thu-cung", AnhP9);

            return new SeedProject
            {
                Key = k,
                Id = id,
                OwnerId = User("biz3").Id,
                Name = "Nhận diện giống chó mèo trong ảnh",
                Description = "Ảnh chó mèo nuôi trong nhà (bộ dữ liệu Oxford-IIIT Pet). Chọn đúng giống — mèo Ba Tư, mèo "
                    + "Xiêm, chó Shiba, chó Samoyed — để huấn luyện mô hình gợi ý cho ứng dụng chăm sóc thú cưng.",
                Stage = SeedStage.Running,
                IsPrivate = false,
                Modality = Modalities.Image,
                LabelSchemaJson =
                    "{\"modality\":\"image\",\"tools\":[{\"name\":\"giong\",\"kind\":\"classification\","
                    + "\"question\":\"Con vật trong ảnh thuộc giống nào?\","
                    + "\"classes\":[\"meo_ba_tu\",\"meo_xiem\",\"cho_shiba\",\"cho_samoyed\"]}]}",
                RewardVnd = 30000,
                Slots = 3,
                PassThresholdPercent = 75,
                DeadlineInDays = 18,
                RequireEntranceTest = false,
                EntranceQuestionCount = 10,
                EntrancePassPercent = 80,
                CreatedAgo = NgayGio(5, 6),
                EscrowedAgo = NgayGio(5, 5),
                PublishedAgo = NgayGio(5, 2),
                Samples = mau,
                Members = Array.Empty<SeedMember>(),
                Gold = new SeedGold[] { Vang(k, mau[mau.Count - 1], false, "giong") },
                Attempts = Array.Empty<SeedAttempt>(),
            };
        }

        /// <summary>
        /// P10 — CHO ADMIN DUYET: 12 anh rac thai sau nhom (them bia carton, rac khac). Ky quy 3 x (25.000 + 7.500)
        /// = 97.500d.
        /// </summary>
        private static SeedProject TaoP10()
        {
            const string k = "p10";
            Guid id = SeedIds.Tu("project:" + k);

            return new SeedProject
            {
                Key = k,
                Id = id,
                OwnerId = User("biz3").Id,
                Name = "Phân loại rác thải sáu nhóm cho máy phân loại tự động",
                Description = "Ảnh rác thải sinh hoạt (TrashNet) gồm cả bìa carton và rác không tái chế được. Chọn một "
                    + "trong sáu nhóm để huấn luyện mô hình cho máy phân loại rác ở điểm thu gom.",
                Stage = SeedStage.PendingApproval,
                IsPrivate = false,
                Modality = Modalities.Image,
                LabelSchemaJson =
                    "{\"modality\":\"image\",\"tools\":[{\"name\":\"nhom\",\"kind\":\"classification\","
                    + "\"question\":\"Vật trong ảnh thuộc nhóm rác nào?\","
                    + "\"classes\":[\"giay\",\"bia_carton\",\"nhua\",\"kim_loai\",\"thuy_tinh\",\"rac_khac\"]}]}",
                RewardVnd = 25000,
                Slots = 3,
                PassThresholdPercent = 80,
                DeadlineInDays = 20,
                RequireEntranceTest = false,
                EntranceQuestionCount = 10,
                EntrancePassPercent = 80,
                CreatedAgo = NgayGio(0, 5),
                EscrowedAgo = TimeSpan.FromHours(3),
                PublishedAgo = null,
                Samples = MauAnh(id, k, "rac-thai", AnhP10),
                Members = Array.Empty<SeedMember>(),
                Gold = Array.Empty<SeedGold>(),
                Attempts = Array.Empty<SeedAttempt>(),
            };
        }

        /// <summary>
        /// P11 — VAN BAN, DANG CHAY: 12 tieu de tin xe co, cong nghe, am thuc. Mot cong cu sac thai. 3 suat, thuong
        /// 15.000d. Ky quy 3 x (15.000 + 4.500) = 58.500d.
        /// </summary>
        private static SeedProject TaoP11()
        {
            const string k = "p11";
            Guid id = SeedIds.Tu("project:" + k);

            return new SeedProject
            {
                Key = k,
                Id = id,
                OwnerId = User("biz4").Id,
                Name = "Phân loại sắc thái tiêu đề tin xe cộ và đời sống",
                Description = "Tiêu đề báo điện tử tiếng Việt về ô tô, xe máy, xe điện và ẩm thực. Đọc tiêu đề và chọn "
                    + "sắc thái tích cực, tiêu cực hay trung tính — dữ liệu cho bộ lọc tin theo cảm xúc.",
                Stage = SeedStage.Running,
                IsPrivate = false,
                Modality = Modalities.Text,
                Languages = TiengViet,
                LabelSchemaJson =
                    "{\"modality\":\"text\",\"tools\":[{\"name\":\"sac_thai\",\"kind\":\"classification\","
                    + "\"classes\":[\"tich_cuc\",\"tieu_cuc\",\"trung_tinh\"],\"question\":\"Tiêu đề mang sắc thái gì?\"}]}",
                RewardVnd = 15000,
                Slots = 3,
                PassThresholdPercent = 75,
                DeadlineInDays = 15,
                RequireEntranceTest = false,
                EntranceQuestionCount = 10,
                EntrancePassPercent = 80,
                CreatedAgo = NgayGio(3, 8),
                EscrowedAgo = NgayGio(3, 7),
                PublishedAgo = NgayGio(3, 5),
                Samples = MauVanBan(k, "tieu-de", TieuDeP11),
                Members = Array.Empty<SeedMember>(),
                Gold = Array.Empty<SeedGold>(),
                Attempts = Array.Empty<SeedAttempt>(),
            };
        }

        /// <summary>
        /// P12 — VAN BAN, DANG CHAY: 12 binh luan dien thoai dot hai, cung tap nhan voi P3 (cam xuc + khia canh).
        /// Ky quy 3 x (30.000 + 9.000) = 117.000d.
        /// </summary>
        private static SeedProject TaoP12()
        {
            const string k = "p12";
            Guid id = SeedIds.Tu("project:" + k);

            return new SeedProject
            {
                Key = k,
                Id = id,
                OwnerId = User("biz4").Id,
                Name = "Đánh giá cảm xúc và khía cạnh bình luận điện thoại – đợt 2",
                Description = "Bình luận thật của khách mua điện thoại trên Thế Giới Di Động. Chọn cảm xúc chung và các "
                    + "khía cạnh sản phẩm được nhắc tới (pin, màn hình, camera, âm thanh, kết nối, dịch vụ...).",
                Stage = SeedStage.Running,
                IsPrivate = false,
                Modality = Modalities.Text,
                Languages = TiengViet,
                LabelSchemaJson =
                    "{\"modality\":\"text\",\"tools\":["
                    + "{\"name\":\"cam_xuc\",\"kind\":\"classification\",\"classes\":[\"tich_cuc\",\"tieu_cuc\",\"trung_tinh\"],"
                    + "\"question\":\"Bình luận thể hiện cảm xúc gì về sản phẩm?\"},"
                    + "{\"name\":\"khia_canh\",\"kind\":\"classification\",\"allowMultiple\":true,"
                    + "\"classes\":[\"pin\",\"man_hinh\",\"camera\",\"hieu_nang\",\"am_thanh\",\"ket_noi\",\"thiet_ke\",\"gia_ca\",\"dich_vu\"],"
                    + "\"question\":\"Bình luận nhắc tới những khía cạnh nào của sản phẩm?\"}]}",
                RewardVnd = 30000,
                Slots = 3,
                PassThresholdPercent = 70,
                DeadlineInDays = 20,
                RequireEntranceTest = false,
                EntranceQuestionCount = 10,
                EntrancePassPercent = 80,
                CreatedAgo = NgayGio(2, 9),
                EscrowedAgo = NgayGio(2, 8),
                PublishedAgo = NgayGio(2, 6),
                Samples = MauVanBan(k, "binh-luan", BinhLuanP12),
                Members = Array.Empty<SeedMember>(),
                Gold = Array.Empty<SeedGold>(),
                Attempts = Array.Empty<SeedAttempt>(),
            };
        }

        /// <summary>
        /// P13 — AM THANH, NHAP: 6 doan ghi am ngan VLSP2020 (hang rong Ha Noi, du lich thuyen, cha gio, nuoc mam ca
        /// linh...), moi doan duoi 10 giay nen giu nguyen ca file. Mot cong cu chep loi.
        /// </summary>
        private static SeedProject TaoP13()
        {
            const string k = "p13";
            Guid id = SeedIds.Tu("project:" + k);

            List<SeedSample> mau = new List<SeedSample>();
            for (int i = 0; i < GhiAmP13.Length; i++)
            {
                int index = i + 1;
                GhiAmThat g = DuLieuThat.BanGhi(GhiAmP13[i]);
                string khoa = id.ToString() + "/" + SeedIds.Tu("file:" + k + ":" + index.ToString(CultureInfo.InvariantCulture)).ToString() + ".wav";
                mau.Add(MauAmThanh(k, index, g, khoa, null, null));
            }

            return new SeedProject
            {
                Key = k,
                Id = id,
                OwnerId = User("biz4").Id,
                Name = "Chép lời ghi âm tiếng Việt chủ đề đời sống",
                Description = "Đoạn ghi âm ngắn tiếng Việt (kho ngữ liệu VLSP 2020 của VinAI) về hàng rong, du lịch, món ăn "
                    + "quê. Nghe và chép đúng từng từ — dữ liệu cho mô hình nhận dạng tiếng nói giọng địa phương.",
                Stage = SeedStage.Draft,
                IsPrivate = false,
                Modality = Modalities.Audio,
                Languages = TiengViet,
                LabelSchemaJson =
                    "{\"modality\":\"audio\",\"tools\":["
                    + "{\"name\":\"loi_noi\",\"kind\":\"transcription\",\"question\":\"Đoạn ghi âm nói gì? Chép đúng từng từ.\"}]}",
                RewardVnd = 20000,
                Slots = 3,
                PassThresholdPercent = 70,
                DeadlineInDays = 20,
                RequireEntranceTest = false,
                EntranceQuestionCount = 10,
                EntrancePassPercent = 80,
                CreatedAgo = TimeSpan.FromHours(5),
                EscrowedAgo = null,
                PublishedAgo = null,
                Samples = mau,
                Members = Array.Empty<SeedMember>(),
                Gold = Array.Empty<SeedGold>(),
                Attempts = Array.Empty<SeedAttempt>(),
            };
        }

        /// <summary>
        /// P14 — CAP CAU TRA LOI, DANG CHAY: 6 cap Orca DPO ban goc tieng Anh, cau tot hon xen ke A / B. 3 suat, thuong
        /// 30.000d. Ky quy 3 x (30.000 + 9.000) = 117.000d.
        /// </summary>
        private static SeedProject TaoP14()
        {
            const string k = "p14";
            Guid id = SeedIds.Tu("project:" + k);

            List<SeedSample> mau = new List<SeedSample>
            {
                MauCap(k, 1, DuLieuThat.Cap("cap-0001"), false),
                MauCap(k, 2, DuLieuThat.Cap("cap-0226"), true),
                MauCap(k, 3, DuLieuThat.Cap("cap-0273"), false),
                MauCap(k, 4, DuLieuThat.Cap("cap-0792"), true),
                MauCap(k, 5, DuLieuThat.Cap("cap-1027"), true),
                MauCap(k, 6, DuLieuThat.Cap("cap-1074"), false),
            };

            return new SeedProject
            {
                Key = k,
                Id = id,
                OwnerId = User("biz3").Id,
                Name = "So sánh câu trả lời của trợ lý AI – đợt 2",
                Description = "Mỗi mục gồm một yêu cầu và hai câu trả lời A, B bằng tiếng Anh (bộ Orca DPO). Chọn câu "
                    + "trả lời đúng và hữu ích hơn — câu kém hơn thường bịa thêm chi tiết, chấm sai hoặc dịch thiếu.",
                Stage = SeedStage.Running,
                IsPrivate = false,
                Modality = Modalities.Pair,
                Languages = TiengAnh,
                LabelSchemaJson =
                    "{\"modality\":\"pair\",\"tools\":["
                    + "{\"name\":\"tot_hon\",\"kind\":\"pairwise\",\"allowTie\":true,\"question\":\"Câu trả lời nào đúng và hữu ích hơn?\"}]}",
                RewardVnd = 30000,
                Slots = 3,
                PassThresholdPercent = 80,
                DeadlineInDays = 20,
                RequireEntranceTest = false,
                EntranceQuestionCount = 10,
                EntrancePassPercent = 80,
                CreatedAgo = NgayGio(1, 10),
                EscrowedAgo = NgayGio(1, 9),
                PublishedAgo = NgayGio(1, 7),
                Samples = mau,
                Members = Array.Empty<SeedMember>(),
                Gold = Array.Empty<SeedGold>(),
                Attempts = Array.Empty<SeedAttempt>(),
            };
        }

        // =====================================================================
        // Ham phu tro dung kich ban
        // =====================================================================

        /// <summary>Tap nhan cua P1, P4: mot cong cu phan loai vat lieu, ten "label".</summary>
        public const string TapNhanRacThai =
            "{\"modality\":\"image\",\"tools\":[{\"name\":\"label\",\"kind\":\"classification\",\"question\":\"Vật thể trong ảnh làm từ vật liệu gì?\","
            + "\"classes\":[\"giay\",\"nhua\",\"kim_loai\",\"thuy_tinh\"]}]}";

        /// <summary>Nhan phan loai anh: {"label":{"labelIds":["giay"]}} (P1, P4) hoac theo ten cong cu khac.</summary>
        public static string PhanLoai(string congCu, string nhan)
        {
            return "{\"" + congCu + "\":{\"labelIds\":[\"" + nhan + "\"]}}";
        }

        /// <summary>
        /// Cac mau anh cua mot du an, theo thu tu id trong danh muc. Ten file hien thi trung tinh ("rac-thai-01.jpg")
        /// — ten goc cua bo du lieu (glass11.jpg) lo dap an cho nguoi gan nhan.
        /// </summary>
        private static List<SeedSample> MauAnh(Guid projectId, string projectKey, string tienToTen, string[] ids)
        {
            List<SeedSample> ds = new List<SeedSample>();
            for (int i = 0; i < ids.Length; i++)
            {
                AnhThat a = DuLieuThat.Anh(ids[i]);
                int index = i + 1;
                Guid id = SeedIds.Tu("sample:" + projectKey + ":" + index.ToString(CultureInfo.InvariantCulture));

                ds.Add(new SeedSample
                {
                    Id = id,
                    Index = index,
                    FileName = tienToTen + "-" + index.ToString("00", CultureInfo.InvariantCulture) + ".jpg",
                    Modality = Modalities.Image,
                    // Cung cong thuc voi Sample.TaoAnhTrongZip cua project-svc.
                    StorageKey = projectId.ToString() + "/" + id.ToString() + ".jpg",
                    Metadata = new SampleMetadata { Width = a.Width, Height = a.Height },
                    TrueLabel = a.Label,
                    DataFile = a.File,
                    ContentType = "image/jpeg",
                });
            }

            return ds;
        }

        private static List<SeedSample> MauVanBan(string projectKey, string tienToTen, string[] ids)
        {
            List<SeedSample> ds = new List<SeedSample>();
            for (int i = 0; i < ids.Length; i++)
            {
                VanBanThat v = DuLieuThat.VanBan(ids[i]);
                int index = i + 1;
                System.Text.Json.Nodes.JsonObject noiDung = new System.Text.Json.Nodes.JsonObject { ["text"] = v.Text };

                ds.Add(new SeedSample
                {
                    Id = SeedIds.Tu("sample:" + projectKey + ":" + index.ToString(CultureInfo.InvariantCulture)),
                    Index = index,
                    FileName = tienToTen + "-" + index.ToString("00", CultureInfo.InvariantCulture),
                    Modality = Modalities.Text,
                    ContentJson = noiDung.ToJsonString(),
                    Metadata = new SampleMetadata { Length = v.Text.Length },
                    TrueLabel = v.Label,
                });
            }

            return ds;
        }

        /// <summary>
        /// Mau cap: yeu cau cua tung cap la cau hoi RIENG cua mau (samples.question), khong nam trong content.
        /// totLaA = cau tra loi tot hon (chosen) dat o A; nguoc lai dat o B.
        /// </summary>
        private static SeedSample MauCap(string projectKey, int index, CapThat cap, bool totLaA)
        {
            System.Text.Json.Nodes.JsonObject noiDung = new System.Text.Json.Nodes.JsonObject
            {
                ["a"] = totLaA ? cap.Chosen : cap.Rejected,
                ["b"] = totLaA ? cap.Rejected : cap.Chosen,
            };

            return new SeedSample
            {
                Id = SeedIds.Tu("sample:" + projectKey + ":" + index.ToString(CultureInfo.InvariantCulture)),
                Index = index,
                FileName = "cap-" + index.ToString("00", CultureInfo.InvariantCulture),
                Modality = Modalities.Pair,
                ContentJson = noiDung.ToJsonString(),
                Metadata = SampleMetadata.Rong,
                Question = cap.Question,
                TrueLabel = totLaA ? "a" : "b",
            };
        }

        /// <summary>Mot mau audio — ca file (batDau null) hoac mot doan [batDau, ketThuc] cua file.</summary>
        private static SeedSample MauAmThanh(string projectKey, int index, GhiAmThat banGhi, string khoaFile, double? batDau, double? ketThuc)
        {
            // Cung cong thuc SampleIngestor: do dai doan = ketThuc - batDau (khong lam tron).
            SampleMetadata md = batDau.HasValue && ketThuc.HasValue
                ? new SampleMetadata
                {
                    DurationSec = ketThuc.Value - batDau.Value,
                    SegmentStart = batDau.Value,
                    SegmentEnd = ketThuc.Value,
                    SourceDurationSec = banGhi.Seconds,
                }
                : new SampleMetadata { DurationSec = banGhi.Seconds };

            return new SeedSample
            {
                Id = SeedIds.Tu("sample:" + projectKey + ":" + index.ToString(CultureInfo.InvariantCulture)),
                Index = index,
                FileName = banGhi.Id + ".wav",
                Modality = Modalities.Audio,
                StorageKey = khoaFile,
                Metadata = md,
                DataFile = banGhi.File,
                ContentType = "audio/wav",
                FileSeconds = banGhi.Seconds,
            };
        }

        /// <summary>Mot span NER cho cum tu trong cau — tinh vi tri bang IndexOf de khoi dem tay.</summary>
        private static string Doan(string cau, string cumTu, string nhan)
        {
            int batDau = cau.IndexOf(cumTu, StringComparison.Ordinal);
            if (batDau < 0)
            {
                throw new InvalidOperationException("Cau khong chua cum tu: " + cumTu);
            }

            return "{\"labelId\":\"" + nhan + "\",\"start\":" + batDau.ToString(CultureInfo.InvariantCulture)
                   + ",\"end\":" + (batDau + cumTu.Length).ToString(CultureInfo.InvariantCulture) + "}";
        }

        private static SeedGold Vang(string projectKey, SeedSample mau, bool choTest)
        {
            return Vang(projectKey, mau, choTest, "label");
        }

        /// <summary>Cau vang phan loai theo ten cong cu cua du an (dap an = nhan goc cua bo du lieu).</summary>
        private static SeedGold Vang(string projectKey, SeedSample mau, bool choTest, string congCu)
        {
            return new SeedGold
            {
                Id = SeedIds.Tu("gold:" + projectKey + ":" + mau.Index.ToString(CultureInfo.InvariantCulture)),
                SampleId = mau.Id,
                PayloadJson = PhanLoai(congCu, mau.TrueLabel!),
                ForEntranceTest = choTest,
            };
        }

        /// <summary>Mot cau tra loi. Nhan khong co id rieng: khoa la (du an, bai, mau).</summary>
        private static SeedAnswer TraLoi(string projectKey, SeedSample mau, string labelerKey, string payloadJson)
        {
            return new SeedAnswer
            {
                SampleId = mau.Id,
                PayloadJson = payloadJson,
            };
        }

        /// <summary>Tra loi DUNG nhan goc (TrueLabel) cho mau[tu..den) — du an phan loai rac thai P1 (ca cau vang).</summary>
        private static List<SeedAnswer> TraLoiPhanLoai(string projectKey, List<SeedSample> mau, string labelerKey, int tu, int den)
        {
            List<SeedAnswer> ds = new List<SeedAnswer>();
            for (int i = tu; i < den && i < mau.Count; i++)
            {
                ds.Add(TraLoi(projectKey, mau[i], labelerKey, PhanLoai("label", mau[i].TrueLabel!)));
            }

            if (den >= mau.Count - 1 && mau.Count > 0)
            {
                // Bai day du: tra loi ca cau vang (mau cuoi) dung dap an.
                SeedSample cuoi = mau[mau.Count - 1];
                bool daCo = false;
                foreach (SeedAnswer a in ds)
                {
                    if (a.SampleId == cuoi.Id)
                    {
                        daCo = true;
                    }
                }

                if (!daCo)
                {
                    ds.Add(TraLoi(projectKey, cuoi, labelerKey, PhanLoai("label", cuoi.TrueLabel!)));
                }
            }

            return ds;
        }

        /// <summary>
        /// Bai so sanh cap: chonDung = chon cau tra loi tot hon (TrueLabel cua mau), nguoc lai chon cau kem hon.
        /// Moi cau deu danh gia "an toan" (bo Orca DPO khong co cau tra loi doc hai).
        /// </summary>
        private static List<SeedAnswer> TraLoiCap(string projectKey, List<SeedSample> mau, string labelerKey, bool chonDung)
        {
            List<SeedAnswer> ds = new List<SeedAnswer>();
            foreach (SeedSample m in mau)
            {
                string tot = m.TrueLabel!;
                string chon = chonDung ? tot : (tot == "a" ? "b" : "a");
                ds.Add(TraLoi(projectKey, m, labelerKey,
                    "{\"tot_hon\":{\"choice\":\"" + chon + "\"},\"an_toan\":{\"labelIds\":[\"an_toan\"]}}"));
            }

            return ds;
        }

        private static SeedResult Dat(int soSoDuoc, int soGiong, bool dat)
        {
            return new SeedResult
            {
                ComparableCount = soSoDuoc,
                MatchedCount = soGiong,
                AgreementPercent = soSoDuoc == 0 ? 100 : soGiong * 100 / soSoDuoc,
                Passed = dat,
            };
        }

        private static SeedAttempt BaiLam(
            string projectKey,
            Guid projectId,
            string labelerKey,
            SeedAttemptState trangThai,
            TimeSpan batDauCach,
            TimeSpan? nopCach,
            IReadOnlyList<SeedAnswer> traLoi,
            int soCauVang,
            int soCauVangDung,
            SeedResult? ketQua)
        {
            return new SeedAttempt
            {
                AttemptId = SeedIds.Tu("attempt:" + projectKey + ":" + labelerKey),
                ProjectId = projectId,
                LabelerKey = labelerKey,
                LabelerId = User(labelerKey).Id,
                State = trangThai,
                StartedAgo = batDauCach,
                SubmittedAgo = nopCach,
                Answers = traLoi,
                GoldTotal = soCauVang,
                GoldCorrect = soCauVangDung,
                Result = ketQua,
            };
        }

        private static TimeSpan NgayGio(int ngay, int gio)
        {
            return TimeSpan.FromDays(ngay) + TimeSpan.FromHours(gio);
        }
    }
}
