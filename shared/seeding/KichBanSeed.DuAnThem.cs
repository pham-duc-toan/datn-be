using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crowd.Labeling;

namespace Crowd.Seeding
{
    /// <summary>
    /// P15 – P37: moi du an phong theo mot bai toan gan nhan THAT da cong bo (bien bao giao thong Viet Nam, te bao mau BCCD,
    /// FoodSeg103, BDD100K, SROIE, UIT-VSFC, PhoNER, PhoMT, ESC-50, UCF101, UltraFeedback...). Gop lai kich ban seed co du SAU
    /// loai du lieu (anh, van ban, cap, danh sach, am thanh, video) va du 14 cong cu.
    ///
    /// Du lieu + dap an nam trong danh-muc-them.json (DuLieuThat.Bo); lop viet thang bang ten de doc, khong qua TenLopMau.
    /// Bai lam da nop cua labeler seed lay tu chu giai goc: nguoi thu nhat = AnswerJson, nguoi thu hai = SecondAnswerJson.
    /// </summary>
    public static partial class KichBanSeed
    {
        private static List<SeedProject> TaoDuAnThem()
        {
            // Danh sach the khai bao trong ham (khong la truong static): thu tu khoi tao static giua hai file partial khong dinh truoc.
            string[] vi = new string[] { "vi" };
            string[] en = new string[] { "en" };
            string[] anhViet = new string[] { "en", "vi" };

            List<SeedProject> ds = new List<SeedProject>();

            // ----- ANH -----
            ds.Add(DuAnMoi("p15", "biz5", "Khoanh biển báo trên ảnh đường phố Việt Nam",
                "Ảnh chụp từ xe máy trên đường phố Thành phố Hồ Chí Minh. Khoanh từng biển báo, chọn nhóm biển và cho biết biển nhìn rõ hay bị che — "
                + "dữ liệu cho mô hình cảnh báo biển báo trên xe.",
                Modalities.Image, "bien_bao", "bien-bao",
                CongCu("bien", ToolKinds.Bbox, "Khoanh từng biển báo và chọn nhóm biển.",
                    Lop("Biển cấm", "Biển cảnh báo", "Biển chỉ dẫn", "Biển phụ")
                    + ",\"attributes\":[{\"name\":\"tinh_trang\",\"type\":\"choice\",\"required\":true,"
                    + "\"options\":[\"Rõ\",\"Bị che hoặc bị cắt\",\"Xa, khó đọc\"]}]"),
                40000, 4, 75, NgayGio(8, 4), null, The("giao-thong"), "lab4", "lab5"));

            ds.Add(DuAnMoi("p16", "biz6", "Khoanh và đếm tế bào máu trên ảnh kính hiển vi",
                "Ảnh tiêu bản máu nhuộm Giemsa (bộ dữ liệu BCCD). Khoanh từng tế bào nằm trọn trong ảnh, chọn loại và nhập tổng số hồng cầu.",
                Modalities.Image, "te_bao", "tieu-ban",
                CongCu("te_bao", ToolKinds.Bbox, "Khoanh từng tế bào và chọn loại.", Lop("Hồng cầu", "Bạch cầu", "Tiểu cầu")) + ","
                + CongCu("so_hong_cau", ToolKinds.Number, "Có bao nhiêu hồng cầu trong ảnh?", "\"min\":0,\"max\":100,\"integer\":true"),
                50000, 3, 75, NgayGio(7, 20), null, The("y-te"), "lab6"));

            ds.Add(DuAnMoi("p17", "biz7", "Tô vùng từng món trên đĩa thức ăn",
                "Ảnh bữa ăn chụp từ trên xuống (bộ dữ liệu FoodSeg103). Tô kín vùng của từng món — dữ liệu cho ứng dụng ước lượng dinh dưỡng.",
                Modalities.Image, "mon_an", "bua-an",
                CongCu("mon", ToolKinds.Mask, "Tô kín vùng của từng món và chọn tên món.",
                    Lop("Cơm", "Bánh mì", "Thịt gia cầm", "Bít tết", "Cá", "Tôm", "Phô mai", "Khoai tây", "Cà rốt", "Cà chua", "Đậu que",
                        "Bông cải xanh", "Súp lơ trắng", "Nấm hương", "Rau mùi, bạc hà", "Dứa", "Chanh", "Ô liu", "Nam việt quất khô", "Nước sốt")),
                60000, 3, 70, NgayGio(7, 6), null, The("thuc-pham-am-thuc", "y-te"), "lab5", "lab7"));

            ds.Add(DuAnMoi("p18", "biz5", "Vẽ vạch kẻ đường và mép đường",
                "Ảnh từ camera hành trình ban ngày (bộ dữ liệu BDD100K). Vẽ đường gấp khúc theo từng vạch kẻ và mép đường ở phía trước xe.",
                Modalities.Image, "lan_duong", "mat-duong",
                CongCu("vach", ToolKinds.Polyline, "Vẽ theo từng vạch kẻ đường và mép đường nhìn thấy.", Lop("Vạch liền", "Vạch đứt", "Mép đường")),
                35000, 3, 70, NgayGio(6, 18), null, The("giao-thong"), "lab8"));

            ds.Add(DuAnMoi("p19", "biz6", "Lấy thông tin trên hoá đơn mua hàng",
                "Ảnh quét hoá đơn bán lẻ tiếng Anh (bộ dữ liệu SROIE). Khoanh tên cửa hàng, địa chỉ, ngày, tổng tiền và gõ lại đúng chữ trong khung.",
                Modalities.Image, "hoa_don", "hoa-don",
                CongCu("truong", ToolKinds.Bbox, "Khoanh bốn thông tin trên hoá đơn và gõ lại nội dung.",
                    Lop("Tên cửa hàng", "Địa chỉ", "Ngày", "Tổng tiền")
                    + ",\"attributes\":[{\"name\":\"noi_dung\",\"type\":\"text\",\"required\":true,\"maxLength\":300}]"),
                45000, 3, 75, NgayGio(6, 8), en, The("tai-chinh-ngan-hang", "thuong-mai-dien-tu"), "lab4"));

            ds.Add(DuAnMoi("p20", "biz6", "Chép lại chữ viết tay tiếng Việt",
                "Mỗi ảnh là một dòng chữ viết tay trong bài văn học sinh. Chép đúng từng chữ, giữ nguyên dấu câu — dữ liệu cho mô hình đọc chữ viết tay.",
                Modalities.Image, "chu_viet_tay", "dong-chu",
                CongCu("chu", ToolKinds.Transcription, "Dòng chữ trong ảnh viết gì?", string.Empty),
                30000, 3, 80, NgayGio(6, 2), vi, The("giao-duc"), "lab5", "lab8"));

            ds.Add(DuAnMoi("p21", "biz5", "Mô tả cảnh đường phố cho người khiếm thị",
                "Ảnh đường phố Việt Nam nhìn từ người đi bộ. Viết một câu nói rõ phía trước có gì và nên đi thế nào — dữ liệu cho trợ lý dẫn đường bằng giọng nói.",
                Modalities.Image, "canh_duong", "duong-pho",
                CongCu("mo_ta", ToolKinds.FreeText, "Phía trước có gì và người đi bộ nên đi thế nào?", "\"maxLength\":500"),
                45000, 5, 70, NgayGio(5, 20), vi, The("giao-thong", "y-te"), "lab6", "lab7"));

            ds.Add(DuAnMoi("p22", "biz7", "Đánh dấu điểm mốc trên cơ thể hổ",
                "Khung hình một con hổ đang đi (bộ dữ liệu Tiger-Pose). Đặt 12 điểm mốc ở đầu, lưng và các khớp chân — dữ liệu nghiên cứu dáng đi động vật.",
                Modalities.Image, "ho", "ho",
                CongCu("diem", ToolKinds.Keypoint, "Đặt điểm vào từng vị trí nhìn thấy trên cơ thể hổ.",
                    Lop("Mũi", "Tai", "Vai", "Gốc đuôi", "Khớp chân trước phải", "Bàn chân trước phải", "Khớp chân trước trái", "Bàn chân trước trái",
                        "Khớp chân sau phải", "Bàn chân sau phải", "Khớp chân sau trái", "Bàn chân sau trái")),
                40000, 3, 75, NgayGio(5, 9), null, The("moi-truong"), "lab4", "lab6"));

            ds.Add(DuAnMoi("p23", "biz5", "Khoanh máy bay, tàu thuyền, xe trên ảnh vệ tinh",
                "Ảnh sân bay, bến tàu, bãi xe chụp từ trên cao (bộ dữ liệu DOTA). Vẽ khung xoay theo hướng của từng vật thể nằm trọn trong ảnh.",
                Modalities.Image, "anh_ve_tinh", "ve-tinh",
                CongCu("vat_the", ToolKinds.Bbox, "Vẽ khung ôm sát từng vật thể, xoay khung theo hướng vật thể.",
                    Lop("Máy bay", "Tàu thuyền", "Xe lớn", "Xe nhỏ", "Bồn chứa", "Bến cảng", "Sân tennis") + ",\"rotatable\":true"),
                50000, 3, 70, NgayGio(5, 1), null, The("an-ninh-giam-sat", "giao-thong"), "lab7"));

            ds.Add(DuAnMoi("p24", "biz7", "Khoanh mái nhà trên ảnh vệ tinh",
                "Ảnh vệ tinh khu dân cư và nhà xưởng. Khoanh đường viền từng toà nhà bằng đa giác — dữ liệu cho bản đồ và quy hoạch.",
                Modalities.Image, "toa_nha", "khu-dat",
                CongCu("mai_nha", ToolKinds.Polygon, "Khoanh đường viền từng toà nhà.", Lop("Toà nhà")),
                45000, 3, 70, NgayGio(4, 16), null, The("bat-dong-san"), "lab5", "lab8"));

            ds.Add(TaoP25());

            // ----- VAN BAN -----
            ds.Add(TaoP26(vi));

            ds.Add(DuAnMoi("p27", "biz6", "Đánh dấu thông tin trong tin tức y tế",
                "Câu trích từ tin tức về dịch bệnh (bộ dữ liệu PhoNER). Bôi đen địa điểm, tổ chức, thời gian, triệu chứng và phương tiện đi lại.",
                Modalities.Text, "tin_y_te", "tin",
                CongCu("thuc_the", ToolKinds.Span, "Bôi đen các cụm từ thuộc những nhóm dưới đây.",
                    Lop("Địa điểm", "Tổ chức", "Thời gian", "Triệu chứng, bệnh", "Phương tiện")),
                30000, 3, 75, NgayGio(4, 2), vi, The("y-te", "truyen-thong-giai-tri"), "lab6"));

            ds.Add(DuAnMoi("p28", "biz7", "Dịch câu về máy tính từ tiếng Anh sang tiếng Việt",
                "Các câu liền nhau trong một bài nói giải thích máy tính xử lý cú bấm chuột thế nào (bộ dữ liệu PhoMT). Dịch tự nhiên, đúng thuật ngữ.",
                Modalities.Text, "dich", "cau",
                CongCu("ban_dich", ToolKinds.FreeText, "Dịch câu này sang tiếng Việt.", "\"maxLength\":1000"),
                50000, 3, 70, NgayGio(3, 20), anhViet, The("cong-nghe-thong-tin", "giao-duc"), "lab4"));

            ds.Add(DuAnMoi("p29", "biz6", "Tóm tắt bài viết tiếng Việt",
                "Bài báo ngắn và bài hướng dẫn tiếng Việt. Tóm tắt mỗi bài trong hai đến bốn câu, giữ đủ ý chính, không thêm ý ngoài bài.",
                Modalities.Text, "tom_tat", "bai-viet",
                CongCu("tom_tat", ToolKinds.FreeText, "Tóm tắt bài viết trong hai đến bốn câu.", "\"maxLength\":1500"),
                40000, 3, 70, NgayGio(0, 6), vi, The("truyen-thong-giai-tri"), SeedStage.PendingApproval));

            // ----- CAP, DANH SACH -----
            ds.Add(DuAnMoi("p30", "biz7", "Chấm độ giống nghĩa của hai câu",
                "Mỗi mục gồm hai câu tiếng Việt mô tả một cảnh (bộ dữ liệu STS Benchmark bản tiếng Việt). Cho điểm từ 0 (khác hẳn) đến 5 (cùng nghĩa).",
                Modalities.Pair, "cau_giong", "cap-cau",
                CongCu("do_giong", ToolKinds.Number, "Hai câu giống nghĩa tới mức nào, từ 0 (khác hẳn) đến 5 (cùng nghĩa)?",
                    "\"min\":0,\"max\":5,\"integer\":true"),
                20000, 5, 70, NgayGio(3, 12), vi, The("cong-nghe-thong-tin"), "lab5", "lab6"));

            ds.Add(DuAnMoi("p36", "biz7", "Xếp hạng câu trả lời của trợ lý AI",
                "Mỗi mục gồm một câu hỏi tiếng Anh có bẫy và bốn câu trả lời của các mô hình khác nhau (bộ dữ liệu UltraFeedback). Xếp từ đúng và hữu ích nhất.",
                Modalities.List, "cau_tra_loi", "nhom-tra-loi",
                CongCu("xep_hang", ToolKinds.Ranking, "Xếp các câu trả lời từ tốt nhất đến kém nhất.", string.Empty),
                40000, 3, 70, NgayGio(3, 2), en, The("cong-nghe-thong-tin"), "lab7"));

            ds.Add(DuAnMoi("p37", "biz6", "Xếp hạng bình luận điện thoại theo mức hài lòng",
                "Mỗi mục gồm ba hoặc bốn bình luận thật về cùng một mẫu điện thoại trên Thế Giới Di Động. Xếp từ hài lòng nhất đến thất vọng nhất.",
                Modalities.List, "xep_binh_luan", "nhom-binh-luan",
                CongCu("xep_hang", ToolKinds.Ranking, "Xếp các bình luận từ hài lòng nhất đến thất vọng nhất.", string.Empty),
                20000, 3, 70, NgayGio(2, 20), vi, The("thuong-mai-dien-tu", "cham-soc-khach-hang"), "lab4", "lab8"));

            // ----- AM THANH, VIDEO -----
            ds.Add(DuAnMoi("p31", "biz5", "Chép lời và phân loại câu nói hằng ngày",
                "Câu nói ngắn khi đi lại, mua bán, ở khách sạn (bộ dữ liệu FPT Open Speech). Chép đúng từng từ và chọn kiểu câu — dữ liệu cho trợ lý giọng nói.",
                Modalities.Audio, "cau_noi", "cau-noi",
                CongCu("loi_noi", ToolKinds.Transcription, "Người nói nói gì? Chép đúng từng từ.", string.Empty) + ","
                + CongCu("kieu_cau", ToolKinds.Classification, "Đây là kiểu câu nào?", Lop("Câu hỏi", "Câu yêu cầu", "Câu kể")),
                25000, 3, 75, NgayGio(2, 14), vi, The("cham-soc-khach-hang"), "lab6", "lab8"));

            ds.Add(DuAnMoi("p32", "biz5", "Nhận diện tiếng động trong nhà và ngoài phố",
                "Đoạn ghi âm 5 giây (bộ dữ liệu ESC-50). Chọn loại tiếng động và đánh dấu khoảng thời gian nghe thấy — dữ liệu cho thiết bị cảnh báo trong nhà.",
                Modalities.Audio, "tieng_dong", "tieng-dong",
                CongCu("loai", ToolKinds.Classification, "Đoạn ghi âm có tiếng gì?",
                    Lop("Chó sủa", "Gà gáy", "Còi ô tô", "Còi hú", "Gõ cửa", "Chuông báo thức", "Tiếng mưa")) + ","
                + CongCu("doan", ToolKinds.TemporalSegment, "Đánh dấu các khoảng nghe thấy tiếng động đó.", Lop("Có tiếng động")),
                30000, 3, 75, NgayGio(2, 6), null, The("an-ninh-giam-sat"), "lab7"));

            ds.Add(DuAnMoi("p33", "biz5", "Theo dõi xe cộ trong video giao thông",
                "Video giao thông ở Sài Gòn và một vòng xuyến ở London, cắt thành đoạn 10 giây. Bám theo từng xe qua các khung hình và đếm số xe máy.",
                Modalities.Video, "video_giao_thong", "giao-thong",
                CongCu("xe", ToolKinds.Track, "Bám theo các xe chạy ở gần, từ lúc xuất hiện tới lúc khuất.",
                    Lop("Xe máy", "Ô tô con", "Xe buýt", "Xe tải", "Xe đạp")) + ","
                + CongCu("so_xe_may", ToolKinds.Number, "Có bao nhiêu xe máy đi qua trong đoạn này?", "\"min\":0,\"max\":200,\"integer\":true"),
                80000, 3, 65, NgayGio(1, 22), null, The("giao-thong", "an-ninh-giam-sat"), 10));

            ds.Add(DuAnMoi("p34", "biz7", "Đánh dấu hành vi động vật trong video",
                "Video chim mớm mồi, chim nhặt hạt và đàn ngựa ngoài đồng, cắt thành đoạn 20 giây. Đánh dấu từng hành vi và tả lại một câu.",
                Modalities.Video, "video_dong_vat", "dong-vat",
                CongCu("hanh_vi", ToolKinds.TemporalSegment, "Đánh dấu khoảng thời gian của từng hành vi.",
                    Lop("Cho ăn", "Kiếm ăn", "Di chuyển", "Đứng yên")) + ","
                + CongCu("mo_ta", ToolKinds.FreeText, "Con vật trong đoạn này đang làm gì?", "\"maxLength\":500"),
                60000, 3, 65, NgayGio(1, 14), null, The("moi-truong"), 20));

            ds.Add(TaoP35());
            return ds;
        }

