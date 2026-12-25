# Bài thuyết trình bảo vệ đồ án (khoảng 11–12 phút)

Dành cho người thuyết trình. Mỗi mục là lời nói của đúng một slide, theo thứ tự trong deck 16 slide. Cùng nội dung này nằm trong ghi chú người nói của từng slide.

- Tổng cộng khoảng 2043 chữ, nói với tốc độ 170 chữ mỗi phút thì mất khoảng **12:01**. Nói chậm hơn thì dài hơn; nếu cần rút còn 11 phút, bỏ bớt ví dụ ở slide 8 và 9.
- Mốc thời gian ở đầu mỗi slide là thời điểm nên bắt đầu nói slide đó.
- Con số ghi bằng chữ để dễ đọc thành tiếng. Các ngưỡng gian lận là ví dụ mặc định, quản trị viên chỉnh được.
- Sau slide 16 là video demo.

## Slide 1. Trang bìa

*47 chữ · khoảng 17 giây · mốc 0:00*

Kính thưa hội đồng, nhóm em xin trình bày đồ án "Xây dựng nền tảng quản lý và gán nhãn dữ liệu phân tán cho cộng đồng người dùng". Phần trình bày kéo dài khoảng mười hai phút, sau đó là video demo các chức năng chính.

## Slide 2. Bài toán

*100 chữ · khoảng 35 giây · mốc 0:17*

Mô hình trí tuệ nhân tạo nào cũng cần dữ liệu đã được gán nhãn: ảnh được khoanh vật thể, câu văn được phân loại, đoạn âm thanh được chép lời. Việc này tốn rất nhiều công sức, nên cách phổ biến là chia nhỏ ra cho đông người cùng làm, gọi là gán nhãn cộng đồng.

Nhưng khi người làm không quen biết nhau thì phát sinh ba bài toán: phải có đủ người làm, phải bảo đảm chất lượng nhãn, và phải trả tiền công bằng. Đồ án của nhóm em giải quyết cả ba bài toán này.

## Slide 3. Khảo sát thị trường và lý do làm đồ án

*129 chữ · khoảng 46 giây · mốc 0:52*

Để xem thị trường đã giải quyết ba bài toán đó đến đâu, nhóm em khảo sát bốn nền tảng phổ biến.

MTurk và Toloka có sẵn rất nhiều người làm và có trả tiền, nhưng hướng tới thị trường nước ngoài, thanh toán ở Việt Nam bất tiện. Label Studio và CVAT có công cụ gán nhãn rất mạnh, mã nguồn mở, nhưng chỉ là công cụ: không có người làm, không có cơ chế trả tiền.

Nhìn vào bảng, cột cuối cùng của đồ án là cột duy nhất có đủ: người làm, trả tiền, công cụ mạnh, chấm chất lượng tự động, thanh toán trong nước, và thu thêm nhãn từ mạng xã hội. Đó cũng chính là lý do nhóm em làm đồ án này.

## Slide 4. Ba vai trong hệ thống

*94 chữ · khoảng 33 giây · mốc 1:37*

Sang phần hai, nghiệp vụ và các thuật toán cốt lõi.

Hệ thống có ba vai. Người thuê tạo dự án, tải dữ liệu lên, đặt mức thưởng và nhận lại dữ liệu đã gán nhãn. Người gán nhãn lướt chợ dự án được gợi ý riêng cho mình, nhận bài, làm bài và nhận thưởng; ngoài ra còn có thể rút gọn link để kiếm thêm. Quản trị viên duyệt dự án và lệnh rút tiền, xử lý gian lận và chỉnh các tham số vận hành ngay khi hệ thống đang chạy.

## Slide 5. Bốn loại dữ liệu, mười hai công cụ

*125 chữ · khoảng 44 giây · mốc 2:11*

Về dữ liệu, nền tảng hỗ trợ bốn loại: ảnh, văn bản, âm thanh và video, với mười hai công cụ gán nhãn.

