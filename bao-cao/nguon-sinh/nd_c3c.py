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
    ("p", "Hệ thống được triển khai bằng Docker Compose trên máy tính cá nhân (Windows 11, Docker Desktop) gồm mười bốn dịch vụ ứng "
          "dụng cùng các thành phần hạ tầng, và chạy được trên cụm Kubernetes ba nút (mục 3.4.8); giao diện Next.js chạy ở cổng 5173 và ứng dụng Android (mục 3.4.7) cùng gọi API qua gateway. Dữ liệu mẫu của hệ thống là "
          "dữ liệu thật lấy từ các bộ dữ liệu công khai: ảnh rác thải sinh hoạt TrashNet, ảnh lá đậu Beans, ảnh giống chó mèo Oxford-IIIT Pet, tiêu đề báo điện tử tiếng "
          "Việt có nhãn cảm xúc, bình luận khách mua điện thoại trên Thế Giới Di Động, ghi âm tiếng Việt từ kho VLSP 2020 và cặp câu "
          "trả lời tiếng Anh của mô hình ngôn ngữ trong bộ Orca DPO [32]. Dữ liệu được giữ nguyên ngôn ngữ của bộ gốc; mỗi dự án gắn thẻ "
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
    ("d", "Giao diện làm bài với dự án phân loại ảnh: ảnh được vẽ trên canvas, công cụ phân loại nằm bên cạnh, thanh câu hỏi cho biết "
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

    ("h3", "3.4.6. Chức năng Trợ lý trò chuyện"),
    ("p", "Ở mọi trang sau khi đăng nhập có nút Trợ lý mở khung trò chuyện bên phải; khung vẫn mở khi người dùng chuyển trang. Mỗi câu "
          "hỏi được gửi kèm đường dẫn trang đang đứng, nên câu hỏi mẫu và câu trả lời bám theo trang đó. Lịch sử các cuộc trò chuyện "
          "được giữ 30 ngày và mở lại được ở mục Cuộc cũ."),
    ("d", "Người gán nhãn ở trang Ví hỏi số dư: trợ lý đọc số dư thật qua sổ cái và gắn nút mở trang Ví. Khi người dùng muốn rút "
          "tiền, trợ lý không tự tạo lệnh rút mà chỉ đưa nút dẫn tới đúng thẻ Rút tiền để người dùng tự thao tác:"),
    ("img", "ss30_tro_ly_labeler.png", 6.3, "ss_tro_ly_labeler", "Trợ lý trò chuyện của người gán nhãn"),
    ("d", "Người thuê đứng ở trang một dự án hỏi tiến độ và chi tiêu: trợ lý gọi lần lượt công cụ đọc tiến độ và công cụ đọc chi tiêu "
          "của đúng dự án đó, trả lời bằng số suất, số bài đã nộp, ký quỹ và tiền đã trả:"),
    ("img", "ss31_tro_ly_nguoi_thue.png", 6.3, "ss_tro_ly_nguoi_thue", "Trợ lý trò chuyện của người thuê"),
    ("d", "Quản trị viên ở trang Duyệt rút tiền hỏi số lệnh đang chờ và hỏi trang dùng để làm gì: trợ lý đọc hàng chờ duyệt và giải "
          "thích chức năng của trang theo tri thức của vai quản trị, bằng ngôn ngữ nghiệp vụ:"),
    ("img", "ss32_tro_ly_admin.png", 6.3, "ss_tro_ly_admin", "Trợ lý trò chuyện của quản trị viên"),

    ("h3", "3.4.7. Ứng dụng di động Android"),
    ("p", "Ứng dụng Android hỗ trợ đủ ba vai trò như giao diện web và dùng chung tài khoản, dữ liệu. Sau khi đăng nhập, ứng dụng mở "
          "khu vực làm việc theo vai trò của tài khoản; người dùng chuyển giữa các chức năng bằng menu bên. Ứng dụng được chạy trên "
          "điện thoại Android, kết nối tới hệ thống triển khai bằng Docker Compose và dùng chung dữ liệu mẫu với giao diện web; trợ lý "
          "trò chuyện (mục 3.4.6) cũng sử dụng được trên ứng dụng."),
    ("d", "Người gán nhãn đăng nhập và xem chợ dự án dưới dạng các thẻ dự án được gợi ý theo sở thích; có thể tìm kiếm không cần gõ "
          "dấu, nhận gợi ý khi gõ và lọc theo loại dữ liệu, lĩnh vực, ngôn ngữ, mức thưởng:"),
    ("img", "ss33_android_dang_nhap_cho.jpg", 6.0, "ss_android_cho", "Giao diện Đăng nhập và Chợ dự án trên ứng dụng Android"),
    ("d", "Màn hình làm bài giữ cách thao tác như trên web: vẽ khung, đa giác trên ảnh bằng ngón tay, phóng to, thu nhỏ; với âm thanh "
          "và video, người làm đánh dấu đoạn thời gian theo vị trí phát trên dòng thời gian. Câu trả lời được lưu nháp ngay trên thiết bị:"),
    ("img", "ss34_android_lam_bai.jpg", 4.2, "ss_android_lam_bai", "Giao diện Làm bài gán nhãn ảnh và âm thanh trên ứng dụng Android"),
    ("d", "Người gán nhãn xem ví, thu nhập và rút tiền; người thuê theo dõi tiến độ, chi phí của dự án; quản trị viên xem số việc trong "
          "các hàng đợi duyệt và thống kê chung ngay trên điện thoại:"),
    ("img", "ss35_android_vi_du_an_admin.jpg", 6.0, "ss_android_vi", "Giao diện Ví, Chi tiết dự án của người thuê và Tổng quan của quản trị viên trên ứng dụng Android"),

    ("h3", "3.4.8. Giám sát hệ thống và vận hành trên Kubernetes"),
    ("p", "Ngoài cách chạy bằng Docker Compose, mười ba dịch vụ (trừ trợ lý trò chuyện) được đóng gói bằng một chart Helm dùng chung và chạy trên cụm Kubernetes ba "
          "nút (kind) trên cùng máy. Các kho dữ liệu (PostgreSQL, RabbitMQ, Kafka, Redis, ClickHouse, MinIO, Elasticsearch) vẫn chạy bằng Docker "
          "Compose, đóng vai trò dịch vụ dữ liệu nằm ngoài cụm như ở môi trường thật. Mỗi dịch vụ chạy tối thiểu hai bản (trừ dịch vụ học máy), "
          "có kiểm tra sống và kiểm tra sẵn sàng (kết nối được cơ sở dữ liệu của mình), cập nhật cuốn chiếu không giảm số bản đang phục vụ; "
          "API Gateway, dịch vụ dự án, cổng vượt link và hệ gợi ý tự tăng từ hai lên bốn bản theo mức dùng CPU. Trước khi chạy nhiều bản, toàn bộ "
          "việc chạy nền của hệ thống đã được rà và sửa để hai bản cùng chạy không làm một việc hai lần: mỗi việc định kỳ chỉ một bản thực hiện "
          "nhờ khoá tư vấn của PostgreSQL, việc nạp mẫu có hạn thuê, email gửi theo từng thư, yêu cầu đối soát của quản trị viên được lưu bền."),
    ("p", "Hệ thống giám sát gồm: mỗi dịch vụ xuất số liệu và dấu vết theo chuẩn OpenTelemetry; Prometheus đọc số liệu mỗi 15 giây từ các dịch "
          "vụ trong Compose lẫn các pod trong cụm (tự tìm pod mới khi cụm thêm bản); OpenTelemetry Collector giữ toàn bộ dấu vết lỗi hoặc chậm hơn "
          "1 giây và 10 % dấu vết bình thường rồi lưu vào Tempo; Grafana dựng bốn bảng theo dõi; Alertmanager gửi email cảnh báo cho đội kỹ thuật. "
          "Log vẫn đi qua bộ ELK, mỗi dòng log mang mã vết để chuyển qua lại giữa log và dấu vết. Các số liệu không gắn mã người dùng hay mã dự án "
          "nên số chuỗi số liệu không tăng theo số người dùng."),
    ("d", "Bảng Tổng quan dịch vụ cho biết số dịch vụ đang chạy, lượng yêu cầu, tỉ lệ lỗi hệ thống và độ trễ p95, p99 của từng dịch vụ. Ảnh lấy "
          "trong ba giờ kiểm thử trên cụm; các đỉnh lỗi là lúc kịch bản kiểm thử cố ý tắt dịch vụ để thử khả năng chịu lỗi:"),
    ("img", "ss24_grafana_tong_quan.png", 6.3, "ss_gs_tong_quan", "Bảng theo dõi Tổng quan dịch vụ"),
    ("d", "Bảng Luồng nghiệp vụ theo dõi các con số do chính hệ thống đếm: bài nộp theo kết quả, bài chờ chấm, sự kiện còn chờ gửi trong outbox "
          "và tuổi của sự kiện cũ nhất, tin nhận được xử lý xong, phải thử lại hay vào hàng lỗi, độ dài hàng đợi RabbitMQ và độ trễ tiêu thụ Kafka:"),
    ("img", "ss25_grafana_nghiep_vu.png", 6.3, "ss_gs_nghiep_vu", "Bảng theo dõi Luồng nghiệp vụ"),
    ("d", "Bảng Tiền theo dõi nạp tiền theo kênh và kết quả, trả thưởng, số ngày đối soát sổ cái và đối soát với cổng thanh toán bị lệch, cùng "
          "mức tiêu hao ngân sách lỗi của mục tiêu nạp tiền:"),
    ("img", "ss26_grafana_tien.png", 6.3, "ss_gs_tien", "Bảng theo dõi Tiền"),
    ("d", "Bảng Cụm Kubernetes cho thấy trạng thái pod, số bản của các dịch vụ có HPA – tăng lên bốn bản trong các đợt đẩy tải rồi trở về hai "
          "bản – cùng CPU và bộ nhớ của từng pod so với mức xin và mức giới hạn:"),
    ("img", "ss27_grafana_cum.png", 6.3, "ss_gs_cum", "Bảng theo dõi Cụm Kubernetes"),
    ("d", "Dấu vết của một lượt nộp bài: yêu cầu đi qua API Gateway tới dịch vụ dự án (kèm từng truy vấn cơ sở dữ liệu), sự kiện được gửi qua "
          "outbox và RabbitMQ rồi được hệ gợi ý và dịch vụ chất lượng nhận. Tất cả nằm chung một dấu vết dù sự kiện được gửi sau khi yêu cầu gốc "
          "đã kết thúc, nhờ mã vết được lưu cùng dòng outbox:"),
    ("img", "ss28_trace_nop_bai.png", 5.2, "ss_gs_trace", "Dấu vết một lượt nộp bài qua nhiều dịch vụ"),
    ("d", "Khi một dịch vụ không còn bản nào phản hồi quá hai phút, Alertmanager gửi email cảnh báo kèm đường dẫn hướng dẫn xử lý; khi dịch vụ "
          "hoạt động lại, một email báo đã hết được gửi tiếp:"),
    ("img", "ss29_email_canh_bao.png", 6.3, "ss_gs_email", "Email cảnh báo dịch vụ ngừng"),
    ("p", "Bộ cảnh báo gồm 30 luật: dịch vụ ngừng, tỉ lệ lỗi tại API Gateway, sự kiện kẹt lâu trong outbox, độ trễ tiêu thụ Kafka tăng liên tục, "
          "đối soát tiền lệch (mức khẩn cấp), kho dữ liệu gần đầy, pod khởi động lại liên tục, dịch vụ chạm số bản tối đa. Ba mục tiêu mức dịch "
          "vụ – 99,5 % lượt nộp bài, 95 % lượt nạp tiền và 99,9 % lượt vượt link thành công – được cảnh báo theo tốc độ tiêu hao ngân sách lỗi "
          "trên bốn cặp cửa sổ thời gian. Mỗi cảnh báo có tài liệu hướng dẫn: nghĩa nghiệp vụ, kiểm tra gì trước, xử lý thế nào."),

    ("h3", "3.4.9. Kiểm thử hệ thống"),
    ("p", "Hệ thống được kiểm thử ở hai mức. Kiểm thử đơn vị kiểm tra các quy tắc nghiệp vụ không cần cơ sở dữ liệu (máy trạng thái dự án, "
          "công thức ký quỹ, ghi kép, kiểm tra nhãn theo tập nhãn, thuật toán chấm và gộp nhãn). Kiểm thử đầu-cuối gọi API thật qua gateway "
          "trên hệ thống chạy bằng Docker Compose với cơ sở dữ liệu, RabbitMQ, Kafka, MinIO thật."),
    ("tbl", "bang_kiem_thu", "Tổng hợp kết quả kiểm thử tự động", ["Loại kiểm thử", "Phạm vi", "Kết quả"], KQ.get("tong_hop", [
        ["Kiểm thử đơn vị .NET", "Các project *.Tests", "(chưa cập nhật)"],
    ]), [2700, 4300, 2600]),
    ("p", "Bộ kiểm thử đầu-cuối gồm nhiều kịch bản, mỗi kịch bản tự tạo tài khoản và dữ liệu riêng (trừ các kịch bản kiểm tra dữ liệu mẫu). "
          "Một số kịch bản tiêu biểu được liệt kê trong {B:bang_e2e}."),
    ("tbl", "bang_e2e", "Một số kịch bản kiểm thử đầu-cuối", ["Kịch bản", "Nội dung kiểm tra", "Số kiểm tra đạt"], _bang_e2e() or [
        ["(chưa cập nhật)", "", ""],
    ], [2500, 5600, 1500], [2]),
    ("p", "Trên cụm Kubernetes, toàn bộ các bộ kịch bản đầu-cuối được chạy lại với hai bản mỗi dịch vụ và đều đạt; riêng các tình huống "
          "chỉ có trên cụm được kiểm bằng một bộ kịch bản riêng, kết quả ở {B:bang_k8s}."),
    ("tbl", "bang_k8s", "Kết quả kiểm thử trên cụm Kubernetes", ["Tình huống", "Kết quả"], [
        ["Tắt cơ sở dữ liệu của cổng link", "Pod link chuyển sang chưa sẵn sàng và bị gỡ khỏi Service nhưng không bị khởi động lại; "
                                            "các API khác vẫn chạy; bật lại cơ sở dữ liệu thì cả hai pod sẵn sàng trở lại"],
        ["Xoá pod dịch vụ dự án khi 20 labeler đang nộp bài vào 6 dự án", "Xoá mềm và xoá cứng đều cho 120/120 lượt nộp thành công; "
                                                                         "không mất, không trùng bài nộp"],
        ["Cập nhật cuốn chiếu lần lượt bốn dịch vụ (dự án, gateway, định danh, sổ cái) giữa lúc có tải đọc và ghi",
         "Cả bốn dịch vụ cập nhật xong và đủ bản sẵn sàng; 317 lượt nạp tiền trong lúc cập nhật cộng đúng số dư, đối soát sổ cái khớp"],
        ["Tạo tải bằng k6 (khoảng 67 request mỗi giây)", "Dịch vụ dự án và hệ gợi ý tăng từ hai lên bốn bản sau 38 giây, gateway sau 58 giây; "
                                                        "hết tải khoảng 200 giây thì về hai bản; tỉ lệ lỗi 0 %; p95 của feed 51 ms lúc thường, 699 ms khi tăng tải"],
        ["Giới hạn đăng nhập sai theo IP khi đi qua ingress", "Hai khách khác IP được đếm riêng; dịch vụ phía sau ghi đúng IP thật của khách"],
        ["Đổi mật khẩu khi có nhiều pod gateway", "Token cũ bị từ chối ở mọi pod, kể cả pod vừa khởi động"],
        ["Kafka và cơ sở dữ liệu tạm ngừng giữa lúc khách vượt link", "28/28 kiểm tra đạt: không mất lượt, không trả tiền hai lần"],
    ], [3600, 6000]),
    ("p", "Với ứng dụng Android, mỗi lần thay đổi mã nguồn đều được biên dịch và kiểm tra tĩnh bằng Android Lint (mọi cảnh báo đều phải "
          "được xử lý) và ktlint; các luồng chính của ba vai trò (đăng nhập, tìm và xem dự án, làm bài, nộp bài, ví, quản lý dự án, duyệt "
          "hồ sơ) được kiểm thử thủ công trên ứng dụng kết nối với hệ thống thật."),
    ("p", "Trợ lý trò chuyện được đánh giá thêm bằng một bộ 30 câu hỏi (mỗi vai 10 câu, 15 câu gửi kèm trang đang đứng) chạy qua gateway "
          "với mô hình qwen3.5:4b trên GPU 4 GB của máy cá nhân, mỗi câu một cuộc trò chuyện mới. Công cụ đúng khi trợ lý gọi đủ công cụ "
          "mong đợi; số liệu đúng khi câu trả lời nhắc đúng con số mà script đọc trực tiếp từ API của dịch vụ chủ bằng cùng token. Lần "
          "đánh giá đầu tìm ra sáu lỗi (nhận nhầm câu hỏi số liệu là yêu cầu làm việc, bỏ công cụ khi đã biết trang, tự đặt điều kiện lọc, "
          "còn ký hiệu markdown, nói sai trạng thái dự án đã đăng, lặp số liệu khi được hỏi trang dùng để làm gì); sau khi sửa, kết quả ở "
          "{B:bang_tro_ly}."),
    ("tbl", "bang_tro_ly", "Kết quả đánh giá trợ lý trò chuyện trên 30 câu hỏi", ["Chỉ số", "Trước khi sửa", "Sau khi sửa"], [
        ["Chọn đúng công cụ", "27/30 (90 %)", "29/30 (97 %)"],
        ["Chọn đúng công cụ ở câu có gửi trang đang đứng", "12/15 (80 %)", "14/15 (93 %)"],
        ["Dẫn đúng trang bằng thẻ hành động", "21/23 (91 %)", "23/23 (100 %)"],
        ["Số liệu khớp dữ liệu thật (câu có bộ kiểm)", "8/8", "8/8"],
        ["Câu trả lời còn ký hiệu markdown", "13/30", "0/30"],
        ["Thời gian trả lời trung vị / p95 / lớn nhất", "7,2 / 16,2 / 32,4 giây", "12,2 / 27,4 / 38,0 giây"],
        ["Câu lỗi (quá tải hoặc quá hạn)", "0/30", "0/30"],
    ], [4600, 2500, 2500]),
    ("p", "Thời gian tăng vì các câu hỏi số liệu nay thật sự đọc dữ liệu qua công cụ (có câu gọi ba, bốn công cụ). Mô hình nhỏ có độ "
          "ngẫu nhiên: chạy lại nhiều lần thì số câu chọn đúng công cụ dao động 28 – 30/30; câu còn sai là câu hỏi \"khoá tài khoản thì ảnh "
          "hưởng gì\" của quản trị viên, đôi khi trợ lý vẫn đưa nút mở trang kèm lời giải thích. Với mô hình lớn hơn ở môi trường thật, "
          "các lỗi dạng này dự kiến giảm mà không phải sửa mã, vì trợ lý gọi mô hình qua API chuẩn."),

] + nd_c35.KHOI + [
    ("h2", "3.6. Kết luận chương"),
    ("p", "Chương 3 đã trình bày các bước xây dựng nền tảng gán nhãn dữ liệu cộng đồng theo kiến trúc microservice. Đầu tiên, các yêu "
          "cầu chức năng, phi chức năng và phạm vi của hệ thống được xác định rõ. Phần phân tích dùng biểu đồ use case để làm rõ chức "
          "năng của từng tác nhân và phân rã hệ thống thành API Gateway cùng mười ba dịch vụ, mỗi dịch vụ một miền nghiệp vụ và một "
          "kho dữ liệu riêng."),
    ("p", "Phần thiết kế đã trình bày kiến trúc tổng thể và cách các dịch vụ giao tiếp qua REST, gRPC, sự kiện RabbitMQ và Kafka (cho lịch sử request và hai sự kiện khối lượng lớn của cổng link); thiết kế lớp "
          "thực thể và cơ sở dữ liệu của từng dịch vụ; biểu đồ lớp thiết kế và biểu đồ tuần tự của bốn chức năng chính – đăng nhập, "
          "tạo và đăng dự án, làm bài gán nhãn, chấm điểm và trả thưởng – trong đó thể hiện rõ các mẫu outbox, saga và idempotent "
          "consumer, cùng biểu đồ tuần tự của chức năng hỏi trợ lý. Cuối cùng, kết quả cài đặt với dữ liệu thật trên cả giao diện web và ứng dụng Android, cùng kết quả kiểm thử tự động cho thấy hệ thống đã hoạt động đúng các luồng "
          "nghiệp vụ đề ra; hệ thống giám sát và cụm Kubernetes cho thấy các dịch vụ chạy được nhiều bản, tự tăng số bản theo tải và "
          "phát hiện được sự cố qua số liệu, dấu vết và cảnh báo."),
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
    ("b", "Xây dựng thành công nền tảng gán nhãn dữ liệu cộng đồng gồm API Gateway và mười ba dịch vụ (mười dịch vụ C#, ba dịch vụ Python), "
          "giao diện web Next.js cho người thuê, người gán nhãn (kể cả chức năng rút gọn link kiếm tiền) và quản trị viên, đáp ứng các mục tiêu đặt ra ban đầu."),
    ("b", "Xây dựng ứng dụng di động Android bằng Kotlin cho cả ba vai trò, dùng chung backend qua API Gateway mà không phải sửa dịch vụ "
          "nào; người gán nhãn làm bài được trên điện thoại với các công cụ gán nhãn ảnh, văn bản, âm thanh, video, câu trả lời được lưu "
          "nháp trên thiết bị và bài nộp được tự động gửi lại khi có mạng."),
    ("b", "Hỗ trợ sáu loại dữ liệu và mười bốn công cụ gán nhãn; tự động chấm bài theo đa số kết hợp câu hỏi vàng, tính uy tín từ "
          "câu vàng và tỉ lệ giống đa số, chấm câu trả lời mở theo nghĩa, phát hiện gian lận."),
    ("b", "Quản lý tiền bằng sổ cái ghi kép bất biến và đối soát; ký quỹ theo dự án, trả thưởng tự động, hoàn tiền, rút tiền "
          "về ngân hàng, thống kê chi tiêu kèm bảng kê PDF; tích hợp cổng thanh toán VNPay, MoMo, ZaloPay ở môi trường thử nghiệm."),
    ("b", "Mở thêm kênh thu thập nhãn qua cổng vượt link với kho dữ liệu riêng (Redis, ClickHouse); bảo vệ dữ liệu bằng chế độ làm bài "
          "chỉ hiện nội dung khi bật toàn màn hình, ẩn nội dung khi rời trang hoặc mở công cụ nhà phát triển, chặn chụp và quay màn hình trên ứng dụng di động; bảo mật tài khoản bằng JWT RS256, xác thực hai lớp, thu hồi phiên tức thì và giới hạn tần suất."),
    ("b", "Xây dựng quy trình kiểm thử và vận hành: kiểm thử đơn vị, kiểm thử đầu-cuối trên hệ thống thật, "
          "log tập trung bằng ELK; giám sát bằng Prometheus, Grafana, OpenTelemetry và Tempo với cảnh báo qua email theo mục tiêu mức dịch "
          "vụ; chạy trên cụm Kubernetes bằng Helm, nhiều bản mỗi dịch vụ, tự tăng số bản theo tải; dữ liệu mẫu là dữ liệu thật từ các bộ dữ liệu công khai."),
    ("b", "Đo hiệu năng sáu đường nóng bằng k6 trên một máy (số đo dùng để tìm điểm nghẽn và thứ tự mở rộng), kèm mô hình ước tính dung lượng dữ liệu "
          "của từng kho theo số người dùng và thời gian."),
    ("b", "Xây dựng trợ lý trò chuyện cho cả ba vai: hiểu trang người dùng đang đứng, đọc đúng dữ liệu của người hỏi qua các API chỉ đọc "
          "bằng token của chính họ, dẫn tới trang cần thao tác thay vì tự thay đổi dữ liệu; mô hình ngôn ngữ chạy trên máy riêng qua Ollama, "
          "lịch sử trò chuyện lưu trong bảng chia phân vùng theo ngày."),
    ("lb", "Các hạn chế"),
    ("b", "Cụm Kubernetes mới chạy trên một máy (ba nút là ba container); các kho dữ liệu vẫn nằm ngoài cụm bằng Docker Compose, chưa có "
          "chính sách mạng riêng cho từng kho dữ liệu, chưa có triển khai canary; ClickHouse và Elasticsearch chưa có số liệu trên bảng giám sát."),
    ("b", "Chế độ gán nhãn cộng tác thời gian thực và các chức năng học máy hỗ trợ gán nhãn (gán nhãn trước, học chủ động, phân vùng "
          "tương tác) chưa được xây dựng."),
    ("b", "Cổng thanh toán mới chạy ở môi trường thử nghiệm; hệ thống chưa được thử với người dùng thật ở quy mô lớn."),
    ("b", "Ứng dụng di động mới có bản Android, chưa có bản iOS, chưa phát hành trên Google Play và chưa có kiểm thử giao diện tự động; "
          "thông báo trên điện thoại chỉ nhận được khi ứng dụng đang mở (qua WebSocket), chưa có thông báo đẩy khi ứng dụng đã tắt."),
    ("b", "Số đo hiệu năng lấy trên một máy với mỗi thành phần một bản, chưa đo khi nhân bản nhiều bản hay trên cụm thật, và đo cổng link trước khi "
          "chuyển sang Kafka; dung lượng theo số người dùng mới là ước tính từ bảng giả định, chưa kiểm chứng bằng dữ liệu thật."),
    ("b", "Hợp đồng sự kiện nghiêm ngặt khiến việc thêm trường vào sự kiện đòi hỏi triển khai đồng loạt các dịch vụ liên quan."),
    ("b", "Trợ lý trò chuyện dùng mô hình nhỏ (4 tỉ tham số) chạy trên GPU 4 GB của máy cá nhân: mỗi câu mất vài giây tới vài chục giây "
          "và đôi khi chọn sai công cụ hoặc trả lời chưa sát ý; trợ lý chưa được đưa lên cụm Kubernetes."),
    ("lb", "Hướng phát triển trong tương lai"),
    ("p", "Hệ thống hiện tại có thể tiếp tục phát triển theo sáu hướng chính:"),
    ("b", "*Triển khai lên môi trường thật*: đưa hệ thống lên hạ tầng đám mây với tên miền và chứng chỉ riêng, cụm Kubernetes nhiều máy và "
          "kho dữ liệu dạng dịch vụ có quản lý; dựng quy trình tích hợp và triển khai liên tục (CI/CD) bằng GitHub Actions [28]: mỗi lần "
          "đẩy mã tự build, chạy kiểm thử đơn vị và kiểm thử đầu-cuối trên một hệ thống dựng mới, đạt mới được "
          "đưa lên cụm; chuyển cổng thanh toán sang môi trường thật."),
    ("b", "*Watermark truy vết dữ liệu*: nhúng dấu riêng của từng người xem vào ảnh, âm thanh, video (dấu hiện mờ và dấu chìm chịu được "
          "nén lại, cắt xén), để khi dữ liệu của người thuê bị lộ ra ngoài thì tra ngược được tài khoản đã làm lộ; xử lý dấu ở phía máy "
          "chủ theo lô và lưu đệm để chi phí không tăng theo số lượt xem."),
    ("b", "*Xây dựng chợ dữ liệu*: người thuê chia sẻ, bán hoặc cho thuê bộ dữ liệu đã gán nhãn; người mua xem mẫu, giấy phép sử dụng, "
          "chỉ số chất lượng của bộ dữ liệu trước khi mua; tiền bán đi qua sổ cái ghi kép như các dòng tiền hiện có."),
    ("b", "*Tích hợp máy ảo để huấn luyện mô hình*: người thuê thuê máy ảo có GPU ngay trên nền tảng, huấn luyện mô hình trên bộ dữ liệu "
          "vừa gán nhãn mà không phải tải dữ liệu về; tính phí theo giờ máy qua ví hiện có; mô hình huấn luyện xong có thể quay lại gán "
          "nhãn trước cho các dự án tiếp theo."),
    ("b", "*Gán nhãn cộng tác thời gian thực*: nhiều người hoặc nhiều thiết bị cùng mở và gán nhãn một bài như soạn chung tài liệu "
          "trực tuyến: thấy con trỏ và vùng đang vẽ của nhau, nhãn vừa vẽ hiện ngay trên mọi máy, hai người sửa cùng một đối tượng vẫn "
          "hợp nhất được mà không mất thao tác (dùng cấu trúc dữ liệu hợp nhất không xung đột – CRDT, đồng bộ qua WebSocket), mất mạng "
          "vẫn làm tiếp và tự đồng bộ khi có mạng lại. Phù hợp dữ liệu nhiều đối tượng như ảnh vệ tinh, ảnh y tế."),
    ("b", "*Hoàn thiện ứng dụng di động*: phát hành bản Android trên Google Play, xây dựng bản iOS và bổ sung thông báo đẩy qua "
          "Firebase Cloud Messaging để báo dự án mới, kết quả chấm và trạng thái lệnh rút tiền ngay cả khi ứng dụng đã tắt."),
    ("b", "Ngoài ra, chạy trợ lý trò chuyện bằng mô hình lớn hơn trên máy chủ GPU riêng, phục vụ qua vLLM [54] để nhiều người hỏi cùng lúc; "
          "vì trợ lý gọi mô hình qua API chuẩn OpenAI nên chỉ cần đổi địa chỉ và tên mô hình trong cấu hình."),
    ("b", "Bổ sung phần thuế – phần duy nhất hiện chưa làm theo quy mô vận hành thật: khấu trừ thuế thu nhập cá nhân khi chi trả cho "
          "người gán nhãn kèm chứng từ khấu trừ; hoá đơn giá trị gia tăng điện tử có ký số và gửi cơ quan thuế."),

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
        "Kubernetes Documentation. https://kubernetes.io/docs/",
        "Helm Documentation. https://helm.sh/docs/",
        "Prometheus Documentation. https://prometheus.io/docs/",
        "OpenTelemetry Documentation. https://opentelemetry.io/docs/ (W3C Trace Context: https://www.w3.org/TR/trace-context/)",
        "Grafana và Grafana Tempo Documentation. https://grafana.com/docs/",
        "B. Beyer, N. R. Murphy, D. K. Rensin, K. Kawahara, S. Thorne (2018), The Site Reliability Workbook, O'Reilly Media, chương 2 và 5 (SLO, cảnh báo theo tốc độ tiêu hao ngân sách lỗi).",
        "A. Vaswani và cộng sự (2017), Attention Is All You Need, Advances in Neural Information Processing Systems 30 (NeurIPS 2017).",
        "T. Brown và cộng sự (2020), Language Models are Few-Shot Learners, Advances in Neural Information Processing Systems 33 (NeurIPS 2020).",
        "S. Yao và cộng sự (2023), ReAct: Synergizing Reasoning and Acting in Language Models, International Conference on Learning Representations (ICLR 2023).",
        "T. Schick và cộng sự (2023), Toolformer: Language Models Can Teach Themselves to Use Tools, Advances in Neural Information Processing Systems 36 (NeurIPS 2023).",
        "P. Lewis và cộng sự (2020), Retrieval-Augmented Generation for Knowledge-Intensive NLP Tasks, Advances in Neural Information Processing Systems 33 (NeurIPS 2020).",
        "OpenAI API Reference – Chat Completions và Function calling. https://platform.openai.com/docs/api-reference/chat",
        "Ollama Documentation. https://docs.ollama.com/",
        "llama.cpp – LLM inference in C/C++. https://github.com/ggml-org/llama.cpp",
        "W. Kwon và cộng sự (2023), Efficient Memory Management for Large Language Model Serving with PagedAttention, Proceedings of the 29th Symposium on Operating Systems Principles (SOSP '23).",
        "Android Developers Documentation. https://developer.android.com/docs",
        "Kotlin Documentation. https://kotlinlang.org/docs/home.html",
        "AndroidX Media3 – ExoPlayer. https://developer.android.com/media/media3",
    ]),
]