        /// <summary>
        /// P25 — ANH, DA CHAM XONG: 12 anh benh la lua sau lop, 3 suat, thuong 30.000d, nguong 80%. lab4 dung ca 12 cau, lab5 sai 1
        /// (91%, dat), lab6 sai 6 cau khac (50%, truot): moi cau van co it nhat hai nguoi chon dung nen da so = nhan goc.
        /// </summary>
        private static SeedProject TaoP25()
        {
            return DuAnDaCham("p25", "biz7", "Nhận diện bệnh trên lá lúa",
                "Ảnh lá lúa chụp ngoài ruộng ở Bangladesh. Chọn bệnh nhìn thấy trên lá hoặc lá khoẻ mạnh — dữ liệu cho ứng dụng hỗ trợ nông dân.",
                Modalities.Image, "la_lua", "la-lua", "tinh_trang", "Lá lúa trong ảnh đang ở tình trạng nào?",
                The("Khoẻ mạnh", "Đạo ôn", "Đốm nâu", "Bạc lá", "Bỏng lá", "Gạch nâu"),
                30000, NgayGio(8, 14), NgayGio(3, 6), The("nong-nghiep"),
                The("lab4", "lab5", "lab6"),
                new int[][] { Array.Empty<int>(), ViTri(6), ViTri(1, 3, 5, 7, 9, 11) });
        }