Ba công cụ dùng cho mọi loại dữ liệu là phân loại, trả lời mở và nhập số. Với ảnh có khung chữ nhật, đa giác, điểm mốc, đường gấp khúc và mặt nạ. Văn bản có đánh dấu thực thể, ví dụ bôi đen tên người, địa danh, tổ chức. Âm thanh và video có chép lời và đánh dấu đoạn thời gian; riêng video có thêm theo dõi đối tượng qua các khung hình.

Một câu hỏi có thể kết hợp nhiều công cụ, và công cụ nào cũng được chấm tự động, em sẽ nói ở các slide sau.

## Slide 6. Cổng vượt link

*123 chữ · khoảng 43 giây · mốc 2:55*

Đây là cơ chế giúp thu thêm nhãn từ mạng xã hội. Người gán nhãn rút gọn một đường link bất kỳ rồi chia sẻ đi.

Khi khách mở link, trang đếm ngược tám giây, rồi khách phải trả lời một bài rất ngắn gồm một vài câu cần gán nhãn, kèm một câu vàng, tức là câu đã biết đáp án, cùng bước xác minh chống bot. Trả lời đúng câu vàng thì mới mở được link đích. Sai thì nhận một bộ câu khác, và sai ba lần liên tiếp thì địa chỉ IP bị chặn hai mươi bốn giờ.

Nhờ vậy người chia sẻ có thu nhập, người thuê có thêm nhãn, còn khách chỉ phải làm một bài ngắn.

## Slide 7. Ký quỹ và trả thưởng

*163 chữ · khoảng 58 giây · mốc 3:38*

Về tiền. Khi người thuê bấm Đăng, hệ thống giữ ngay tiền thưởng cộng ba mươi phần trăm phí nền tảng vào một tài khoản ký quỹ riêng của dự án; ví không đủ thì dự án quay về bản nháp. Quản trị viên duyệt xong thì dự án lên chợ.

Hết hạn, hệ thống chấm toàn bộ một lần. Các suất thưởng được trao cho những bài đạt, ưu tiên bài có tỉ lệ giống đa số cao nhất; phần ký quỹ còn dư hoàn lại cho người thuê.

Với cổng link, mỗi nhãn của khách có đơn giá một nghìn đồng, người chia sẻ nhận trọn; một lượt gồm hai nhãn nên được hai nghìn đồng. Người thuê trả một nghìn ba trăm đồng mỗi nhãn, trong đó ba trăm là phí nền tảng. Mỗi địa chỉ IP chỉ được tính tiền một lần cho mỗi link trong hai mươi bốn giờ, và chủ link tự vượt thì không được tính.

## Slide 8. Chấm theo đa số và câu vàng

*136 chữ · khoảng 48 giây · mốc 4:36*

Bây giờ là cách chấm. Khi dự án đóng, với từng câu, hệ thống gộp câu trả lời của mọi người để tìm đáp án đa số. Câu đó phải có ít nhất hai người trả lời và một đáp án chiếm quá nửa, nếu không thì không tính cho ai.

Mỗi bài có một tỉ lệ giống đa số, bằng số câu giống chia cho số câu so được; câu bỏ trống tính là khác. Bài chỉ đạt khi tỉ lệ từ ngưỡng của dự án, mặc định tám mươi phần trăm, và đúng hết các câu vàng.

Trong ví dụ này, Bình và Hà giống đa số hai trên ba câu nên trượt; Cường giống hết nhưng sai câu vàng nên cũng trượt. Dự án dưới ba bài nộp thì chỉ xét câu vàng.

## Slide 9. Đo độ "giống" theo công cụ

*134 chữ · khoảng 47 giây · mốc 5:24*

Chữ "giống" được đo khác nhau theo từng công cụ. Phân loại thì chỉ cần trùng lớp.

