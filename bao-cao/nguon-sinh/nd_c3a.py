# Chuong 3 phan A: yeu cau he thong, phan tich (use case), phan ra dich vu.

RONG = [9600]


def mo_ta(*dong):
    """Bang mo ta use case mot cot theo dung kieu bao cao mau."""
    return "\n".join("- " + d for d in dong)


KHOI = [
    ("h1", "Chương 3: Áp dụng kiến trúc microservice vào xây dựng nền tảng gán nhãn dữ liệu cộng đồng"),
    ("h2", "3.1. Yêu cầu của hệ thống"),
    ("h3", "3.1.1. Yêu cầu chức năng"),
    ("p", "Các yêu cầu chức năng sau cần thực hiện:"),
    ("li", "- Quản lý tài khoản:"),
    ("b", "Cho phép người dùng đăng ký tài khoản, chọn vai trò (người thuê hoặc người gán nhãn) và sở thích (lĩnh "
          "vực, ngôn ngữ, loại dữ liệu); xác thực email bằng đường dẫn gửi qua thư."),
    ("b", "Đăng nhập bằng email hoặc username, xác thực hai lớp bằng mã TOTP, đăng xuất, đăng xuất trên mọi thiết bị."),
    ("b", "Khôi phục mật khẩu qua email, đổi mật khẩu, quản lý hồ sơ và ảnh đại diện."),
    ("b", "Xác minh danh tính bằng ảnh hai mặt căn cước công dân: người thuê cần được duyệt trước khi đăng dự án; người gán nhãn cần khi tham gia dự án yêu cầu xác minh."),
    ("li", "- Quản lý dự án gán nhãn (người thuê):"),
    ("b", "Tạo dự án, chọn loại dữ liệu (ảnh, văn bản, âm thanh, video, cặp, danh sách) và định nghĩa tập nhãn gồm một hoặc nhiều "
          "công cụ, mỗi công cụ có danh sách lớp và câu hỏi hiển thị cho người làm."),
    ("b", "Nạp dữ liệu mẫu bằng cách tải file trực tiếp, tải file ZIP ảnh (giải nén chạy nền), nạp dòng JSON hoặc nhập từ nguồn ngoài; "
          "đặt câu hỏi riêng cho từng mẫu."),
    ("b", "Tạo câu hỏi vàng kiểm tra chất lượng và bài kiểm tra đầu vào."),
    ("b", "Cấu hình tiền thưởng mỗi suất, số suất, ngưỡng đạt, hạn chót; kênh phân phối (công khai, riêng tư, cần duyệt, cổng vượt "
          "link); điều kiện tham gia (cấp độ, uy tín, xác minh danh tính, bài kiểm tra); bảo vệ dữ liệu (NDA, cảnh báo nội dung nhạy "
          "cảm, xoá file sau khi đóng)."),
    ("b", "Quản lý thành viên: mời theo email hoặc username, tạo mã mời, duyệt đơn xin tham gia, chặn người làm."),
    ("b", "Kiểm tra mức sẵn sàng và đăng dự án (ký quỹ); tạm dừng, chạy tiếp, kết thúc sớm, huỷ dự án."),
    ("b", "Theo dõi tiến độ, chất lượng; xem kết quả gộp, sửa kết quả cuối của từng mẫu; xuất dữ liệu JSON, CSV, COCO, YOLO, Pascal VOC, "
          "CoNLL (chạy nền)."),
    ("li", "- Làm bài gán nhãn (người gán nhãn):"),
    ("b", "Lướt chợ dự án được gợi ý cá nhân hoá theo khả năng kiếm tiền, xem mẫu xem trước, thích dự án để được nhắc khi sắp hết hạn."),
    ("b", "Tham gia dự án (công khai, bằng mã mời hoặc xin duyệt), ký NDA khi được yêu cầu, làm bài kiểm tra đầu vào."),
    ("b", "Bắt đầu bài làm gồm toàn bộ câu hỏi của dự án (câu vàng trộn lẫn), gán nhãn trên khung làm việc chuyên dụng cho từng loại "
          "dữ liệu, lưu nháp trên trình duyệt hoặc trên điện thoại, bỏ qua câu khó, báo lỗi mẫu, nộp cả bài một lần."),
    ("b", "Xem kết quả bài và xem lại từng câu sau khi chấm (giống hay khác đa số, đáp án đa số; câu vàng chỉ báo đúng hay sai), "
          "kết quả chấm là cuối cùng; xem cấp độ, uy tín, huy hiệu, bảng xếp hạng."),
    ("li", "- Chấm điểm và đảm bảo chất lượng:"),
    ("b", "Chấm toàn bộ bài một lần khi dự án đóng thu bài: gộp đa số từng câu, tính tỉ lệ giống, xét câu vàng, chọn các bài được "
          "thưởng theo số suất."),
    ("b", "Cập nhật uy tín (câu vàng + tỉ lệ giống đa số) và cấp độ người gán nhãn; chấm câu trả lời mở theo nghĩa."),
    ("b", "Phát hiện gian lận: làm quá nhanh, nhiều tài khoản chung địa chỉ IP hoặc thiết bị; quản trị viên xem từng câu trả lời "
          "của bài bị nghi và mức trùng đáp án giữa các tài khoản trước khi phán quyết."),
    ("li", "- Ví và thanh toán:"),
    ("b", "Nạp tiền qua VNPay, MoMo, ZaloPay hoặc chuyển khoản; ký quỹ khi đăng dự án; trả thưởng cho bài đạt; hoàn ký quỹ thừa."),
    ("b", "Rút tiền về tài khoản ngân hàng (quản trị viên chuyển khoản rồi xác nhận); thống kê chi tiêu và bảng kê PDF cho người thuê; đối soát sổ cái tự động, lệch thì gửi email cho đội kỹ thuật."),
    ("li", "- Cổng vượt link:"),
    ("b", "Rút gọn link (đơn lẻ, hàng loạt, Quick Link, API), quản lý chiến dịch, thống kê doanh thu, chương trình giới thiệu."),
    ("b", "Khách mở link, giải câu gán nhãn ngắn có câu vàng, qua xác minh chống bot rồi nhận link đích; trượt thì làm bài khác ngay trên cùng link."),
    ("li", "- Thông báo và quản trị:"),
    ("b", "Thông báo trong ứng dụng theo thời gian thực và qua email, người dùng tuỳ chọn loại thông báo nhận email và ngôn ngữ."),
    ("b", "Quản trị viên duyệt xác minh danh tính, dự án, lệnh rút tiền, nạp chuyển khoản; chặn tên miền, vô "
          "hiệu hoá link; khoá, mở tài khoản; quản lý cài đặt hệ thống, mẫu bài toán, thẻ; xem lịch sử request, thống kê; gửi thông báo toàn hệ thống."),
    ("li", "- Trợ lý trò chuyện:"),
    ("b", "Người thuê, người gán nhãn và quản trị viên hỏi đáp bằng tiếng Việt về nghiệp vụ của vai mình; trợ lý hiểu câu hỏi theo "
          "trang người dùng đang mở (ví dụ đang ở trang cài đặt hệ thống thì hiểu là hỏi về cài đặt)."),
    ("b", "Trợ lý đọc số liệu của chính người hỏi (số dư, thu nhập, bài làm, tiến độ dự án, chi tiêu, hàng việc chờ duyệt…) và chỉ "
          "đọc; việc cần thay đổi dữ liệu thì trợ lý đưa nút dẫn tới đúng trang để người dùng tự làm. Lịch sử trò chuyện giữ 30 ngày."),

    ("h3", "3.1.2. Yêu cầu phi chức năng"),
    ("li", "- Hiệu suất:"),
    ("b", "Hệ thống phải phục vụ đồng thời các thao tác thường dùng với thời gian phản hồi (p95) dưới 2 giây: tối thiểu 120 lượt mở "
          "chợ dự án, 300 lượt tìm kiếm, 160 lượt mở thông báo, 150 lượt vượt link và 8 bài nộp mỗi giây trên một máy chủ 16 luồng."),
    ("b", "Đăng nhập phải đạt tối thiểu 30 lượt mỗi giây; thời gian phản hồi được phép dài hơn (dưới 6 giây) vì việc băm mật khẩu "
          "cố ý tốn tài nguyên để chống dò mật khẩu."),
    ("b", "Các tác vụ tốn thời gian (giải nén tệp ảnh, xuất kết quả, chấm bài) phải chạy nền, người dùng không phải chờ trên màn hình."),
    ("li", "- Bảo mật:"),
    ("b", "Đảm bảo an toàn thông tin cá nhân của người dùng; mật khẩu và số giấy tờ tuỳ thân không được lưu nguyên văn."),
    ("b", "Có cơ chế xác thực (kèm xác thực hai lớp) và phân quyền theo vai trò, theo thành viên dự án; phiên đăng nhập phải bị thu "
          "hồi ngay khi đổi mật khẩu hoặc tài khoản bị khoá; giới hạn số lần thử đăng nhập để chống dò mật khẩu."),
    ("b", "Chỉ một điểm truy cập được mở ra ngoài; các thành phần bên trong không nhận yêu cầu trực tiếp từ người dùng."),
    ("b", "Dữ liệu của người thuê phải được bảo vệ khỏi sao chép: tệp mẫu chỉ xem được qua đường dẫn có hạn ngắn; khi làm bài, nội dung "
          "chỉ hiện ở chế độ toàn màn hình và bị che khi rời trang hoặc mở công cụ nhà phát triển (trên ứng dụng Android, màn hình làm "
          "bài không cho phép chụp, quay màn hình và được ẩn trong danh sách ứng dụng gần đây)."),
    ("li", "- Toàn vẹn dữ liệu tiền:"),
    ("b", "Mọi biến động số dư phải được ghi lại và không được sửa, xoá; số dư của từng tài khoản luôn khớp với lịch sử giao dịch và "
          "được đối soát tự động theo từng ngày."),
    ("b", "Một thao tác tiền bị gửi lặp lại (bấm hai lần, mạng chập chờn) không được làm cộng hoặc trừ tiền hai lần; thông báo từ "
          "cổng thanh toán phải được xác thực trước khi ghi nhận."),
    ("li", "- Khả năng mở rộng:"),
    ("b", "Hệ thống cần được thiết kế để mở rộng từng phần độc lập: phần nào chịu tải lớn (chợ dự án, vượt link, nộp bài) thì tăng số "
          "bản chạy của riêng phần đó mà không kéo theo các phần khác."),
    ("b", "Bổ sung một ứng dụng khách mới (như ứng dụng di động) không phải sửa các dịch vụ phía sau."),
    ("li", "- Tính khả dụng:"),
    ("b", "Hệ thống không được mất dữ liệu nghiệp vụ khi một thành phần tạm thời gặp sự cố; khi thành phần đó hoạt động trở lại, các "
          "việc còn dở được xử lý tiếp."),
    ("b", "Các chức năng phụ (gợi ý dự án, học máy, thông báo, trợ lý trò chuyện) gặp sự cố thì luồng làm bài, chấm điểm và trả thưởng "
          "vẫn hoạt động."),
    ("b", "Khi một thành phần ngừng hoạt động quá 2 phút, đội kỹ thuật phải nhận được cảnh báo qua email."),
    ("li", "- Khả năng bảo trì:"),
    ("b", "Mỗi phần của hệ thống được cập nhật, triển khai riêng mà không làm gián đoạn các phần khác."),
    ("b", "Các tham số nghiệp vụ (phí, ngưỡng, thời hạn) thay đổi được lúc hệ thống đang chạy, không phải triển khai lại."),
    ("b", "Log được lưu tập trung và truy vết được một yêu cầu qua nhiều dịch vụ; mỗi lần thay đổi mã đều chạy lại kiểm thử tự động."),
    ("li", "- Đa nền tảng:"),
    ("b", "Hệ thống sử dụng được qua trình duyệt web và ứng dụng Android (Android 10 trở lên) với cùng tài khoản, cùng dữ liệu; giao "
          "diện hai bên khác nhau nhưng mọi quy tắc nghiệp vụ đều do backend kiểm tra."),
    ("b", "Trên ứng dụng di động, câu trả lời được lưu nháp ngay trên thiết bị; bài nộp khi mất mạng được giữ lại và tự động gửi khi "
          "có mạng trở lại."),

    ("h3", "3.1.3. Phạm vi của hệ thống"),
    ("p", "Những người được vào hệ thống và chức năng mỗi người được thực hiện được quy định như sau (các chức năng chính có trên "
          "cả giao diện web và ứng dụng Android; trang vượt link dành cho khách chỉ có trên web):"),
    ("d", "Thành viên của hệ thống:"),
    ("b", "Đăng ký, đăng nhập, đăng xuất, khôi phục mật khẩu."),
    ("b", "Quản lý hồ sơ, bảo mật tài khoản (đổi mật khẩu, xác thực hai lớp), xem thông báo."),
    ("b", "Hỏi trợ lý trò chuyện về nghiệp vụ của vai mình."),
    ("d", "Người thuê:"),
    ("b", "Được thực hiện các chức năng như thành viên."),
    ("b", "Xác minh danh tính, nạp tiền, xem ví và thống kê chi tiêu."),
    ("b", "Quản lý dự án gán nhãn, thành viên, câu hỏi vàng; đăng dự án; xem kết quả, chất lượng và xuất dữ liệu."),
    ("d", "Người gán nhãn:"),
    ("b", "Được thực hiện các chức năng như thành viên."),
    ("b", "Lướt chợ dự án, tham gia dự án, làm bài kiểm tra đầu vào, làm bài, nộp bài, xem kết quả."),
    ("b", "Xem cấp độ, uy tín, thu nhập và rút tiền."),
    ("b", "Rút gọn và quản lý link, xem thống kê doanh thu, mời giới thiệu (cổng vượt link)."),
    ("d", "Khách vượt link (không cần tài khoản):"),
    ("b", "Mở link rút gọn, giải câu gán nhãn ngắn để nhận link đích."),
    ("d", "Quản trị viên:"),
    ("b", "Được thực hiện các chức năng như thành viên."),
    ("b", "Duyệt các loại hồ sơ, dự án và giao dịch; quản lý người dùng; quản lý cài đặt và danh mục của hệ thống; theo "
          "dõi lịch sử request, thống kê."),

    ("h2", "3.2. Phân tích hệ thống"),
    ("h3", "3.2.1. Biểu đồ use case"),
    ("lbi", "a) Biểu đồ use case tổng quát"),
    ("img", "h3_1_uc_tong_quat.png", 4.6, "uc_tong_quat", "Biểu đồ use case tổng quát hệ thống"),
    ("tbl", "bang_uc_tong_quat", "Mô tả use case tổng quát", ["Mô tả các use case"], [[mo_ta(
        "Use case *Đăng ký tài khoản* cho phép khách tạo tài khoản mới, chọn vai trò và sở thích.",
        "Use case *Khôi phục mật khẩu* cho phép khách đặt lại mật khẩu qua đường dẫn gửi tới email.",
        "Use case *Đăng nhập / đăng xuất* cho phép thành viên đăng nhập (kèm xác thực hai lớp nếu bật) và kết thúc phiên.",
        "Use case *Quản lý hồ sơ và bảo mật* cho phép thành viên sửa hồ sơ, đổi mật khẩu, bật xác thực hai lớp, đăng xuất mọi thiết bị.",
        "Use case *Xem thông báo* cho phép thành viên xem thông báo trong ứng dụng và cấu hình thông báo email.",
        "Use case *Xác minh danh tính* cho phép người thuê nộp thông tin và ảnh căn cước công dân để được đăng dự án.",
        "Use case *Quản lý dự án gán nhãn* cho phép người thuê tạo, cấu hình, đăng và điều khiển vòng đời dự án.",
        "Use case *Nạp tiền, ví và thống kê chi tiêu* cho phép người thuê nạp tiền qua cổng thanh toán, xem số dư, ký quỹ, thống kê chi tiêu và xuất bảng kê PDF.",
        "Use case *Xem kết quả, xuất dữ liệu* cho phép người thuê xem kết quả gộp, chất lượng và tải dữ liệu đã gán nhãn.",
        "Use case *Lướt chợ dự án* cho phép người gán nhãn tìm dự án phù hợp được gợi ý cá nhân hoá.",
        "Use case *Làm bài gán nhãn* cho phép người gán nhãn tham gia dự án, làm và nộp bài.",
        "Use case *Rút tiền* cho phép người gán nhãn rút tiền (thưởng làm bài và doanh thu link) về tài khoản ngân hàng.",
        "Use case *Quản lý link rút gọn* cho phép người gán nhãn tạo, quản lý link và xem doanh thu.",
        "Use case *Vượt link* cho phép khách giải câu gán nhãn ngắn để mở link đích.",
        "Use case *Duyệt dự án, xác minh danh tính, rút tiền* cho phép quản trị viên xử lý các loại đơn cần duyệt.",
        "Use case *Quản lý người dùng và cài đặt hệ thống* cho phép quản trị viên khoá, mở tài khoản và thay đổi tham số vận hành.",
        "Use case *Hỏi trợ lý* cho phép người thuê, người gán nhãn và quản trị viên hỏi về nghiệp vụ của vai mình, xem số liệu của chính mình và được dẫn tới đúng trang để tự thao tác.",
    )]], RONG),
    ("lbi", "b) Biểu đồ use case chi tiết một số chức năng"),
    ("p", "Khi xây dựng nền tảng theo kiến trúc microservice, các module \"Quản lý dự án gán nhãn\", \"Làm bài gán nhãn\", \"Ví và "
          "thanh toán\", \"Quản trị hệ thống\" và \"Cổng vượt link\" được chọn để trình bày chi tiết, vì đây là các module thể hiện "
          "vòng giá trị cốt lõi của nền tảng: người thuê đặt việc và ký quỹ, người gán nhãn làm việc, hệ thống chấm và trả tiền, "
          "quản trị viên kiểm soát, cùng kênh thu thập nhãn thứ hai."),
    ("lbi", "- Module Quản lý dự án gán nhãn"),
    ("img", "h3_2_uc_du_an.png", 5.0, "uc_du_an", "Biểu đồ use case chi tiết module Quản lý dự án gán nhãn"),
    ("tbl", "bang_uc_du_an", "Mô tả use case chi tiết module Quản lý dự án gán nhãn", ["Mô tả use case"], [[mo_ta(
        "Use case *Đăng nhập* cho phép người thuê đăng nhập vào hệ thống.",
        "Use case *Quản lý dự án* cho phép người thuê xem danh sách dự án và thực hiện các thao tác trên dự án.",
        "Use case *Tạo dự án* cho phép người thuê tạo dự án mới với tên, mô tả và loại dữ liệu.",
        "Use case *Cấu hình tập nhãn* cho phép người thuê thêm các công cụ gán nhãn, danh sách lớp và câu hỏi của từng công cụ.",
        "Use case *Nạp dữ liệu mẫu* cho phép người thuê tải file, file ZIP ảnh, dòng JSON hoặc nhập từ nguồn ngoài.",
        "Use case *Tạo câu vàng và bài kiểm tra đầu vào* cho phép người thuê đặt đáp án cho một số mẫu để kiểm tra người làm.",
        "Use case *Cấu hình thưởng, số suất, ngưỡng đạt, hạn chót* cho phép người thuê đặt điều kiện kinh tế của dự án.",
        "Use case *Đặt điều kiện tham gia, kênh phân phối, bảo vệ dữ liệu* cho phép người thuê giới hạn người được làm và cách dữ liệu được hiển thị.",
        "Use case *Quản lý thành viên* cho phép người thuê mời, tạo mã mời, duyệt đơn xin tham gia và chặn người làm.",
        "Use case *Đăng dự án* cho phép người thuê đăng dự án; bao gồm *Kiểm tra sẵn sàng* (đủ dữ liệu, câu hỏi, cấu hình) và *Ký quỹ* tiền thưởng.",
        "Use case *Tạm dừng, tiếp tục, kết thúc sớm, huỷ* cho phép người thuê điều khiển vòng đời dự án đang chạy.",
        "Use case *Theo dõi tiến độ và chất lượng* cho phép người thuê xem số bài, chi phí, hệ số đồng thuận, kỹ năng người làm.",
        "Use case *Xem kết quả gộp, sửa kết quả cuối* cho phép người thuê xem nhãn đã gộp của từng mẫu và sửa khi cần.",
        "Use case *Xuất dữ liệu* cho phép người thuê tạo file kết quả theo định dạng mong muốn (chạy nền) và tải về.",
    )]], RONG),
    ("lbi", "- Module Làm bài gán nhãn"),
    ("img", "h3_3_uc_lam_bai.png", 6.2, "uc_lam_bai", "Biểu đồ use case chi tiết module Làm bài gán nhãn"),
    ("tbl", "bang_uc_lam_bai", "Mô tả use case chi tiết module Làm bài gán nhãn", ["Mô tả use case"], [[mo_ta(
        "Use case *Đăng nhập* cho phép người gán nhãn đăng nhập vào hệ thống.",
        "Use case *Làm bài gán nhãn* là chức năng tổng hợp của người gán nhãn đối với dự án.",
        "Use case *Lướt chợ dự án* cho phép xem các dự án được gợi ý theo khả năng kiếm tiền, tab mới nhất và dự án đã thích.",
        "Use case *Xem chi tiết và mẫu xem trước* cho phép xem mô tả, thưởng, hạn chót, công cụ và một mẫu dữ liệu của dự án.",
        "Use case *Tham gia dự án* cho phép vào dự án công khai, vào bằng mã mời hoặc gửi đơn xin tham gia; bao gồm *Ký cam kết NDA* khi dự án yêu cầu.",
        "Use case *Làm bài kiểm tra đầu vào* mở rộng việc tham gia đối với dự án yêu cầu kiểm tra trình độ.",
        "Use case *Bắt đầu bài làm* tạo một bài gồm toàn bộ câu hỏi của dự án với hạn làm bài; bao gồm *Gán nhãn từng câu* và *Nộp bài*.",
        "Use case *Lưu nháp, bỏ qua câu* cho phép lưu câu trả lời trên trình duyệt hoặc trên điện thoại và quay lại sau.",
        "Use case *Báo lỗi mẫu* cho phép báo mẫu hỏng hoặc không phù hợp để chủ dự án loại khỏi chấm điểm.",
        "Use case *Xem kết quả bài* cho phép xem tỉ lệ giống đa số, kết quả đạt hay trượt, tiền thưởng và xem lại từng câu: câu nào giống, khác đa số hay bỏ trống kèm đáp án đa số; câu vàng chỉ báo đúng hay sai, không lộ đáp án chuẩn.",
    )]], RONG),
    ("lbi", "- Module Ví và thanh toán"),
    ("img", "h3_4_uc_tai_chinh.png", 4.4, "uc_tai_chinh", "Biểu đồ use case chi tiết module Ví và thanh toán"),
    ("tbl", "bang_uc_tai_chinh", "Mô tả use case chi tiết module Ví và thanh toán", ["Mô tả use case"], [[mo_ta(
        "Use case *Nạp tiền vào ví* cho phép người thuê tạo lệnh nạp và thanh toán qua VNPay, MoMo, ZaloPay hoặc chuyển khoản.",
        "Use case *Xem số dư khả dụng và số dư ký quỹ* cho phép xem tiền đang có và tiền đang giữ cho từng dự án.",
        "Use case *Xem lịch sử giao dịch* cho phép xem các lần chuyển tiền vào, ra tài khoản của mình.",
        "Use case *Thống kê chi tiêu* cho phép người thuê xem số tiền đã nạp, ký quỹ, trả thưởng, trả cổng link, phí nền tảng theo khoảng ngày và theo dự án, xuất bảng kê PDF.",
        "Use case *Xem thống kê thu nhập* cho phép người gán nhãn xem thu nhập theo ngày và theo dự án.",
        "Use case *Yêu cầu rút tiền* cho phép rút tiền về ngân hàng; quản trị viên chuyển khoản rồi xác nhận lệnh chi.",
        "Use case *Duyệt nạp chuyển khoản* cho phép quản trị viên xác nhận khoản chuyển khoản thủ công.",
        "Use case *Duyệt lệnh rút tiền* cho phép quản trị viên duyệt hoặc từ chối lệnh rút vượt ngưỡng tự duyệt.",
    )]], RONG),
    ("lbi", "- Module Quản trị hệ thống"),
    ("img", "h3_5_uc_quan_tri.png", 5.0, "uc_quan_tri", "Biểu đồ use case chi tiết module Quản trị hệ thống"),
    ("tbl", "bang_uc_quan_tri", "Mô tả use case chi tiết module Quản trị hệ thống", ["Mô tả use case"], [[mo_ta(
        "Use case *Duyệt dự án trước khi chạy* cho phép quản trị viên xem đầy đủ dự án đã ký quỹ rồi duyệt hoặc từ chối (hoàn ký quỹ).",
        "Use case *Duyệt xác minh danh tính* cho phép quản trị viên kiểm tra ảnh căn cước công dân của người thuê và người gán nhãn rồi chấp nhận hoặc từ chối hồ sơ.",
        "Use case *Khoá / mở tài khoản, gỡ 2FA* cho phép quản trị viên xử lý tài khoản vi phạm hoặc mất thiết bị xác thực.",
        "Use case *Xử lý hồ sơ nghi gian lận* cho phép xem thông tin từng người trong hồ sơ (cấp độ, uy tín, lịch sử làm bài), xem từng câu trả lời của bài bị nghi, rồi bỏ qua hoặc xác nhận; khi xác nhận, quản trị viên có thể khoá tài khoản và/hoặc trừ một số điểm uy tín của từng người trong hồ sơ (người bị trừ nhận thông báo kèm lý do).",
        "Use case *Quản lý cài đặt hệ thống* cho phép đổi phí nền tảng, ngưỡng, thời hạn, chu kỳ worker; mọi thay đổi được ghi lịch sử.",
        "Use case *Quản lý mẫu bài toán và thẻ* cho phép quản lý các mẫu tập nhãn dựng sẵn và danh mục lĩnh vực, ngôn ngữ.",
        "Use case *Xem lịch sử request, thống kê*, *Gửi thông báo toàn hệ thống* và *Chặn tên miền, vô hiệu hoá link* hỗ trợ vận hành và truy vết.",
    )]], RONG),
    ("lbi", "- Module Cổng vượt link"),
    ("img", "h3_6_uc_cong_link.png", 6.0, "uc_cong_link", "Biểu đồ use case chi tiết module Cổng vượt link"),
    ("tbl", "bang_uc_cong_link", "Mô tả use case chi tiết module Cổng vượt link", ["Mô tả use case"], [[mo_ta(
        "Use case *Rút gọn link* cho phép người gán nhãn rút gọn một link, nhiều link hoặc qua API; tên miền đích bị cấm sẽ bị từ chối.",
        "Use case *Quản lý link và chiến dịch* cho phép đặt mật khẩu, hạn dùng, gom link theo chiến dịch.",
        "Use case *Xem thống kê doanh thu* cho phép xem lượt vượt, doanh thu theo ngày, link hàng đầu, nguồn truy cập.",
        "Use case *Mời giới thiệu* cho phép nhận hoa hồng trên thu nhập của người được mời.",
        "Use case *Mở link rút gọn* bao gồm *Giải bài gán nhãn ngắn* (câu thật xen câu vàng), việc giải bài bao gồm *Xác minh chống bot*.",
        "Use case *Nhận link đích* chỉ thực hiện được khi khách trả lời đúng câu vàng; nếu câu vàng của bộ câu vừa bị loại thì "
        "khách được mời tải bộ câu mới mà không bị tính trượt.",
    )]], RONG),

    ("h3", "3.2.2. Phân rã các dịch vụ"),
    ("p", "Dựa trên các chức năng đã mô tả và nguyên tắc mỗi dịch vụ một miền nghiệp vụ, mỗi dịch vụ một kho dữ liệu, hệ thống được "
          "phân rã thành các dịch vụ như sau:"),
    ("lb", "- API Gateway (gateway):"),
    ("b", "Cửa vào duy nhất của client; định tuyến, xác thực JWT, giới hạn tần suất, chặn phiên đã thu hồi, gắn correlation ID."),
    ("lb", "- Identity Service (identity-svc):"),
    ("b", "Đăng ký, đăng nhập, xác thực hai lớp, phát và thu hồi token, công bố khoá công khai (JWKS)."),
    ("b", "Hồ sơ, sở thích, xác minh danh tính, cấp độ, huy hiệu, bảng xếp hạng; khoá, mở tài khoản."),
    ("lb", "- Project Service (project-svc):"),
    ("b", "Vòng đời dự án, tập nhãn, dữ liệu mẫu, câu vàng, bài kiểm tra đầu vào, thành viên, mã mời, NDA."),
    ("b", "Làm bài (bắt đầu, nộp), báo lỗi câu, lưu nhãn, đóng thu bài, ghi kết quả chấm, kết quả gộp, xuất dữ liệu chạy nền."),
    ("lb", "- Ledger Service (ledger-svc):"),
    ("b", "Chủ duy nhất của số dư: sổ cái ghi kép, ký quỹ theo dự án, trả thưởng, chi trả cổng link, hoàn ký quỹ, rút tiền, thống kê chi tiêu, đối soát."),
    ("lb", "- Payment Service (payment-svc):"),
    ("b", "Tích hợp cổng thanh toán VNPay, MoMo, ZaloPay và chuyển khoản; nhận webhook; chi tiền ra ngân hàng theo ba pha."),
    ("lb", "- Link Service (link-svc) và Gate Service (gate-svc):"),
    ("b", "link-svc quản lý link rút gọn, chiến dịch, khoá API, tên miền cấm, giới thiệu."),
    ("b", "gate-svc phục vụ trang vượt link với lưu lượng lớn: phiên trong Redis, chấm câu vàng, ghi lượt click vào ClickHouse, chuyển sự kiện ghi nhãn và chi trả sang Kafka."),
    ("lb", "- Quality Service (quality-svc, Python):"),
    ("b", "Chấm bài theo đa số và câu vàng, uy tín, phát hiện gian lận, gộp nhãn cho kết quả và file xuất."),
    ("lb", "- Các dịch vụ hỗ trợ:"),
    ("b", "notification-svc: thông báo trong ứng dụng (WebSocket) và email. admin-svc: cài đặt hệ thống, mẫu bài toán, thẻ, lịch sử request, thống kê tổng quan, theo dõi hàng lỗi."),
    ("b", "reco-svc: feed chợ dự án cá nhân hoá. ml-svc (Python): nhúng câu, học mô hình gợi ý. media-svc (Python): phát file mẫu, tạo bản xem trước dùng chung."),
    ("b", "assistant-svc: trợ lý trò chuyện cho ba vai – gọi mô hình ngôn ngữ, đọc số liệu qua API GET của các dịch vụ khác bằng "
          "token của người hỏi, lưu lịch sử trò chuyện."),
    ("tbl", "bang_dich_vu", "Tổng hợp các dịch vụ của hệ thống", ["Dịch vụ", "Ngôn ngữ", "Kho dữ liệu", "Vai trò chính"], [
        ["gateway", "C#", "Redis", "Cửa vào, xác thực, giới hạn tần suất"],
        ["identity-svc", "C#", "PostgreSQL", "Tài khoản, phiên, xác minh danh tính, cấp độ"],
        ["project-svc", "C#", "PostgreSQL, MinIO", "Dự án, dữ liệu mẫu, làm bài, nhãn"],
        ["ledger-svc", "C#", "PostgreSQL", "Sổ cái, ký quỹ, thưởng, rút tiền"],
        ["payment-svc", "C#", "PostgreSQL", "Cổng thanh toán, chi trả"],
        ["link-svc", "C#", "PostgreSQL", "Link rút gọn, giới thiệu"],
        ["gate-svc", "C#", "ClickHouse, Redis, PostgreSQL", "Trang vượt link"],
        ["notification-svc", "C#", "PostgreSQL", "Thông báo, email"],
        ["admin-svc", "C#", "PostgreSQL, ClickHouse", "Cài đặt, lịch sử request, thống kê"],
        ["reco-svc", "C#", "PostgreSQL, Redis, ClickHouse", "Gợi ý chợ dự án"],
        ["quality-svc", "Python", "PostgreSQL", "Chấm bài, chất lượng, gian lận"],
        ["ml-svc", "Python", "PostgreSQL (pgvector), MinIO", "Nhúng câu, mô hình gợi ý"],
        ["media-svc", "Python", "MinIO (không có CSDL)", "Phát file mẫu, bản xem trước"],
        ["assistant-svc", "C#", "PostgreSQL (chia phân vùng theo ngày)", "Trợ lý trò chuyện, chỉ đọc"],
    ], [1900, 1100, 2900, 3700], [1]),
]