        /// <summary>P35 — VIDEO, DA CHAM XONG: 12 doan video the thao UCF101 sau mon, ca ba nguoi dat (100%, 100%, 83%).</summary>
        private static SeedProject TaoP35()
        {
            return DuAnDaCham("p35", "biz6", "Nhận diện môn thể thao trong video ngắn",
                "Đoạn video vài giây (bộ dữ liệu UCF101). Chọn hoạt động đang diễn ra — dữ liệu cho mô hình tìm và sắp xếp video thể thao.",
                Modalities.Video, "the_thao", "the-thao", "mon", "Video quay hoạt động nào?",
                The("Bắn cung", "Cầu thăng bằng", "Diễu hành nhạc kèn", "Ném bóng chày", "Bóng rổ", "Nằm đẩy tạ"),
                35000, NgayGio(8, 10), NgayGio(2, 10), The("the-thao", "truyen-thong-giai-tri"),
                The("lab5", "lab6", "lab7"),
                new int[][] { Array.Empty<int>(), Array.Empty<int>(), ViTri(2, 8) });
        }

        /// <summary>P26 — VAN BAN, DANG CHAY, CO BAI KIEM TRA DAU VAO: 12 y kien sinh vien + 3 cau test, dau khi dung tu 2 cau.</summary>
        private static SeedProject TaoP26(string[] ngonNgu)
        {
            const string k = "p26";
            Guid id = SeedIds.Tu("project:" + k);
            IReadOnlyList<MauThem> nguon = DuLieuThat.Bo("y_kien");
            List<SeedSample> mau = MauTuBo(id, k, "y-kien", Modalities.Text, nguon);

            List<SeedGold> vang = new List<SeedGold>();
            for (int i = nguon.Count - 3; i < nguon.Count; i++)
            {
                vang.Add(new SeedGold
                {
                    Id = SeedIds.Tu("gold:" + k + ":" + mau[i].Index.ToString(CultureInfo.InvariantCulture)),
                    SampleId = mau[i].Id,
                    PayloadJson = nguon[i].AnswerJson!,
                    ForEntranceTest = true,
                });
            }

            TimeSpan tao = NgayGio(4, 9);
            return new SeedProject
            {
                Key = k,
                Id = id,
                OwnerId = User("biz6").Id,
                Name = "Phân loại ý kiến sinh viên về giảng dạy",
                Description = "Ý kiến thật của sinh viên cuối học kỳ (bộ dữ liệu UIT-VSFC). Chọn thái độ và chủ đề của từng ý kiến; "
                    + "người làm cần qua bài kiểm tra 3 câu.",
                Modality = Modalities.Text,
                LabelSchemaJson = TapNhan(Modalities.Text, null,
                    CongCu("cam_xuc", ToolKinds.Classification, "Ý kiến thể hiện thái độ gì?", Lop("Tích cực", "Tiêu cực", "Trung tính")) + ","
                    + CongCu("chu_de", ToolKinds.Classification, "Ý kiến nói về điều gì?",
                        Lop("Giảng viên", "Chương trình đào tạo", "Cơ sở vật chất", "Khác"))),
                Stage = SeedStage.Running,
                Languages = ngonNgu,
                Domains = new string[] { "giao-duc" },
                IsPrivate = false,
                RewardVnd = 25000,
                Slots = 5,
                PassThresholdPercent = 75,
                DeadlineInDays = 18,
                RequireEntranceTest = true,
                EntranceQuestionCount = 3,
                EntrancePassPercent = 60,
                CreatedAgo = tao,
                EscrowedAgo = tao - TimeSpan.FromHours(1),
                PublishedAgo = tao - TimeSpan.FromHours(3),
                Samples = mau,
                Members = Array.Empty<SeedMember>(),
                Gold = vang,
                Attempts = Array.Empty<SeedAttempt>(),
            };
        }

