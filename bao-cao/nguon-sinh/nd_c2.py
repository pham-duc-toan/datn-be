# Chuong 2: Mot so co so de xay dung nen tang gan nhan du lieu cong dong.

KHOI = [
    ("h1", "Chương 2: Một số cơ sở để xây dựng nền tảng gán nhãn dữ liệu cộng đồng"),
    ("h2", "2.1. Kiến trúc microservice và các thành phần sử dụng trong hệ thống"),
    ("h3", "2.1.1. Giới thiệu kiến trúc microservice"),
    ("p", "Microservice [5] là phương pháp tổ chức phần mềm thành tập hợp các dịch vụ nhỏ, liên kết lỏng lẻo, mỗi dịch vụ đảm nhận "
          "một khả năng nghiệp vụ, sở hữu dữ liệu riêng, được phát triển và triển khai độc lập, giao tiếp với nhau qua các giao diện "
          "được định nghĩa rõ ràng (API đồng bộ hoặc thông điệp bất đồng bộ). Ranh giới mỗi dịch vụ thường trùng với một bounded "
          "context trong thiết kế hướng miền (Domain-Driven Design)."),
    ("li", "Ưu điểm của kiến trúc microservice:"),
    ("b", "Tính linh hoạt: mỗi dịch vụ do một nhóm nhỏ phụ trách, làm việc trong một phạm vi hẹp và được hiểu rõ, nên chu kỳ phát triển ngắn."),
    ("b", "Khả năng mở rộng độc lập: dịch vụ chịu tải cao được nhân bản riêng, không kéo theo các dịch vụ khác."),
    ("b", "Triển khai dễ dàng: đơn vị triển khai nhỏ, phù hợp tích hợp và phân phối liên tục, lỗi dễ khoanh vùng và khôi phục."),
    ("b", "Tự do công nghệ: mỗi dịch vụ chọn ngôn ngữ, framework và kho dữ liệu phù hợp nhất với bài toán của nó."),
    ("b", "Khả năng phục hồi: một dịch vụ gặp sự cố chỉ làm suy giảm một phần chức năng thay vì làm sập toàn bộ ứng dụng."),
    ("p", "Trong đồ án, kiến trúc microservice được áp dụng theo sáu nguyên tắc: mỗi dịch vụ một máy chủ cơ sở dữ liệu riêng; không "
          "gọi đồng bộ giữa các dịch vụ trên đường xử lý nóng; tiền không bao giờ đi qua giao dịch phân tán; đường ghi nóng phải mỏng, "
          "việc nặng đẩy sang tiến trình nền; học máy chỉ gợi ý, không tự quyết định nhãn cuối; mọi sự kiện được giao ít nhất một lần và mọi "
          "consumer đều idempotent."),

    ("h3", "2.1.2. Các thành phần và mẫu thiết kế microservice sử dụng trong hệ thống"),
    ("lb", "a) API Gateway"),
    ("p", "API Gateway là thành phần trung gian giữa client và các dịch vụ phía sau, đóng vai trò cửa vào duy nhất của hệ thống. "
          "Client chỉ biết một địa chỉ; gateway định tuyến yêu cầu tới đúng dịch vụ và xử lý các mối quan tâm xuyên suốt trước khi "
          "yêu cầu chạm tới nghiệp vụ."),
    ("li", "Chức năng chính của API Gateway:"),
    ("b", "Routing: chuyển tiếp yêu cầu tới dịch vụ tương ứng dựa trên đường dẫn và phương thức HTTP."),
    ("b", "Authentication: kiểm tra token của người dùng, từ chối sớm các yêu cầu không hợp lệ."),
    ("b", "Rate limiting: giới hạn số yêu cầu của mỗi người dùng hoặc mỗi địa chỉ IP trong một khoảng thời gian."),
    ("b", "Logging và tracing: gắn mã truy vết (correlation ID) để theo dõi một yêu cầu qua nhiều dịch vụ."),
    ("b", "CORS và các chính sách bảo mật chung cho mọi dịch vụ."),
    ("p", "Hệ thống dùng thư viện Ocelot làm API Gateway. Mỗi yêu cầu đi qua một chuỗi middleware cố định trước khi được định tuyến "
          "{H:gateway}: CORS, gắn correlation ID, giới hạn tần suất (bộ đếm dùng chung trong Redis để nhiều instance gateway đếm "
          "cùng nhau), chặn access token đã bị thu hồi, xác thực JWT và cuối cùng là định tuyến theo bảng ocelot.json."),
    ("img", "h2_1_gateway.png", 3.4, "gateway", "Chuỗi xử lý yêu cầu tại API Gateway của hệ thống"),

    ("lb", "b) Cơ sở dữ liệu riêng cho từng dịch vụ (database per service)"),
    ("p", "Mẫu database per service yêu cầu mỗi dịch vụ sở hữu dữ liệu của mình; dịch vụ khác không được đọc ghi trực tiếp vào bảng "
          "của nó. Có nhiều mức cô lập: dùng chung bảng, chung cơ sở dữ liệu khác schema, mỗi dịch vụ một cơ sở dữ liệu trên chung máy "
          "chủ, và mức cao nhất là mỗi dịch vụ một máy chủ cơ sở dữ liệu riêng. Hệ thống áp dụng mức cao nhất: mỗi dịch vụ có container "
          "PostgreSQL riêng với tài khoản riêng, nên một dịch vụ không có thông tin đăng nhập để chạm vào dữ liệu của dịch vụ khác."),
    ("p", "Khi một dịch vụ cần dữ liệu của dịch vụ khác, hệ thống dùng ba cách thay cho truy vấn chéo: (1) sự thật một chiều về chính "
          "người đang gọi (đã xác thực email, đã được duyệt xác minh danh tính) được đưa vào claim của access token; (2) dữ liệu cần đọc "
          "nhiều được chủ dữ liệu mở dưới dạng view chỉ đọc, bên đọc nạp vào bộ nhớ lúc khởi động; (3) việc chạy nền ít khi xảy ra "
          "thì hỏi thẳng chủ dữ liệu qua gRPC."),

    ("lb", "c) Transactional Outbox và Idempotent Consumer"),
    ("p", "Một dịch vụ thường phải vừa ghi dữ liệu vừa phát sự kiện cho dịch vụ khác. Nếu ghi xong mà phát sự kiện thất bại (hoặc "
          "ngược lại) thì hệ thống mất nhất quán. Mẫu Transactional Outbox [7] giải quyết bằng cách ghi sự kiện vào một bảng outbox "
          "trong **cùng giao dịch** với dữ liệu nghiệp vụ; một tiến trình nền đọc bảng outbox và gửi sang message broker, gửi thành "
          "công mới đánh dấu đã gửi {H:outbox}. Vì broker giao thông điệp theo kiểu ít nhất một lần, phía nhận dùng mẫu Idempotent "
          "Consumer: chèn mã sự kiện vào bảng processed_events trong cùng giao dịch xử lý, nếu trùng khoá thì sự kiện đã được xử lý "
          "và bỏ qua."),
    ("img", "h2_2_outbox.png", 6.5, "outbox", "Mẫu Transactional Outbox và Idempotent Consumer"),

    ("lb", "d) Saga"),
    ("p", "Saga [8] là chuỗi các giao dịch cục bộ trên nhiều dịch vụ, mỗi bước phát sự kiện kích hoạt bước tiếp theo; khi một bước thất "
          "bại, các bước bù trừ (compensating transaction) được chạy để đưa hệ thống về trạng thái nhất quán. Hệ thống dùng saga dạng "
          "biên đạo (choreography) – không có bộ điều phối trung tâm, mỗi dịch vụ phản ứng với sự kiện của dịch vụ khác. Ví dụ điển hình "
          "là saga đăng dự án: dự án chuyển sang chờ ký quỹ, sổ cái giữ tiền nếu đủ số dư, ngược lại trả dự án về trạng thái nháp "
          "{H:saga}."),
    ("img", "h2_3_saga.png", 6.4, "saga", "Saga đăng dự án và ký quỹ giữa project-svc và ledger-svc"),

    ("lb", "e) Khám phá dịch vụ"),
    ("p", "Trong kiến trúc microservice, vị trí các instance dịch vụ thay đổi liên tục nên cần cơ chế khám phá dịch vụ (service "
          "discovery). Hệ thống dùng khám phá phía máy chủ dựa trên DNS nội bộ của môi trường container: mỗi dịch vụ được gọi bằng tên "
          "(ví dụ project-svc), gateway ánh xạ tên này qua cấu hình DownstreamHosts. Khi triển khai lên Kubernetes, vai trò này do "
          "Service và DNS của cụm đảm nhận mà không phải sửa mã nguồn."),

    ("h2", "2.2. Giao tiếp giữa các dịch vụ"),
    ("p", "Mục 2.1 đã nêu nguyên tắc mỗi dịch vụ sở hữu dữ liệu riêng. Hệ quả là mọi phối hợp giữa các dịch vụ đều phải đi qua mạng, "
          "và chọn kênh giao tiếp cho từng cặp dịch vụ là một trong những quyết định ảnh hưởng nhiều nhất tới độ tin cậy và khả năng "
          "mở rộng của hệ thống. Mục này trình bày cơ sở lý thuyết của các kênh được dùng (REST, gRPC, RabbitMQ, Kafka, Redis Stream), "
          "rồi so sánh và nêu tiêu chí chọn kênh."),

    ("h3", "2.2.1. Giao tiếp đồng bộ, bất đồng bộ và mức đảm bảo giao nhận"),
    ("p", "Giao tiếp **đồng bộ** xảy ra khi bên gọi gửi yêu cầu rồi chờ phản hồi mới làm tiếp. Cách này đơn giản và trả kết quả ngay, "
          "nhưng tạo ra **phụ thuộc thời gian**: bên được gọi chậm hoặc tắt thì bên gọi cũng chậm hoặc lỗi theo. Nếu một yêu cầu của "
          "người dùng phải đi qua chuỗi n dịch vụ, mỗi dịch vụ sẵn sàng 99,9 % thời gian, thì cả chuỗi chỉ sẵn sàng khoảng 0,999ⁿ "
          "(n = 5 còn 99,5 %, tức gần 44 giờ gián đoạn mỗi năm thay vì 9 giờ). Giao tiếp **bất đồng bộ** tách hai bên qua một kênh trung "
          "gian: bên gửi ghi thông điệp vào broker rồi làm tiếp; bên nhận xử lý khi sẵn sàng. Bên nhận tắt thì thông điệp nằm chờ, và "
          "mỗi bên được mở rộng theo tải của riêng nó. Đổi lại, kết quả đến sau (nhất quán sau một khoảng thời gian – eventual "
          "consistency) và hệ thống phải xử lý thông điệp trùng, đến lệch thứ tự hoặc xử lý mãi không được [34]."),
    ("p", "Khi truyền thông điệp qua mạng, bên gửi không thể phân biệt \"thông điệp bị mất\" với \"thông điệp đã tới nhưng xác nhận bị "
          "mất\". Vì vậy có ba mức đảm bảo giao nhận:"),
    ("b", "**Nhiều nhất một lần** (at-most-once): gửi một lần, không gửi lại. Không trùng nhưng có thể mất – chỉ hợp với dữ liệu mất vài "
          "bản ghi cũng không sao."),
    ("b", "**Ít nhất một lần** (at-least-once): gửi lại cho tới khi nhận được xác nhận. Không mất nhưng có thể trùng."),
    ("b", "**Đúng một lần** (exactly-once): về lý thuyết không đạt được ở tầng truyền tin giữa hai hệ độc lập. Trong thực tế, \"đúng một "
          "lần\" đạt được ở **tầng xử lý** bằng cách ghép ít nhất một lần với bên nhận idempotent: xử lý lại cùng thông điệp cho cùng "
          "kết quả."),
    ("p", "Hệ thống chọn ít nhất một lần cho mọi sự kiện nghiệp vụ và dựng \"đúng một lần ở tầng xử lý\" bằng hai mẫu đã trình bày ở "
          "2.1.2: Transactional Outbox (sự kiện được ghi cùng giao dịch với dữ liệu nên không bao giờ mất) và Idempotent Consumer (bên "
          "nhận ghi mã sự kiện vào bảng processed_events cùng giao dịch xử lý, gặp lại mã cũ thì bỏ qua). Với tiền, lớp chống trùng "
          "thứ hai là khoá duy nhất trên bút toán (ví dụ mỗi lượt vượt link một mã clickId), nên dù sự kiện được giao mười lần, ví "
          "người nhận chỉ được cộng một lần. Hai sự kiện của cổng link (click.validated, gate.solved) không đi qua bảng outbox: nguồn bền "
          "của chúng là Redis Stream, tiến trình relay chỉ xác nhận (XACK) mục stream sau khi Kafka đã xác nhận bản ghi, nên gửi lại "
          "được và cũng không mất; bên nhận Kafka vẫn là Idempotent Consumer."),

    ("h3", "2.2.2. REST"),
    ("p", "REST (Representational State Transfer) là kiểu kiến trúc dịch vụ web dựa trên HTTP: dữ liệu và chức năng được tổ chức thành "
          "**tài nguyên** định danh bằng URI, thao tác bằng các phương thức HTTP, mỗi yêu cầu mang đủ thông tin để máy chủ xử lý "
          "(stateless). Ngữ nghĩa phương thức quyết định việc gửi lại có an toàn không: GET, PUT, DELETE là **idempotent** (gửi lại cho "
          "cùng kết quả), POST thì không – vì vậy các lệnh tạo tiền của hệ thống (nạp tiền, rút tiền) nhận thêm khoá chống trùng do "
          "client sinh. Mã trạng thái HTTP mang ý nghĩa chung cho mọi client: 2xx thành công, 4xx lỗi phía người gọi (400 dữ liệu sai, "
          "401 chưa đăng nhập, 403 không có quyền, 404 không có, 409 xung đột trạng thái, 429 gọi quá nhanh), 5xx lỗi phía máy chủ."),
    ("p", "Trong hệ thống, REST là kênh duy nhất giữa frontend và backend: mọi yêu cầu đi qua API Gateway, dữ liệu dạng JSON, lỗi trả theo "
          "chuẩn ProblemDetails (RFC 9457) kèm mã lỗi ổn định để giao diện dịch sang lời dễ hiểu. Giữa các dịch vụ backend, REST chỉ "
          "dùng cho webhook của cổng thanh toán bên ngoài gọi vào payment-svc."),

    ("h3", "2.2.3. gRPC"),
    ("p", "gRPC [9] là framework gọi thủ tục từ xa (RPC): bên gọi gọi một hàm như gọi hàm cục bộ, thư viện lo tuần tự hoá và truyền qua "
          "mạng. gRPC chạy trên **HTTP/2** – nhiều lời gọi song song chia sẻ một kết nối TCP (multiplexing), header được nén – và dùng "
          "**Protocol Buffers** để mô tả giao diện và tuần tự hoá dữ liệu. Giao diện khai báo trong file .proto; trình sinh mã tạo lớp "
          "cho mọi ngôn ngữ, nên một dịch vụ C# và một dịch vụ Python dùng chung đúng một hợp đồng, sai kiểu là lỗi biên dịch. Bản tin "
          "nhị phân gọn và nhanh hơn JSON nhiều lần; mỗi trường có số hiệu cố định nên thêm trường mới không làm hỏng bên cũ (tương "
          "thích xuôi và ngược)."),
    ("li", "gRPC có bốn kiểu gọi:"),
    ("b", "**Unary**: một yêu cầu, một phản hồi – giống một lời gọi hàm thường."),
    ("b", "**Server streaming**: một yêu cầu, máy chủ trả một dòng nhiều bản tin – dùng khi kết quả lớn, bên nhận xử lý dần mà không "
          "giữ hết trong bộ nhớ."),
    ("b", "**Client streaming**: client gửi một dòng bản tin, máy chủ trả một phản hồi – ví dụ tải lên theo khúc."),
    ("b", "**Bidirectional streaming**: hai bên gửi dòng bản tin độc lập trên cùng một kết nối."),
    ("p", "Mỗi lời gọi gRPC mang **deadline**: quá hạn thì cả hai phía đều huỷ việc đang làm, tránh việc yêu cầu đã bị bỏ vẫn chiếm tài "
          "nguyên ở phía sau. Hệ thống có sáu giao diện gRPC nội bộ, tất cả phục vụ việc chạy nền chứ không nằm trên đường xử lý nóng: "
          "QualityData (quality-svc đọc đề bài, bài nộp và dùng server streaming để đọc toàn bộ nhãn của một dự án từ project-svc khi "
          "chấm) {H:grpc}, LabelAggregation (project-svc nhờ quality-svc gộp nhãn – thuật toán gộp chỉ viết một lần ở Python), "
          "LabelerStatsData, IdentityData, LedgerData và StatsSource (admin-svc lấy số liệu chốt theo ngày). Mỗi lời gọi kèm khoá nội "
          "bộ trong metadata và deadline vài giây; chủ dữ liệu không trả lời kịp thì bên gọi thử lại ở vòng sau thay vì treo."),
    ("img", "h2_5_grpc.png", 6.0, "grpc", "Lời gọi gRPC nội bộ giữa quality-svc và project-svc"),

    ("h3", "2.2.4. RabbitMQ"),
    ("p", "RabbitMQ [10] là message broker triển khai giao thức AMQP 0-9-1. Producer không gửi thẳng vào hàng đợi mà gửi tới một "
          "**exchange** kèm khoá định tuyến (routing key); exchange chép thông điệp vào các **hàng đợi** có binding khớp; consumer lấy "
          "thông điệp từ hàng đợi. Thông điệp bị xoá khỏi hàng đợi khi consumer xác nhận đã xử lý xong."),
    ("li", "Bốn loại exchange:"),
    ("b", "**Direct**: chép vào hàng đợi có khoá binding trùng khớp khoá định tuyến."),
    ("b", "**Fanout**: chép vào mọi hàng đợi gắn với nó, bỏ qua khoá."),
    ("b", "**Topic**: khoá dạng các từ ngăn bằng dấu chấm, binding dùng ký tự đại diện (∗ thay cho một từ, # thay cho nhiều từ) – ví dụ binding "
          "\"escrow.∗\" nhận cả escrow.reserved và escrow.rejected."),
    ("b", "**Headers**: định tuyến theo các trường header thay vì khoá."),
    ("p", "**Xác nhận và nhận trước.** Consumer gửi ack khi xử lý xong, nack khi lỗi (kèm lựa chọn đưa lại vào hàng đợi). Kết nối đứt "
          "trước khi ack thì broker giao lại thông điệp cho consumer khác – đây chính là \"ít nhất một lần\". Tham số prefetch giới hạn "
          "số thông điệp đã giao mà chưa ack trên một kênh: quá nhỏ thì consumer chờ mạng giữa các thông điệp, quá lớn thì một consumer "
          "ôm nhiều việc trong khi consumer khác rảnh (hệ thống đặt 10, quản trị viên chỉnh được)."),
    ("p", "**Quorum queue.** Hàng đợi kiểu quorum sao chép nội dung lên nhiều nút bằng thuật toán đồng thuận Raft: một thông điệp chỉ "
          "được xác nhận với producer khi đa số nút đã ghi xuống đĩa, nên mất một nút không mất thông điệp. Quorum queue còn đếm số lần "
          "giao thất bại của từng thông điệp (header x-delivery-count) và tự chuyển thông điệp sang **dead-letter exchange** khi vượt "
          "giới hạn (x-delivery-limit). Hàng đợi chứa các thông điệp đó gọi là dead-letter queue (DLQ)."),
    ("p", "Hệ thống dùng một exchange kiểu topic tên datn.events, khoá định tuyến là tên sự kiện; mỗi cặp (dịch vụ, sự kiện) có một quorum "
          "queue riêng tên dạng <dịch vụ>.<sự kiện> kèm một DLQ {H:rabbitmq}. Nhờ vậy một dịch vụ xử lý chậm một loại sự kiện không làm "
          "nghẽn sự kiện khác, và thêm một dịch vụ quan tâm tới sự kiện có sẵn chỉ là thêm một hàng đợi, bên phát không phải sửa. Khi "
          "xử lý một sự kiện, consumer phân ba loại kết quả: **bỏ qua** (ca nghiệp vụ bình thường, ví dụ sự kiện đến sau khi dự án đã "
          "xoá – ack, không thử lại), **cần người xem** (không phải lỗi kỹ thuật nhưng để lại hậu quả, ví dụ khoản thưởng không chi "
          "được – ghi nhận một lần rồi ack) và **lỗi kỹ thuật** (thử lại giãn cách 1 s, 3 s, 9 s, 27 s; hết lượt thì broker chuyển vào "
          "DLQ và đội kỹ thuật được báo). Chỉ loại thứ ba nằm trong DLQ, nên số thông điệp trong DLQ là tín hiệu cảnh báo đáng tin."),
    ("img", "h2_4_rabbitmq.png", 6.3, "rabbitmq", "Định tuyến sự kiện qua exchange datn.events của RabbitMQ"),

    ("h3", "2.2.5. Apache Kafka"),
    ("p", "Apache Kafka [33] là nền tảng lưu và truyền dòng sự kiện phân tán, xây dựng quanh khái niệm **log**: một dãy bản ghi chỉ nối "
          "thêm vào cuối, mỗi bản ghi có số thứ tự tăng dần gọi là **offset**. Một topic được chia thành nhiều **phân vùng** "
          "(partition), mỗi phân vùng là một log riêng; producer chọn phân vùng theo băm của khoá bản ghi, nên mọi bản ghi cùng khoá "
          "nằm cùng phân vùng và giữ đúng thứ tự. Khác RabbitMQ, đọc không xoá bản ghi: bản ghi được giữ theo thời hạn hoặc dung lượng "
          "cấu hình (retention), nhiều nhóm đọc độc lập cùng đọc một topic, và một nhóm có thể đọc lại từ đầu."),
    ("p", "**Consumer group.** Các consumer cùng nhóm chia nhau các phân vùng – mỗi phân vùng chỉ giao cho một consumer trong nhóm – nên "
          "số phân vùng là trần song song của một nhóm. Nhóm tự lưu offset đã xử lý (commit offset); consumer chết thì phân vùng của nó "
          "được giao lại và consumer mới đọc tiếp từ offset đã commit. Commit offset **sau** khi ghi xong kết quả cho ít nhất một lần; "
          "commit trước cho nhiều nhất một lần."),
    ("p", "**Sao chép và độ bền.** Mỗi phân vùng có một bản leader và các bản follower trên các broker khác; tập bản sao đang theo kịp "
          "leader gọi là ISR (in-sync replicas). Producer đặt acks=all thì chỉ nhận xác nhận khi mọi bản trong ISR đã ghi; kết hợp "
          "min.insync.replicas ≥ 2, mất một broker không mất bản ghi đã xác nhận. Producer **idempotent** gắn mã producer và số thứ tự "
          "cho từng bản ghi để broker loại bản gửi lại do mạng chập chờn, nên gửi lại không sinh bản trùng trong log."),
    ("p", "Kafka hợp với dòng sự kiện khối lượng lớn, cần giữ thứ tự theo khoá và cần đọc lại; RabbitMQ hợp với định tuyến linh hoạt tới "
          "từng dịch vụ, mỗi thông điệp là một việc riêng có ack và DLQ riêng. Hệ thống dùng Kafka cho hai luồng: (1) lịch sử request – "
          "gateway và các dịch vụ gọi ra bên ngoài ghi mỗi lần trao đổi vào topic request-log mà không chờ, admin-svc đọc theo lô và chỉ "
          "commit offset sau khi đã ghi vào ClickHouse; (2) hai sự kiện có khối lượng lớn nhất của cổng link: lượt vượt link được ghi "
          "nhận (click.validated, khoá theo người tạo link) và câu trả lời được ghi nhận (gate.solved, khoá theo dự án). Hai sự kiện "
          "này phát sinh theo từng lượt truy cập của người ngoài nên khối lượng có thể gấp hàng trăm lần mọi sự kiện khác; phần phân "
          "tích chọn kênh cho từng luồng được trình bày ở 2.2.7; việc chọn Kafka cho hai sự kiện của cổng link được phân tích tiếp ở mục 3.5.3."),

    ("h3", "2.2.6. Redis Stream"),
    ("p", "Redis Stream là cấu trúc log chỉ nối thêm nằm trong Redis [24]: lệnh XADD thêm một mục và trả mã mục tăng dần; nhóm đọc "
          "(consumer group) dùng XREADGROUP để nhận các mục chưa giao, XACK để xác nhận. Mục đã giao mà chưa xác nhận nằm trong danh "
          "sách chờ (PEL – pending entries list) của nhóm; consumer chết thì consumer khác dùng XAUTOCLAIM nhận lại các mục đã chờ quá "
          "lâu. Như vậy Redis Stream cho mô hình \"ít nhất một lần\" giống Kafka nhưng chạy trong bộ nhớ: ghi mất dưới một mili giây, "
          "phù hợp làm **bộ đệm ghi** ngay trên đường xử lý nóng; đổi lại độ bền phụ thuộc cấu hình lưu đĩa của Redis và dung lượng "
          "bị giới hạn bởi RAM, nên stream luôn có giới hạn độ dài và chỉ giữ dữ liệu trong thời gian ngắn."),
    ("p", "Hệ thống dùng Redis Stream ở hai nơi cần nhận dữ liệu với tần suất rất cao mà không chạm cơ sở dữ liệu trên đường request: "
          "gate-svc ghi mỗi lượt nộp đáp án ở cổng link vào stream gate:events bằng một script nguyên tử, rồi các tiến trình relay đọc "
          "theo nhóm để chuyển tiếp (sang Kafka, sang ClickHouse); reco-svc ghi các lượt hiển thị, mở, bỏ qua dự án của người gán nhãn "
          "vào stream rồi relay cộng dồn vào hồ sơ sở thích theo lô."),

    ("h3", "2.2.7. So sánh và tiêu chí chọn kênh giao tiếp"),
    ("tbl", "bang_so_sanh_kenh", "So sánh các kênh giao tiếp sử dụng trong hệ thống",
     ["Tiêu chí", "REST", "gRPC", "RabbitMQ", "Kafka", "Redis Stream"], [
        ["Kiểu", "Đồng bộ", "Đồng bộ (có streaming)", "Bất đồng bộ, hàng đợi", "Bất đồng bộ, log", "Bất đồng bộ, log trong RAM"],
        ["Bên nhận tắt", "Bên gọi lỗi", "Bên gọi lỗi", "Thông điệp chờ", "Bản ghi chờ", "Mục chờ (giới hạn RAM)"],
        ["Thứ tự", "–", "Trong một luồng", "Theo hàng đợi, mất khi giao lại", "Theo phân vùng (khoá)", "Theo stream"],
        ["Đọc lại", "Không", "Không", "Không (đã ack là xoá)", "Có (trong retention)", "Có (trong giới hạn độ dài)"],
        ["Thông điệp lỗi", "Mã lỗi HTTP", "Mã trạng thái gRPC", "DLQ tự động", "Tự làm (topic .dlt)", "Tự làm (stream riêng)"],
        ["Thông lượng một nút", "Thấp – vừa", "Vừa – cao", "Vừa", "Rất cao", "Rất cao"],
        ["Dùng trong hệ thống", "Frontend → backend, webhook", "Đọc dữ liệu chủ sở hữu khi chạy nền",
         "Sự kiện nghiệp vụ giữa dịch vụ", "Lịch sử request; vượt link, câu trả lời ở cổng link", "Bộ đệm ghi của gate, reco"],
    ], [1500, 1500, 1600, 1700, 1700, 1600]),
    ("li", "Từ các đặc điểm trên, hệ thống chọn kênh cho mỗi cặp dịch vụ theo bốn câu hỏi, xét lần lượt:"),
    ("b", "**Người dùng có đang chờ kết quả không?** Có, và kết quả nằm trọn trong một dịch vụ → REST tới dịch vụ đó. Không → bất đồng "
          "bộ. Đường xử lý nóng không bao giờ gọi đồng bộ sang dịch vụ khác, vì khi đó độ sẵn sàng nhân với nhau như đã tính ở 2.2.1."),
    ("b", "**Việc nền có cần đọc dữ liệu của dịch vụ khác không?** Có, ít khi, và cần câu trả lời ngay để làm tiếp → gRPC kèm deadline "
          "(ví dụ quality-svc đọc nhãn để chấm). Đọc nhiều và thường xuyên → chủ dữ liệu mở view chỉ đọc, bên đọc nạp vào bộ nhớ."),
    ("b", "**Đây là \"điều đã xảy ra\" mà dịch vụ khác cần phản ứng?** → sự kiện qua outbox. Mỗi thông điệp là một việc riêng, cần định "
          "tuyến tới vài dịch vụ, cần DLQ để khoanh lỗi → RabbitMQ."),
    ("b", "**Khối lượng có tỉ lệ thuận với lượt truy cập của người ngoài, hoặc cần giữ thứ tự theo khoá, hoặc cần đọc lại?** → Kafka. "
          "Cần ghi ngay trên đường nóng mà không chạm cơ sở dữ liệu → Redis Stream làm bộ đệm trước."),
    ("p", "Áp dụng vào luồng cổng link: một lượt vượt link đi qua Redis Stream (ghi dưới một mili giây trên đường request), relay chuyển "
          "sang Kafka (giữ thứ tự theo người tạo link, chịu được khối lượng lớn), ledger-svc và project-svc đọc Kafka, ghi cơ sở dữ liệu "
          "xong mới commit offset và chống trùng theo clickId. Các sự kiện còn lại (đăng dự án, ký quỹ, chấm bài, rút tiền…) có khối "
          "lượng tỉ lệ với số dự án và số bài nộp, cần định tuyến tới nhiều dịch vụ và cần DLQ nên giữ ở RabbitMQ."),

    ("h2", "2.3. Ngôn ngữ và framework sử dụng xây dựng Frontend"),
    ("h3", "2.3.1. Giới thiệu về HTML, CSS và Tailwind CSS"),
    ("p", "HTML (HyperText Markup Language) là ngôn ngữ đánh dấu dùng để tạo và cấu trúc nội dung trang web; CSS (Cascading Style "
          "Sheets) mô tả cách hiển thị các phần tử HTML như màu sắc, font chữ, bố cục. Tailwind CSS [14] là framework CSS theo hướng "
          "utility-first: thay vì viết lớp CSS riêng cho từng thành phần, lập trình viên ghép các lớp tiện ích nhỏ (ví dụ flex, gap-4, "
          "text-sm) ngay trong mã giao diện."),
    ("li", "Các đặc điểm chính của Tailwind CSS:"),
    ("b", "Giao diện nhất quán nhờ hệ thống khoảng cách, màu sắc, cỡ chữ được định nghĩa sẵn."),
    ("b", "Chỉ sinh CSS cho các lớp thực sự được dùng, file CSS cuối cùng nhỏ."),
    ("b", "Hỗ trợ responsive và chế độ tối (dark mode) bằng tiền tố, ví dụ md:grid-cols-2, dark:bg-muted."),
    ("h3", "2.3.2. Giới thiệu về TypeScript"),
    ("p", "TypeScript [11] là ngôn ngữ lập trình mã nguồn mở do Microsoft phát triển, là tập cha của JavaScript có bổ sung hệ thống "
          "kiểu tĩnh. Mã TypeScript được biên dịch sang JavaScript để chạy trên trình duyệt. Trong đồ án, toàn bộ frontend viết bằng "
          "TypeScript, các kiểu dữ liệu trao đổi với backend (dự án, bài làm, tập nhãn) được khai báo thành type để trình biên dịch "
          "phát hiện sai sót từ sớm."),
    ("li", "Các tính năng chính của TypeScript:"),
    ("b", "Kiểm tra kiểu tĩnh cho biến, tham số, giá trị trả về; hỗ trợ kiểu hợp (union), kiểu tổng quát (generic)."),
    ("b", "Hỗ trợ lớp, interface, mô-đun và các tính năng ECMAScript mới nhất."),
    ("b", "Gợi ý mã và tái cấu trúc an toàn trong trình soạn thảo nhờ thông tin kiểu."),
    ("h3", "2.3.3. Giới thiệu về thư viện ReactJS"),
    ("p", "React [12] là thư viện JavaScript mã nguồn mở do Meta phát triển, dùng để xây dựng giao diện người dùng theo mô hình thành "
          "phần (component). Đồ án dùng React 19."),
    ("li", "Các đặc điểm chính của React:"),
    ("b", "Component-based: giao diện được chia thành các thành phần tái sử dụng, ví dụ khung làm bài, bảng câu hỏi, thẻ dự án."),
    ("b", "Virtual DOM: React so sánh cây giao diện mới với cây cũ và chỉ cập nhật phần thay đổi trên DOM thật."),
    ("b", "Luồng dữ liệu một chiều: dữ liệu truyền từ component cha xuống con qua props, giúp dễ theo dõi trạng thái."),
    ("b", "Hooks (useState, useEffect, useMemo...) để quản lý trạng thái và vòng đời trong component dạng hàm."),
    ("h3", "2.3.4. Giới thiệu về framework NextJS"),
    ("p", "Next.js [13] là framework dựa trên React do Vercel phát triển, cung cấp sẵn định tuyến, render phía máy chủ và tối ưu hoá "
          "build. Đồ án dùng Next.js 16 với App Router: mỗi thư mục trong src/app là một route, ví dụ /du-an/[id] là trang chi tiết dự "
          "án, /lam-viec/[id] là trang làm bài."),
    ("li", "Các tính năng chính của NextJS:"),
    ("b", "File-based routing: route được tạo bằng cách thêm thư mục và file page.tsx; hỗ trợ nhóm route và route động."),
    ("b", "Server-Side Rendering và Static Site Generation cho trang cần tải nhanh, kết hợp component phía client cho trang tương tác."),
    ("b", "Tự động chia mã (code splitting): mỗi trang chỉ tải phần JavaScript cần thiết."),
    ("b", "Hot Module Replacement và trình biên dịch Turbopack giúp phát triển nhanh."),
    ("h3", "2.3.5. Thư viện giao diện shadcn/ui và Radix UI"),
    ("p", "shadcn/ui [15] là bộ thành phần giao diện được sao chép trực tiếp vào mã nguồn dự án thay vì cài như một thư viện đóng gói; "
          "các thành phần được xây dựng trên Radix UI – thư viện thành phần không định kiểu, bảo đảm khả năng truy cập (accessibility) "
          "và điều khiển bằng bàn phím – và được định kiểu bằng Tailwind CSS. Nhờ đó giao diện của hệ thống (hộp thoại, bảng, menu, "
          "tab, thông báo) thống nhất mà vẫn tuỳ biến được hoàn toàn."),
    ("h3", "2.3.6. Một số thư viện hỗ trợ giao diện gán nhãn"),
    ("b", "*Konva và react-konva* [16]: thư viện vẽ trên canvas HTML5, dùng cho công cụ gán nhãn ảnh: vẽ khung bao (kể cả khung xoay), "
          "đa giác, đường gấp khúc, điểm mốc, mặt nạ; hỗ trợ phóng to, kéo thả và chọn đối tượng."),
    ("b", "*TanStack Query*: quản lý dữ liệu lấy từ server (cache, tải lại, đồng bộ trạng thái) cho các trang danh sách và chi tiết."),
    ("b", "*Recharts*: vẽ biểu đồ tiến độ, chất lượng, doanh thu; *dnd-kit*: kéo thả cho công cụ xếp hạng."),
    ("h3", "2.3.7. Ngôn ngữ và thư viện xây dựng ứng dụng Android"),
    ("p", "Bên cạnh giao diện web, nền tảng có ứng dụng Android phục vụ cả ba vai trò: người thuê, người gán nhãn và quản trị viên. "
          "Ứng dụng gọi cùng các API qua API Gateway như giao diện web, chỉ khác ở cách hiển thị và cách lưu dữ liệu trên thiết bị. "
          "Các công nghệ chính gồm:"),
    ("b", "*Kotlin và Android SDK* [55], [56]: Kotlin là ngôn ngữ được Google khuyến nghị để phát triển ứng dụng Android, có kiểu tĩnh, "
          "kiểm soát giá trị null ngay khi biên dịch và hỗ trợ coroutine giúp viết mã bất đồng bộ dễ đọc như mã tuần tự. Ứng dụng hỗ "
          "trợ từ Android 10 (API 29) trở lên."),
    ("b", "*Mô hình MVVM và thư viện Android Jetpack*: mỗi màn hình gồm Fragment đảm nhận phần hiển thị và ViewModel giữ trạng thái "
          "của màn hình; ViewModel lấy dữ liệu thông qua lớp Repository. Trạng thái được phát qua StateFlow nên giao diện tự cập nhật "
          "khi dữ liệu thay đổi và không mất dữ liệu khi xoay màn hình."),
    ("b", "*Retrofit, OkHttp và Gson*: Retrofit khai báo các API REST dưới dạng interface Kotlin; OkHttp thực hiện kết nối HTTP, tự gắn "
          "access token vào mỗi yêu cầu, tự làm mới token khi nhận lỗi 401 và duy trì kết nối WebSocket để nhận thông báo thời gian "
          "thực; Gson chuyển đổi giữa dữ liệu JSON và đối tượng Kotlin."),
    ("b", "*Media3 ExoPlayer* [57]: thư viện phát âm thanh, video của Android, dùng cho các công cụ chép lời, đánh dấu đoạn thời gian "
          "và theo dõi đối tượng trong video; khi mẫu là một đoạn cắt từ tệp gốc, ứng dụng chỉ phát đúng đoạn đó. Công cụ gán nhãn "
          "ảnh được vẽ trực tiếp trên Canvas của Android."),
    ("b", "*WorkManager và Android Keystore*: WorkManager chạy các tác vụ nền như gửi lại bài đã nộp khi thiết bị mất mạng và nhắc hạn "
          "làm bài; cặp token đăng nhập được mã hoá bằng khoá lưu trong Android Keystore. Màn hình làm bài bật cờ FLAG_SECURE để hệ "
          "điều hành chặn chụp và quay màn hình."),

    ("h2", "2.4. Ngôn ngữ và framework sử dụng xây dựng Backend"),
    ("h3", "2.4.1. Ngôn ngữ C# và nền tảng .NET 10"),
    ("p", "C# là ngôn ngữ lập trình hướng đối tượng, kiểu tĩnh do Microsoft phát triển; .NET là nền tảng mã nguồn mở, đa nền tảng để "
          "chạy ứng dụng C#. ASP.NET Core [17] là framework xây dựng ứng dụng web và API trên .NET. Đồ án dùng .NET 10 (bản hỗ trợ dài "
          "hạn) cho API Gateway và mười dịch vụ nghiệp vụ, tổ chức API theo kiểu Controller."),
    ("li", "Các đặc điểm chính của ASP.NET Core:"),
    ("b", "Dependency Injection có sẵn: các service, DbContext, client gRPC được đăng ký tập trung trong Program.cs và tiêm vào controller."),
    ("b", "Pipeline middleware: xác thực, phân quyền, xử lý lỗi được ghép thành chuỗi xử lý yêu cầu."),
    ("b", "Hosted service (BackgroundService) để chạy tiến trình nền: gửi outbox, nhận sự kiện từ RabbitMQ và Kafka, worker chấm điểm, dọn dữ liệu."),
    ("b", "Hiệu năng cao với máy chủ Kestrel tích hợp, hỗ trợ gRPC trên cùng tiến trình."),
    ("p", "Dịch vụ có quy tắc nghiệp vụ phức tạp (project, ledger, payment, gate) được tách thành bốn project: Api, Domain, "
          "Infrastructure và Tests theo thiết kế hướng miền; Domain không tham chiếu thư viện hạ tầng nào nên kiểm thử được mà không "
          "cần cơ sở dữ liệu. Dịch vụ chủ yếu là CRUD tổ chức theo lớp Controllers – Services – Helpers."),
    ("h3", "2.4.2. Entity Framework Core"),
    ("p", "Entity Framework Core [18] là ORM của .NET, ánh xạ lớp C# thành bảng cơ sở dữ liệu, sinh câu SQL từ truy vấn LINQ và quản lý "
          "thay đổi lược đồ bằng migration. Hệ thống dùng EF Core với Npgsql cho PostgreSQL."),
    ("li", "Các đặc điểm chính của Entity Framework Core được sử dụng trong đề tài:"),
    ("b", "Code-first và migration: mỗi dịch vụ tự chạy migration của mình khi khởi động."),
    ("b", "Change tracking và Unit of Work: SaveChanges ghi mọi thay đổi (kể cả dòng outbox) trong một giao dịch."),
    ("b", "Khoá lạc quan bằng cột hệ thống xmin của PostgreSQL để chống ghi đè đồng thời; truy vấn SQL thô cho khoá dòng FOR UPDATE."),
    ("b", "Ánh xạ cột JSONB cho tập nhãn và nhãn đa hình."),
    ("h3", "2.4.3. Ocelot"),
    ("p", "Ocelot [6] là thư viện API Gateway mã nguồn mở cho .NET. Bảng định tuyến được khai báo trong file ocelot.json (đường dẫn "
          "ngoài, dịch vụ đích, phương thức, yêu cầu xác thực); Ocelot tích hợp với cơ chế xác thực của ASP.NET Core để kiểm tra JWT "
          "trước khi chuyển tiếp, và cho phép chèn middleware riêng của hệ thống (giới hạn tần suất, thu hồi phiên) vào pipeline."),
    ("h3", "2.4.4. Xác thực và phân quyền bằng JWT"),
    ("p", "JSON Web Token [19] là chuẩn mở để truyền thông tin xác thực dưới dạng chuỗi JSON đã ký số. Hệ thống phát access token "
          "sống 15 phút ký bằng thuật toán RS256: khoá riêng chỉ nằm ở identity-svc, khoá công khai được công bố qua tài liệu JWKS "
          "nên mọi dịch vụ tự kiểm tra chữ ký mà không phải hỏi lại identity-svc. Refresh token được xoay vòng mỗi lần làm mới; dùng "
          "lại một refresh token cũ bị coi là bị đánh cắp và cả phiên bị thu hồi."),
    ("li", "Các đặc điểm chính:"),
    ("b", "Xác thực (Authentication): đăng nhập bằng email hoặc username, xác thực hai lớp bằng mã TOTP, khoá ký RSA."),
    ("b", "Phân quyền dọc (RBAC): ba vai trò người thuê, người gán nhãn và quản trị viên nằm trong claim role (rút gọn link là chức năng của người gán nhãn)."),
    ("b", "Phân quyền ngang: quyền trên từng dự án kiểm tra theo bảng thành viên dự án, chống truy cập trái phép dữ liệu của người khác (BOLA)."),
    ("h3", "2.4.5. Ngôn ngữ Python và framework FastAPI"),
    ("p", "Python là ngôn ngữ có hệ sinh thái mạnh nhất cho xử lý dữ liệu và học máy. FastAPI [20] là framework xây dựng API hiệu năng "
          "cao trên chuẩn ASGI, khai báo kiểu dữ liệu bằng Pydantic và hỗ trợ lập trình bất đồng bộ (async/await). Đồ án dùng Python "
          "3.12 và FastAPI cho ba dịch vụ: quality-svc (chấm bài, uy tín, gian lận), ml-svc (nhúng câu, học mô hình gợi ý) và "
          "media-svc (phát file mẫu, tạo bản xem trước dùng chung)."),
    ("li", "Các đặc điểm chính của FastAPI:"),
    ("b", "Kiểm tra dữ liệu vào ra tự động theo kiểu khai báo, sinh tài liệu OpenAPI."),
    ("b", "Hỗ trợ bất đồng bộ đầy đủ, phù hợp với các worker đọc RabbitMQ (aio-pika) và cơ sở dữ liệu (SQLAlchemy, asyncpg)."),
    ("h3", "2.4.6. Các thư viện xử lý dữ liệu và học máy"),
    ("b", "*NumPy và scikit-learn*: tính toán hình học cho thuật toán gộp nhãn (IoU đa giác, bỏ phiếu từng điểm ảnh của mặt nạ); mô hình hồi quy logistic cho gợi ý dự án."),
    ("b", "*LightGBM* [21]: mô hình cây tăng cường gradient học xác suất người gán nhãn bắt đầu và làm đạt một dự án, dùng xếp hạng chợ dự án."),
    ("b", "*fastembed*: chạy mô hình nhúng câu đa ngôn ngữ trên CPU để chấm câu trả lời mở theo nghĩa."),
    ("b", "*OpenCV và ffmpeg*: tạo ảnh thu nhỏ và clip 15 giây làm bản xem trước dùng chung trên chợ dự án."),

    ("h2", "2.5. Cơ sở dữ liệu và lưu trữ"),
    ("h3", "2.5.1. PostgreSQL"),
    ("p", "PostgreSQL [23] là hệ quản trị cơ sở dữ liệu quan hệ mã nguồn mở, tuân thủ chuẩn SQL và nổi tiếng về độ tin cậy. Hệ thống "
          "dùng PostgreSQL 16 làm kho dữ liệu chính của mười một dịch vụ, mỗi dịch vụ một container riêng."),
    ("li", "Các đặc điểm chính của PostgreSQL được khai thác trong đề tài:"),
    ("b", "Giao dịch ACID, khoá dòng (SELECT … FOR UPDATE, SKIP LOCKED) và khoá tư vấn (advisory lock) để tránh xử lý trùng giữa nhiều worker."),
    ("b", "Kiểu JSONB lưu tập nhãn và nhãn đa hình; phân vùng HASH bảng mẫu và bảng nhãn theo dự án."),
    ("b", "Trigger chặn sửa, xoá lịch sử chuyển tiền của sổ cái; view kèm vai trò chỉ đọc để dịch vụ khác đọc dữ liệu được phép."),
    ("b", "Phần mở rộng pgvector lưu vector nhúng câu của ml-svc."),
    ("h3", "2.5.2. Redis"),
    ("p", "Redis [24] là kho dữ liệu khoá–giá trị lưu trên bộ nhớ, tốc độ truy xuất rất nhanh, hỗ trợ nhiều cấu trúc dữ liệu (string, "
          "hash, set, sorted set, stream, HyperLogLog) và thời gian sống cho từng khoá. Hệ thống dùng ba instance Redis tách biệt: bộ "
          "đếm giới hạn tần suất của gateway; phiên vượt link, mã token dùng một lần và chống trùng IP của gate-svc; bộ nhớ đệm feed "
          "gợi ý và hành vi người dùng của reco-svc."),
    ("h3", "2.5.3. ClickHouse"),
    ("p", "ClickHouse [25] là hệ quản trị cơ sở dữ liệu hướng cột, tối ưu cho truy vấn phân tích trên lượng dữ liệu lớn. Bảng lượt "
          "click của cổng vượt link chỉ ghi thêm hàng triệu dòng mỗi ngày và mọi truy vấn đều là thống kê theo thời gian, nên hệ thống "
          "lưu ở ClickHouse (bảng ReplacingMergeTree phân vùng theo tháng) thay vì PostgreSQL; hành vi người dùng trên chợ dự án dùng "
          "để học mô hình gợi ý cũng được lưu ở đây. Lịch sử request (mọi request người dùng gửi vào và mọi lần hệ thống gọi dịch vụ "
          "bên ngoài, giữ nguyên nội dung làm bằng chứng) và bảng thống kê theo ngày đã chốt cũng nằm ở đây. Hai bảng này chỉ được thêm: "
          "ClickHouse không có trigger, nên tài khoản của ứng dụng chỉ được cấp quyền đọc và thêm dòng, mọi lệnh sửa, xoá đều bị từ "
          "chối; lịch sử request tự hết hạn sau 30 ngày nhờ TTL của bảng, ClickHouse bỏ nguyên phần dữ liệu quá hạn chứ không xoá từng dòng."),
    ("h3", "2.5.4. MinIO"),
    ("p", "MinIO [26] là hệ thống lưu trữ đối tượng mã nguồn mở tương thích giao diện Amazon S3. Hệ thống lưu file mẫu (ảnh, âm thanh, "
          "video), file kết quả xuất, ảnh giấy tờ xác minh danh tính, ảnh đại diện và file mô hình học máy trong các bucket riêng. "
          "Client tải file lên thẳng MinIO bằng đường dẫn ký sẵn (presigned URL) nên dữ liệu lớn không đi qua các dịch vụ."),

    ("h2", "2.6. Công nghệ triển khai và vận hành"),
    ("h3", "2.6.1. Docker và Docker Compose"),
    ("p", "Docker [27] đóng gói ứng dụng cùng toàn bộ phụ thuộc thành image chạy được ở mọi môi trường; Docker Compose mô tả và khởi "
          "động một hệ thống nhiều container bằng một file cấu hình. Toàn bộ nền tảng – mười bốn dịch vụ ứng dụng cùng PostgreSQL, "
          "Redis, ClickHouse, RabbitMQ, Kafka, MinIO, Mailpit và bộ ELK – được dựng bằng một lệnh docker compose. Một Dockerfile chung build "
          "mọi dịch vụ .NET trong một bước, các dịch vụ Python có Dockerfile riêng."),
    ("h3", "2.6.2. Bộ công cụ ELK"),
    ("p", "Bộ công cụ Elastic [29] gồm Filebeat thu thập log từ các container, Elasticsearch lưu trữ và đánh chỉ mục, Kibana tìm kiếm và "
          "trực quan hoá. Mọi dịch vụ ghi log dạng JSON có kèm correlation ID, nhờ đó có thể lần theo một yêu cầu hoặc một sự kiện lỗi "
          "đi qua nhiều dịch vụ; thông điệp rơi vào hàng đợi lỗi cũng được ghi log mức Error để đội kỹ thuật tra cứu."),
    ("h3", "2.6.3. Kubernetes và Helm"),
    ("p", "Kubernetes [40] là nền tảng điều phối container. Người vận hành khai báo trạng thái mong muốn – mỗi dịch vụ chạy mấy bản, "
          "được dùng bao nhiêu CPU và bộ nhớ, kiểm tra sống bằng cách nào – và Kubernetes liên tục đưa hệ thống về trạng thái đó: khởi động lại "
          "container hỏng, dựng lại bản trên nút khác khi một nút chết, cập nhật phiên bản mới cuốn chiếu từng bản. Các khái niệm đồ án sử dụng:"),
    ("b", "*Pod* là đơn vị chạy nhỏ nhất (một container của dịch vụ); *Deployment* giữ đúng số pod của một dịch vụ và thực hiện cập nhật cuốn "
          "chiếu; *Service* cho các pod một tên và một địa chỉ chung để dịch vụ khác gọi tới; *Ingress* đưa yêu cầu từ ngoài cụm vào API Gateway."),
    ("b", "*Probe* kiểm tra sức khoẻ của pod: *startup* chờ dịch vụ khởi động xong, *liveness* hỏi \"tiến trình còn chạy không\" – không trả "
          "lời thì khởi động lại pod, *readiness* hỏi \"đã sẵn sàng nhận yêu cầu chưa\" – chưa thì pod bị rút khỏi danh sách nhận yêu cầu."),
    ("b", "*HorizontalPodAutoscaler (HPA)* tự tăng, giảm số bản theo mức dùng CPU; *PodDisruptionBudget* giữ tối thiểu một số bản luôn chạy "
          "khi nút được bảo trì."),
    ("p", "Helm [41] đóng gói các bản khai báo Kubernetes thành *chart* có tham số. Đồ án dùng một chart chung cho mười ba dịch vụ (trừ trợ lý trò chuyện, vốn cần máy có GPU), mỗi dịch vụ "
          "một file giá trị riêng (cổng, số bản, giới hạn tài nguyên, biến môi trường). Cụm chạy trên máy cá nhân bằng kind (Kubernetes in Docker), "
          "mỗi nút của cụm là một container."),
    ("h3", "2.6.4. Prometheus, Grafana và OpenTelemetry"),
    ("p", "Giám sát một hệ thống phân tán dựa trên ba loại tín hiệu: *số liệu* (metrics) cho biết hệ thống có khoẻ không, *dấu vết* (traces) cho biết "
          "một yêu cầu đã đi qua những dịch vụ nào và chậm hay hỏng ở bước nào, *log* cho biết bên trong mỗi bước đã xảy ra chuyện gì."),
    ("p", "Prometheus [42] là cơ sở dữ liệu chuỗi thời gian theo mô hình *kéo*: mỗi dịch vụ mở một địa chỉ /metrics chứa giá trị hiện tại của các bộ "
          "đếm và đồng hồ đo; Prometheus định kỳ đọc, lưu mỗi giá trị kèm thời điểm và các nhãn (tên dịch vụ, kết quả…), đồng thời tính các luật "
          "cảnh báo; Alertmanager gom nhóm cảnh báo, chống gửi trùng và gửi thông báo. Grafana [44] dựng bảng theo dõi từ nhiều nguồn dữ liệu."),
    ("p", "OpenTelemetry [43] là chuẩn mở để sinh số liệu và dấu vết, không phụ thuộc nơi lưu. Một dấu vết gồm nhiều *span* có chung mã vết; mã này "
          "được truyền giữa các dịch vụ qua tiêu đề traceparent theo chuẩn W3C Trace Context, cả qua lời gọi HTTP, gRPC lẫn tin nhắn RabbitMQ, Kafka. "
          "Dấu vết được gửi về OpenTelemetry Collector để lọc, rồi lưu ở Grafana Tempo [44]."),
    ("p", "*Mục tiêu mức dịch vụ* (Service Level Objective – SLO) [45] đặt ra tỉ lệ yêu cầu thành công phải đạt trong một khoảng thời gian, ví dụ 99,5 % "
          "lượt nộp bài trong ba ngày. Phần còn lại (0,5 %) là *ngân sách lỗi*. Thay vì báo động mỗi khi tỉ lệ lỗi vượt một ngưỡng tức thời, hệ thống "
          "cảnh báo theo *tốc độ tiêu hao ngân sách* đo trên đồng thời một cửa sổ dài và một cửa sổ ngắn: lỗi kéo dài thì báo, lỗi thoáng qua thì "
          "không, nhờ đó giảm báo động giả."),

    ("h2", "2.7. Cơ sở lý thuyết về đảm bảo chất lượng nhãn"),
    ("h3", "2.7.1. Gộp nhãn theo đa số và câu hỏi vàng"),
    ("p", "Khi một mẫu được nhiều người gán nhãn độc lập, nhãn cuối được chọn theo đa số (majority vote): với công cụ phân loại là lớp "
          "được quá nửa số người chọn; với công cụ hình học, các khung hoặc đa giác của nhiều người được ghép cặp theo IoU rồi lấy kết "
          "quả đại diện; với chép lời, độ giống được đo bằng tỉ lệ lỗi ký tự CER; với câu trả lời mở, độ giống được đo bằng cosine giữa "
          "các vector nhúng câu. Câu hỏi vàng là câu đã biết đáp án, được trộn lẫn vào bài để người làm không phân biệt được; sai câu "
          "vàng là dấu hiệu làm ẩu hoặc gian lận."),
    ("p", "Hệ thống chấm mỗi bài làm theo công thức: tỉ lệ giống = ⌊100 × số câu giống đa số / số câu so được⌋; bài **đạt** khi tỉ lệ "
          "giống không nhỏ hơn ngưỡng t do người thuê chọn và trả lời đúng hết câu vàng kiểm tra. Khi dự án có ít hơn ba bài nộp, "
          "khái niệm đa số không còn ý nghĩa thống kê nên chỉ xét câu vàng."),
    ("h3", "2.7.2. Điểm uy tín của người gán nhãn"),
    ("p", "Mỗi người gán nhãn có một điểm uy tín thang 0–100, cập nhật dần sau mỗi bài được chấm bằng trung bình trượt có hệ số "
          "(exponential moving average). Trước hết tính điểm của riêng bài vừa chấm từ hai nguồn bằng chứng: tỉ lệ đúng câu vàng "
          "(đo trực tiếp) và tỉ lệ câu giống đa số; điểm bài = 100 × (w × tỉ lệ câu vàng + (1 − w) × tỉ lệ giống đa số) với w = 0,6, "
          "thiếu một nguồn thì dùng nguồn còn lại. Câu bỏ trống được tính là không giống đa số, nên bỏ qua câu khó không làm tăng điểm."),
    ("p", "Sau đó điểm mới = (1 − α) × điểm cũ + α × điểm bài; người mới bắt đầu từ điểm khởi đầu 70. Hệ số α phụ thuộc số câu được "
          "tính trong bài (câu vàng cộng câu so được với đa số): bài dưới 10 câu α = 0,1, từ 10 câu α = 0,2, từ 50 câu α = 0,3. Bài ít "
          "câu cho kết quả kém tin cậy nên chỉ kéo điểm một chút; bài nhiều câu kéo mạnh hơn; bài gần đây nặng hơn bài cũ nên điểm phản "
          "ánh phong độ hiện tại. Cách cập nhật này chỉ cần điểm cũ và kết quả của bài vừa chấm, không phải đọc lại toàn bộ lịch sử bài "
          "làm. Trọng số w, điểm khởi đầu, ba hệ số α và hai mốc số câu là cài đặt hệ thống quản trị viên chỉnh được."),
    ("h3", "2.7.3. Các mô hình đã cân nhắc nhưng không dùng"),
    ("p", "Mô hình Dawid–Skene [30] ước lượng đồng thời nhãn đúng của từng mẫu và ma trận nhầm lẫn của từng người gán nhãn bằng thuật "
          "toán Expectation–Maximization; thư viện Crowd-Kit [22] có sẵn cài đặt. Hệ số Krippendorff's alpha [31] α = 1 − Do / De đo mức "
          "đồng thuận đã trừ phần trùng hợp ngẫu nhiên. Đồ án đã cài đặt thử cả hai cùng Fleiss' kappa và STAPLE, sau đó bỏ khỏi bản "
          "cuối vì: (1) chúng không ảnh hưởng tới việc chấm và trả thưởng, chỉ để báo cáo; (2) Dawid–Skene chỉ áp dụng cho công cụ chọn "
          "một giá trị và cần mỗi người có đủ nhãn mới ước lượng ổn định, trong khi một bài làm thường ngắn; (3) các con số này khó "
          "giải thích cho người thuê và người gán nhãn so với tỉ lệ câu có đa số, tỉ lệ đúng câu vàng và tỉ lệ giống đa số."),

    ("h2", "2.8. Cơ sở lý thuyết về hệ gợi ý"),
    ("p", "Chợ dự án của nền tảng có thể có hàng nghìn dự án đang mở cùng lúc, trong khi mỗi người gán nhãn chỉ lướt qua vài chục "
          "thẻ trong một lần mở ứng dụng. Hệ gợi ý (recommender system) [35] có nhiệm vụ chọn và xếp thứ tự những dự án mà người đó "
          "nhiều khả năng muốn làm và làm được nhất. Mục này trình bày các khái niệm nền mà thiết kế ở Chương 3 dựa vào."),

    ("h3", "2.8.1. Kiến trúc nhiều tầng của hệ gợi ý"),
    ("p", "Các hệ gợi ý lớn (video, thương mại điện tử, mạng xã hội) đều tổ chức theo nhiều tầng có chi phí tăng dần và số ứng viên "
          "giảm dần [36]:"),
    ("b", "**Lấy ứng viên** (candidate generation): từ hàng triệu mục chọn nhanh vài trăm mục có liên quan bằng các phép rẻ – lọc theo "
          "điều kiện, chỉ mục ngược, tìm láng giềng gần trên vector nhúng."),
    ("b", "**Xếp hạng** (ranking): với từng ứng viên tính một vector đặc trưng của cặp (người, mục) và cho mô hình dự đoán xác suất "
          "người đó sẽ tương tác; mỗi ứng viên tốn vài micro giây đến vài mili giây."),
    ("b", "**Xếp lại** (re-ranking): áp các luật về sự đa dạng, công bằng giữa các bên cung cấp, chèn mục khám phá, loại mục trùng."),
    ("p", "Với vài nghìn dự án đang mở, tầng lấy ứng viên chỉ cần lọc theo điều kiện trên dữ liệu đã nạp sẵn trong bộ nhớ; khi số dự "
          "án mở tăng lên hàng chục nghìn, tầng này mới cần chỉ mục hoặc tìm láng giềng gần."),

    ("h3", "2.8.2. Lọc theo nội dung, lọc cộng tác và lai"),
    ("p", "**Lọc theo nội dung** (content-based filtering) mô tả mỗi mục bằng thuộc tính (ở đây là lĩnh vực, ngôn ngữ, loại dữ liệu, "
          "loại công cụ) và mỗi người bằng mức ưa thích từng thuộc tính học từ hành vi; mục mới có thuộc tính là gợi ý được ngay. "
          "**Lọc cộng tác** (collaborative filtering) dựa vào ma trận tương tác người × mục: hai người từng thích giống nhau thì "
          "mục người này thích được gợi ý cho người kia; phương pháp phổ biến là phân rã ma trận thành hai ma trận nhân tố ẩn. "
          "**Lai** (hybrid) kết hợp cả hai."),
    ("p", "Lọc cộng tác không hợp với chợ dự án gán nhãn vì ba lý do: (1) **mục sống ngắn** – một dự án chỉ mở vài ngày đến vài tuần "
          "rồi đóng, nên phần lớn thời gian sống của nó rơi vào giai đoạn chưa có tương tác (khởi đầu lạnh – cold start); (2) **mỗi "
          "người làm một dự án nhiều nhất một lần**, nên không thể gợi ý lại mục đã tương tác như video hay bài hát; (3) ma trận rất "
          "thưa. Thuộc tính của dự án thì luôn có từ lúc tạo. Vì vậy hệ thống dùng lọc theo nội dung, thêm các tín hiệu về chính dự án "
          "(thưởng, số suất, độ cạnh tranh, tỉ lệ người thấy rồi bắt đầu làm)."),

    ("h3", "2.8.3. Mô hình Beta–Bernoulli và quên dần"),
    ("p", "Mức ưa thích một thuộc tính được mô hình hoá như xác suất θ để người đó phản hồi tích cực khi gặp mục có thuộc tính ấy – "
          "một phép thử Bernoulli. Phân phối Beta(α, β) là tiên nghiệm liên hợp của Bernoulli: quan sát thêm s lần tích cực và f lần "
          "tiêu cực thì hậu nghiệm là Beta(α + s, β + f), nên cập nhật chỉ là cộng hai bộ đếm. Kỳ vọng hậu nghiệm"),
    ("ct", "E[θ] = (α + s) / (α + β + s + f)"),
    ("p", "là ước lượng mức ưa thích. Với tiên nghiệm Beta(1, 1) (phân phối đều), thuộc tính chưa có tín hiệu nào có mức ưa thích 0,5; "
          "thuộc tính có 3 tín hiệu tích cực, 0 tiêu cực có mức (1 + 3) / (2 + 3) = 0,8 – thấp hơn 1,0 vì ba lần quan sát chưa đủ chắc "
          "chắn. Tín hiệu không nhất thiết là số nguyên: hành vi yếu (lướt qua một thẻ) cộng một lượng nhỏ, hành vi mạnh (làm đạt một "
          "bài) cộng một lượng lớn."),
    ("p", "Sở thích thay đổi theo thời gian, nên tín hiệu cũ phải nhẹ dần. **Quên dần theo chu kỳ bán rã** (exponential decay) nhân "
          "mọi bộ đếm với 0,5^(Δt / T) trước mỗi lần cộng, với Δt là thời gian từ lần cập nhật trước và T là chu kỳ bán rã: tín hiệu "
          "cách đây T ngày nặng bằng một nửa tín hiệu hôm nay. Vì phép nhân này đều trên mọi bộ đếm của một người, chỉ cần lưu **một** "
          "mốc cập nhật cho cả hồ sơ thay vì một mốc cho mỗi thuộc tính."),

    ("h3", "2.8.4. Xếp theo giá trị kỳ vọng"),
    ("p", "Xếp theo xác suất bấm (click-through rate) thuần tuý dễ đẩy lên các mục hấp dẫn nhưng ít giá trị. Trong chợ lao động, "
          "điều người làm thật sự quan tâm là **thu nhập kỳ vọng trên mỗi phút công sức**. Nếu một dự án trả thưởng R cho bài đạt, "
          "người làm đạt với xác suất P(đạt), lọt vào số suất thưởng còn lại với xác suất P(lọt suất) và mất khoảng m phút, thì "
          "giá trị kỳ vọng của một phút làm là R × P(đạt) × P(lọt suất) / m. Nhân thêm P(bắt đầu | thấy thẻ) để ưu tiên dự án người "
          "đó thật sự muốn làm, ta được một điểm xếp hạng có ý nghĩa kinh tế rõ ràng và giải thích được cho người dùng (\"kiếm tốt\", "
          "\"hợp sở thích\", \"hay đạt\", \"làm nhanh\")."),

    ("h3", "2.8.5. Hồi quy logistic, LightGBM và độ đo AUC"),
    ("p", "Hai xác suất P(bắt đầu | thấy) và P(đạt | đã bắt đầu) là bài toán phân loại nhị phân trên vector đặc trưng x. **Hồi quy "
          "logistic** dự đoán P = σ(w·x + b) với σ(z) = 1 / (1 + e^(−z)); mô hình ít tham số, học nhanh, ổn định khi ít dữ liệu và "
          "trọng số đọc được (dấu hiệu nào làm tăng, dấu hiệu nào làm giảm xác suất). **Gradient boosting trên cây quyết định** cộng "
          "dồn nhiều cây nhỏ, mỗi cây sửa phần sai của các cây trước; LightGBM [21] là cài đặt nhanh nhờ chia giá trị đặc trưng thành "
          "các ô (histogram) và mọc cây theo lá. Cây bắt được tương tác phi tuyến giữa đặc trưng (ví dụ thưởng cao chỉ hấp dẫn khi số "
          "câu vừa phải) nhưng cần nhiều dữ liệu hơn và dễ học thuộc khi dữ liệu ít."),
    ("p", "Mô hình được so bằng **AUC** – diện tích dưới đường ROC [39], bằng xác suất mô hình cho một mẫu dương ngẫu nhiên điểm cao "
          "hơn một mẫu âm ngẫu nhiên. AUC = 0,5 là đoán ngẫu nhiên, 1,0 là xếp đúng hoàn toàn. AUC chỉ phụ thuộc thứ tự, không phụ "
          "thuộc tỉ lệ mẫu dương, nên hợp với dữ liệu lệch như \"thấy → bắt đầu\" (thường chỉ vài phần trăm). Dữ liệu kiểm tra phải "
          "chia **theo thời gian** (học trên quá khứ, kiểm trên giai đoạn sau) để không lấy thông tin tương lai."),

    ("h3", "2.8.6. Khai thác và khám phá"),
    ("p", "Một hệ chỉ gợi ý mục có điểm cao nhất (khai thác – exploitation) sẽ không bao giờ thu được tín hiệu về mục mới hoặc loại "
          "việc người đó chưa thử, nên điểm của chúng mãi thấp – vòng lặp tự củng cố. Bài toán cân bằng với **khám phá** (exploration) "
          "được nghiên cứu dưới dạng multi-armed bandit; các chiến lược phổ biến là ε-greedy (một tỉ lệ ε lượt chọn ngẫu nhiên), UCB "
          "(cộng thêm một khoảng tin cậy cho mục ít quan sát) và Thompson sampling (rút ngẫu nhiên từ hậu nghiệm Beta). Hệ thống dùng "
          "biến thể đơn giản của ε-greedy có kiểm soát vị trí: cứ K thẻ có một thẻ khám phá, cộng hệ số ưu tiên cho dự án mới tới khi "
          "đủ số người đã thấy."),

    ("h3", "2.8.7. Thử nghiệm A/B và kiểm định hai tỉ lệ"),
    ("p", "Một mô hình tốt hơn trên dữ liệu cũ chưa chắc tốt hơn khi chạy thật, vì dữ liệu cũ được sinh ra bởi chính cách xếp cũ. "
          "Thử nghiệm A/B [38] chia ngẫu nhiên người dùng thành nhóm đối chứng (cách cũ) và nhóm thử (cách mới), rồi so một chỉ số "
          "mục tiêu – ở đây là tỉ lệ \"thấy thẻ → bắt đầu làm trong 24 giờ\". Với n₁, n₂ lượt thấy và tỉ lệ p₁, p₂, kiểm định z hai "
          "tỉ lệ dùng tỉ lệ gộp p̂ = (x₁ + x₂) / (n₁ + n₂):"),
    ("ct", "z = (p₂ − p₁) / √( p̂ (1 − p̂) (1/n₁ + 1/n₂) )"),
    ("p", "|z| > 1,96 nghĩa là chênh lệch có ý nghĩa ở mức 5 %. Chia nhóm bằng băm mã người dùng giữ mỗi người luôn ở một nhóm, "
          "tránh trải nghiệm đổi qua đổi lại."),

    ("h3", "2.8.8. HyperLogLog và kho đặc trưng"),
    ("p", "Để biết một dự án đã được bao nhiêu người **khác nhau** thấy, đếm chính xác cần lưu tập mã người – bộ nhớ tăng theo số "
          "người. **HyperLogLog** [37] ước lượng số phần tử khác nhau bằng cách băm từng phần tử và ghi nhận độ dài dãy bit 0 đầu "
          "tiên dài nhất trong mỗi ô; với 12 KB bộ nhớ, sai số chuẩn khoảng 0,81 % bất kể có bao nhiêu phần tử. Redis có sẵn cấu "
          "trúc này (PFADD, PFCOUNT)."),
    ("p", "**Kho đặc trưng** (feature store) là tầng lưu các đặc trưng đã tính sẵn của từng thực thể để mô hình đọc khi phục vụ, theo "
          "nguyên tắc đọc một khoá trả đủ dữ liệu cần thiết. Hồ sơ sở thích của mỗi người gán nhãn được lưu theo đúng nguyên tắc "
          "này: một dòng duy nhất mỗi người, các bộ đếm đóng gói nhị phân, cache trong Redis dưới dạng một chuỗi byte."),

    ("h2", "2.9. Cơ sở lý thuyết về trợ lý dùng mô hình ngôn ngữ lớn"),
    ("p", "Nền tảng có nhiều trang và nhiều quy tắc nghiệp vụ (ký quỹ, chấm điểm, cấp độ, rút tiền); người dùng mới thường không biết "
          "tìm thông tin ở đâu. Trợ lý trò chuyện trả lời câu hỏi bằng ngôn ngữ tự nhiên, đọc đúng dữ liệu của người hỏi và dẫn họ tới "
          "trang cần thao tác. Mục này trình bày các khái niệm dùng để xây dựng trợ lý ở mục 3.3."),

    ("h3", "2.9.1. Mô hình ngôn ngữ lớn"),
    ("p", "Mô hình ngôn ngữ lớn (Large Language Model – LLM) là mạng nơ-ron kiến trúc Transformer [46] được huấn luyện trên lượng văn "
          "bản rất lớn để dự đoán **token** (mẩu từ) tiếp theo của một chuỗi. Câu trả lời được sinh lần lượt từng token, mỗi token "
          "mới dựa trên toàn bộ các token trước đó. Khi đủ lớn, mô hình làm được nhiều việc chỉ nhờ lời dặn và vài ví dụ trong câu "
          "hỏi mà không cần huấn luyện lại [47]. Các khái niệm đồ án sử dụng:"),
    ("b", "*Cửa sổ ngữ cảnh* (context window): số token tối đa mô hình đọc được trong một lần gọi, gồm lời dặn, lịch sử trò chuyện, "
          "kết quả công cụ và câu trả lời. Cửa sổ càng lớn thì càng tốn bộ nhớ và chạy càng chậm, nên chỉ đưa vào những gì cần cho câu hỏi."),
    ("b", "*Lời dặn hệ thống* (system prompt): đoạn văn đặt ở đầu mỗi lần gọi, quy định vai trò, phạm vi và cách trả lời. Mô hình "
          "không nhớ gì giữa các lần gọi, nên lời dặn và các tin gần nhất phải được gửi lại mỗi lần."),
    ("b", "*Ảo giác* (hallucination): mô hình có thể viết ra số liệu hoặc chức năng không có thật mà vẫn trôi chảy. Cách hạn chế là "
          "bắt mô hình lấy số liệu từ công cụ thay vì tự nhớ, và dặn rõ những gì không được tự suy ra (ví dụ không tự cộng trừ tiền)."),

    ("h3", "2.9.2. Gọi công cụ"),
    ("p", "**Gọi công cụ** (tool calling, function calling) cho phép mô hình yêu cầu chương trình chạy một hàm thay vì trả lời ngay. "
          "Chương trình gửi kèm danh sách công cụ, mỗi công cụ gồm tên, mô tả và lược đồ JSON của tham số; mô hình trả về tên công "
          "cụ cùng tham số, chương trình chạy hàm rồi gửi kết quả lại cho mô hình để viết câu trả lời. Vòng này có thể lặp vài lần "
          "trong một câu hỏi, xen kẽ suy luận và hành động như trong ReAct [48]; Toolformer [49] cho thấy mô hình học được khi nào nên "
          "gọi công cụ. Giao thức gọi công cụ của API chat completions theo chuẩn OpenAI [51] được nhiều máy chủ mô hình hỗ trợ, nhờ "
          "đó đổi mô hình hoặc máy chủ mà không phải sửa mã."),
    ("p", "Vì chính chương trình chạy công cụ, quyền truy cập dữ liệu nằm ở chương trình chứ không ở mô hình: mỗi vai chỉ được cấp "
          "những công cụ của vai đó, công cụ gọi API bằng chính token của người hỏi, và kết quả được lọc bỏ các trường riêng tư trước "
          "khi đưa cho mô hình. Mô hình có viết sai tham số thì cũng chỉ đọc được những gì người hỏi vốn được xem."),

    ("h3", "2.9.3. Đưa tri thức vào câu trả lời"),
    ("p", "Mô hình không biết gì về nghiệp vụ riêng của nền tảng, nên tri thức phải được đưa vào ngữ cảnh. Cách phổ biến là sinh "
          "tăng cường truy xuất (Retrieval-Augmented Generation – RAG) [50]: chia tài liệu thành đoạn, tính vector nhúng cho từng "
          "đoạn, khi có câu hỏi thì tìm các đoạn gần nhất theo vector rồi đưa vào ngữ cảnh. RAG hợp với kho tài liệu lớn và tự do, "
          "nhưng cần thêm mô hình nhúng và kho vector."),
    ("p", "Tri thức của nền tảng nhỏ và có cấu trúc sẵn theo **vai** và **trang**: mỗi trang có mục đích, các thao tác chính và quy "
          "tắc liên quan. Vì vậy đồ án chọn cách tra cứu xác định thay cho tìm theo vector: đường dẫn trang người dùng đang đứng "
          "được khớp với mẫu đường dẫn trong tệp tri thức của vai (mẫu dài nhất thắng), phần tri thức của trang đó được đặt vào lời "
          "dặn, các trang khác được đọc qua một công cụ khi mô hình cần. Cách này không tốn thêm mô hình nhúng, luôn cho cùng kết quả "
          "với cùng trang, và không thể lấy nhầm tri thức của vai khác."),

    ("h3", "2.9.4. Chạy mô hình trên máy chủ riêng"),
    ("p", "Mô hình có thể dùng qua API của nhà cung cấp hoặc chạy trên máy chủ riêng. Chạy riêng giữ dữ liệu người dùng trong hệ "
          "thống và không tốn phí theo token, đổi lại phải có máy đủ bộ nhớ. Để mô hình vừa bộ nhớ, trọng số được **lượng tử hoá** "
          "(quantization) từ 16 bit xuống khoảng 4 – 8 bit, chấp nhận giảm chất lượng một chút; llama.cpp [53] là thư viện suy luận "
          "phổ biến cho mô hình lượng tử hoá, chia các lớp của mô hình giữa GPU và CPU khi GPU không đủ bộ nhớ."),
    ("p", "**Ollama** [52] đóng gói llama.cpp thành một máy chủ có API chuẩn OpenAI, tự tải mô hình và giữ mô hình trong bộ nhớ một "
          "khoảng thời gian (keep-alive) sau lần gọi cuối. Lần gọi đầu tiên phải nạp mô hình từ ổ đĩa nên chậm hơn hẳn các lần sau; "
          "cách khắc phục là nạp sẵn mô hình khi khởi động và gọi nhắc định kỳ để mô hình không bị giải phóng. Khi phục vụ nhiều người "
          "cùng lúc trên máy chủ GPU, vLLM [54] quản lý bộ nhớ đệm khoá – giá trị theo trang (PagedAttention) và gộp nhiều yêu cầu "
          "vào một lượt tính, cho thông lượng cao hơn nhiều; vLLM cũng có API chuẩn OpenAI nên có thể thay Ollama mà không sửa mã."),

    ("h2", "2.10. Kết luận chương"),
    ("p", "Chương 2 đã trình bày các cơ sở lý thuyết và công nghệ để xây dựng nền tảng gán nhãn dữ liệu cộng đồng theo kiến trúc "
          "microservice. Đầu tiên là kiến trúc microservice cùng các thành phần và mẫu thiết kế được áp dụng: API Gateway, cơ sở dữ "
          "liệu riêng cho từng dịch vụ, Transactional Outbox, Idempotent Consumer, Saga và khám phá dịch vụ. Tiếp đó là cơ sở lý thuyết "
          "về giao tiếp giữa các dịch vụ: đồng bộ và bất đồng bộ, ba mức đảm bảo giao nhận, các kênh REST, gRPC, RabbitMQ, Kafka, Redis "
          "Stream cùng bảng so sánh và bốn câu hỏi dùng để chọn kênh cho từng cặp dịch vụ."),
    ("p", "Tiếp theo, chương đã giới thiệu các công nghệ frontend (HTML, CSS, Tailwind CSS, TypeScript, React, Next.js, shadcn/ui, Konva), "
          "ứng dụng Android (Kotlin, MVVM, Retrofit, OkHttp, Media3) và backend (C#, .NET 10, ASP.NET Core, Entity Framework Core, Ocelot, JWT, Python, FastAPI cùng các thư viện học máy). So với "
          "một hệ thống thông thường, đồ án sử dụng thêm nhiều loại kho dữ liệu theo đúng đặc điểm truy cập (PostgreSQL, Redis, "
          "ClickHouse, MinIO), các công cụ triển khai và vận hành (Docker, Kubernetes, Helm, ELK, Prometheus, Grafana, OpenTelemetry). "
          "Cuối cùng là cơ sở lý thuyết về đảm bảo chất lượng nhãn (gộp đa số, câu hỏi vàng, điểm uy tín trung bình trượt, các mô "
          "hình đã cân nhắc) và về hệ gợi ý (kiến trúc nhiều tầng, lọc theo nội dung, Beta–Bernoulli và quên dần, xếp theo giá trị "
          "kỳ vọng, logistic / LightGBM / AUC, khai thác – khám phá, A/B, HyperLogLog) và về trợ lý dùng mô hình ngôn ngữ lớn (gọi "
          "công cụ, đưa tri thức vào ngữ cảnh, chạy mô hình trên máy chủ riêng). Đây là nền tảng để phân tích, thiết kế và cài đặt hệ thống ở chương tiếp theo."),
]
