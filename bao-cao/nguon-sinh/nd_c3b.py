# Chuong 3 phan B: thiet ke he thong (kien truc, lop thuc the va CSDL, lop thiet ke, tuan tu).

KHOI = [
    ("h2", "3.3. Thiết kế hệ thống"),
    ("h3", "3.3.1. Thiết kế kiến trúc tổng thể"),
    ("p", "Dựa trên các dịch vụ đã phân rã, kiến trúc tổng thể của nền tảng được thiết kế như {H:kien_truc}. Trình duyệt chỉ giao "
          "tiếp với API Gateway; phía sau là mười hai dịch vụ nghiệp vụ, mỗi dịch vụ một kho dữ liệu riêng; các dịch vụ trao đổi "
          "sự kiện qua RabbitMQ và gọi nhau qua gRPC ở một số việc chạy nền."),
    ("img", "h3_7_kien_truc.png", 6.4, "kien_truc", "Kiến trúc tổng quan hệ thống"),
    ("lbi", "Các phương thức giao tiếp giữa các thành phần:"),
    ("lbi", "- API Gateway:"),
    ("b", "Mọi yêu cầu từ client gửi tới API Gateway bằng REST/JSON kèm access token; gateway kiểm tra chữ ký JWT bằng khoá công khai "
          "lấy từ identity-svc, giới hạn tần suất bằng bộ đếm trong Redis, chặn token phát trước mốc thu hồi phiên rồi chuyển tiếp."),
    ("b", "Thông báo thời gian thực đi qua WebSocket; trình duyệt xin một vé có chữ ký (sống 30 giây, máy chủ không phải lưu) rồi mở "
          "kết nối tới notification-svc qua gateway. Thông báo toàn hệ thống được lưu một lần cho cả nhóm người nhận và đẩy tới mọi kết "
          "nối có vai trò phù hợp; email của nó gửi dần theo giới hạn số email mỗi phút."),
    ("lbi", "- Identity Service:"),
    ("b", "Kết nối PostgreSQL riêng; công bố JWKS; phát các sự kiện người dùng (đăng ký, xác thực email, khoá, thu hồi phiên, xác minh danh tính)."),
    ("b", "Cung cấp gRPC IdentityData để project-svc tra cứu hồ sơ người gán nhãn khi mời, khi vào dự án và khi bắt đầu bài làm."),
    ("lbi", "- Project Service:"),
    ("b", "Kết nối PostgreSQL riêng và MinIO; mở REST cho client và gRPC nội bộ (QualityData, LabelerStatsData, LedgerData)."),
    ("b", "Phát sự kiện project.publish_requested, project.published, attempt.submitted, project.collection_finished, project.completed; "
          "lắng nghe escrow.reserved, escrow.rejected, project.graded, gate.solved."),
    ("lbi", "- Ledger Service:"),
    ("b", "Kết nối PostgreSQL riêng; là nơi duy nhất ghi số dư. Lắng nghe sự kiện từ project, quality, payment, gate để giữ ký quỹ, trả "
          "thưởng, hoàn tiền, chi trả cổng link; phát escrow.reserved, escrow.rejected, payout.requested."),
    ("lbi", "- Payment Service:"),
    ("b", "Giao tiếp với cổng thanh toán bên ngoài qua HTTP và webhook có chữ ký; phát deposit.confirmed, payout.completed, payout.failed."),
    ("lbi", "- Quality Service:"),
    ("b", "Kết nối PostgreSQL riêng; lắng nghe attempt.submitted, project.collection_finished; đọc dữ liệu chấm từ project-svc qua gRPC; "
          "gọi ml-svc lấy vector nhúng câu; phát project.graded, reputation.changed, reputation.penalized, fraud.case_confirmed."),
    ("lbi", "- Gate Service:"),
    ("b", "Đường nóng chỉ dùng Redis và bộ nhớ: dự án, mẫu, câu vàng, trần ngân sách, link được đọc từ view của project, ledger, link "
          "vào bộ nhớ lúc khởi động và đọc lại mỗi 5 giây; dữ liệu cũ quá 15 giây (cơ sở dữ liệu nguồn không đọc được) thì cổng tạm "
          "ngừng thay vì phục vụ dữ liệu sai."),
    ("b", "Trạng thái thay đổi theo từng lượt (tổng tiền đã phát của dự án, số nhãn của mỗi mẫu, chống trùng IP, phiên, token) nằm "
          "trong Redis dùng chung cho mọi instance. Mỗi lần nộp bài là một script Lua chạy nguyên tử: xoá phiên, chốt trần nhãn mỗi "
          "mẫu, giữ lượt IP, trừ ngân sách và ghi sự kiện vào Redis Stream cùng lúc, nên Redis sập ở bất kỳ đâu thì hoặc có đủ, hoặc "
          "không có gì."),
    ("b", "Hai nhóm đọc độc lập trên stream: một nhóm ghi gate.solved và click.validated vào outbox, một nhóm ghi lượt click vào "
          "ClickHouse; ClickHouse sập không làm chậm phần nhãn và tiền. Mục bị bỏ dở khi instance chết được nhóm nhận lại sau 60 giây; "
          "mục lỗi mãi được để riêng và báo quản trị viên."),
    ("lbi", "- Các dịch vụ còn lại:"),
    ("b", "notification-svc lắng nghe hầu hết sự kiện nghiệp vụ để tạo thông báo và email; admin-svc giữ lịch sử request (gateway "
          "và các lời gọi ra dịch vụ bên ngoài ghi vào Kafka, admin-svc đọc theo lô rồi ghi vào một bảng ClickHouse gồm các cột để "
          "lọc và hai cột JSON request, response giữ nguyên văn; nội dung dạng file chỉ lưu mã băm SHA-256 và kích thước; giữ 30 "
          "ngày), quản lý cài đặt mà các dịch vụ khác đọc qua view, và tổng hợp số liệu thống kê: mỗi 00:00 một job hỏi identity, "
          "project, ledger, quality qua gRPC số liệu của các ngày đã qua còn thiếu (tiền chỉ tính ngày đã khép đối soát) rồi ghi mỗi "
          "ngày một dòng vào bảng ClickHouse chỉ thêm; trang tổng quan chỉ đọc bảng này và có nút tổng hợp ngay; reco-svc đọc view "
          "dự án của project-svc để dựng feed; media-svc phát file mẫu có watermark lấy từ MinIO."),
    ("p", "Các sự kiện chính của luồng nghiệp vụ được tổng hợp trong {B:bang_su_kien}."),
    ("tbl", "bang_su_kien", "Các sự kiện chính trao đổi qua RabbitMQ", ["Sự kiện", "Phát", "Nhận", "Ý nghĩa"], [
        ["project.publish_requested", "project", "ledger", "Xin giữ ký quỹ khi người thuê đăng dự án"],
        ["escrow.reserved / escrow.rejected", "ledger", "project", "Đủ tiền → chờ duyệt; thiếu tiền → về nháp"],
        ["project.published", "project", "ledger, notification", "Dự án chạy, chốt điều khoản thưởng"],
        ["attempt.submitted", "project", "quality", "Có bài nộp mới (xét gian lận, nhúng câu trả lời mở)"],
        ["project.collection_finished", "project", "quality", "Đóng thu bài, yêu cầu chấm"],
        ["project.graded", "quality", "project, ledger, notification", "Kết quả chấm từng bài; trả thưởng bài đạt"],
        ["attempt.appeal_resolved", "project", "ledger, identity, notification", "Phân xử khiếu nại"],
        ["project.completed / cancelled", "project", "quality, ledger, notification", "Kết thúc dự án, hoàn ký quỹ còn dư"],
        ["deposit.confirmed", "payment", "ledger, notification", "Nạp tiền thành công"],
        ["payout.requested / completed / failed", "ledger / payment", "payment / ledger", "Chi tiền rút ra ngân hàng"],
        ["gate.solved / click.validated", "gate", "project / ledger", "Khách vượt link gán nhãn; trả tiền người chia sẻ"],
        ["user.sessions_revoked", "identity", "gateway", "Thu hồi mọi phiên của người dùng"],
    ], [2900, 1300, 2100, 3300]),

    ("h3", "3.3.2. Thiết kế lớp thực thể và cơ sở dữ liệu cho từng dịch vụ"),
    ("p", "Mọi dịch vụ phát sự kiện đều có thêm hai bảng hạ tầng: outbox (sự kiện chờ gửi, ghi cùng giao dịch nghiệp vụ) và "
          "processed_events (mã sự kiện đã xử lý, chống xử lý trùng). Hai bảng này giống nhau ở mọi dịch vụ nên không lặp lại trong các "
          "biểu đồ dưới đây. Dịch vụ có việc chạy nền (Project, Quality) có thêm bảng jobs cùng một khuôn: mỗi dòng là một việc với loại "
          "việc, trạng thái (chờ, đang làm, xong, lỗi), số lần thử, hạn thử lại, đầu vào và kết quả dạng JSON; bộ chạy việc dùng chung "
          "nhận việc bằng SELECT … FOR UPDATE SKIP LOCKED, thử lại lỗi tạm thời với giãn cách tăng dần và lấy lại việc bị kẹt."),
    ("lbi", "a) Biểu đồ lớp thực thể và cơ sở dữ liệu của Identity service"),
    ("p", "Identity service quản lý tài khoản, xác thực và hồ sơ người dùng ⇒ xác định được các đối tượng cần quản lý:"),
    ("b", "Người dùng ⇒ lớp User: email, username, tên hiển thị, mật khẩu đã băm, danh sách vai trò, trạng thái, thời điểm xác thực email, "
          "thời điểm bị khoá, ảnh đại diện, sở thích (lĩnh vực, ngôn ngữ, loại dữ liệu)."),
    ("b", "Phiên đăng nhập ⇒ lớp PhienDangNhap: người dùng, băm của refresh token hiện tại, số lần xoay, hạn dùng, thời điểm thu hồi."),
    ("b", "Mã dùng một lần ⇒ lớp MaTaiKhoan: mục đích (xác thực email, đặt lại mật khẩu, thử thách hai lớp), băm của mã, số lần nhập sai, hạn dùng."),
    ("b", "Xác thực hai lớp ⇒ lớp HaiLop: khoá TOTP đã mã hoá, thời điểm bật, bước thời gian đã dùng gần nhất, mã dự phòng đã băm."),
    ("b", "Hồ sơ xác minh danh tính (căn cước công dân, dùng cho cả người thuê và người gán nhãn) ⇒ lớp XacMinhDanhTinh; cấp độ ⇒ lớp ThongKeLabeler; "
          "huy hiệu ⇒ lớp UserBadge; mốc thu hồi phiên ⇒ lớp MocThuHoiPhien."),
    ("li", "Quan hệ giữa các lớp thực thể:"),
    ("b", "Một người dùng có nhiều phiên đăng nhập và nhiều mã dùng một lần ⇒ User – PhienDangNhap 1-n, User – MaTaiKhoan 1-n."),
    ("b", "Một người dùng có tối đa một cấu hình hai lớp, một hồ sơ xác minh danh tính, một bản ghi cấp độ, một mốc thu hồi ⇒ quan hệ 1-0..1."),
    ("b", "Một người dùng có nhiều huy hiệu ⇒ User – UserBadge 1-n."),
    ("img", "h3_8_lop_identity.png", 6.0, "lop_identity", "Biểu đồ lớp thực thể cho Identity service"),
    ("img", "h3_9_csdl_identity.png", 6.2, "csdl_identity", "Biểu đồ cơ sở dữ liệu cho Identity service"),

    ("lbi", "b) Biểu đồ lớp thực thể và cơ sở dữ liệu của Project service"),
    ("p", "Project service quản lý vòng đời dự án, dữ liệu mẫu, thành viên và toàn bộ phần làm bài, nhãn – vì bài làm và nhãn có cùng "
          "vòng đời với dự án nên nằm chung một cơ sở dữ liệu. Các đối tượng cần quản lý:"),
    ("b", "Dự án ⇒ lớp LabelingProject (aggregate root): chủ dự án, tên, mô tả, loại dữ liệu, trạng thái, chế độ hiển thị, tập nhãn, số "
          "suất, thưởng mỗi suất, phần trăm phí, ngưỡng đạt, hạn chót, điều kiện tham gia, kênh phân phối, cấu hình bảo vệ dữ liệu."),
    ("b", "Tập nhãn ⇒ đối tượng giá trị LabelSchema: loại dữ liệu, độ dài đoạn cắt (âm thanh, video), danh sách công cụ."),
    ("b", "Mẫu dữ liệu ⇒ lớp Sample: khoá file trên MinIO hoặc nội dung JSON, dấu vân tay SHA-256, metadata (kích thước ảnh, thời lượng, "
          "độ dài văn bản), trạng thái nạp, câu hỏi riêng; câu hỏi vàng ⇒ lớp GoldItem: mẫu, mục đích (kiểm tra hay bài test), đáp án."),
    ("b", "Thành viên, lời mời, mã mời, đơn xin tham gia, lượt kiểm tra đầu vào ⇒ các lớp ProjectMember, "
          "ProjectInvitation, InviteCode, JoinRequest, EntranceAttempt; việc chạy nền (giải nén ZIP ảnh, tạo file kết quả) ⇒ lớp "
          "BackgroundJob dùng chung: loại việc, khoá chống trùng, trạng thái, số lần thử, đầu vào và kết quả dạng JSON."),
    ("b", "Đợt thu bài ⇒ lớp CollectionRound; bài làm ⇒ lớp Attempt: người làm, trạng thái, hạn làm, thứ tự câu đã trộn, kết quả câu vàng, "
          "kết quả chấm (số câu so được, số câu giống, tỉ lệ, đạt, được thưởng), trạng thái khiếu nại."),
    ("b", "Nhãn ⇒ lớp LabelAnnotation: bài làm, mẫu, người làm, nguồn (chuyên nghiệp, cổng link), nội dung nhãn; kết quả gộp ⇒ "
          "SampleResult; kết quả do người thuê sửa ⇒ SampleOverride; báo lỗi mẫu ⇒ SampleReport."),
    ("li", "Quan hệ giữa các lớp thực thể:"),
    ("b", "Một dự án có nhiều mẫu, nhiều câu vàng, nhiều thành viên, nhiều bài làm ⇒ LabelingProject – Sample 1-n, LabelingProject – GoldItem 1-n, "
          "LabelingProject – ProjectMember 1-n, LabelingProject – Attempt 1-n; một mẫu có tối đa một câu vàng."),
    ("b", "Một dự án có tối đa một đợt thu bài đang mở ⇒ LabelingProject – CollectionRound 1-0..1."),
    ("b", "Một bài làm có nhiều nhãn, một mẫu có nhiều nhãn của nhiều người ⇒ Attempt – LabelAnnotation 1-n, Sample – LabelAnnotation 1-n."),
    ("img", "h3_10_lop_project_du_an.png", 6.0, "lop_project_du_an", "Biểu đồ lớp thực thể cho Project service – phần dự án và dữ liệu"),
    ("img", "h3_11_lop_project_lam_bai.png", 5.6, "lop_project_lam_bai", "Biểu đồ lớp thực thể cho Project service – phần làm bài và nhãn"),
    ("img", "h3_12_csdl_project.png", 6.0, "csdl_project", "Biểu đồ cơ sở dữ liệu cho Project service"),
    ("p", "Trạng thái của dự án đi theo một máy trạng thái khai báo trong lớp LabelingProject {B:bang_trang_thai}; mọi lần chuyển trạng "
          "thái dùng khoá lạc quan để hai thao tác đồng thời không ghi đè nhau. Bảng samples và annotations được phân vùng HASH theo "
          "mã dự án thành 64 phần vì đây là hai bảng lớn nhất của hệ thống."),
    ("tbl", "bang_trang_thai", "Các trạng thái trong vòng đời dự án", ["Trạng thái", "Ý nghĩa", "Chuyển tiếp"], [
        ["Draft (Nháp)", "Đang cấu hình", "Đăng dự án → PendingEscrow"],
        ["PendingEscrow", "Chờ sổ cái giữ ký quỹ", "Đủ tiền → PendingApproval; thiếu tiền → Draft"],
        ["PendingApproval", "Chờ quản trị viên duyệt", "Duyệt → Running; từ chối hoặc quá 72 giờ → Cancelled"],
        ["Running", "Đang nhận bài", "Tạm dừng → Paused; hết hạn hoặc kết thúc sớm → Grading"],
        ["Paused", "Tạm dừng nhận bài", "Chạy tiếp → Running; huỷ (khi chưa có bài nộp) → Cancelled"],
        ["Grading", "Đã đóng thu bài, đang chấm và trong hạn khiếu nại", "Hết hạn khiếu nại → Completed"],
        ["Completed / Cancelled", "Đã kết thúc", "Sổ cái hoàn phần ký quỹ còn dư"],
    ], [2100, 3300, 4200]),

    ("lbi", "c) Biểu đồ lớp thực thể và cơ sở dữ liệu của Ledger service"),
    ("p", "Ledger service là dịch vụ duy nhất ghi số dư, quản lý tiền theo phương pháp ghi kép. Các đối tượng cần quản lý:"),
    ("b", "Tài khoản ⇒ lớp Account: mã tài khoản (ví dụ business:{id}:available, escrow:project:{id}, labeler:{id}:available, platform:fee) và số dư."),
    ("b", "Lần chuyển tiền ⇒ lớp Transfer: số thứ tự ghi sổ, loại, mã tham chiếu sự việc gốc, tài khoản nguồn, tài khoản đích và số tiền "
          "luôn dương. Các lần chuyển của cùng một sự việc (ví dụ thưởng một bài: ký quỹ sang ví người gán nhãn và ký quỹ sang phí nền "
          "tảng) chung loại và mã tham chiếu, được gói trong lớp Posting để ghi cùng lúc."),
    ("b", "Ký quỹ dự án ⇒ lớp ProjectEscrow: số suất, thưởng mỗi suất, phí, số tiền đã giữ, ngân sách cổng link, trạng thái (đang giữ, "
          "đang đóng, đã đóng); khoản thu đã vào ví (thưởng bài đạt, doanh thu cổng link, hoa hồng) ⇒ lớp Earning; lệnh rút tiền ⇒ lớp Withdrawal; lượt click cổng link ⇒ GateClick; hoá đơn ⇒ Invoice."),
    ("li", "Quan hệ giữa các lớp thực thể:"),
    ("b", "Mỗi lần chuyển đi từ một tài khoản tới một tài khoản ⇒ Account – Transfer 1-n (theo nguồn và theo đích); "
          "một sự việc gồm một hoặc vài lần chuyển ⇒ Posting – Transfer 1-n."),
    ("b", "Một ký quỹ dự án sinh nhiều khoản thu cho người gán nhãn và người chia sẻ link ⇒ ProjectEscrow – Earning 1-n."),
    ("img", "h3_13_lop_ledger.png", 5.0, "lop_ledger", "Biểu đồ lớp thực thể cho Ledger service"),
    ("img", "h3_14_csdl_ledger.png", 6.0, "csdl_ledger", "Biểu đồ cơ sở dữ liệu cho Ledger service"),
    ("p", "Sổ cái gồm hai bảng: transfers là lịch sử, mỗi hàng một lần chuyển tiền; accounts là số dư hiện tại, bằng tổng chuyển vào trừ "
          "tổng chuyển ra và được cập nhật trong cùng giao dịch. Ràng buộc CHECK buộc số tiền dương và tài khoản nguồn khác tài khoản đích, "
          "nên mỗi hàng tự cân bằng; trigger chặn mọi lệnh UPDATE, DELETE trên transfers. Mỗi lần ghi chỉ khoá đúng các dòng tài khoản nó "
          "chạm tới (SELECT … FOR UPDATE, theo thứ tự mã tài khoản để không vòng chờ) và trừ tiền bằng câu lệnh có điều kiện số dư không âm, "
          "nhờ đó không thể chi vượt số dư khi nhiều sự kiện tới đồng thời, còn các giao dịch không chung tài khoản chạy song song."),

    ("lbi", "d) Cơ sở dữ liệu của Payment service và Quality service"),
    ("p", "Payment service lưu lệnh nạp tiền (payment_intents) và lệnh chi tiền ra ngân hàng (payouts); lệnh chi chạy ba pha: ghi ý định, "
          "commit, gọi cổng thanh toán, rồi ghi kết quả trong giao dịch mới để không bao giờ gọi ra ngoài khi đang giữ giao dịch "
          "{H:csdl_payment}."),
    ("img", "h3_15_csdl_payment.png", 4.6, "csdl_payment", "Biểu đồ cơ sở dữ liệu cho Payment service"),
    ("p", "Quality service không giữ bản sao dữ liệu của project-svc; nó chỉ lưu kết quả tự tính và hàng chờ công việc của mình {H:csdl_quality}: "
          "project_gradings theo dõi chuỗi chấm – uy tín của từng dự án; sample_majorities lưu kết quả đa số của từng câu; "
          "reputations lưu điểm uy tín, cập nhật sau mỗi bài theo điểm mới = (1 − α) × điểm cũ + α × điểm bài (cột score giữ số "
          "thực, cột reputation là số làm tròn công bố); fraud_cases lưu hồ sơ nghi gian lận; jobs (loại review) và review_results là việc nền "
          "và kết quả tạm của chức năng xem lại bài theo từng câu: lần đầu có người mở thì tính lại cho cả dự án với tham số lúc chấm "
          "(project_gradings.params), giữ trong vài giờ rồi xoá."),
    ("img", "h3_16_csdl_quality.png", 6.0, "csdl_quality", "Biểu đồ cơ sở dữ liệu cho Quality service"),

    ("lbi", "e) Cơ sở dữ liệu của Link service, Gate service, Notification service và Admin service"),
    ("p", "Link service lưu link rút gọn, chiến dịch, báo cáo vi phạm, tên miền cấm, khoá API và quan hệ giới thiệu trong PostgreSQL; "
          "Gate service lưu lượt click trong ClickHouse; Redis của gate (bật ghi nhật ký AOF mỗi giây) giữ phiên vượt link, token "
          "dùng một lần, chống trùng IP, số nhãn của mỗi mẫu, tổng tiền đã phát của mỗi dự án và stream sự kiện; PostgreSQL của gate "
          "chỉ giữ outbox {H:csdl_link_gate}. Notification "
          "service lưu thông báo (thông báo toàn hệ thống chỉ là một dòng cho cả nhóm người nhận), mốc đã đọc thông báo toàn hệ thống "
          "của từng người, tuỳ chọn email và email giao dịch; Admin service lưu cài đặt và lịch sử thay đổi, việc cần làm "
          "tay và mẫu bài toán trong PostgreSQL, còn lịch sử request và thống kê ngày nằm ở ClickHouse, chỉ được thêm "
          "{H:csdl_notification_admin}."),
    ("img", "h3_17_csdl_link_gate.png", 6.2, "csdl_link_gate", "Biểu đồ cơ sở dữ liệu cho Link service và Gate service"),
    ("img", "h3_18_csdl_notification_admin.png", 6.2, "csdl_notification_admin", "Biểu đồ cơ sở dữ liệu cho Notification service và Admin service"),

    ("h3", "3.3.3. Biểu đồ lớp thiết kế của một số chức năng"),
    ("lbi", "a) Chức năng Đăng nhập"),
    ("d", "Biểu đồ lớp thiết kế của khối client và API Gateway {H:tk_dang_nhap_client}:"),
    ("b", "Giao diện chính có lớp LoginPage; lớp ngữ cảnh AuthProvider giữ trạng thái đăng nhập và cung cấp các hàm login, verifyTwoFactor, logout."),
    ("b", "Lớp ApiClient (lib/api.ts) gửi yêu cầu, tự làm mới token khi gặp lỗi 401; lớp TokenStore (lib/tokens.ts) lưu cặp token trong "
          "localStorage và đồng bộ giữa các tab qua BroadcastChannel."),
    ("b", "Khối API Gateway gồm chuỗi middleware CorrelationIdMiddleware, GioiHanTanSuat, ThuHoiPhienMiddleware (tra ThuHoiPhienStore) và bộ định tuyến Ocelot."),
    ("img", "h3_19_tk_dang_nhap_client.png", 4.4, "tk_dang_nhap_client", "Biểu đồ lớp thiết kế của client và API Gateway chức năng Đăng nhập"),
    ("d", "Biểu đồ lớp thiết kế của khối Identity service {H:tk_dang_nhap_identity}:"),
    ("b", "Tầng controller gồm lớp AuthController; tầng helper gồm AuthRequestValidator kiểm tra hình dạng dữ liệu vào."),
    ("b", "Tầng service gồm AuthService (nghiệp vụ đăng nhập, làm mới, đăng xuất), MatKhauService (băm và so khớp mật khẩu), TokenIssuer "
          "(phát access token, refresh token) dùng SigningKeyProvider giữ khoá RSA, MaTaiKhoanService (phát mã thử thách hai lớp)."),
    ("b", "Tầng persistence gồm IdentityDbContext quản lý các thực thể User, PhienDangNhap, HaiLop; tầng dto gồm LoginRequest, TokenResponse."),
    ("img", "h3_20_tk_dang_nhap_identity.png", 6.5, "tk_dang_nhap_identity", "Biểu đồ lớp thiết kế Identity service chức năng Đăng nhập"),

    ("lbi", "b) Chức năng Tạo và đăng dự án"),
    ("d", "Biểu đồ lớp thiết kế của khối client {H:tk_du_an_client}:"),
    ("b", "Giao diện chính có các lớp NewProjectPage (tạo dự án) và ProjectDetailPage (chi tiết dự án gồm nhiều tab)."),
    ("b", "Các lớp là component của trang chi tiết: ConfigTab (cấu hình thưởng, điều kiện, kênh), SchemaEditor (soạn tập nhãn), DataTab "
          "(nạp dữ liệu), GoldTab (câu vàng), PublishChecklist (kiểm tra sẵn sàng và đăng dự án)."),
    ("b", "Hook useProject đọc và cập nhật dự án theo từng nhóm cấu hình; lớp ApiClient gửi yêu cầu tới gateway."),
    ("img", "h3_22_tk_du_an_client.png", 3.6, "tk_du_an_client", "Biểu đồ lớp thiết kế của client chức năng Tạo và đăng dự án"),
    ("d", "Biểu đồ lớp thiết kế của khối Project service và Ledger service {H:tk_du_an_server}:"),
    ("b", "Tầng controller gồm ProjectsController (tạo, cập nhật, kiểm tra sẵn sàng, đăng), MauController (xin link tải lên, thêm mẫu, nạp ZIP), "
          "AdminProjectsController (duyệt, từ chối)."),
    ("b", "Tầng service gồm ProjectService, ProjectAccessService (kiểm quyền chủ dự án), SampleIngestor (đọc file đã tải lên thành mẫu); tầng "
          "domain gồm aggregate LabelingProject giữ toàn bộ luật nghiệp vụ và máy trạng thái."),
    ("b", "ProjectEventPublisher ghi sự kiện vào outbox; EscrowReservedProcessor nhận kết quả ký quỹ từ sổ cái."),
    ("b", "Ở ledger-svc: ProjectPublishRequestedProcessor nhận yêu cầu ký quỹ, MoneyFlowService thực hiện nghiệp vụ tiền qua LedgerWriter "
          "(khoá tài khoản, đọc số dư, ghi các lần chuyển) với các lần chuyển dựng sẵn trong Postings, tạo aggregate ProjectEscrow."),
    ("img", "h3_23_tk_du_an_server.png", 6.2, "tk_du_an_server", "Biểu đồ lớp thiết kế Project service và Ledger service chức năng Tạo và đăng dự án"),

    ("lbi", "c) Chức năng Làm bài gán nhãn"),
    ("d", "Biểu đồ lớp thiết kế của khối client {H:tk_lam_bai_client}:"),
    ("b", "Giao diện chính có các lớp MarketplacePage (chợ dự án), LabelerProjectPage (chi tiết dự án phía người gán nhãn), ExamPage (trang làm bài)."),
    ("b", "Lớp Workspace là khung làm việc dựng theo tập nhãn, ghép các component công cụ: ImageCanvas (vẽ khung, đa giác, điểm mốc), "
          "ClassificationPanel, TextSpanView (bôi đen thực thể), MediaView (phát âm thanh, video), PairwisePanel (so sánh cặp)."),
    ("b", "Lớp AttemptDraft (lib/attempt-draft.ts) lưu nháp từng câu trong localStorage; ApiClient gửi yêu cầu bắt đầu và nộp bài."),
    ("img", "h3_25_tk_lam_bai_client.png", 4.4, "tk_lam_bai_client", "Biểu đồ lớp thiết kế của client chức năng Làm bài gán nhãn"),
    ("d", "Biểu đồ lớp thiết kế của khối Project service {H:tk_lam_bai_server}:"),
    ("b", "Tầng controller gồm TasksController; tầng service gồm LamBaiService (bắt đầu, lấy, nộp, bỏ bài) và LamBaiQueries (các câu khoá "
          "dòng FOR UPDATE theo thứ tự cố định đợt thu bài → bài làm)."),
    ("b", "IdentityDataClient gọi gRPC tới identity-svc để kiểm tra người làm có bị khoá, đủ cấp độ và uy tín."),
    ("b", "Tầng domain gồm Attempt, CollectionRound, LabelAnnotation; thư viện dùng chung Crowd.Labeling cung cấp LabelSchema và "
          "LabelPayload để kiểm tra từng câu trả lời theo tập nhãn và chấm câu vàng."),
    ("img", "h3_26_tk_lam_bai_server.png", 6.3, "tk_lam_bai_server", "Biểu đồ lớp thiết kế Project service chức năng Làm bài gán nhãn"),

    ("lbi", "d) Chức năng Chấm điểm và trả thưởng"),
    ("p", "Chức năng này chạy hoàn toàn bằng sự kiện giữa ba dịch vụ {H:tk_cham_diem}. Ở project-svc, ProjectService (người thuê kết "
          "thúc sớm) hoặc BaiLamWorker (dự án hết hạn chót) gọi ThuBaiService để đóng thu bài; QualityDataService cung cấp dữ liệu chấm qua "
          "gRPC. Ở quality-svc, mô-đun processors nhận sự kiện, project_client đọc dữ liệu, cham và consensus thực hiện thuật toán chấm. "
          "Ở ledger-svc, ProjectGradedProcessor và MoneyFlowService trả thưởng thẳng vào ví khả dụng và ghi khoản thu Earning; ProjectGradedProcessor của "
          "project-svc ghi kết quả vào từng bài."),
    ("img", "h3_28_tk_cham_diem.png", 6.3, "tk_cham_diem", "Biểu đồ lớp thiết kế chức năng Chấm điểm và trả thưởng"),

    ("h3", "3.3.4. Biểu đồ tuần tự một số chức năng"),
    ("lbi", "a) Chức năng Đăng nhập"),
    ("li", "Kịch bản:"),
    ("n", [
        "Người dùng nhập email (hoặc username) và mật khẩu tại trang đăng nhập rồi bấm Đăng nhập.",
        "Client gửi yêu cầu POST /auth/login tới API Gateway.",
        "Gateway gắn correlation ID và kiểm tra hạn mức yêu cầu xác thực theo địa chỉ IP.",
        "Gateway chuyển tiếp yêu cầu tới identity-svc (đường dẫn /auth/* không yêu cầu token).",
        "AuthController gọi AuthRequestValidator kiểm tra hình dạng dữ liệu vào.",
        "AuthController gọi AuthService.DangNhapAsync.",
        "AuthService tìm người dùng theo email hoặc username trong IdentityDbContext.",
        "IdentityDbContext trả về người dùng.",
        "AuthService gọi MatKhauService so khớp mật khẩu (nếu không tìm thấy người dùng vẫn chạy một lần băm giả để thời gian phản hồi như nhau).",
        "MatKhauService trả kết quả so khớp.",
        "Nếu sai thông tin, AuthService trả kết quả SaiThongTin.",
        "AuthController trả 401 với một thông báo chung cho mọi trường hợp sai, tránh lộ email nào đã đăng ký.",
        "Nếu tài khoản bật xác thực hai lớp, AuthService trả kết quả cần mã hai lớp kèm mã thử thách.",
        "AuthController trả 200 kèm challengeToken; client hiển thị ô nhập mã TOTP và gọi tiếp POST /auth/2fa/verify.",
        "Nếu hợp lệ, AuthService gọi TokenIssuer tạo refresh token mới gắn mã phiên.",
        "AuthService thêm bản ghi PhienDangNhap chỉ lưu băm SHA-256 của refresh token.",
        "AuthService gọi TokenIssuer tạo access token chứa các claim (mã người dùng, vai trò, đã xác thực email, đã xác minh danh tính, cấp độ).",
        "TokenIssuer trả access token ký RS256 bằng khoá riêng.",
        "AuthService lưu thay đổi xuống cơ sở dữ liệu.",
        "AuthService trả TokenResponse cho AuthController.",
        "AuthController trả 200 kèm access token, refresh token và thời hạn.",
        "Client lưu cặp token vào localStorage và báo cho các tab khác.",
        "Client gọi GET /me kèm Bearer token để lấy hồ sơ.",
        "Gateway kiểm tra token rồi trả về hồ sơ người dùng.",
        "Client chuyển người dùng tới trang tổng quan theo vai trò.",
    ]),
    ("img", "h3_21_tt_dang_nhap.png", 6.5, "tt_dang_nhap", "Biểu đồ tuần tự chức năng Đăng nhập"),

    ("lbi", "b) Chức năng Tạo và đăng dự án"),
    ("li", "Kịch bản (sau khi người thuê đã tạo dự án, cấu hình tập nhãn, nạp dữ liệu mẫu và cấu hình thưởng):"),
    ("n", [
        "Người thuê bấm \"Đăng dự án\" trên bảng kiểm tra sẵn sàng.",
        "Client gửi GET /projects/{id}/readiness tới gateway.",
        "Gateway (đã kiểm tra JWT) chuyển tiếp tới ProjectsController.SanSang.",
        "ProjectsController gọi ProjectService.KiemTraSanSangAsync.",
        "ProjectService trả về ready = true cùng danh sách điều kiện đã đạt (có mẫu sẵn sàng, mọi công cụ có câu hỏi, cấu hình giá hợp lệ...).",
        "Client gửi POST /projects/{id}/publish.",
        "Gateway chuyển tiếp tới ProjectsController.Publish.",
        "ProjectsController gọi ProjectService.YeuCauPublishAsync.",
        "ProjectService kiểm tra người gọi là chủ dự án, đã được xác minh danh tính và đã xác thực email (đọc từ claim của token).",
        "ProjectService gọi LabelingProject.YeuCauPublish với số câu, phần trăm phí hiện hành.",
        "LabelingProject kiểm tra luật nghiệp vụ và chuyển trạng thái Nháp → Chờ ký quỹ.",
        "ProjectService ghi sự kiện project.publish_requested (kèm số tiền ký quỹ = số suất × (thưởng + phí)) vào outbox.",
        "ProjectService lưu dự án và dòng outbox trong cùng một giao dịch.",
        "Cơ sở dữ liệu xác nhận đã lưu.",
        "ProjectService trả thông tin dự án cho controller.",
        "Controller trả 200 với trạng thái \"Chờ ký quỹ\".",
        "Client hiển thị trạng thái mới cho người thuê.",
    ]),
    ("img", "h3_24_tt_du_an.png", 6.5, "tt_du_an", "Biểu đồ tuần tự chức năng Đăng dự án"),
    ("li", "Kịch bản saga ký quỹ và duyệt dự án:"),
    ("n", [
        "OutboxPublisher của project-svc gửi sự kiện project.publish_requested lên RabbitMQ.",
        "ledger-svc nhận sự kiện, MoneyFlowService.DatKyQuyAsync được gọi.",
        "MoneyFlowService khoá dòng tài khoản ví của người thuê (SELECT … FOR UPDATE) để không giao dịch nào chen giữa đọc và ghi số dư.",
        "MoneyFlowService đọc số dư khả dụng của người thuê.",
        "Nếu đủ tiền: ghi một lần chuyển số tiền ký quỹ từ business:{id}:available sang escrow:project:{id}.",
        "Tạo bản ghi ProjectEscrow và ghi sự kiện escrow.reserved vào outbox trong cùng giao dịch.",
        "Sự kiện escrow.reserved được gửi lên RabbitMQ.",
        "EscrowReservedProcessor của project-svc nhận sự kiện.",
        "Processor gọi LabelingProject.XacNhanDaKyQuy.",
        "Dự án chuyển sang Chờ duyệt.",
        "Quản trị viên xem dự án và gửi POST /projects/{id}/approve; ProjectService.DuyetAsync gọi LabelingProject.Duyet.",
        "Dự án chuyển sang Đang chạy và mở đợt thu bài trong cùng giao dịch.",
        "project-svc phát project.published để ledger chốt điều khoản thưởng và notification báo cho người thuê.",
        "Nếu thiếu tiền: MoneyFlowService ghi sự kiện escrow.rejected kèm lý do vào outbox.",
        "Sự kiện escrow.rejected được gửi lên RabbitMQ.",
        "project-svc nhận sự kiện và đưa dự án về Nháp kèm lý do (bước bù trừ của saga); người thuê được thông báo nạp thêm tiền.",
    ]),
    ("img", "h3_24b_tt_ky_quy.png", 6.5, "tt_ky_quy", "Biểu đồ tuần tự saga ký quỹ và duyệt dự án"),

    ("lbi", "c) Chức năng Làm bài gán nhãn"),
    ("li", "Kịch bản:"),
    ("n", [
        "Người gán nhãn bấm \"Bắt đầu làm bài\" trên trang dự án đã tham gia.",
        "Client gửi POST /tasks/projects/{p}/attempt.",
        "TasksController gọi LamBaiService.BatDauAsync.",
        "LamBaiService hỏi identity-svc qua gRPC để kiểm tra người làm không bị khoá, đủ cấp độ, uy tín, xác minh theo điều kiện dự án.",
        "LamBaiService khoá đợt thu bài, kiểm tra dự án còn nhận bài rồi gọi Attempt.BatDau với danh sách câu thật trộn lẫn câu vàng, hạn làm bài 48 giờ.",
        "LamBaiService lưu bài làm.",
        "Client nhận danh sách câu hỏi, tập nhãn và đường dẫn xem file có watermark.",
        "Người gán nhãn gán nhãn từng câu bằng công cụ tương ứng.",
        "Client lưu nháp câu vừa sửa vào localStorage (không gọi API).",
        "Người gán nhãn bấm \"Nộp bài\".",
        "Client đọc toàn bộ nháp của bài.",
        "Client gửi POST /tasks/attempts/{a}/submit với mọi câu trả lời.",
        "TasksController gọi LamBaiService.NopAsync.",
        "LamBaiService mở giao dịch, khoá đợt thu bài rồi khoá bài làm theo thứ tự cố định để tránh deadlock.",
        "Mỗi câu trả lời được kiểm tra bằng LabelPayload.Tao theo tập nhãn và metadata của mẫu (lớp hợp lệ, toạ độ trong ảnh, đoạn văn bản trong độ dài...).",
        "Câu vàng được chấm ngay bằng KhopDapAn; chỉ số câu đúng / tổng được lưu, không lộ câu nào là câu vàng.",
        "Câu thật được ghi thành các bản ghi LabelAnnotation.",
        "Attempt.Nop chuyển bài sang Đã nộp (khoá lạc quan chống nộp hai lần).",
        "Sự kiện attempt.submitted được ghi vào outbox, giao dịch được commit.",
        "Client nhận phản hồi 200.",
        "Client xoá nháp của bài.",
        "Client thông báo đã nộp bài; quality-svc sẽ nhận attempt.submitted để xét gian lận.",
    ]),
    ("img", "h3_27_tt_lam_bai.png", 6.0, "tt_lam_bai", "Biểu đồ tuần tự chức năng Làm bài gán nhãn"),

    ("lbi", "d) Chức năng Chấm điểm và trả thưởng"),
    ("li", "Kịch bản:"),
    ("n", [
        "Người thuê bấm \"Kết thúc sớm\" (POST /projects/{id}/finish) hoặc BaiLamWorker phát hiện dự án đã quá hạn chót.",
        "ThuBaiService khoá đợt thu bài và đóng thu bài; dự án chuyển sang Đang chấm.",
        "Các bài đang làm dở chuyển sang Hết hạn.",
        "Sự kiện project.collection_finished (danh sách bài cần chấm, câu bị loại) được ghi outbox và gửi lên RabbitMQ.",
        "quality-svc nhận sự kiện, ghi yêu cầu chấm vào project_gradings.",
        "quality-svc giữ khoá tư vấn theo dự án và gọi gRPC tới project-svc để đọc đề bài, bài nộp và nhãn.",
        "project-svc trả dữ liệu chấm (nhãn được trả theo luồng).",
        "processors gọi hàm cham_du_an.",
        "Với từng câu thật, nhãn của mọi bài được gộp theo đa số cho từng công cụ.",
        "Mỗi bài được tính tỉ lệ giống đa số; bài đạt khi tỉ lệ không nhỏ hơn ngưỡng và đúng hết câu vàng.",
        "Trong các bài đạt, các bài nộp sớm nhất được chọn nhận thưởng cho tới khi hết số suất.",
        "Kết quả từng bài được trả về processors.",
        "quality-svc phát project.graded.",
        "ledger-svc nhận sự kiện, MoneyFlowService.ChiThuongDuAnAsync được gọi.",
        "Với mỗi bài được thưởng: ghi lần chuyển từ ký quỹ sang ví người gán nhãn và từ ký quỹ sang phí nền tảng; chặn chi vượt số suất.",
        "project-svc nhận project.graded, ThuBaiService.GhiKetQuaChamAsync ghi kết quả vào từng bài.",
        "Nhãn của bài đạt được đưa vào kết quả gộp, bài trượt bị loại; hạn khiếu nại 3 ngày được mở.",
        "notification-svc gửi thông báo kết quả và tiền thưởng cho người thuê và người gán nhãn.",
    ]),
    ("img", "h3_29_tt_cham_diem.png", 6.4, "tt_cham_diem", "Biểu đồ tuần tự chức năng Chấm điểm và trả thưởng"),
    ("p", "Khi hết hạn khiếu nại và không còn khiếu nại đang mở, project-svc phát project.completed kèm số bài được thưởng cuối cùng; "
          "ledger-svc đối chiếu số bài đã trả với số này rồi hoàn phần ký quỹ còn dư cho người thuê. Nếu sự kiện trả thưởng tới sau sự "
          "kiện kết thúc (do đi qua hai hàng đợi khác nhau), ký quỹ ở trạng thái \"đang đóng\" và chỉ hoàn tiền khi đã trả đủ – kịch bản "
          "này được phát hiện nhờ đặc tả TLA+ của đồ án."),
]
