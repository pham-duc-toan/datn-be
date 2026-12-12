# Chuong 3 phan C: ket qua cai dat, kiem thu, ket luan chuong; KET LUAN; TAI LIEU THAM KHAO.
import json
import os

import nd_c35
import nd_so_lieu as S

GOC = os.path.dirname(os.path.abspath(__file__))
KQ = {}
_kq = os.path.join(GOC, "ket_qua_kiem_thu.json")
if os.path.exists(_kq):
    KQ = json.load(open(_kq, encoding="utf-8"))


def _bang_e2e():
    hang = []
    for ten, mo_ta, so in KQ.get("e2e", []):
        hang.append([ten, mo_ta, str(so)])
    return hang


KHOI = [
    ("h2", "3.4. Kết quả cài đặt"),
    ("p", "Hệ thống được triển khai bằng Docker Compose trên máy tính cá nhân (Windows 11, Docker Desktop) gồm mười ba dịch vụ ứng "
          "dụng cùng các thành phần hạ tầng; giao diện Next.js chạy ở cổng 5173 và gọi API qua gateway. Dữ liệu mẫu của hệ thống là "
          "dữ liệu thật lấy từ các bộ dữ liệu công khai: ảnh rác thải sinh hoạt TrashNet, ảnh lá đậu Beans, ảnh giống chó mèo Oxford-IIIT Pet, tiêu đề báo điện tử tiếng "
          "Việt có nhãn cảm xúc, bình luận khách mua điện thoại trên Thế Giới Di Động, ghi âm tiếng Việt từ kho VLSP 2020 và cặp câu "
          "trả lời tiếng Anh của mô hình ngôn ngữ trong bộ Orca DPO [33]. Dữ liệu được giữ nguyên ngôn ngữ của bộ gốc; mỗi dự án gắn thẻ "
          "ngôn ngữ tương ứng (tiếng Việt hoặc tiếng Anh) để người gán nhãn lọc dự án phù hợp. Phần dưới trình bày giao diện của các "
          "chức năng đã phân tích, thiết kế ở các mục trên."),

    ("h3", "3.4.1. Chức năng Đăng nhập"),
    ("d", "Người dùng truy cập trang đăng nhập, nhập email hoặc username và mật khẩu:"),
    ("img", "ss01_dang_nhap.png", 6.3, "ss_dang_nhap", "Giao diện Đăng nhập"),
    ("d", "Đăng nhập thành công, hệ thống chuyển tới trang chính theo vai trò và hiển thị menu tương ứng. Với người thuê, đó là trang "
          "Dự án của tôi liệt kê các dự án cùng loại dữ liệu, tiền thưởng mỗi suất, hạn chót và trạng thái:"),
    ("img", "ss03_du_an_ds.png", 6.3, "ss_du_an_ds", "Giao diện Dự án của tôi sau khi đăng nhập"),

    ("h3", "3.4.2. Chức năng Tạo và đăng dự án"),
    ("d", "Từ menu Tạo dự án, người thuê nhập tên, mô tả và chọn loại dữ liệu:"),
    ("img", "ss04_du_an_moi.png", 6.3, "ss_du_an_moi", "Giao diện Tạo dự án mới"),
    ("d", "Sau khi tạo, người thuê soạn tập nhãn: thêm công cụ, khai báo các lớp và câu hỏi hiển thị cho người làm. Ví dụ dự án đánh "
          "giá bình luận điện thoại dùng hai công cụ phân loại – cảm xúc (chọn một) và khía cạnh sản phẩm (chọn nhiều):"),
    ("img", "ss05_tap_nhan.png", 6.3, "ss_tap_nhan", "Giao diện Soạn tập nhãn"),
    ("d", "Ở tab Dữ liệu, người thuê tải ảnh, file ZIP hoặc dòng JSON; mỗi mẫu hiển thị trạng thái nạp. Hình dưới là dữ liệu của dự án "
          "phân loại rác thải sinh hoạt gồm các ảnh TrashNet:"),
    ("img", "ss06_du_lieu.png", 6.3, "ss_du_lieu", "Giao diện Dữ liệu mẫu của dự án"),
    ("d", "Bảng kiểm tra sẵn sàng liệt kê các điều kiện cần trước khi đăng (đã xác minh danh tính, có mẫu, mọi công cụ có câu hỏi, cấu "
          "hình thưởng hợp lệ) và số tiền cần ký quỹ. Người thuê bấm Đăng dự án:"),
    ("img", "ss07_san_sang.png", 6.3, "ss_san_sang", "Giao diện Kiểm tra sẵn sàng và đăng dự án"),
    ("d", "Sổ cái giữ ký quỹ, dự án chuyển sang chờ quản trị viên duyệt. Quản trị viên xem đầy đủ thông tin dự án và duyệt:"),
    ("img", "ss08_admin_duyet.png", 6.3, "ss_admin_duyet", "Giao diện Duyệt dự án của quản trị viên"),
    ("d", "Ví người thuê thể hiện số dư khả dụng, số tiền đang ký quỹ cho từng dự án và lịch sử giao dịch:"),
    ("img", "ss09_vi_dn.png", 6.3, "ss_vi_dn", "Giao diện Ví của người thuê"),

    ("h3", "3.4.3. Chức năng Làm bài gán nhãn"),
    ("d", "Người gán nhãn mở Chợ dự án, các dự án được gợi ý theo khả năng kiếm tiền, mỗi thẻ hiển thị tiền thưởng, hạn chót, công cụ và "
          "một mẫu xem trước:"),
    ("img", "ss10_cho.png", 6.3, "ss_cho", "Giao diện Chợ dự án"),
    ("d", "Chọn một dự án để xem chi tiết, điều kiện tham gia và bắt đầu làm bài:"),
    ("img", "ss11_cho_ct.png", 6.3, "ss_cho_ct", "Giao diện Chi tiết dự án phía người gán nhãn"),
    ("d", "Với dự án yêu cầu kiểm tra đầu vào, người gán nhãn phải làm bài kiểm tra và đạt ngưỡng mới được tham gia:"),
    ("img", "ss12_bai_test.png", 6.3, "ss_bai_test", "Giao diện Bài kiểm tra đầu vào"),
    ("d", "Giao diện làm bài với dự án phân loại ảnh: ảnh được vẽ trên canvas có phủ mờ mã người xem, công cụ phân loại nằm bên cạnh, thanh câu hỏi cho biết "
          "tiến độ và các câu đã trả lời:"),
    ("img", "ss13_lam_anh.png", 6.3, "ss_lam_anh", "Giao diện Làm bài phân loại ảnh"),
    ("d", "Với dữ liệu văn bản, người gán nhãn chọn cảm xúc và bôi đen các thực thể (tên người, địa danh, tổ chức) ngay trên tiêu đề báo:"),
    ("img", "ss14_lam_van_ban.png", 6.3, "ss_lam_van_ban", "Giao diện Làm bài cảm xúc và nhận dạng thực thể"),
    ("d", "Với dữ liệu âm thanh, người gán nhãn nghe đoạn ghi âm 10 giây, chép lại lời nói và đánh dấu các đoạn giọng nói, nhạc nền, khoảng lặng:"),
    ("img", "ss15_lam_am_thanh.png", 6.3, "ss_lam_am_thanh", "Giao diện Làm bài chép lời và đánh dấu đoạn ghi âm"),
    ("d", "Câu trả lời được lưu nháp trên trình duyệt; khi đã làm xong, người gán nhãn bấm Nộp bài và xác nhận:"),
    ("img", "ss16_nop_bai.png", 6.3, "ss_nop_bai", "Giao diện Xác nhận nộp bài"),

    ("h3", "3.4.4. Chức năng Chấm điểm và xem kết quả"),
    ("d", "Khi dự án đóng thu bài, hệ thống chấm tự động. Người thuê xem kết quả gộp của từng mẫu – ví dụ dự án so sánh câu trả lời "
          "tiếng Anh của trợ lý AI với lựa chọn của số đông ở mỗi cặp:"),
    ("img", "ss17_ket_qua.png", 6.3, "ss_ket_qua", "Giao diện Kết quả gộp của dự án"),
    ("d", "Tab Chất lượng hiển thị số bài đạt, số câu có đa số / hoà phiếu, tỉ lệ đúng câu kiểm tra và kết quả từng bài: tỉ lệ giống "
          "đa số, đạt hay chưa đạt, uy tín của người làm. Ở dự án so sánh câu trả lời, một trong ba người làm chọn ngược số đông ở cả năm "
          "cặp nên bài của người này không đạt:"),
    ("img", "ss18_chat_luong.png", 6.3, "ss_chat_luong", "Giao diện Chất lượng dự án"),
    ("d", "Người gán nhãn xem kết quả các bài đã làm (tỉ lệ giống đa số, đạt hay trượt, tiền thưởng) ở trang Việc của tôi:"),
    ("img", "ss19_viec_cua_toi.png", 6.3, "ss_viec_cua_toi", "Giao diện Việc của tôi"),
    ("d", "Tiền thưởng của bài đạt được chuyển ngay vào ví người gán nhãn và có thể rút về ngân hàng:"),
    ("img", "ss20_vi_labeler.png", 6.3, "ss_vi_labeler", "Giao diện Ví của người gán nhãn"),

    ("h3", "3.4.5. Chức năng Quản trị"),
    ("d", "Quản trị viên tra cứu người dùng theo email, vai trò, trạng thái và tình trạng xác minh danh tính; việc khoá tài khoản có hiệu "
          "lực ngay – phiên đang dùng bị thu hồi và người bị khoá nhận email kèm lý do:"),
    ("img", "ss21_admin_tong_quan.png", 6.3, "ss_admin_nguoi_dung", "Giao diện Quản lý người dùng"),
    ("d", "Quản trị viên thay đổi các tham số vận hành (phí nền tảng, ngưỡng đạt, thời hạn, chu kỳ worker) ngay lúc hệ thống đang chạy; "
          "mỗi thay đổi được ghi lịch sử kèm lý do:"),
    ("img", "ss22_admin_cai_dat.png", 6.3, "ss_admin_cai_dat", "Giao diện Cài đặt hệ thống"),
    ("d", "Mọi request người dùng gửi vào hệ thống và mọi lần hệ thống gọi dịch vụ bên ngoài (cổng thanh toán, kiểm tra link, gửi "
          "email) được giữ nguyên nội dung trong 30 ngày; quản trị viên lọc theo người dùng, thời gian, kết quả và mở từng dòng để xem "
          "dữ liệu gửi đi, nhận về làm bằng chứng khi tra soát:"),
    ("img", "ss23_admin_lich_su_request.png", 6.3, "ss_admin_lich_su_request", "Giao diện Lịch sử request"),

    ("h3", "3.4.6. Kiểm thử hệ thống"),
    ("p", "Hệ thống được kiểm thử ở ba mức. Kiểm thử đơn vị kiểm tra các quy tắc nghiệp vụ không cần cơ sở dữ liệu (máy trạng thái dự án, "
          "công thức ký quỹ, ghi kép, kiểm tra nhãn theo tập nhãn, thuật toán chấm và gộp nhãn). Kiểm thử đầu-cuối gọi API thật qua gateway "
          "trên hệ thống chạy bằng Docker Compose với cơ sở dữ liệu, RabbitMQ, Kafka, MinIO thật. Ngoài ra, dòng tiền khi đóng dự án được kiểm "
          "chứng hình thức bằng TLA+."),
    ("tbl", "bang_kiem_thu", "Tổng hợp kết quả kiểm thử tự động", ["Loại kiểm thử", "Phạm vi", "Kết quả"], KQ.get("tong_hop", [
        ["Kiểm thử đơn vị .NET", "Các project *.Tests", "(chưa cập nhật)"],
    ]), [2700, 4300, 2600]),
    ("p", "Bộ kiểm thử đầu-cuối gồm nhiều kịch bản, mỗi kịch bản tự tạo tài khoản và dữ liệu riêng (trừ các kịch bản kiểm tra dữ liệu mẫu). "
          "Một số kịch bản tiêu biểu được liệt kê trong {B:bang_e2e}."),
    ("tbl", "bang_e2e", "Một số kịch bản kiểm thử đầu-cuối", ["Kịch bản", "Nội dung kiểm tra", "Số kiểm tra đạt"], _bang_e2e() or [
        ["(chưa cập nhật)", "", ""],
    ], [2500, 5600, 1500], [2]),

] + nd_c35.KHOI + [
    ("h2", "3.6. Kết luận chương"),
    ("p", "Chương 3 đã trình bày các bước xây dựng nền tảng gán nhãn dữ liệu cộng đồng theo kiến trúc microservice. Đầu tiên, các yêu "
          "cầu chức năng, phi chức năng và phạm vi của hệ thống được xác định rõ. Phần phân tích dùng biểu đồ use case để làm rõ chức "
          "năng của từng tác nhân và phân rã hệ thống thành API Gateway cùng mười hai dịch vụ, mỗi dịch vụ một miền nghiệp vụ và một "
          "kho dữ liệu riêng."),
    ("p", "Phần thiết kế đã trình bày kiến trúc tổng thể và cách các dịch vụ giao tiếp qua REST, gRPC, sự kiện RabbitMQ và Kafka (cho lịch sử request và hai sự kiện khối lượng lớn của cổng link); thiết kế lớp "
          "thực thể và cơ sở dữ liệu của từng dịch vụ; biểu đồ lớp thiết kế và biểu đồ tuần tự của bốn chức năng chính – đăng nhập, "
          "tạo và đăng dự án, làm bài gán nhãn, chấm điểm và trả thưởng – trong đó thể hiện rõ các mẫu outbox, saga và idempotent "
          "consumer. Cuối cùng, kết quả cài đặt với dữ liệu thật và kết quả kiểm thử tự động cho thấy hệ thống đã hoạt động đúng các luồng "
          "nghiệp vụ đề ra."),
    ("p", "Phần đánh giá (mục 3.5) đo sáu đường nóng trên một máy duy nhất: đường tiền và cổng link chịu tải tốt nhất (cổng link không lỗi tới "
          "290 request mỗi giây), còn đăng nhập (băm mật khẩu), feed, thông báo và tìm kiếm bão hoà trước và đều mở rộng được bằng cách thêm "
          "bản chạy; nộp bài là đường duy nhất cần tối ưu thiết kế vì tranh khoá trong cơ sở dữ liệu. Ước tính dung lượng theo số người dùng "
          "cho thấy cơ sở dữ liệu của project-svc là kho khó mở rộng nhất sẽ đầy trước (" + (
              "khoảng " + S.so([r for r in S.tran_nguoi_dung() if r["mo_rong"].startswith("khó")][0]["nmax"]) + " người dùng sau một năm, theo bảng giả định"
              if S.tran_nguoi_dung() else "chưa có kết quả mô hình") + "), kèm các phương án xử lý theo thứ tự chi phí."),

    # ---------------------------------------------------------------- KET LUAN
    ("h1", "KẾT LUẬN"),
    ("lb", "Kết quả đạt được"),
    ("p", "Qua quá trình thực hiện đồ án, đã đạt được những kết quả sau:"),
    ("b", "Nghiên cứu và áp dụng kiến trúc microservice hướng sự kiện cùng các mẫu thiết kế quan trọng của hệ thống phân tán: API Gateway, "
          "cơ sở dữ liệu riêng cho từng dịch vụ, Transactional Outbox, Idempotent Consumer, Saga, giao tiếp gRPC, RabbitMQ và Kafka."),
    ("b", "Xây dựng thành công nền tảng gán nhãn dữ liệu cộng đồng gồm API Gateway và mười hai dịch vụ (chín dịch vụ C#, ba dịch vụ Python), "
          "giao diện web Next.js cho người thuê, người gán nhãn (kể cả chức năng rút gọn link kiếm tiền) và quản trị viên, đáp ứng các mục tiêu đặt ra ban đầu."),
    ("b", "Hỗ trợ sáu loại dữ liệu và mười bốn công cụ gán nhãn; tự động chấm bài theo đa số kết hợp câu hỏi vàng, tính uy tín từ "
          "câu vàng và tỉ lệ giống đa số, chấm câu trả lời mở theo nghĩa, phát hiện gian lận."),
    ("b", "Quản lý tiền bằng sổ cái ghi kép bất biến và đối soát; ký quỹ theo dự án, trả thưởng tự động, hoàn tiền, rút tiền "
          "về ngân hàng, thống kê chi tiêu kèm bảng kê PDF; tích hợp cổng thanh toán VNPay, MoMo, ZaloPay ở môi trường thử nghiệm."),
    ("b", "Mở thêm kênh thu thập nhãn qua cổng vượt link với kho dữ liệu riêng (Redis, ClickHouse); bảo vệ dữ liệu bằng chế độ làm bài "
          "phủ mã người xem; bảo mật tài khoản bằng JWT RS256, xác thực hai lớp, thu hồi phiên tức thì và giới hạn tần suất."),
    ("b", "Xây dựng quy trình kiểm thử và vận hành: kiểm thử đơn vị, kiểm thử đầu-cuối trên hệ thống thật, kiểm chứng hình thức bằng TLA+, "
          "tích hợp liên tục bằng GitHub Actions, log tập trung bằng ELK; dữ liệu mẫu là dữ liệu thật từ các bộ dữ liệu công khai."),
    ("b", "Đo hiệu năng sáu đường nóng bằng k6 trên một máy (số đo dùng để tìm điểm nghẽn và thứ tự mở rộng), kèm mô hình ước tính dung lượng dữ liệu "
          "của từng kho theo số người dùng và thời gian."),
    ("lb", "Các hạn chế"),
    ("b", "Hệ thống mới được triển khai bằng Docker Compose trên một máy; chưa triển khai trên cụm Kubernetes với cơ chế tự mở rộng, "
          "chính sách mạng riêng cho từng kho dữ liệu và triển khai cuốn chiếu."),
    ("b", "Chế độ gán nhãn cộng tác thời gian thực và các chức năng học máy hỗ trợ gán nhãn (gán nhãn trước, học chủ động, phân vùng "
          "tương tác) chưa được xây dựng."),
    ("b", "Cổng thanh toán mới chạy ở môi trường thử nghiệm; hệ thống chưa được thử với người dùng thật ở quy mô lớn."),
    ("b", "Số đo hiệu năng lấy trên một máy với mỗi thành phần một bản, chưa đo khi nhân bản nhiều bản hay trên cụm thật, và đo cổng link trước khi "
          "chuyển sang Kafka; dung lượng theo số người dùng mới là ước tính từ bảng giả định, chưa kiểm chứng bằng dữ liệu thật."),
    ("b", "Hợp đồng sự kiện nghiêm ngặt khiến việc thêm trường vào sự kiện đòi hỏi triển khai đồng loạt các dịch vụ liên quan."),
    ("lb", "Hướng phát triển trong tương lai"),
    ("p", "Hệ thống hiện tại có thể tiếp tục phát triển theo các hướng:"),
    ("b", "Triển khai lên Kubernetes với Helm, tự động mở rộng theo tải, NetworkPolicy cho từng kho dữ liệu, triển khai canary và bổ sung "
          "giám sát số liệu (Prometheus, Grafana), truy vết phân tán (OpenTelemetry)."),
    ("b", "Xây dựng gán nhãn cộng tác thời gian thực cho dữ liệu nhiều đối tượng (ảnh vệ tinh, ảnh y tế) và các chức năng học máy hỗ trợ: "
          "gán nhãn trước, học chủ động, phân vùng tương tác."),
    ("b", "Mở rộng thành chợ dữ liệu: chia sẻ, bán, cho thuê bộ dữ liệu đã gán nhãn kèm mã nguồn và notebook của cộng đồng."),
    ("b", "Đo tải trên cụm nhiều bản (Kubernetes) để kiểm chứng ngưỡng mở rộng ở mục 3.5, đo lại cổng link sau khi chuyển sang Kafka, và xử lý các "
          "kho gần trần theo thứ tự chi phí đã nêu: dọn dữ liệu, phân vùng, kho lạnh, bản đọc, cuối cùng chia cụm."),
    ("b", "Phát triển ứng dụng di động cho người gán nhãn và tích hợp cổng thanh toán ở môi trường thật."),
    ("b", "Nhân bản Redis của cổng vượt link (bản sao kèm Sentinel, chờ ghi sang bản sao trước khi báo khách đạt) để mất điện không "
          "làm mất lượt nào; tách trần nhãn tính tiền và nhãn không tính tiền của mỗi mẫu; phát hiện traffic bất thường."),
    ("b", "Bổ sung phần thuế – phần duy nhất hiện chưa làm theo quy mô vận hành thật: khấu trừ thuế thu nhập cá nhân khi chi trả cho "
          "người gán nhãn kèm chứng từ khấu trừ; hoá đơn giá trị gia tăng điện tử có ký số và gửi cơ quan thuế; "
          "mã số thuế cho người thuê muốn hoá đơn đứng tên tổ chức. Sổ cái sẽ thêm tài khoản thuế tạm giữ bằng migration mới, không "
          "sửa lịch sử đã ghi."),

    # ---------------------------------------------------------------- TAI LIEU THAM KHAO
    ("h1", "DANH MỤC TÀI LIỆU THAM KHẢO"),
    ("lb", "Các website và tài liệu tham khảo:"),
    ("tltk", [
        "Amazon Mechanical Turk. https://www.mturk.com/ (bảng phí: https://requester.mturk.com/pricing)",
        "Toloka AI. https://toloka.ai/",
        "Label Studio – HumanSignal. https://labelstud.io/",
        "CVAT – Computer Vision Annotation Tool. https://www.cvat.ai/",
        "C. Richardson, Microservice Architecture. https://microservices.io/",
        "Ocelot – .NET API Gateway. https://ocelot.readthedocs.io/",
        "C. Richardson, Pattern: Transactional outbox. https://microservices.io/patterns/data/transactional-outbox.html",
        "C. Richardson, Pattern: Saga. https://microservices.io/patterns/data/saga.html",
        "gRPC Documentation. https://grpc.io/docs/",
        "RabbitMQ Documentation. https://www.rabbitmq.com/docs",
        "TypeScript Documentation. https://www.typescriptlang.org/docs/",
        "React Documentation. https://react.dev/",
        "Next.js Documentation. https://nextjs.org/docs",
        "Tailwind CSS Documentation. https://tailwindcss.com/docs",
        "shadcn/ui. https://ui.shadcn.com/",
        "Konva – HTML5 Canvas JavaScript framework. https://konvajs.org/",
        "ASP.NET Core Documentation. https://learn.microsoft.com/aspnet/core/",
        "Entity Framework Core Documentation. https://learn.microsoft.com/ef/core/",
        "M. Jones, J. Bradley, N. Sakimura, RFC 7519 – JSON Web Token (JWT). https://datatracker.ietf.org/doc/html/rfc7519",
        "FastAPI Documentation. https://fastapi.tiangolo.com/",
        "LightGBM Documentation. https://lightgbm.readthedocs.io/",
        "Crowd-Kit – Computational Quality Control for Crowdsourcing. https://github.com/Toloka/crowd-kit",
        "PostgreSQL 16 Documentation. https://www.postgresql.org/docs/16/",
        "Redis Documentation. https://redis.io/docs/",
        "ClickHouse Documentation. https://clickhouse.com/docs",
        "MinIO Documentation. https://min.io/docs/",
        "Docker Documentation. https://docs.docker.com/",
        "GitHub Actions Documentation. https://docs.github.com/actions",
        "Elastic Stack Documentation. https://www.elastic.co/guide/",
        "L. Lamport, The TLA+ Home Page. https://lamport.azurewebsites.net/tla/tla.html",
        "A. P. Dawid, A. M. Skene (1979), Maximum Likelihood Estimation of Observer Error-Rates Using the EM Algorithm, "
        "Journal of the Royal Statistical Society, Series C (Applied Statistics), 28(1), 20–28.",
        "K. Krippendorff (2011), Computing Krippendorff's Alpha-Reliability. https://repository.upenn.edu/asc_papers/43/",
        "Bộ dữ liệu mẫu: G. Thung, M. Yang (2016), TrashNet (https://github.com/garythung/trashnet); Makerere AI Lab, Beans "
        "(https://huggingface.co/datasets/AI-Lab-Makerere/beans); O. M. Parkhi và cộng sự (2012), Oxford-IIIT Pet "
        "(https://www.robots.ox.ac.uk/~vgg/data/pets/); VinAI, VLSP 2020 ASR 100h "
        "(https://huggingface.co/datasets/doof-ferb/vlsp2020_vinai_100h); Vietnamese newspaper titles sentimental labeled; "
        "Vietnamese electronics product reviews; Intel, orca_dpo_pairs (https://huggingface.co/datasets/Intel/orca_dpo_pairs).",
        "Apache Kafka Documentation. https://kafka.apache.org/documentation/",
        "M. Kleppmann (2017), Designing Data-Intensive Applications, O'Reilly Media.",
        "F. Ricci, L. Rokach, B. Shapira (eds.) (2022), Recommender Systems Handbook, 3rd ed., Springer.",
        "P. Covington, J. Adams, E. Sargin (2016), Deep Neural Networks for YouTube Recommendations, Proceedings of the 10th "
        "ACM Conference on Recommender Systems (RecSys '16), 191–198.",
        "P. Flajolet, É. Fusy, O. Gandouet, F. Meunier (2007), HyperLogLog: the analysis of a near-optimal cardinality estimation "
        "algorithm, Discrete Mathematics and Theoretical Computer Science Proceedings, AofA 2007, 137–156.",
        "R. Kohavi, D. Tang, Y. Xu (2020), Trustworthy Online Controlled Experiments: A Practical Guide to A/B Testing, Cambridge "
        "University Press.",
        "T. Fawcett (2006), An introduction to ROC analysis, Pattern Recognition Letters, 27(8), 861–874.",
    ]),
]
