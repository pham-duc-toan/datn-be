# Chuong 1: Gioi thieu nen tang gan nhan du lieu cong dong.

KHOI = [
    ("h1", "Chương 1: Giới thiệu nền tảng gán nhãn dữ liệu cộng đồng"),
    ("h2", "1.1. Giới thiệu nền tảng gán nhãn dữ liệu cộng đồng"),
    ("p", "Gán nhãn dữ liệu (data labeling) là quá trình con người gắn thông tin có ý nghĩa vào dữ liệu thô để máy học được từ đó: "
          "chọn lớp cho một bức ảnh, vẽ khung bao quanh vật thể, khoanh vùng đối tượng bằng đa giác, bôi đen tên người và địa danh "
          "trong một câu, chép lại lời nói trong đoạn ghi âm, hoặc chọn câu trả lời tốt hơn giữa hai câu trả lời của một mô hình ngôn "
          "ngữ. Dữ liệu đã gán nhãn là nguyên liệu đầu vào của hầu hết các mô hình học có giám sát."),
    ("p", "Gán nhãn cộng đồng (crowdsourcing) chia một khối lượng lớn dữ liệu thành nhiều phần nhỏ và giao cho nhiều người cùng làm. "
          "Vì từng người có thể nhầm lẫn hoặc làm ẩu, mỗi mẫu thường được giao cho nhiều người, kết quả cuối được gộp theo đa số; xen "
          "vào đó là các câu hỏi vàng (đã biết đáp án) để phát hiện người làm sai. Cách làm này cho phép thu được nhãn chất lượng tốt "
          "với chi phí thấp hơn nhiều so với thuê chuyên gia."),
    ("p", "Nền tảng gán nhãn dữ liệu cộng đồng là hệ thống trung gian kết nối người thuê gán nhãn (cá nhân cần dữ liệu đã gán nhãn) với cộng đồng "
          "người gán nhãn. Người thuê nạp tiền vào ví, tạo dự án gồm dữ liệu cần gán nhãn, tập nhãn và mức thưởng; khi dự án được "
          "đăng, tiền thưởng được giữ lại (ký quỹ) để bảo đảm người làm đạt chuẩn chắc chắn được trả. Người gán nhãn chọn dự án phù hợp, "
          "làm một bài gồm toàn bộ câu hỏi của dự án và nộp bài. Khi dự án kết thúc thu bài, hệ thống tự chấm từng bài theo độ giống "
          "với đa số và kết quả câu vàng, trả thưởng cho các bài đạt và hoàn phần ký quỹ thừa cho người thuê. Nền tảng thu phí trên "
          "mỗi suất thưởng được chi trả."),
    ("p", "Ngoài kênh người gán nhãn chuyên nghiệp, nền tảng mở thêm kênh **cổng vượt link**: người gán nhãn rút gọn đường dẫn rồi "
          "đăng lên mạng xã hội; khách muốn mở link phải giải một vài câu gán nhãn ngắn (trong đó có câu vàng). Bot không giải được câu "
          "vàng nên không sinh ra nhãn hợp lệ, còn người tạo link được trả tiền theo lượt vượt link hợp lệ."),
    ("p", "Hệ thống phục vụ các tác nhân sau:"),
    ("b", "*Người thuê*: xác minh danh tính bằng căn cước công dân, nạp tiền vào ví, tạo và cấu hình dự án gán nhãn (dữ liệu, tập nhãn, câu hỏi "
          "vàng, mức thưởng, số suất, ngưỡng đạt, điều kiện tham gia), đăng dự án, theo dõi tiến độ và chất lượng, xem kết quả gộp và "
          "xuất dữ liệu theo các định dạng phổ biến, xem thống kê chi tiêu và xuất bảng kê PDF."),
    ("b", "*Người gán nhãn*: lướt chợ dự án được gợi ý theo khả năng kiếm tiền, tham gia dự án, làm bài kiểm tra đầu vào, làm bài gán "
          "nhãn trên giao diện chuyên dụng cho từng loại dữ liệu, nộp bài, xem kết quả, xem cấp độ, uy tín và rút tiền; ngoài ra có thể rút gọn link (đơn lẻ, hàng loạt, qua API), quản lý chiến dịch, xem thống kê doanh thu và mời giới thiệu để kiếm tiền từ cổng vượt link."),
    ("b", "*Khách vượt link*: mở link rút gọn, giải vài câu gán nhãn ngắn để nhận link đích."),
    ("b", "*Quản trị viên*: duyệt xác minh danh tính, duyệt dự án, duyệt rút tiền, xử lý gian lận, quản lý người "
          "dùng và các tham số vận hành của hệ thống."),

    ("h2", "1.2. Khảo sát thực trạng"),
    ("h3", "1.2.1. Các nền tảng gán nhãn dữ liệu phổ biến hiện nay"),
    ("lbi", "a. Amazon Mechanical Turk"),
    ("p", "Amazon Mechanical Turk (MTurk) [1] là chợ việc làm vi mô do Amazon ra mắt năm 2005. Người đặt việc (requester) đăng các "
          "nhiệm vụ nhỏ gọi là HIT (Human Intelligence Task) kèm tiền công; người lao động (worker) chọn và hoàn thành nhiệm vụ, người "
          "đặt việc duyệt kết quả rồi trả tiền. MTurk là một trong những nền tảng gán nhãn cộng đồng lâu đời và phổ biến nhất thế giới."),
    ("li", "Một số chức năng chính của Amazon Mechanical Turk:"),
    ("b", "Đăng nhiệm vụ theo mẫu có sẵn (phân loại ảnh, khảo sát, chép lời) hoặc tự viết giao diện bằng HTML."),
    ("b", "Giao một nhiệm vụ cho nhiều người (số assignment) để gộp kết quả."),
    ("b", "Bài kiểm tra trình độ (qualification) và nhóm người lao động Masters có thành tích tốt."),
    ("b", "Duyệt hoặc từ chối từng kết quả, thưởng thêm cho người làm tốt."),
    ("b", "Giao diện lập trình (API, SDK) để tự động hoá việc đăng nhiệm vụ và lấy kết quả."),
    ("li", "Ưu điểm:"),
    ("b", "Lực lượng lao động rất lớn, có người làm gần như mọi thời điểm trong ngày."),
    ("b", "Linh hoạt về mức giá và loại nhiệm vụ, tích hợp được với các dịch vụ khác của Amazon."),
    ("li", "Nhược điểm:"),
    ("b", "Phí nền tảng cao: 20% tiền công, cộng thêm 20% với nhiệm vụ có từ 10 assignment trở lên."),
    ("b", "Việc kiểm soát chất lượng (câu vàng, gộp đa số, chặn người làm ẩu) phần lớn do người đặt việc tự thiết kế."),
    ("b", "Giao diện tạo nhiệm vụ cho các bài toán phức tạp (vẽ khung, phân vùng) phải tự xây dựng; người lao động tại Việt Nam khó "
          "đăng ký và nhận tiền."),

    ("lbi", "b. Toloka"),
    ("p", "Toloka [2] là nền tảng gán nhãn cộng đồng được Yandex phát triển từ năm 2014, nay hoạt động độc lập dưới tên Toloka AI. "
          "Toloka hướng tới việc thu thập dữ liệu huấn luyện cho các mô hình học máy và cung cấp nhiều công cụ kiểm soát chất lượng "
          "có sẵn cho người đặt việc."),
    ("li", "Một số chức năng chính của Toloka:"),
    ("b", "Tạo dự án theo mẫu giao diện, chia dữ liệu thành các pool nhiệm vụ."),
    ("b", "Cấu hình gán trùng (overlap), câu hỏi kiểm soát (control tasks), kỹ năng và luật tự động chặn người làm kém."),
    ("b", "Gộp kết quả của nhiều người theo đa số hoặc theo mô hình Dawid–Skene [30] (thư viện mã nguồn mở Crowd-Kit [22])."),
    ("b", "Bộ công cụ lập trình (Toloka-Kit) để tự động hoá toàn bộ quy trình."),
    ("li", "Ưu điểm:"),
    ("b", "Công cụ kiểm soát chất lượng và gộp kết quả phong phú, có cơ sở lý thuyết rõ ràng."),
    ("b", "Hỗ trợ nhiều loại nhiệm vụ: phân loại, vẽ khung, chép lời, so sánh, đánh giá câu trả lời."),
    ("li", "Nhược điểm:"),
    ("b", "Giao diện và tài liệu chủ yếu bằng tiếng Anh; quy trình cấu hình chất lượng phức tạp với doanh nghiệp nhỏ."),
    ("b", "Chưa phù hợp với phương thức thanh toán và nhu cầu dữ liệu tiếng Việt của doanh nghiệp trong nước."),

    ("lbi", "c. Label Studio"),
    ("p", "Label Studio [3] là phần mềm gán nhãn dữ liệu mã nguồn mở do HumanSignal phát triển. Doanh nghiệp tự cài đặt trên máy chủ "
          "của mình rồi mời nhân viên vào gán nhãn. Label Studio nổi bật ở khả năng cấu hình giao diện gán nhãn cho nhiều loại dữ liệu."),
    ("li", "Một số chức năng chính của Label Studio:"),
    ("b", "Hỗ trợ ảnh, văn bản, âm thanh, video, chuỗi thời gian; giao diện gán nhãn cấu hình bằng thẻ tương tự XML."),
    ("b", "Nhiều công cụ: phân loại, khung bao, đa giác, phân vùng, nhận dạng thực thể, chép lời, so sánh cặp."),
    ("b", "Kết nối mô hình học máy (ML backend) để gán nhãn trước và học chủ động."),
    ("b", "Xuất dữ liệu sang nhiều định dạng: JSON, CSV, COCO, Pascal VOC, YOLO, CoNLL."),
    ("li", "Ưu điểm:"),
    ("b", "Miễn phí, mã nguồn mở, linh hoạt; dữ liệu nằm trên máy chủ của doanh nghiệp."),
    ("li", "Nhược điểm:"),
    ("b", "Chỉ là công cụ: không có lực lượng người gán nhãn, không có cơ chế trả tiền cho người làm."),
    ("b", "Các tính năng đánh giá đồng thuận, duyệt nhiều cấp chủ yếu nằm ở phiên bản thương mại; doanh nghiệp phải tự vận hành máy chủ."),

    ("lbi", "d. CVAT"),
    ("p", "CVAT (Computer Vision Annotation Tool) [4] là công cụ gán nhãn ảnh và video mã nguồn mở, ban đầu do Intel phát triển, "
          "nay do CVAT.ai duy trì. CVAT được dùng rộng rãi trong các dự án thị giác máy tính nhờ bộ công cụ vẽ mạnh và hỗ trợ gán "
          "nhãn tự động bằng mô hình."),
    ("li", "Một số chức năng chính của CVAT:"),
    ("b", "Khung bao, đa giác, đường gấp khúc, điểm mốc, khung xương, theo dõi đối tượng qua các khung hình video."),
    ("b", "Gán nhãn hỗ trợ bởi mô hình (phát hiện vật thể, phân vùng tương tác)."),
    ("b", "Phân công công việc theo nhóm, xuất dữ liệu COCO, YOLO, Pascal VOC và nhiều định dạng khác."),
    ("li", "Ưu điểm:"),
    ("b", "Công cụ vẽ cho ảnh và video rất mạnh, hiệu năng tốt với dữ liệu lớn."),
    ("li", "Nhược điểm:"),
    ("b", "Chỉ phục vụ dữ liệu ảnh và video, không hỗ trợ văn bản, âm thanh hay đánh giá câu trả lời của mô hình ngôn ngữ."),
    ("b", "Không có chợ việc làm và thanh toán cho người gán nhãn."),

    ("h3", "1.2.2. Các kiến trúc thiết kế hệ thống phổ biến"),
    ("lbi", "a. Kiến trúc nguyên khối"),
    ("p", "Trong kiến trúc nguyên khối (monolithic), mọi thành phần của ứng dụng – giao diện, logic nghiệp vụ và tầng truy cập dữ liệu – "
          "được đóng gói thành một chương trình duy nhất, chạy trong một tiến trình và dùng chung một cơ sở dữ liệu {H:nguyen_khoi}. "
          "Mọi chức năng gọi nhau trực tiếp trong bộ nhớ."),
    ("img", "h1_1_nguyen_khoi.png", 3.3, "nguyen_khoi", "Kiến trúc nguyên khối"),
    ("li", "Ưu điểm:"),
    ("b", "Dễ phát triển, kiểm thử và triển khai ở giai đoạn đầu; chỉ có một đơn vị triển khai."),
    ("b", "Gọi hàm trong cùng tiến trình nên nhanh; giao dịch cơ sở dữ liệu trải trên mọi chức năng dễ dàng."),
    ("li", "Nhược điểm:"),
    ("b", "Mã nguồn phình to theo thời gian, ranh giới giữa các mô-đun mờ dần, khó hiểu và khó sửa."),
    ("b", "Mỗi thay đổi nhỏ đều phải build và triển khai lại toàn bộ ứng dụng."),
    ("b", "Chỉ mở rộng được cả khối: phần chịu tải cao (ví dụ trang vượt link) kéo theo nhân bản cả phần ít dùng."),
    ("b", "Một lỗi rò bộ nhớ hay treo luồng ở một chức năng có thể làm sập cả hệ thống; khó áp dụng ngôn ngữ khác cho phần chuyên biệt."),

    ("lbi", "b. Kiến trúc hướng dịch vụ"),
    ("p", "Kiến trúc hướng dịch vụ (SOA) chia ứng dụng thành các dịch vụ có giao diện rõ ràng, liên kết lỏng lẻo và có thể tái sử dụng "
          "giữa nhiều ứng dụng. Các dịch vụ thường giao tiếp qua một trục tích hợp chung là Enterprise Service Bus (ESB), nơi đảm nhận "
          "định tuyến, chuyển đổi định dạng thông điệp và điều phối quy trình {H:soa}."),
    ("img", "h1_2_soa.png", 2.6, "soa", "Kiến trúc hướng dịch vụ (SOA)"),
    ("li", "Ưu điểm:"),
    ("b", "Tái sử dụng dịch vụ giữa nhiều ứng dụng trong cùng tổ chức."),
    ("b", "Dịch vụ có thể phát triển song song và bảo trì độc lập hơn so với nguyên khối."),
    ("li", "Nhược điểm:"),
    ("b", "ESB trở thành điểm tập trung logic và điểm nghẽn; các dịch vụ thường vẫn dùng chung cơ sở dữ liệu."),
    ("b", "Chi phí đầu tư và vận hành hạ tầng tích hợp cao, độ trễ tăng do mọi thông điệp đi qua trục chung."),

    ("lbi", "c. Kiến trúc microservice"),
    ("p", "Kiến trúc microservice chia ứng dụng thành nhiều dịch vụ nhỏ, mỗi dịch vụ đảm nhận trọn vẹn một miền nghiệp vụ, sở hữu "
          "cơ sở dữ liệu riêng, được triển khai độc lập và giao tiếp với nhau qua API hoặc qua sự kiện. Phía trước các dịch vụ thường "
          "có một API Gateway làm cửa vào duy nhất cho client {H:microservice}."),
    ("img", "h1_3_microservice.png", 3.6, "microservice", "Kiến trúc microservice"),
    ("li", "Ưu điểm:"),
    ("b", "Mỗi dịch vụ được build, kiểm thử và triển khai độc lập; lỗi ở một dịch vụ được cô lập."),
    ("b", "Mở rộng theo chiều ngang từng dịch vụ đúng theo tải của nó."),
    ("b", "Tự do chọn ngôn ngữ và kho dữ liệu phù hợp cho từng dịch vụ."),
    ("b", "Ranh giới nghiệp vụ rõ ràng, dễ phân chia công việc và bảo trì lâu dài."),
    ("li", "Nhược điểm:"),
    ("b", "Hệ thống phân tán phức tạp: phải xử lý mất thông điệp, trùng lặp, thứ tự sự kiện và nhất quán dữ liệu giữa các dịch vụ."),
    ("b", "Không còn giao dịch cơ sở dữ liệu xuyên dịch vụ; cần các mẫu thiết kế như outbox, saga."),
    ("b", "Kiểm thử đầu-cuối, giám sát và truy vết khó hơn; chi phí hạ tầng lớn hơn."),

    ("h2", "1.3. Đề xuất xây dựng nền tảng gán nhãn dữ liệu cộng đồng"),
    ("p", "Các nền tảng khảo sát ở trên đều có thế mạnh riêng, nhưng khi áp dụng cho doanh nghiệp và người gán nhãn tại Việt Nam vẫn "
          "còn những hạn chế:"),
    ("b", "Nền tảng có lực lượng người làm (MTurk, Toloka) thì giao diện, thanh toán và hỗ trợ chủ yếu hướng tới thị trường nước ngoài, "
          "phí cao; nền tảng có công cụ mạnh (Label Studio, CVAT) thì không có người làm và không có cơ chế trả tiền."),
    ("b", "Việc kiểm soát chất lượng phần lớn đặt lên vai người đặt việc: tự thiết kế câu vàng, tự duyệt từng kết quả."),
    ("b", "Chưa có cơ chế bảo đảm tiền cho người gán nhãn ngay từ lúc đăng việc, cũng như cách chấm minh bạch để người làm biết vì sao mình bị đánh trượt."),
    ("b", "Chưa tận dụng lượng truy cập lớn từ mạng xã hội để thu thập nhãn đơn giản với chi phí thấp."),
    ("p", "Để giải quyết các vấn đề trên, đồ án đề xuất xây dựng **nền tảng gán nhãn dữ liệu cộng đồng** với các mục tiêu cụ thể:"),
    ("d", "Hỗ trợ đa dạng bài toán gán nhãn"),
    ("b", "Sáu loại dữ liệu: ảnh, văn bản, âm thanh, video, cặp câu trả lời và danh sách; mười bốn công cụ gán nhãn từ phân loại, "
          "khung bao (kể cả khung xoay), đa giác, mặt nạ, điểm mốc, nhận dạng thực thể, chép lời, đánh dấu đoạn thời gian, "
          "theo dõi đối tượng tới so sánh cặp và xếp hạng."),
    ("b", "Xuất kết quả theo các định dạng phổ biến: JSON, CSV, COCO, YOLO, Pascal VOC, CoNLL."),
    ("d", "Tự động đảm bảo chất lượng"),
    ("b", "Chấm bài một lần khi dự án kết thúc thu bài: so từng câu với kết quả đa số, kết hợp câu hỏi vàng trộn lẫn trong bài; "
          "người thuê không phải duyệt từng nhãn."),
    ("b", "Tính điểm uy tín của từng người gán nhãn từ câu vàng và tỉ lệ giống đa số, thống kê số câu có đa số của dự án, phát hiện gian lận."),
    ("d", "Minh bạch và an toàn về tiền"),
    ("b", "Ký quỹ tiền thưởng ngay khi đăng dự án, trả thưởng tự động cho bài đạt, hoàn tiền thừa cho người thuê."),
    ("b", "Sổ cái ghi kép bất biến, đối soát được; nạp tiền qua VNPay, MoMo, ZaloPay; thống kê chi tiêu và bảng kê PDF cho người thuê."),
    ("d", "Mở thêm kênh thu thập nhãn"),
    ("b", "Cổng vượt link rút gọn: khách giải câu gán nhãn ngắn để mở link, người tạo link được trả theo lượt hợp lệ."),
    ("d", "Bảo vệ dữ liệu và tài khoản"),
    ("b", "Xác thực JWT, xác thực hai lớp, thu hồi phiên tức thì; ở chế độ làm bài, ảnh được vẽ trên canvas, nội dung chỉ hiện "
          "khi bật toàn màn hình và bị ẩn khi người làm rời trang hoặc mở công cụ nhà phát triển; trên ứng dụng di động, màn hình "
          "làm bài không cho phép chụp và quay màn hình."),
    ("d", "Làm việc trên nhiều thiết bị"),
    ("b", "Ngoài giao diện web, nền tảng có ứng dụng Android để người gán nhãn tìm dự án, làm bài, nhận thông báo và rút tiền trên "
          "điện thoại; người thuê và quản trị viên có thể theo dõi, xử lý công việc khi không dùng máy tính."),
    ("d", "Hỗ trợ người dùng"),
    ("b", "Trợ lý trò chuyện cho từng vai: hiểu trang người dùng đang đứng, trả lời bằng chính dữ liệu của người hỏi "
          "(số dư, tiến độ dự án, hàng chờ duyệt) và dẫn tới đúng trang khi cần thao tác."),
    ("d", "Khả năng mở rộng và bảo trì"),
    ("b", "Mỗi miền nghiệp vụ là một dịch vụ độc lập, mở rộng và triển khai riêng; cấu hình nghiệp vụ thay đổi được lúc hệ thống đang chạy."),
    ("lbi", "Đề xuất kiến trúc thiết kế hệ thống:"),
    ("p", "Dựa trên phân tích các kiến trúc phổ biến ở mục 1.2.2, đồ án lựa chọn **kiến trúc microservice hướng sự kiện** cho nền tảng "
          "với các lý do sau:"),
    ("b", "*Tải không đồng đều giữa các phần*: trang vượt link có thể nhận lượng truy cập gấp hàng trăm lần phần còn lại, nên cần "
          "một dịch vụ riêng, kho dữ liệu riêng (ClickHouse, Redis) và mở rộng độc lập mà không kéo theo các chức năng khác."),
    ("b", "*Tiền phải nhất quán tuyệt đối*: chỉ một dịch vụ sổ cái được ghi số dư, mọi chức năng khác tương tác với nó qua sự kiện và "
          "saga, nhờ vậy cô lập được phần rủi ro nhất của hệ thống."),
    ("b", "*Nhiều ngôn ngữ phù hợp từng việc*: phần chấm điểm, ước lượng độ tin cậy, nhúng câu và xử lý ảnh, âm thanh, video dùng "
          "hệ sinh thái Python (NumPy, scikit-learn, LightGBM, OpenCV); phần nghiệp vụ dùng C# và .NET."),
    ("b", "*Cô lập sự cố*: dịch vụ phụ như gợi ý, học máy hay thông báo gặp lỗi thì luồng chính (làm bài, chấm, trả thưởng) vẫn chạy."),
    ("b", "*Phát triển và triển khai độc lập*: mỗi dịch vụ có cơ sở dữ liệu, migration và kiểm thử riêng, dễ mở rộng chức năng mới."),
    ("b", "*Nhiều ứng dụng khách dùng chung một điểm truy cập*: giao diện web và ứng dụng Android cùng gọi API Gateway qua REST/JSON, "
          "nên khi bổ sung một ứng dụng khách mới không cần sửa các dịch vụ phía sau."),
    ("h2", "1.4. Kết luận chương"),
    ("p", "Chương này đã giới thiệu tổng quan về bài toán gán nhãn dữ liệu và nền tảng gán nhãn dữ liệu cộng đồng, khảo sát bốn nền "
          "tảng phổ biến là Amazon Mechanical Turk, Toloka, Label Studio và CVAT cùng ưu, nhược điểm của từng nền tảng. Qua đó thấy "
          "rằng vẫn thiếu một nền tảng vừa có lực lượng người gán nhãn, vừa có công cụ gán nhãn đa dạng, vừa tự động đảm bảo chất lượng "
          "và minh bạch về tiền cho thị trường Việt Nam."),
    ("p", "Sau khi so sánh kiến trúc nguyên khối, kiến trúc hướng dịch vụ và kiến trúc microservice, đồ án lựa chọn kiến trúc "
          "microservice hướng sự kiện vì khả năng mở rộng độc lập, cô lập sự cố, cho phép dùng ngôn ngữ và kho dữ liệu phù hợp với "
          "từng phần của hệ thống. Chương tiếp theo trình bày các cơ sở lý thuyết và công nghệ để hiện thực hoá kiến trúc này."),
]