Với khung chữ nhật, đa giác hay mặt nạ, hệ thống dùng IoU, tức diện tích phần chung chia cho diện tích phần hợp của hai hình; ngưỡng mặc định là một nửa. Đoạn thời gian và theo dõi đối tượng cũng vậy. Điểm mốc so khoảng cách, cho phép lệch tới hai phần trăm đường chéo ảnh. Chép lời đo tỉ lệ lỗi ký tự, tối đa mười phần trăm.

Trả lời mở thì so theo nghĩa: dịch vụ học máy biến câu thành vector rồi đo độ tương đồng cosine, nên hai câu cùng nghĩa dù khác chữ vẫn khớp. Câu vàng cũng dùng đúng các ngưỡng này, và quản trị viên chỉnh được chúng.

## Slide 10. Gian lận, uy tín và cấp độ

*193 chữ · khoảng 68 giây · mốc 6:11*

Hệ thống kiểm soát người làm bằng ba lớp.

Thứ nhất là gian lận. Mỗi bài nộp được xét hai dấu hiệu. Một là làm quá nhanh: số giây mỗi câu thấp hơn hẳn trung vị của các bài khác trong cùng dự án, nên ngưỡng tự thích nghi theo độ khó. Hai là từ ba tài khoản trở lên dùng chung một IP hoặc thiết bị trong hai mươi bốn giờ; các ngưỡng này chỉ là ví dụ. Hệ thống không tự khoá ai, chỉ mở hồ sơ kèm bằng chứng để quản trị viên quyết định, tránh khoá oan.

Thứ hai là điểm uy tín. Người mới bắt đầu ở bảy mươi điểm. Sau mỗi bài được chấm, uy tín được kéo dần về điểm của bài, tính từ câu vàng với trọng số sáu mươi phần trăm và độ giống đa số bốn mươi phần trăm.

Thứ ba là cấp độ: muốn lên cấp phải đủ cả số nhãn được duyệt lẫn điểm uy tín tối thiểu, và cấp có thể tụt khi uy tín giảm. Người thuê dùng cấp và uy tín làm điều kiện tham gia dự án.

## Slide 11. Đề xuất dự án và học máy

*191 chữ · khoảng 67 giây · mốc 7:19*

Cuối phần hai là đề xuất dự án. Chợ có thể có hàng nghìn dự án mở, nên hệ thống xếp riêng cho từng người theo thu nhập kỳ vọng trên mỗi phút công sức: tiền thưởng nhân xác suất làm đạt, nhân xác suất còn suất, chia cho số phút ước tính, rồi nhân xác suất người đó muốn bắt đầu làm, lấy từ hồ sơ sở thích của họ. Dự án mới được cộng hệ số ưu tiên để không bị chìm. Mỗi thẻ hiện kèm lý do, như kiếm tốt, hợp sở thích, làm nhanh.

Khi đã có dữ liệu, dịch vụ học máy học lại mỗi đêm hai xác suất: bắt đầu làm và làm đạt. Dùng hồi quy logistic, thêm LightGBM khi có từ hai trăm nghìn lượt hiển thị; mô hình được chọn theo AUC trên dữ liệu mới nhất rồi thử A/B trên một nửa người dùng.

Trong mô phỏng ba mươi ngày, xếp theo thời gian đăng cho tỉ lệ bắt đầu làm là năm phẩy chín phần trăm, công thức đạt tám phẩy chín, mô hình logistic đạt mười một phẩy hai.

## Slide 12. Toàn bộ hệ thống (Hình 3.8)

*145 chữ · khoảng 51 giây · mốc 8:26*

Sang phần ba, triển khai. Đây là toàn bộ hệ thống, Hình ba chấm tám trong báo cáo.

Web, ứng dụng Android và trang vượt link đều đi qua một API Gateway, nơi xác thực, giới hạn tần suất và ghi lịch sử request. Phía sau là mười ba dịch vụ, mỗi dịch vụ có kho dữ liệu riêng: PostgreSQL, Redis, ClickHouse, MinIO, Elasticsearch.