        // =====================================================================
        // Ham dung du an
        // =====================================================================

        /// <summary>Du an DANG CHAY, bai da nop cua toi da hai labeler (nguoi 1 theo chu giai goc, nguoi 2 theo ban lam thu hai).</summary>
        private static SeedProject DuAnMoi(
            string k, string chu, string ten, string moTa, string loai, string bo, string tienToTen, string congCu,
            long thuong, int suat, int nguong, TimeSpan tao, string[]? ngonNgu, string[] linhVuc, params string[] nguoiLam)
        {
            return DungDuAn(k, chu, ten, moTa, loai, bo, tienToTen, congCu, null, thuong, suat, nguong, tao, ngonNgu, linhVuc, SeedStage.Running, nguoiLam);
        }

        /// <summary>Du an chua co ai lam, dung o buoc cho truoc.</summary>
        private static SeedProject DuAnMoi(
            string k, string chu, string ten, string moTa, string loai, string bo, string tienToTen, string congCu,
            long thuong, int suat, int nguong, TimeSpan tao, string[]? ngonNgu, string[] linhVuc, SeedStage buoc)
        {
            return DungDuAn(k, chu, ten, moTa, loai, bo, tienToTen, congCu, null, thuong, suat, nguong, tao, ngonNgu, linhVuc, buoc, Array.Empty<string>());
        }

