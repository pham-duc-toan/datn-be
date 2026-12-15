# Chuong 3, muc 3.3.7: the thiet ke cua 14 thanh phan (G6; assistant-svc them 15/12/2026). Moi dich vu mot bang hai cot.
# So tai lay tu nen-1-ban (muc 3.5.2); so du lieu phinh lay tu mo hinh tang truong (muc 3.5.4, UOC TINH) qua nd_so_lieu.
import nd_so_lieu as S

RONG = [1900, 7700]
TIEU_DE = ["Mục", "Nội dung"]


def _the(khoa, ten, hang):
    return ("tbl", "the_" + khoa, "Thẻ thiết kế của " + ten, TIEU_DE, hang, RONG)


def _o(mot, hai, ba, bon, nam, sau, bay):
    return [
        ["Trách nhiệm", mot],
        ["Lưu gì, ở đâu, vì sao", hai],
        ["Giao tiếp", ba],
        ["Đường nóng", bon],
        ["Tải đo được", nam],
        ["Dữ liệu phình (ước tính)", sau],
        ["Giới hạn và phương án", bay],
    ]


def _tran_nong():
    return "bậc 1 (30 lượt/s)"


KHOI = [
    ("h3", "3.3.7. Thẻ thiết kế của từng dịch vụ"),
    ("p", "Mục này gom thiết kế của mười bốn thành phần (API Gateway và mười ba dịch vụ) vào mỗi thành phần một thẻ: nhiệm vụ, "
          "dữ liệu lưu ở đâu và vì sao, giao tiếp với ai bằng kênh nào, đường nóng, tải đã đo, mức phình dữ liệu và giới hạn kèm "
          "phương án mở rộng. Thẻ đặt ở cuối phần thiết kế vì tổng hợp lại các mục 3.3.1 – 3.3.6 theo chiều từng dịch vụ, để người "
          "đọc tra một dịch vụ không phải ghép từ nhiều chỗ. Cột *Tải đo được* lấy từ các kịch bản đo ở mục 3.5.2 (một bản mỗi dịch "
          "vụ, một máy duy nhất nên số tuyệt đối thấp hơn máy chủ thật); dịch vụ không nằm trong sáu kịch bản đo được ghi rõ là "
          "chưa đo. Cột *Dữ liệu phình* là con số ước tính ở mục 3.5.4 cho 1 triệu người dùng đăng ký sau 1 năm, theo bảng giả định "
          "nêu ở đó – không phải số đo."),

    _the("gateway", "API Gateway", _o(
        "Cửa vào duy nhất của client: định tuyến, xác thực JWT, giới hạn tần suất ba tầng (chung 600 yêu cầu mỗi phút, xác thực 20 "
        "yêu cầu mỗi phút theo IP), chặn phiên đã thu hồi, gắn mã truy vết, ghi lịch sử request.",
        "Không có cơ sở dữ liệu nghiệp vụ. Redis giữ bộ đếm giới hạn tần suất dùng chung giữa các bản gateway (ngắn hạn, mất thì "
        "đếm lại từ đầu); mốc thu hồi phiên giữ trong bộ nhớ và nạp lại từ identity-svc khi khởi động.",
        "REST với client và mọi dịch vụ phía sau; lấy khoá công khai JWKS từ identity; nghe user.sessions_revoked (RabbitMQ); ghi mỗi "
        "request một bản ghi vào Kafka (topic request-log) mà không chờ.",
        "Mọi request đi qua gateway; phần việc mỗi request là kiểm chữ ký, đếm, chuyển tiếp.",
        "Trong kịch bản mở feed gateway dùng tới 195% CPU (khoảng 2 nhân), tìm kiếm 162%, thông báo 128%; RAM tới 2,2 GB khi tải "
        "cao. Gateway luôn đứng sau dịch vụ đích trong danh sách nóng nhất nên không phải điểm nghẽn đầu tiên.",
        "Không có CSDL. Lịch sử request vào Kafka: " + (
            "%s tin mỗi ngày, giữ 7 ngày khoảng %s." % (S.so(S.kafka("request-log")[0]), S.byte(S.kafka("request-log")[1]))
            if S.CO else S.CHUA),
        "Không giữ trạng thái nên thêm bản chạy sau bộ cân bằng tải là tăng được năng lực; việc ghi lịch sử không chặn request nên "
        "Kafka chậm hay sập không làm gateway chậm theo.")),

    _the("identity", "identity-svc", _o(
        "Tài khoản, đăng nhập, xác thực hai lớp, phát và thu hồi token, xác minh CCCD, hồ sơ, cấp độ, huy hiệu, bảng xếp hạng.",
        "PostgreSQL: người dùng, phiên đăng nhập (một dòng mỗi phiên, xoay tại chỗ), mã xác thực, hồ sơ xác minh – dữ liệu quan hệ cần "
        "ràng buộc duy nhất (email) và giao dịch. Ảnh giấy tờ ở MinIO (bucket identity-docs), không vào CSDL.",
        "REST qua gateway; gRPC IdentityData cho project-svc tra hồ sơ người gán nhãn, gRPC thống kê cho admin-svc; phát sự kiện người "
        "dùng qua RabbitMQ (outbox).",
        "Đăng nhập và làm mới token; băm mật khẩu PBKDF2 tốn CPU có chủ đích.",
        "Đăng nhập: bậc 30 lượt/s chạy được không lỗi nhưng độ trễ p95 5,4 giây, identity dùng 983% CPU (gần 10 nhân); từ 60 lượt/s "
        "chỉ xử lý được 17 – 33 lượt/s và quá hạn 30 giây ở các bậc cao. Cơ sở dữ liệu của identity chỉ 22% CPU.",
        "PostgreSQL identity: " + S.pg("identity") + ". Tăng theo số người đăng ký, không theo mức hoạt động; ảnh CCCD ở MinIO: " +
        S.minio("identity-docs") + ".",
        "Giới hạn là CPU băm mật khẩu, không phải dữ liệu. Phương án: thêm bản identity (không trạng thái, tăng gần tuyến tính); "
        "giữ nguyên độ khó băm; giới hạn 20 lần xác thực mỗi phút theo IP của gateway đã chặn dò mật khẩu.")),

    _the("project", "project-svc", _o(
        "Vòng đời dự án, tập nhãn, dữ liệu mẫu, câu vàng, thành viên; làm bài (bắt đầu, nộp), nhãn, kết quả gộp, xuất dữ liệu chạy nền.",
        "PostgreSQL: dự án, bài làm, mẫu và nhãn; mẫu và nhãn chia phân vùng băm theo mã dự án (64 phần) vì mọi truy vấn đều theo dự "
        "án nên chỉ chạm một phân vùng. MinIO (bucket datasets) giữ file mẫu: dữ liệu lớn, không để trong CSDL.",
        "REST qua gateway; gRPC cho quality-svc đọc nhãn, ledger-svc đọc điều khoản tiền và identity-svc đọc hồ sơ; RabbitMQ cho "
        "sự kiện dự án và bài nộp; đọc Kafka topic gate.solved (nhãn từ cổng link); mở view cho reco-svc và gate-svc đọc.",
        "Bắt đầu bài và nộp bài: mỗi lượt ghi bài làm, nhãn và sự kiện outbox trong một giao dịch.",
        "Nộp bài (mỗi lượt gồm tham gia, bắt đầu, nộp – 3 request): 8 bài/s chạy sạch, p95 143 ms; 16 bài/s p95 2,2 giây và 7 trong 9 "
        "phiên PostgreSQL đang chờ khoá; từ 24 bài/s p95 5,7 giây và k6 bỏ lượt. project dùng 127% CPU, cơ sở dữ liệu 85%. Kịch bản "
        "chỉ có 4 dự án nhận bài nên lượt nộp dồn vào cùng vài dòng dự án (trường hợp xấu).",
        "PostgreSQL project: " + S.pg("project") + " – lớn nhất hệ thống; riêng nhãn " + S.pg_bang_chuoi("project", "annotations") +
        ", mẫu " + S.pg_bang_chuoi("project", "samples") + ". File mẫu ở MinIO: " + S.minio("datasets") + " (ảnh) và " +
        S.minio("media") + " (video).",
        "Kho nặng nhất và khó chia nhất. Phương án theo chi phí: thêm bản project (nộp bài tăng tuyến tính tới khi cơ sở dữ liệu nghẽn); "
        "chuyển nhãn của dự án đã đóng sang kho lạnh (ClickHouse / Parquet); bản đọc cho báo cáo và xuất kết quả; cuối cùng chia cụm "
        "theo mã dự án.")),

    _the("ledger", "ledger-svc", _o(
        "Chủ duy nhất của số dư: sổ cái ghi kép, ký quỹ, thưởng, chi trả cổng link, hoàn tiền, rút tiền, thống kê chi tiêu, đối soát.",
        "PostgreSQL: bút toán chỉ thêm, tài khoản, lệnh rút – cần giao dịch ACID và ràng buộc duy nhất chống ghi trùng tiền. "
        "ClickHouse: bản sao lịch sử chuyển tiền và số dư cuối ngày để đối soát và thống kê đọc nhanh mà không quét bảng chính.",
        "RabbitMQ: nghe project, quality, payment, phát escrow.reserved, payout.requested; Kafka: đọc click.validated của cổng link "
        "(khoá người tạo link, nên ví một người được cộng đúng thứ tự); gRPC LedgerData cho project-svc và thống kê cho admin-svc.",
        "Chi trả mỗi lượt cổng link và trả thưởng bài đạt: cộng ví dưới khoá một dòng.",
        "Trong kịch bản cổng link (đo trước khi chuyển sang Kafka): ledger dùng 55% CPU, cơ sở dữ liệu 29%, không lỗi, hàng đợi "
        "RabbitMQ chờ tối đa 11 tin, chỉ bậc cao nhất xuất hiện 1 trong 2 phiên chờ khoá.",
        "PostgreSQL ledger: " + S.pg("ledger") + "; bút toán " + S.pg_bang_chuoi("ledger", "transfers") +
        ". ClickHouse (bản sao bút toán): " + S.ch_bang_chuoi("ledger.transfers") + ".",
        "Bảng bút toán không chia phân vùng theo thời gian được vì ràng buộc duy nhất chống ghi trùng phải chứa khoá phân vùng. "
        "Phương án: giữ cửa sổ nóng ở PostgreSQL, bản sao đầy đủ ở ClickHouse; bản đọc cho thống kê; chia cụm theo người dùng là "
        "bước cuối.")),

    _the("payment", "payment-svc", _o(
        "Tích hợp cổng thanh toán VNPay, MoMo, ZaloPay và chuyển khoản; nhận webhook có chữ ký; chi tiền ra ngân hàng theo ba pha; "
        "đối soát với file quyết toán của cổng.",
        "PostgreSQL: lệnh nạp, lệnh chi, bản đối soát – ít dòng nhưng phải bền và truy vết được từng lệnh.",
        "HTTP ra cổng thanh toán (ghi vào lịch sử request chiều ra) và webhook vào; RabbitMQ phát deposit.confirmed, "
        "payout.completed, payout.failed.",
        "Không nằm trên đường nóng: nạp và rút là thao tác thưa.",
        "Chưa có kịch bản đo; trong sáu kịch bản dịch vụ chỉ dùng 2 – 3% CPU.",
        "PostgreSQL payment: " + S.pg("payment") + " – rất nhỏ.",
        "Giới hạn nằm ở bên ngoài (hạn mức, thời gian phản hồi của cổng), không ở tài nguyên nội bộ. Phương án: khoá chống lặp "
        "(Idempotency-Key), thử lại có giãn cách, đối soát theo mã lệnh.")),

    _the("link", "link-svc", _o(
        "Link rút gọn, chiến dịch, khoá API, tên miền cấm, giới thiệu; kiểm link đích bằng Google Safe Browsing.",
        "PostgreSQL: link và quan hệ giới thiệu – quan hệ, ít, đọc theo mã.",
        "REST qua gateway; mở view cho gate-svc đọc (gate nạp vào RAM, không gọi lúc khách vào); HTTP ra Safe Browsing; RabbitMQ.",
        "Không: trang vượt link do gate-svc phục vụ, link-svc chỉ quản lý.",
        "Chưa có kịch bản riêng; CPU 2 – 3% ở mọi kịch bản.",
        "PostgreSQL link: " + S.pg("link") + ".",
        "Không phải điểm nghẽn. Nếu cần, thêm bản chạy; gate đã tách đường đọc nên tải khách không dồn về đây.")),

    _the("gate", "gate-svc", _o(
        "Phục vụ trang vượt link với lưu lượng lớn: mở phiên, chấm câu vàng, đếm nhãn, trừ ngân sách, ghi lượt click, đẩy sự kiện.",
        "Redis (trạng thái chung mọi bản chạy, ghi AOF): phiên, bộ đếm, ngân sách, stream gate:events – để đường nóng không chờ CSDL. "
        "ClickHouse: bảng lượt click (hạn giữ 13 tháng) cho thống kê. PostgreSQL chỉ giữ outbox cảnh báo kỹ thuật và dấu chống trùng.",
        "Đọc view của project, ledger, link vào RAM mỗi 5 giây; Kafka: producer idempotent đẩy click.validated (khoá người tạo link) và "
        "gate.solved (khoá dự án) rồi mới xác nhận mục stream; HTTP ra Turnstile; RabbitMQ chỉ cho cảnh báo kỹ thuật.",
        "Toàn bộ vòng đời một lượt: mở phiên, nộp câu trả lời trong một script Redis nguyên tử.",
        "150 lượt/s (khoảng 290 request/s, mỗi lượt hai request) 0% lỗi, p95 105 ms; gate dùng 186% CPU, cơ sở dữ liệu 24%; chưa thấy "
        "điểm bão hoà trong dải đo. Số đo này trước khi chuyển hai sự kiện sang Kafka (khi đó qua outbox PostgreSQL và RabbitMQ).",
        "Click ở ClickHouse: " + S.ch_bang_chuoi("gate_db.click_events") + "; Redis gate " + S.redis("gate") +
        " (phần lớn là trần của stream); PostgreSQL gate: " + S.pg("gate") + ".",
        "Một Redis là điểm tập trung trạng thái. Phương án: thêm bản gate (trạng thái đã ở Redis chung); chia Redis theo mã dự án "
        "(cụm Redis); nhân bản Redis kèm Sentinel; thêm phân vùng Kafka để thêm bản ledger / project đọc song song.")),

    _the("notification", "notification-svc", _o(
        "Thông báo trong ứng dụng (kể cả WebSocket), thông báo toàn hệ thống lưu một dòng, email giao dịch và email hàng loạt.",
        "PostgreSQL: thông báo cá nhân, con trỏ đã đọc của thông báo chung, hàng email – truy vấn theo người nhận và thời gian. Vé "
        "WebSocket ký HMAC nên không lưu gì.",
        "Nghe hầu hết sự kiện nghiệp vụ qua RabbitMQ; WebSocket qua gateway; SMTP ra ngoài.",
        "Mở danh sách thông báo và đếm chưa đọc: ghép thông báo của riêng người dùng với thông báo chung theo vai trò.",
        "160 lượt/s p95 0,6 giây; từ 320 lượt/s chỉ đạt khoảng 120 – 200 lượt/s, p95 12 – 16 giây. Nóng nhất: notification 234% CPU và "
        "cơ sở dữ liệu 182% – cả hai nghẽn; RabbitMQ cũng 255% CPU khi tải cao.",
        "PostgreSQL notification: " + S.pg("notification") + "; thông báo " + S.pg_bang_chuoi("notification", "notifications") +
        " (giữ 180 ngày).",
        "Điểm nghẽn thấp nhất trong các đường đọc. Phương án: giữ số chưa đọc trong Redis, đọc từ bản đọc của PostgreSQL, chia "
        "phân vùng thông báo theo thời gian để xoá bằng DROP PARTITION, rút hạn giữ.")),

    _the("admin", "admin-svc", _o(
        "Cài đặt hệ thống (các dịch vụ khác đọc qua view), mẫu bài toán, thẻ, thông báo toàn hệ thống, lịch sử request, thống kê "
        "tổng quan, hàng việc cần quản trị viên xử lý.",
        "PostgreSQL: cài đặt và lịch sử cài đặt (ít, cần giao dịch). ClickHouse: lịch sử request (hạn giữ 30 ngày) và thống kê ngày "
        "chốt sẵn – dữ liệu chỉ thêm, khối lượng lớn, truy vấn theo thời gian.",
        "Đọc Kafka topic request-log theo lô (1000 tin hoặc 1 giây), ghi một lần vào ClickHouse rồi mới commit offset; gRPC lấy số "
        "liệu ngày từ identity, project, ledger, quality; RabbitMQ.",
        "Không: ghi lịch sử là việc nền theo lô, không nằm trong request của người dùng.",
        "Chưa có kịch bản riêng; CPU tối đa 27% (khi mở feed, do phải ghi lịch sử mọi request).",
        "ClickHouse lịch sử request: " + S.ch_bang_chuoi("admin.request_log") + " (hạn giữ 30 ngày nên không tăng thêm sau tháng "
        "đầu); PostgreSQL admin: " + S.pg("admin") + ".",
        "Lịch sử request là bảng lớn nhất của ClickHouse; kích thước thật phụ thuộc thân request. Phương án: nén cột chữ, rút hạn "
        "giữ, thêm shard ClickHouse, tăng phân vùng Kafka và số bản admin đọc.")),

    _the("reco", "reco-svc", _o(
        "Feed chợ dự án cá nhân hoá, tìm kiếm dự án, hồ sơ sở thích của mỗi người làm, thu hành vi (xem, mở, thích, lướt qua).",
        "PostgreSQL: hồ sơ sở thích một dòng mỗi labeler (nhị phân gọn thay cho nhiều dòng). Redis: bộ đệm hồ sơ, ảnh feed, tập dự án "
        "đã xem. ClickHouse: sự kiện hành vi và lượt phục vụ feed (hạn giữ 90 ngày). Elasticsearch riêng cho tìm kiếm văn bản "
        "tiếng Việt kể cả không dấu.",
        "Đọc view dự án của project-svc vào RAM (làm mới 30 giây hoặc ngay khi có sự kiện mở / đóng dự án); RabbitMQ nghe sự kiện bài "
        "làm; mô hình xếp hạng do ml-svc huấn luyện.",
        "Mở feed và tìm kiếm.",
        "Feed: 120 lượt/s p95 1,3 giây; 330 lượt/s vẫn 0% lỗi nhưng p95 2,4 giây; từ 480 lượt/s bão hoà (đạt khoảng 230, bỏ 6830 "
        "lượt). reco 207 – 338% CPU. Tìm kiếm: 300 lượt/s p95 0,88 giây; 400 lượt/s p95 3,6 giây; es-search 246 – 383% CPU (một nút, "
        "heap 512 MB).",
        "PostgreSQL reco: " + S.pg("reco") + "; Redis reco " + S.redis("reco") + " (phần lớn là tập đã xem không hạn); ClickHouse "
        "hành vi: " + S.ch_bang_chuoi("reco.reco_events") + ".",
        "Phương án: thêm bản reco (mỗi bản giữ ảnh dự án trong RAM, không trạng thái); thêm nút và bản sao phân mảnh cho "
        "Elasticsearch; bộ đệm kết quả truy vấn tìm kiếm phổ biến; đặt hạn cho tập đã xem.")),

    _the("quality", "quality-svc (Python)", _o(
        "Chấm bài theo đa số và câu vàng, uy tín labeler, phát hiện gian lận, gộp nhãn cho kết quả và file xuất, chấm câu trả lời mở.",
        "PostgreSQL: kết quả chấm theo dự án, ca gian lận, vector câu trả lời mở (pgvector). Không giữ bản sao nhãn: đọc nhãn từ "
        "project-svc qua gRPC khi cần chấm.",
        "RabbitMQ: nghe attempt.submitted, project.collection_finished; phát project.graded, reputation.changed, fraud.case_confirmed; "
        "gRPC đọc nhãn từ project; gọi ml-svc lấy vector nhúng câu.",
        "Không: chấm là việc nền sau khi đợt thu bài đóng.",
        "Chưa có kịch bản riêng; tối đa 21% CPU trong kịch bản nộp bài (xét gian lận từng bài nộp).",
        "PostgreSQL quality: " + S.pg("quality") + "; vector câu mở " + S.pg_bang_chuoi("quality", "freetext_vectors") +
        " (chưa có việc dọn).",
        "Phương án: thêm bản chạy (chấm theo dự án, song song); việc dọn vector của dự án đã đóng; chấm theo lô lớn hơn.")),

    _the("ml", "ml-svc (Python)", _o(
        "Nhúng câu thành vector (ONNX chạy CPU), học mô hình gợi ý mỗi đêm và đưa lên bản chính thức sau khi thử A/B.",
        "PostgreSQL (pgvector): bộ đệm vector theo nguyên văn câu; MinIO (bucket ml-models): bản mô hình – file lớn, phiên bản hoá.",
        "Nhận lời gọi từ quality-svc; đọc sự kiện hành vi từ ClickHouse của reco bằng tài khoản chỉ đọc.",
        "Không: nhúng và huấn luyện đều là việc nền.",
        "Chưa có kịch bản đo; CPU gần 0 trong sáu kịch bản (dùng RAM khoảng 464 MB để giữ mô hình).",
        "PostgreSQL ml: " + S.pg("ml") + " (bộ đệm vector chưa có việc dọn).",
        "Phương án: thêm bản chạy cho nhúng song song; dọn bộ đệm theo lần dùng cuối; đưa việc huấn luyện sang máy riêng khi mô "
        "hình lớn.")),

    _the("media", "media-svc (Python)", _o(
        "Phát file mẫu qua link mã hoá hết hạn sau 5 phút, tạo bản xem trước dùng chung, phát video theo từng đoạn.",
        "MinIO (không có CSDL riêng): chỉ là trung gian giữa client và kho file, không có dữ liệu nghiệp vụ cần lưu.",
        "REST qua gateway; đọc file từ MinIO; link xem do dịch vụ phát file ký bằng khoá dùng chung nên media-svc kiểm được mà không gọi ngược.",
        "Mỗi lần người làm mở một ảnh hoặc video.",
        "Chưa có kịch bản đo; CPU 1 – 2% ở sáu kịch bản (RAM tới 344 MB).",
        "File mẫu ở MinIO: " + S.minio_tong() + " (ảnh " + S.minio("datasets") + ", video " + S.minio("media") + ").",
        "Băng thông và dung lượng MinIO là giới hạn thật. Phương án: bộ đệm CDN trước media-svc, thêm máy MinIO (phân tán theo "
        "erasure coding), thêm bản media.")),

    _the("assistant", "assistant-svc", _o(
        "Trợ lý trò chuyện cho ba vai: trả lời câu hỏi nghiệp vụ theo vai và theo trang người dùng đang đứng, đọc số liệu của chính "
        "người hỏi qua các API GET sẵn có, dẫn người dùng tới đúng trang khi họ muốn thay đổi dữ liệu. Không tự ghi gì vào hệ thống.",
        "PostgreSQL: cuộc trò chuyện và tin nhắn; bảng tin nhắn chia phân vùng theo ngày nên xoá tin quá hạn bằng cách bỏ nguyên "
        "phân vùng. Không lưu dữ liệu công cụ trả về. Kiến thức nghiệp vụ theo vai và theo trang là file đóng trong ảnh container, "
        "nạp vào RAM lúc khởi động.",
        "REST qua gateway (chờ tối đa 90 giây); gọi mô hình ngôn ngữ qua API chuẩn OpenAI (Ollama chạy ngoài cụm); gọi API GET công "
        "khai của identity, project, ledger, payment, link, admin, reco bằng chính token của người dùng.",
        "Không nằm trên đường nóng nghiệp vụ nào; mỗi câu hỏi mất 5 – 20 giây do mô hình, hạn tổng 75 giây.",
        "Chưa đo tải; mỗi câu hỏi giữ một lượt mô hình. Thời gian trả lời và độ chính xác đo ở mục 3.4.8.",
        "Chưa nằm trong mô hình ở mục 3.5.4. Ước lượng riêng: 1 triệu người dùng, 10% hỏi mỗi ngày, 5 câu mỗi người, khoảng 600 byte "
        "mỗi tin – khoảng 0,6 GB mỗi ngày, khoảng 18 GB cho 30 ngày giữ.",
        "Năng lực bị chặn bởi mô hình ngôn ngữ chứ không bởi dịch vụ. Phương án: chạy mô hình lớn hơn trên máy chủ GPU bằng vLLM "
        "(chỉ đổi địa chỉ và tên mô hình), thêm bản assistant-svc (không giữ trạng thái ngoài CSDL), nhiều máy GPU sau bộ cân bằng tải.")),
]