Khi người dùng đang chờ, các dịch vụ không gọi đồng bộ lẫn nhau mà giao tiếp bằng sự kiện. RabbitMQ chở sự kiện nghiệp vụ như ký quỹ, chấm bài, trả thưởng; Kafka chở hai luồng khối lượng lớn là lịch sử request và lượt vượt link. Sự kiện được ghi cùng giao dịch với dữ liệu nên không bị mất, và bên nhận ghi lại mã sự kiện đã xử lý nên không bao giờ trả tiền hai lần.

## Slide 13. Khả năng mở rộng

*165 chữ · khoảng 58 giây · mốc 9:18*

Nhóm em đo tải bằng k6 trên một máy mười sáu luồng, hai mươi tám gigabyte RAM. Máy vừa phát tải vừa chạy cả hệ thống, mỗi dịch vụ một pod, nên con số tuyệt đối thấp hơn máy chủ thật; giá trị của phép đo là chỉ ra điểm nghẽn, tức là nên tăng phần nào trước.

Thiết kế cho phép mở rộng theo thứ tự chi phí tăng dần, và số pod n tăng giảm động chứ không cố định.

Một: thêm pod. Kubernetes tự tăng từ hai lên n pod theo mức dùng CPU, vì các dịch vụ không giữ trạng thái. Hai: nâng cơ sở dữ liệu, thêm bản đọc, chuyển dự án đã đóng sang kho lạnh. Ba: thêm nút cho Kafka, Elasticsearch, Redis; Kafka chia phân vùng nên thêm pod là đọc song song được nhiều hơn, và production chạy cụm nhiều nút có nhân bản. Bốn, đắt nhất: chia cơ sở dữ liệu project theo mã dự án.

## Slide 14. Vận hành và giám sát

*141 chữ · khoảng 50 giây · mốc 10:16*

Hệ thống chạy trên cụm Kubernetes ba nút, cài bằng Helm. Mỗi dịch vụ có kiểm tra còn sống và sẵn sàng.

Prometheus lấy số liệu mỗi mười lăm giây, Grafana có bốn bảng theo dõi: dịch vụ, nghiệp vụ, dòng tiền và tài nguyên cụm. Khi có sự cố, Alertmanager gửi email theo ba mươi luật cảnh báo, ví dụ dịch vụ ngừng quá hai phút, hàng đợi tồn đọng, hoặc sổ cái lệch khi đối soát; mỗi cảnh báo có hướng dẫn xử lý.

Mọi request qua gateway được ghi lại và lưu ba mươi ngày để quản trị viên tra cứu. Log của các dịch vụ gom về Elasticsearch, xem trên Kibana; mỗi dòng log có mã truy vết, từ đó mở Tempo để thấy request đi qua những dịch vụ nào và mỗi bước mất bao lâu.

## Slide 15. Kết luận và hướng phát triển

*125 chữ · khoảng 44 giây · mốc 11:06*

Phần cuối là kết luận. Nhóm em đã xây dựng được nền tảng gán nhãn cộng đồng cho ba vai trên web và Android, gồm mười ba dịch vụ; chấm tự động cho cả mười hai công cụ, gợi ý dự án có học máy, và chạy trên Kubernetes với giám sát, cảnh báo, truy vết.

Về hạn chế, cụm Kubernetes mới chạy trên một máy và cổng thanh toán còn ở môi trường thử nghiệm.

Về hướng phát triển, nhóm em đề xuất đưa hệ thống lên đám mây với CI/CD, nhúng watermark để truy ra người làm lộ dữ liệu, mở chợ mua bán bộ dữ liệu đã gán nhãn, và cho nhiều người cùng gán nhãn một bài theo thời gian thực.

## Slide 16. Cảm ơn và chuyển sang video demo

*32 chữ · khoảng 11 giây · mốc 11:50*

Phần trình bày của nhóm em đến đây là hết. Xin cảm ơn hội đồng đã lắng nghe. Xin mời hội đồng xem video demo các chức năng chính của hệ thống.