        /// <summary>Du an am thanh / video cat doan, dang chay, chua co ai lam.</summary>
        private static SeedProject DuAnMoi(
            string k, string chu, string ten, string moTa, string loai, string bo, string tienToTen, string congCu,
            long thuong, int suat, int nguong, TimeSpan tao, string[]? ngonNgu, string[] linhVuc, int catDoanGiay)
        {
            return DungDuAn(
                k, chu, ten, moTa, loai, bo, tienToTen, congCu, catDoanGiay, thuong, suat, nguong, tao, ngonNgu, linhVuc, SeedStage.Running, Array.Empty<string>());
        }

        private static SeedProject DungDuAn(
            string k, string chu, string ten, string moTa, string loai, string bo, string tienToTen, string congCu, int? catDoanGiay,
            long thuong, int suat, int nguong, TimeSpan tao, string[]? ngonNgu, string[] linhVuc, SeedStage buoc, string[] nguoiLam)
        {
            Guid id = SeedIds.Tu("project:" + k);
            IReadOnlyList<MauThem> nguon = DuLieuThat.Bo(bo);
            List<SeedSample> mau = MauTuBo(id, k, tienToTen, loai, nguon);

            // Tao → ky quy sau 1 gio → admin duyet sau 3 gio → thanh vien vao sau 4 gio (ProjectSeeder) → lam bai tu gio thu 6.
            List<SeedMember> thanhVien = new List<SeedMember>();
            List<SeedAttempt> bai = new List<SeedAttempt>();
            for (int n = 0; n < nguoiLam.Length; n++)
            {
                List<SeedAnswer> traLoi = new List<SeedAnswer>();
                for (int i = 0; i < mau.Count; i++)
                {
                    string? dapAn = n == 0 ? nguon[i].AnswerJson : nguon[i].SecondAnswerJson;
                    traLoi.Add(TraLoi(k, mau[i], nguoiLam[n], dapAn ?? throw new InvalidOperationException(nguon[i].Id + " khong co dap an.")));
                }

                TimeSpan batDau = tao - TimeSpan.FromHours(6 + (5 * n));
                bai.Add(BaiLam(k, id, nguoiLam[n], SeedAttemptState.Submitted, batDau, batDau - ThoiGianLam(congCu, mau.Count, n), traLoi, 0, 0, null));
                thanhVien.Add(new SeedMember { UserId = User(nguoiLam[n]).Id, Role = SeedMemberRole.Labeler });
            }

            return new SeedProject
            {
                Key = k,
                Id = id,
                OwnerId = User(chu).Id,
                Name = ten,
                Description = moTa,
                Modality = loai,
                LabelSchemaJson = TapNhan(loai, catDoanGiay, congCu),
                Stage = buoc,
                Languages = ngonNgu ?? Array.Empty<string>(),
                Domains = linhVuc,
                IsPrivate = false,
                RewardVnd = thuong,
                Slots = suat,
                PassThresholdPercent = nguong,
                DeadlineInDays = 18,
                RequireEntranceTest = false,
                EntranceQuestionCount = 10,
                EntrancePassPercent = 80,
                CreatedAgo = tao,
                EscrowedAgo = tao - TimeSpan.FromHours(1),
                PublishedAgo = buoc == SeedStage.Running ? tao - TimeSpan.FromHours(3) : null,
                Samples = mau,
                Members = thanhVien,
                Gold = Array.Empty<SeedGold>(),
                Attempts = bai,
            };
        }

