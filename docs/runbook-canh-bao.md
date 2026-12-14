# Sổ tay xử lý cảnh báo

Cảnh báo do Prometheus đánh giá (luật ở `deploy/giam-sat/prometheus/rules/*.yml`), Alertmanager gửi **email vào Mailpit**
(`quan-tri@crowd.local`, xem tại http://127.0.0.1:18025). Mỗi cảnh báo có đường dẫn về mục tương ứng ở dưới.

Bảng điều khiển (Grafana http://127.0.0.1:13000): **Tổng quan dịch vụ**, **Luồng nghiệp vụ**, **Tiền**, **Cụm Kubernetes**.
Prometheus http://127.0.0.1:19090 (tab Alerts), Alertmanager http://127.0.0.1:19093.

Lệnh mẫu dùng tên container của stack demo (`datn-demo-<dịch vụ>`). Chạy trong cụm kind thì thay `docker logs datn-demo-x` bằng
`kubectl --context kind-datn -n datn logs deploy/x`. Log tìm trong Kibana (http://127.0.0.1:15601, data view `crowd-logs*`) hoặc
trong Grafana (nguồn "Nhật ký (Elasticsearch)").

Mức độ: `warning` (xem trong giờ làm việc) < `critical` (xử lý ngay) < `emergency` (khẩn cấp — liên quan tiền thật).

**Không có cảnh báo "hàng lỗi có tin mới"** ở bộ này: tin rơi vào hàng lỗi do hệ thống quản trị (admin) đã tự gửi email
(`DlqMonitorWorker`), tránh gửi trùng. Bảng "Luồng nghiệp vụ" vẫn vẽ số tin đang nằm trong hàng lỗi.

Các ngưỡng (1 %, 5 phút, 1000 tin, 80 %, 15 %, 5 GiB…) và mục tiêu SLO (99,5 % / 95 % / 99,9 %) là con số khởi đầu; chủ đồ án
chốt lại bằng cách sửa trực tiếp file luật.

---

## Cảnh báo dịch vụ

<a id="gatewayloi5xxcao"></a>
### GatewayLoi5xxCao — cổng vào trả lỗi hệ thống cho hơn 1 % yêu cầu

- **Nghĩa là gì.** Người dùng bấm nút nào đó và nhận "lỗi máy chủ" (mã 5xx). Hơn 1 % yêu cầu qua cổng vào trong 5 phút gần nhất
  bị như vậy (và có ít nhất ~0,1 yêu cầu/giây, để vài yêu cầu lẻ không báo động).
- **Kiểm gì trước.**
  1. Bảng *Tổng quan dịch vụ* → "Tỉ lệ lỗi hệ thống (5xx), theo dịch vụ": lỗi dồn vào dịch vụ nào? Gateway chỉ chuyển tiếp,
     thủ phạm thường là dịch vụ phía sau.
  2. Có cảnh báo `DichVuNgung` / `OutboxTonLau` / `KhoDuLieuMatKetNoi` cùng lúc không — nếu có, xử lý chúng trước.
  3. Log lỗi của dịch vụ đó (Kibana, lọc `app.LogLevel: Error`); lấy `trace_id` của một dòng lỗi mở trong Tempo (Grafana → Explore → Tempo).
- **Xử lý.** Dịch vụ phía sau chết hoặc treo → khởi động lại đúng dịch vụ đó (`docker compose -f docker-compose.demo.yml up -d <svc>`
  hoặc `kubectl rollout restart deploy/<svc>`). Lỗi sau một lần triển khai mới → quay lại image cũ. Kho dữ liệu (Postgres, Redis,
  RabbitMQ) hỏng → xem các mục tương ứng bên dưới.

<a id="dichvungung"></a>
### DichVuNgung — một dịch vụ không trả số liệu quá 2 phút

- **Nghĩa là gì.** Prometheus không kéo được số liệu của dịch vụ: hoặc dịch vụ đã dừng / treo (người dùng đang không dùng được
  chức năng của nó), hoặc image chạy chưa có đường `/metrics` (xem ghi chú ở `deploy/giam-sat/README.md`).
- **Kiểm gì trước.** `docker ps` (hoặc `kubectl get pods -n datn`) xem container / pod còn chạy không; Prometheus → Status →
  Targets xem lỗi cụ thể (`connection refused` = chết; `404` = image chưa có `/metrics`; `context deadline exceeded` = treo).
  Dịch vụ đã dừng thì các cảnh báo phụ của chính nó (5xx, outbox) tự bị ẩn — chỉ còn cảnh báo này.
- **Xử lý.** Chết → xem `docker logs` / `kubectl logs --previous` để biết vì sao, rồi chạy lại. `connection refused` ở một bản
  trong cụm mà các bản khác vẫn chạy → pod đang khởi động / bị thay, đợi 2–3 phút. `404` kéo dài → build image mới có `/metrics`.

<a id="hatangkhongdoc"></a>
### HaTangKhongDoc — không đọc được số liệu của một thành phần hạ tầng

- **Nghĩa là gì.** Bộ giám sát mất tầm nhìn vào RabbitMQ, Kafka, Redis, Postgres, MinIO, cAdvisor hay chính Prometheus / Grafana /
  Tempo. Chưa chắc thành phần đó hỏng; có thể chỉ bộ đọc (exporter) hỏng.
- **Kiểm gì trước.** Prometheus → Targets, đọc `Last error` của job tên trong cảnh báo; `docker ps --filter name=datn-gs` xem
  exporter còn chạy; `docker ps` xem thành phần thật còn chạy.
- **Xử lý.** Exporter chết → `bash deploy/giam-sat/bat.sh` (chạy lại an toàn). Thành phần thật chết → khởi động lại nó; các cảnh
  báo `KhoDuLieuMatKetNoi`, `DichVuNgung` thường kèm theo. Job `kube-*`, `cum-cadvisor` DOWN khi cụm kind không chạy là bình thường.

---

## Cảnh báo luồng nghiệp vụ

<a id="outboxtonlau"></a>
### OutboxTonLau — sự kiện kẹt chưa gửi quá 5 phút

- **Nghĩa là gì.** Mỗi dịch vụ ghi "sự kiện cần báo cho dịch vụ khác" (nộp bài xong, nạp tiền xong, duyệt xong…) vào một hộp thư đi
  cùng lúc với việc chính, rồi một tiến trình nền chuyển lên hàng đợi. Sự kiện cũ nhất đã chờ quá 5 phút: dữ liệu của dịch vụ này đã
  đổi nhưng các dịch vụ khác chưa biết — thông báo đến chậm, tiền chưa chuyển, trạng thái chưa cập nhật.
- **Kiểm gì trước.** Bảng *Luồng nghiệp vụ* → "Tuổi sự kiện kẹt lâu nhất, theo dịch vụ" để biết dịch vụ nào; `RabbitMQDangChanGuiTin`
  có đang bắn không; log của dịch vụ đó tìm lỗi kết nối RabbitMQ; RabbitMQ còn sống không (http://127.0.0.1:25672).
- **Xử lý.** RabbitMQ chết / đầy → xử lý RabbitMQ trước, hộp thư tự thoát sau khi bus lên lại (sự kiện không mất, được gửi theo thứ
  tự). Bus ổn mà dịch vụ vẫn kẹt → khởi động lại dịch vụ đó (tiến trình nền chạy cùng dịch vụ). Không xoá tay dòng nào trong bảng `outbox`.

<a id="kafkalagtanglientuc"></a>
### KafkaLagTangLienTuc — bên nhận Kafka không theo kịp, hàng chờ dồn liên tục 10 phút

- **Nghĩa là gì.** Kafka chở hai dòng: lượt vượt link của cổng link (tiền thưởng cho người chia sẻ, thống kê dự án) và lịch sử request.
  "Lag" là số bản ghi bên nhận chưa đọc. Lag trên 100 và chỉ tăng / không giảm suốt 10 phút nghĩa là bên nhận chậm hoặc đã đứng:
  tiền thưởng link ghi trễ, thống kê sai lệch tạm thời.
- **Kiểm gì trước.** Bảng *Luồng nghiệp vụ* → "Kafka: số bản ghi bên nhận chưa đọc kịp" (nhóm nhận nào, topic nào: `gate.click-validated`,
  `gate.solved` → ledger / project; `request-log` → ClickHouse); log của dịch vụ nhận; chủ đề `.dlt` (bản ghi hỏng).
- **Xử lý.** Dịch vụ nhận chết → chạy lại, lag tự giảm. Dịch vụ nhận chạy mà vẫn chậm → xem DB của nó có chậm / hết kết nối
  (`PostgresGanHetKetNoi`). Một bản ghi hỏng chặn cả phân vùng → bản ghi tự chuyển sang `.dlt` sau số lần thử; xử lý như tin
  ở hàng lỗi (admin đã có email báo).

<a id="doisoatlech"></a>
### DoiSoatLech — đối soát tiền lệch (khẩn cấp)

- **Nghĩa là gì.** Có ít nhất một ngày trong 30 ngày gần nhất mà tiền ở hai phía không khớp: **sổ cái** (`kind=ledger`: số dư ≠ tổng
  chuyển vào − chuyển ra) hoặc **cổng thanh toán ↔ sổ cái** (`kind=payment`: có lệnh nạp / rút thành công ở bên này mà bên kia không
  ghi). Đây là chênh lệch tiền thật, không phải sự cố kỹ thuật thuần tuý.
- **Kiểm gì trước.** Bảng *Tiền* → "Số ngày lệch" cho biết phía nào. Email "đối soát lệch" của admin (nhắc tối đa mỗi ngày một lần)
  và việc tay trong admin nêu ngày / lệnh cụ thể. `GET /ledger/admin/reconciliation`, `GET /payments/admin/reconciliation` (qua gateway,
  tài khoản admin) cho danh sách ngày lệch.
- **Xử lý.** Dừng việc nạp / rút thủ công khi chưa hiểu nguyên nhân. Tìm lệnh lệch, sửa tại nguồn (ghi bù một bút toán đúng nghiệp vụ,
  không sửa số dư trực tiếp), sau đó chạy lại đối soát ngày đó: `POST /payments/admin/reconciliation/run?day=YYYY-MM-DD` hoặc
  `POST /ledger/admin/reconciliation/run?full=true`. Số ngày lệch về 0 thì cảnh báo tự tắt. Cảnh báo này nhắc lại mỗi 30 phút cho tới khi hết.
  Lưu ý: kết quả đối soát chậm tối đa một ngày; cảnh báo có thể kéo dài tới lần đối soát kế tiếp sau khi đã sửa.

<a id="hangdoirabbittondong"></a>
### HangDoiRabbitTonDong — một hàng đợi (không tính hàng lỗi) tồn hơn 1000 tin suốt 10 phút

- **Nghĩa là gì.** Một nhóm tin (ví dụ "thông báo nạp tiền") đang chờ xử lý nhiều hơn mức thường: bên nhận chậm hoặc đã dừng, người
  dùng thấy thông báo / cập nhật đến muộn.
- **Kiểm gì trước.** Tên hàng đợi trong cảnh báo (`<dịch-vụ-nhận>.<loại-sự-kiện>`) cho biết dịch vụ nhận nào; bảng *Luồng nghiệp vụ* →
  "Hàng đợi chính dài nhất"; `DichVuNgung` của dịch vụ đó; log tìm `retry` / lỗi xử lý.
- **Xử lý.** Dịch vụ nhận chết → chạy lại, hàng tự vơi. Dịch vụ chạy nhưng chậm → tăng số bản (cụm: HPA / `kubectl scale`) hoặc sửa
  nguyên nhân chậm (DB). Tin hỏng lặp lại → sẽ tự sang hàng lỗi, admin được email.

<a id="rabbitmqdangchanguitin"></a>
### RabbitMQDangChanGuiTin — bus tin nhắn đầy bộ nhớ hoặc ổ đĩa, chặn gửi

- **Nghĩa là gì.** RabbitMQ chạm ngưỡng báo động bộ nhớ hoặc ổ đĩa trống và **chặn mọi bên gửi tin**. Dịch vụ không gửi được sẽ để
  sự kiện kẹt trong hộp thư đi (`OutboxTonLau` sẽ bắn theo). Nhiều luồng nghiệp vụ (thông báo, chuyển tiền, chấm bài) dừng.
- **Kiểm gì trước.** http://127.0.0.1:25672 (Overview → báo động đỏ); `OCungDockerGanDay`; hàng đợi nào đang phình (bảng *Luồng nghiệp vụ*).
- **Xử lý.** Giải phóng ổ đĩa (xem `OCungDockerGanDay`) hoặc xử lý bên nhận để hàng đợi vơi; báo động tự tắt khi dưới ngưỡng. Không xoá
  hàng đợi bằng tay khi chưa biết tin trong đó là gì.

---

## Cảnh báo kho dữ liệu và hạ tầng

<a id="khodulieumatketnoi"></a>
### KhoDuLieuMatKetNoi — không kết nối được Postgres / Redis

- **Nghĩa là gì.** Bộ giám sát nối không được vào một cơ sở dữ liệu (`service` = `db-…`) hoặc Redis. Dịch vụ dùng kho đó đang lỗi
  hoặc sắp lỗi. (Exporter vẫn trả "up" khi không nối được DB nên phải đọc `pg_up` / `redis_up`.)
- **Kiểm gì trước.** `docker ps` / `docker logs datn-demo-db-<tên>`; tình trạng ổ đĩa (`OCungDockerGanDay`); `PostgresGanHetKetNoi`.
  Nếu chỉ riêng một DB và password của role `giam_sat` vừa đổi → chạy lại `bash deploy/giam-sat/bat.sh`.
- **Xử lý.** DB dừng → chạy lại (`docker compose -f docker-compose.demo.yml up -d db-<tên>`); dữ liệu nằm ở volume nên không mất.

<a id="postgresganhetketnoi"></a>
### PostgresGanHetKetNoi — cơ sở dữ liệu dùng hơn 80 % số kết nối tối đa

- **Nghĩa là gì.** Hết chỗ kết nối thì dịch vụ báo lỗi mỗi khi cần đọc / ghi dữ liệu. Thường do nhiều bản dịch vụ cùng mở kết nối,
  hoặc truy vấn chậm giữ kết nối lâu.
- **Kiểm gì trước.** Số bản đang chạy (bảng *Cụm Kubernetes*); truy vấn đang chạy lâu: `docker exec datn-demo-db-<tên> psql -U <user> -d <db> -c "select state,count(*) from pg_stat_activity group by 1"`.
- **Xử lý.** Giảm số bản dư hoặc `Maximum Pool Size` của dịch vụ; kết thúc phiên treo; về lâu dài đặt bộ gom kết nối (PgBouncer) trước DB.

<a id="postgresdungluonglon"></a>
### PostgresDungLuongLon — một cơ sở dữ liệu lớn hơn 5 GiB

- **Nghĩa là gì.** Dữ liệu một DB lớn bất thường. Nguyên nhân hay gặp là bảng nhật ký / hộp thư đi không được dọn (hai bảng này vốn tự dọn
  theo `outbox.retention`, `consumers.processed_retention`).
- **Kiểm gì trước.** Bảng nào lớn: `select relname, pg_size_pretty(pg_total_relation_size(oid)) from pg_class order by pg_total_relation_size(oid) desc limit 10;`.
  Có kèm `OutboxTonLau` không (hộp thư không gửi được thì không dọn được).
- **Xử lý.** Sửa nguyên nhân phình (job dọn không chạy, sự kiện kẹt). Không xoá dữ liệu sổ cái (kiểm toán, không bao giờ xoá).

<a id="minioganday"></a>
### MinIOGanDay — kho lưu file còn dưới 15 % chỗ trống

- **Nghĩa là gì.** Ảnh, âm thanh, tệp xuất của người dùng nằm ở MinIO. Hết chỗ thì không tải lên được.
- **Kiểm gì trước.** http://127.0.0.1:19001 (console MinIO) xem bucket nào lớn; `OCungDockerGanDay` (cùng ổ đĩa).
- **Xử lý.** Dọn tệp xuất cũ / mở rộng ổ đĩa. Xoá file của dự án đã đóng cần người thuê đồng ý (xem mục dọn dữ liệu trong kiến trúc).

<a id="redisganday"></a>
### RedisGanDay — bộ nhớ đệm Redis dùng hơn 80 % giới hạn

- **Nghĩa là gì.** Chỉ áp cho Redis có đặt giới hạn bộ nhớ (hiện là `redis-reco`, 256 MB). Đầy thì khoá có hạn bị đẩy ra, gợi ý dự án
  chậm hơn vì phải tính lại.
- **Kiểm gì trước.** Dịch vụ dùng Redis đó có khoá tăng đột biến không; log dịch vụ.
- **Xử lý.** Dọn / nâng `--maxmemory`. Khoá không có hạn (luồng sự kiện, bộ đếm) không bị xoá tự động nên không được để phình.

<a id="ocungdockerganday"></a>
### OCungDockerGanDay — ổ đĩa của máy chạy Docker còn dưới 15 %

- **Nghĩa là gì.** Mọi kho dữ liệu (Postgres, ClickHouse, MinIO, Elasticsearch, Kafka) cùng nằm trên ổ này. Đầy là tất cả cùng hỏng.
- **Kiểm gì trước.** `docker system df`; kho nào lớn nhất (Elasticsearch / Kafka thường là log và lịch sử request).
- **Xử lý.** `docker image prune`, xoá volume không dùng, giảm thời gian giữ log (`deploy/elk/ilm-policy.json`), mở rộng ổ đĩa.
- **ClickHouse chưa có số liệu riêng:** ClickHouse chưa bật cổng số liệu Prometheus nên chưa có cảnh báo riêng cho nó; bật mục
  `<prometheus>` trong cấu hình ClickHouse (cần khởi động lại ch-gate) rồi thêm job + luật.

---

## Cảnh báo cụm Kubernetes

<a id="podkhoidonglailientuc"></a>
### PodKhoiDongLaiLienTuc — một pod tự khởi động lại hơn 3 lần trong 15 phút

- **Nghĩa là gì.** Dịch vụ chạy được một lúc rồi chết, lặp lại (crash loop), hoặc bị ép tắt vì dùng quá RAM. Người dùng gặp lỗi chập chờn.
- **Kiểm gì trước.** `kubectl --context kind-datn -n datn describe pod <pod>` (Last State: `OOMKilled` = hết RAM; `Error` = tự thoát);
  `kubectl logs <pod> --previous`; bảng *Cụm Kubernetes* → RAM theo pod so với giới hạn.
- **Xử lý.** `OOMKilled` → tăng giới hạn RAM trong `deploy/k8s/values/<svc>.yaml` rồi `helm upgrade`. Tự thoát → đọc log lỗi lúc khởi động
  (thường thiếu biến môi trường / không nối được kho dữ liệu). Sau một lần triển khai mới → quay lại image cũ.

<a id="podkhongsansang"></a>
### PodKhongSanSang — pod chạy nhưng chưa sẵn sàng quá 10 phút

- **Nghĩa là gì.** Pod sống nhưng không qua kiểm tra sẵn sàng (`/health/ready`: nối được DB / bus chưa), nên không được giao yêu cầu.
  Còn đủ bản khác thì người dùng không thấy; hết bản thì là sự cố.
- **Kiểm gì trước.** `kubectl describe pod` (Events: `Readiness probe failed` nói lý do); `/health/ready` trả 503 kèm lý do ngắn;
  kho dữ liệu phía sau còn sống không (`KhoDuLieuMatKetNoi`).
- **Xử lý.** Sửa phụ thuộc đang hỏng (DB, RabbitMQ); pod tự sẵn sàng lại. Kẹt do cấu hình sai → sửa rồi `rollout restart`.

<a id="hpachamtran"></a>
### HPAChamTran — dịch vụ đã chạy đủ số bản tối đa suốt 10 phút

- **Nghĩa là gì.** Tải cao tới mức hệ thống đã mở thêm bản hết mức cho phép (`maxReplicas`) mà CPU vẫn vượt ngưỡng. Tải tăng nữa thì
  dịch vụ chậm / lỗi, vì không mở thêm được.
- **Kiểm gì trước.** Bảng *Cụm Kubernetes* → "Số bản đang chạy"; bảng *Tổng quan dịch vụ* xem độ trễ có xấu đi không; tải có thật
  (đợt cao điểm) hay bất thường (vòng lặp gọi lại, tấn công)?
- **Xử lý.** Tải thật và kéo dài → nâng `hpa.maxReplicas` trong `deploy/k8s/values/<svc>.yaml` (kiểm cụm còn đủ CPU / RAM — kind chỉ
  có 2 nút chạy việc). Tải bất thường → tìm nguồn (log gateway, giới hạn tần suất).

---

## Mục tiêu chất lượng (SLO)

SLO tính từ số liệu thật của người dùng, gộp mọi nơi chạy (compose + cụm). Luật ở `deploy/giam-sat/prometheus/rules/slo.yml`:
tỉ lệ lỗi theo bảy cửa sổ (5 phút → 3 ngày), cảnh báo theo *tốc độ đốt ngân sách lỗi* với hai cửa sổ cùng lúc để vừa nhạy vừa ít báo nhầm:

| Tên cảnh báo (đuôi) | Tốc độ đốt | Cửa sổ dài / ngắn | Mức |
|---|---|---|---|
| `…Dot1H` | gấp 14,4 lần | 1 giờ / 5 phút | critical — ngân sách 30 ngày cạn trong ~2 ngày |
| `…Dot6H` | gấp 6 lần | 6 giờ / 30 phút | critical — cạn trong ~5 ngày |
| `…Dot1D` | gấp 3 lần | 1 ngày / 2 giờ | warning — cạn trong ~10 ngày |
| `…Dot3D` | gấp 1 lần | 3 ngày / 6 giờ | warning — đang hao đúng bằng mức cho phép |

Ý nghĩa tốc độ đốt: mục tiêu 99,5 % cho phép 0,5 % lượt lỗi. "Gấp 14,4 lần" nghĩa là lỗi đang ở mức 7,2 % — cứ thế thì ngân sách lỗi cả
tháng cạn sau chừng 2 ngày. Khi không có lưu lượng, tỉ lệ không xác định nên không báo.

<a id="slo-nop-bai"></a>
### SLONopBaiDot… — mục tiêu "nộp bài thành công" (99,5 %)

- **Đo gì.** Tỉ lệ lượt nộp bài bị **lỗi hệ thống** (`crowd_attempts_submitted_total{result="error"}`) trên tổng lượt nộp. Bài bị từ chối
  theo luật nghiệp vụ (`rejected`: bài chưa hợp lệ, dự án tạm dừng…) **không** tính là lỗi.
- **Nghĩa là gì.** Người làm đang nộp bài mà gặp lỗi máy chủ nhiều hơn mức cho phép — họ mất công làm, kết quả không được ghi.
- **Kiểm gì trước.** Bảng *Luồng nghiệp vụ* → "Nộp bài theo kết quả"; dịch vụ project (log lỗi, kết nối DB); `GatewayLoi5xxCao`; hàng đợi chờ chấm.
- **Xử lý.** Như `GatewayLoi5xxCao` với dịch vụ project; bảo đảm không mất bài: lượt nộp lỗi được trả mã lỗi để người làm nộp lại.

<a id="slo-nap-tien"></a>
### SLONapTienDot… — mục tiêu "nạp tiền thành công" (95 %)

- **Đo gì.** Tỉ lệ lệnh nạp đã chốt mà **không thành công** (`failed` hoặc `expired`) trên tổng lệnh đã chốt (`crowd_deposits_total`).
  Lưu ý: `failed` gồm cả trường hợp ngân hàng từ chối do người dùng — nên mục tiêu đặt thấp hơn hai SLO còn lại và cần chủ đồ án chốt lại.
- **Nghĩa là gì.** Người thuê nạp tiền nhưng nhiều lệnh không về — mất khả năng giao việc, dễ khiếu nại.
- **Kiểm gì trước.** Bảng *Tiền* → "Nạp tiền theo kênh và kết quả": hỏng ở một kênh (cổng) hay mọi kênh; `DoiSoatLech`; log payment (lỗi gọi cổng, chữ ký IPN sai).
- **Xử lý.** Một kênh hỏng → báo nhà cung cấp cổng, tạm đóng kênh đó nếu có cấu hình. Lệnh hết hạn nhiều → cổng không gọi lại (IPN) được: kiểm
  địa chỉ nhận IPN, chữ ký, chứng chỉ. Sau khi sửa, chạy đối soát để nhặt các lệnh đã trả tiền mà chưa ghi.

<a id="slo-vuot-link"></a>
### SLOVuotLinkDot… — mục tiêu "vượt link" (99,9 %)

- **Đo gì.** Tỉ lệ yêu cầu tới cổng link (dịch vụ `gate`, bỏ đường kiểm tra sống / số liệu) bị lỗi hệ thống 5xx.
  Làm sai bộ câu hỏi (`failed`) hay bị chặn (`blocked`) **không** tính là lỗi hệ thống.
- **Nghĩa là gì.** Người bấm link chia sẻ không vào được trang kiểm tra — mất lượt vượt link, người chia sẻ mất thưởng.
- **Kiểm gì trước.** Dịch vụ gate (log, Redis `redis-gate`, ClickHouse), `KafkaLagTangLienTuc` (ghi sự kiện cổng), bảng *Luồng nghiệp vụ* → "Lượt vượt link".
- **Xử lý.** Gate phụ thuộc Redis (phiên, chống trùng) và ClickHouse (lịch sử click): kho nào chậm / chết thì xử lý kho đó trước; gate là dịch vụ
  có lưu lượng lớn nhất nên tăng số bản (HPA đã bật trong cụm).