        /// <summary>
        /// Du an phan loai mot nhan DA CHAM XONG, 3 suat, nguong 80%. cauSai[n] = vi tri cac cau nguoi thu n chon sai (chon lop ke
        /// tiep). Ket qua tinh dung cong thuc quality-svc: so giong da so / so cau so duoc.
        /// </summary>
        private static SeedProject DuAnDaCham(
            string k, string chu, string ten, string moTa, string loai, string bo, string tienToTen, string congCu, string cauHoi, string[] lop,
            long thuong, TimeSpan tao, TimeSpan cham, string[] linhVuc, string[] nguoiLam, int[][] cauSai)
        {
            const int Nguong = 80;
            string moTaCongCu = CongCu(congCu, ToolKinds.Classification, cauHoi, Lop(lop));
            Guid id = SeedIds.Tu("project:" + k);
            List<SeedSample> mau = MauTuBo(id, k, tienToTen, loai, DuLieuThat.Bo(bo));

            string[][] chon = new string[nguoiLam.Length][];
            for (int n = 0; n < nguoiLam.Length; n++)
            {
                chon[n] = new string[mau.Count];
                for (int i = 0; i < mau.Count; i++)
                {
                    int dung = Array.IndexOf(lop, mau[i].TrueLabel);
                    bool sai = Array.IndexOf(cauSai[n], i) >= 0;
                    chon[n][i] = lop[sai ? (dung + 1) % lop.Length : dung];
                }
            }

            List<SeedMember> thanhVien = new List<SeedMember>();
            List<SeedAttempt> bai = new List<SeedAttempt>();
            for (int n = 0; n < nguoiLam.Length; n++)
            {
                List<SeedAnswer> traLoi = new List<SeedAnswer>();
                int soSoDuoc = 0;
                int soGiong = 0;
                for (int i = 0; i < mau.Count; i++)
                {
                    traLoi.Add(TraLoi(k, mau[i], nguoiLam[n], PhanLoai(congCu, chon[n][i])));
                    string? daSo = DaSo(chon, i);
                    if (daSo != null)
                    {
                        soSoDuoc++;
                        soGiong = soGiong + (daSo == chon[n][i] ? 1 : 0);
                    }
                }

                TimeSpan batDau = cham + TimeSpan.FromHours(30 - (8 * n));
                bool dat = soSoDuoc == 0 || soGiong * 100 / soSoDuoc >= Nguong;
                bai.Add(BaiLam(
                    k, id, nguoiLam[n], SeedAttemptState.Submitted, batDau, batDau - ThoiGianLam(moTaCongCu, mau.Count, n), traLoi, 0, 0,
                    Dat(soSoDuoc, soGiong, dat)));
                thanhVien.Add(new SeedMember { UserId = User(nguoiLam[n]).Id, Role = SeedMemberRole.Labeler });
            }

            return new SeedProject
            {
                Key = k,
                Id = id,
                OwnerId = User(chu).Id,
                Name = ten,
                Description = moTa,
                Modality = loai,
                LabelSchemaJson = TapNhan(loai, null, moTaCongCu),
                Stage = SeedStage.Completed,
                Domains = linhVuc,
                IsPrivate = false,
                RewardVnd = thuong,
                Slots = nguoiLam.Length,
                PassThresholdPercent = Nguong,
                DeadlineInDays = 18,
                RequireEntranceTest = false,
                EntranceQuestionCount = 10,
                EntrancePassPercent = 80,
                CreatedAgo = tao,
                EscrowedAgo = tao - TimeSpan.FromHours(1),
                PublishedAgo = tao - TimeSpan.FromHours(3),
                GradedAgo = cham,
                CompletedAgo = cham,
                Samples = mau,
                Members = thanhVien,
                Gold = Array.Empty<SeedGold>(),
                Attempts = bai,
            };
        }

        /// <summary>
        /// Thoi gian lam ca bai theo cong cu cham nhat cua du an. Bo goi y lay trung vi cac bai da nop lam "so phut du kien"
        /// hien cho labeler, nen phai sat thuc te. Nguoi sau cham hon nguoi truoc 25%.
        /// </summary>
        private static TimeSpan ThoiGianLam(string congCu, int soCau, int thuTuNguoi)
        {
            int giayMoiCau = 0;
            foreach (KeyValuePair<string, int> g in GiayTheoCongCu())
            {
                if (congCu.Contains("\"kind\":\"" + g.Key + "\"", StringComparison.Ordinal) && g.Value > giayMoiCau)
                {
                    giayMoiCau = g.Value;
                }
            }

            return TimeSpan.FromSeconds(soCau * giayMoiCau * (100 + (25 * thuTuNguoi)) / 100);
        }

        private static Dictionary<string, int> GiayTheoCongCu()
        {
            return new Dictionary<string, int>(StringComparer.Ordinal)
            {
                { ToolKinds.Classification, 15 },
                { ToolKinds.Number, 20 },
                { ToolKinds.TemporalSegment, 40 },
                { ToolKinds.Transcription, 45 },
                { ToolKinds.Span, 60 },
                { ToolKinds.Ranking, 75 },
                { ToolKinds.FreeText, 90 },
                { ToolKinds.Keypoint, 90 },
                { ToolKinds.Polyline, 90 },
                { ToolKinds.Bbox, 100 },
                { ToolKinds.Polygon, 150 },
                { ToolKinds.Mask, 180 },
            };
        }

        /// <summary>Lop duoc QUA NUA so nguoi chon o cau i; null neu khong co.</summary>
        private static string? DaSo(string[][] chon, int i)
        {
            foreach (string[] ung in chon)
            {
                int dem = 0;
                foreach (string[] c in chon)
                {
                    dem = dem + (c[i] == ung[i] ? 1 : 0);
                }

                if (dem * 2 > chon.Length)
                {
                    return ung[i];
                }
            }

            return null;
        }

        // =====================================================================
        // Tap nhan, mau
        // =====================================================================

        private static string TapNhan(string loai, int? catDoanGiay, string congCu)
        {
            return "{\"modality\":\"" + loai + "\","
                + (catDoanGiay.HasValue ? "\"segmentSeconds\":" + catDoanGiay.Value.ToString(CultureInfo.InvariantCulture) + "," : string.Empty)
                + "\"tools\":[" + congCu + "]}";
        }

        private static string CongCu(string ten, string kind, string cauHoi, string them)
        {
            return "{\"name\":\"" + ten + "\",\"kind\":\"" + kind + "\",\"question\":" + JsonSerializer.Serialize(cauHoi)
                + (them.Length == 0 ? string.Empty : "," + them) + "}";
        }

        /// <summary>Danh sach ma the hay ten, viet gon trong loi goi.</summary>
        private static string[] The(params string[] ma)
        {
            return ma;
        }

        /// <summary>Vi tri (tu 0) cac cau chon sai.</summary>
        private static int[] ViTri(params int[] cau)
        {
            return cau;
        }

        private static string Lop(params string[] ten)
        {
            return "\"classes\":" + JsonSerializer.Serialize(ten);
        }

        /// <summary>
        /// Cac mau cua mot bo trong danh-muc-them.json. Ten hien thi trung tinh ("la-lua-01.jpg") — ten goc cua bo du lieu lo dap an.
        /// Cac doan cat tu mot file dung chung khoa MinIO va mang moc doan trong ten, nhu SampleIngestor.
        /// </summary>
        private static List<SeedSample> MauTuBo(Guid projectId, string projectKey, string tienToTen, string loai, IReadOnlyList<MauThem> nguon)
        {
            List<SeedSample> ds = new List<SeedSample>();
            Dictionary<string, int> soFile = new Dictionary<string, int>(StringComparer.Ordinal);

            for (int i = 0; i < nguon.Count; i++)
            {
                MauThem m = nguon[i];
                int index = i + 1;
                Guid id = SeedIds.Tu("sample:" + projectKey + ":" + index.ToString(CultureInfo.InvariantCulture));

                if (m.File == null)
                {
                    ds.Add(new SeedSample
                    {
                        Id = id,
                        Index = index,
                        FileName = tienToTen + "-" + index.ToString("00", CultureInfo.InvariantCulture),
                        Modality = loai,
                        ContentJson = m.Content!.ToJsonString(),
                        Question = m.Question,
                        Metadata = new SampleMetadata
                        {
                            Length = (m.Content["text"] as JsonValue)?.GetValue<string>().Length,
                            ItemCount = (m.Content["items"] as JsonArray)?.Count,
                        },
                        TrueLabel = m.Label,
                    });
                    continue;
                }

                int so;
                if (!soFile.TryGetValue(m.File, out so))
                {
                    so = soFile.Count + 1;
                    soFile[m.File] = so;
                }

                string duoi = m.File.Substring(m.File.LastIndexOf('.'));
                string ten = tienToTen + "-" + so.ToString("00", CultureInfo.InvariantCulture) + duoi;

                // Doan phu ca file = file khong bi cat (SampleIngestor.CatDoan tra mot doan).
                bool catDoan = m.SegmentStart.HasValue && (m.SegmentStart.Value > 0 || m.SegmentEnd!.Value < m.Seconds!.Value);
                if (catDoan)
                {
                    ten = ten + " [" + m.SegmentStart!.Value.ToString("0.#", CultureInfo.InvariantCulture)
                        + "-" + m.SegmentEnd!.Value.ToString("0.#", CultureInfo.InvariantCulture) + "s]";
                }

                ds.Add(new SeedSample
                {
                    Id = id,
                    Index = index,
                    FileName = ten,
                    Modality = loai,
                    StorageKey = projectId.ToString() + "/"
                        + (loai == Modalities.Image ? id : SeedIds.Tu("file:" + projectKey + ":" + so.ToString(CultureInfo.InvariantCulture))).ToString() + duoi,
                    Question = m.Question,
                    Metadata = new SampleMetadata
                    {
                        Width = m.Width,
                        Height = m.Height,
                        Fps = m.Fps,
                        DurationSec = catDoan ? m.SegmentEnd!.Value - m.SegmentStart!.Value : m.Seconds,
                        SegmentStart = catDoan ? m.SegmentStart : null,
                        SegmentEnd = catDoan ? m.SegmentEnd : null,
                        SourceDurationSec = catDoan ? m.Seconds : null,
                    },
                    TrueLabel = m.Label,
                    DataFile = m.File,
                    ContentType = loai == Modalities.Image ? "image/jpeg" : (loai == Modalities.Audio ? "audio/wav" : "video/mp4"),
                    FileSeconds = m.Seconds ?? 0,
                });
            }

            return ds;
        }
    }
}
