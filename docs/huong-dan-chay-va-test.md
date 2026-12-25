# Hướng dẫn khởi động dự án và test API

**Tài liệu liên quan:** [Kiến trúc backend](kien-truc-backend.md) · [Tích hợp frontend](tich-hop-frontend.md) · [Danh mục event](../contracts/events/CATALOG.md) · [Sổ vấn đề](van-de-can-giai-quyet.md)

Tài liệu này dành cho người lần đầu chạy hệ thống trên máy dev. Sau khi làm theo, bạn sẽ có hạ tầng và 6 service nghiệp vụ đang chạy, kèm **dữ liệu mẫu (seed) đủ cho mọi luồng chính**. Phần cuối là bộ lệnh `curl` để test từng luồng qua gateway.

Mọi lệnh đều ghi đầy đủ địa chỉ và ID, copy là chạy được. Chỉ có hai loại giá trị phải tự dán vào:

| Chỗ trống | Lấy ở đâu |
|---|---|
| `<token-admin>`, `<token-biz1>`, `<token-biz2>`, `<token-lab1>`, `<token-lab2>`, `<token-lab3>`, `<token-rev1>` | Trường `accessToken` khi đăng nhập tài khoản tương ứng (mục 5) |
| `<assignmentId>`, `<attemptId>`, `<id-du-an-moi>`, `<intentId-moi>`, `<sampleId>`, `<refreshToken>` | Trường cùng tên trong response của lệnh ngay trước đó |

Khi dán, xóa luôn cặp dấu `< >`. Ví dụ `Bearer <token-biz1>` sẽ thành `Bearer eyJhbGciOi...`.

---

## 0. Chạy nhanh (đã quen thì chỉ cần mục này)

```bash
# 1. Hạ tầng: RabbitMQ, MinIO, Mailpit, Postgres của các service P0 (kể cả admin) + P1 + P2 (cổng link)
#    + P3 (quality) + P6 (notification)
docker compose -f docker-compose.infra.yml --profile p0 --profile p1 --profile p2 --profile p3 --profile p6 up -d

# 2. Build một lần
dotnet build datn.slnx

# 3. Mỗi service một terminal (thứ tự không quan trọng; admin-svc giữ setting hệ thống)
dotnet run --project services/admin/Crowd.Admin.Api
dotnet run --project services/identity/Crowd.Identity.Api
dotnet run --project services/project/Crowd.Project.Api      # gồm cả làm bài (/tasks) và nhãn (/annotations)
dotnet run --project services/ledger/Crowd.Ledger.Api
dotnet run --project services/payment/Crowd.Payment.Api
dotnet run --project services/link/Crowd.Link.Api            # cổng link: link rút gọn của người chia sẻ
dotnet run --project services/gate/Crowd.Gate.Api            # cổng link: trang vượt link
dotnet run --project services/notification/Crowd.Notification.Api   # thông báo + email (Mailpit)
dotnet run --project services/gateway/Crowd.Gateway.Api
cd services/quality && .venv/Scripts/python -m app.main     # quality-svc (Python) — tạo .venv lần đầu: mục 3
cd services/media && .venv/Scripts/python -m app.main       # media-svc (Python): link xem file (file gốc, có Range) + bản xem trước dùng chung — mục 3

# 4. Đăng nhập thử bằng tài khoản seed (mật khẩu chung: Matkhau@123)
curl -s -X POST http://localhost:8080/auth/login -H "Content-Type: application/json" \
  -d '{"email":"admin@crowd.local","password":"Matkhau@123"}'
```

## 0.1 Chạy cả hệ thống bằng Docker (demo một lệnh)

Không cần cài .NET hay Python, chỉ cần Docker. Toàn bộ 11 service, hạ tầng và dữ liệu seed chạy trong container, **tách hẳn khỏi môi trường dev**: tên `datn-demo-*`, volume riêng, cổng lệch +10000, nên chạy song song với dev được.

```bash
python deploy/tao_env.py                                      # lần đầu: sinh .env (mật khẩu ngẫu nhiên, không commit)
docker compose -f docker-compose.demo.yml up -d --build      # lần đầu build khoảng 5–10 phút
python tests/e2e/cho_san_sang.py                              # chờ migrate + seed xong (pip install requests)

curl -s -X POST http://localhost:18080/auth/login -H "Content-Type: application/json" \
  -d '{"email":"admin@crowd.local","password":"Matkhau@123"}'

docker compose -f docker-compose.demo.yml down -v             # tắt và XOÁ dữ liệu demo
```

| Địa chỉ | Dùng để |
|---|---|
| http://localhost:18080 | Gateway: mọi API ở mục 6, thay `8080` bằng `18080` |
| http://localhost:18025 | Mailpit (email) |
| http://localhost:19001 | MinIO console (`datn` / `MINIO_PASSWORD` trong `.env`) |
| http://localhost:25672 | RabbitMQ management (`datn` / `RABBIT_PASSWORD` trong `.env`) |
| 18107 / 18108 | link / gate gọi thẳng (cho E2E) |
| 18113 | assistant-svc gọi thẳng (kiểm tra phân vùng, E2E trợ lý) |

Chỉ gateway (18080) mở ra mạng; mọi cổng còn lại chỉ bind `127.0.0.1` (VD-S-06) — mở từ máy khác trong mạng LAN sẽ không vào được.

Khác với chạy trên máy:
- Link xem / tải file ký bằng `ObjectStorage:PublicUrl` = `http://localhost:19000`, vì trong mạng compose các service gọi MinIO qua `minio:9000`, còn trình duyệt chỉ tới được cổng publish.
- Gateway ghi đè host của `ocelot.json` bằng `DownstreamHosts__<cổng>=<service>`.
- gate-svc và link-svc tin `X-Forwarded-For` từ mạng nội bộ `10.88.0.0/24` (`ForwardedHeaders:TrustedNetworks`); nếu không, mọi khách sẽ mang IP của gateway.
- project-svc tin `X-Forwarded-For` từ cùng mạng đó (IP người nộp bài cho chống gian lận).
- Gateway nạp mốc thu hồi phiên từ `http://identity:8101` (`SessionRevocation__IdentityUrl`).

**Bí mật (S-08).** `docker-compose.demo.yml` không chứa mật khẩu nào: mật khẩu 11 database, RabbitMQ, MinIO, khoá API nội bộ và khoá link xem file (`MEDIA_GRANT_KEY`) đọc từ `.env` ở gốc repo (danh sách biến: [.env.example](../.env.example)). Thiếu `.env` thì compose dừng với thông báo `chay python deploy/tao_env.py`. Khoá ký JWT do identity tự sinh lần đầu và giữ trong volume `identity-keys` (không nằm trong image). `.env` và mọi thư mục `secrets/` bị loại khỏi git và khỏi ngữ cảnh build Docker.

| Tình huống | Lệnh |
|---|---|
| Máy mới / CI | `python deploy/tao_env.py` — mật khẩu ngẫu nhiên. `.env` đã có (bản cũ thiếu biến mới) thì script chỉ **bổ sung** biến còn thiếu, không đổi giá trị cũ |
| Stack demo đã chạy **trước** khi có `.env` (volume cũ vẫn giữ mật khẩu dev) | `python deploy/tao_env.py --dev` — dùng lại `dev_<tên>_pw`, không phải xoá dữ liệu |
| Muốn đổi sang mật khẩu ngẫu nhiên cho stack cũ | `docker compose -f docker-compose.demo.yml down -v` (**xoá dữ liệu demo**) rồi `python deploy/tao_env.py --ghi-de` |

Postgres / RabbitMQ chỉ đặt mật khẩu **lúc tạo volume**: đổi `.env` mà giữ volume thì service không đăng nhập được DB.

Chế độ chạy service trên máy (mục 0, `docker-compose.infra.yml` + `appsettings.Development.json`) vẫn dùng mật khẩu dev cố định — chỉ cho máy dev: cổng hạ tầng chỉ bind `127.0.0.1`, và service chạy với môi trường **khác Development** mà còn thấy mật khẩu / khoá dev thì **từ chối khởi động** (lỗi `S-08: moi truong ... dang dung mat khau / khoa DEV o: <khoá cấu hình>`).

**Biến / thành phần mới (đợt 10/2026).** `.env` cũ thiếu biến thì chạy lại `python deploy/tao_env.py` (chỉ bổ sung):

| Biến / thành phần | Dùng cho |
|---|---|
| `IDENTITY_DATA_KEY` | identity mã hoá bí mật 2FA, băm có khoá số giấy tờ (FC-04, FP-05). **Giữ nguyên mãi** — đổi khoá thì 2FA đã bật và số giấy tờ đã lưu không đọc lại được |
| `NOTIFICATION_TICKET_KEY` | notification ký vé mở WebSocket thông báo (`Realtime:TicketKey`, kiến trúc 3.55). Thiếu / ngắn hơn 32 byte thì notification không khởi động. Đổi khoá chỉ làm vé đang trong 30 giây hết hiệu lực (frontend tự xin vé mới) |
| container `redis-gateway` | Gateway đếm rate limit dùng chung (`ConnectionStrings__GatewayRedis`). Redis sập thì gateway tạm đếm trong bộ nhớ |
| Cổng thanh toán | Không có cổng giả lập. VNPay / MoMo / ZaloPay chỉ mở khi `.env` có khoá (`VNPAY_*`, `MOMO_*`, `ZALOPAY_*` → `PaymentProviders:*`); bật / tắt thêm bằng setting `payment.enabled_providers`. Không có khoá thì nạp bằng **chuyển khoản thủ công** (người thuê báo đã chuyển, admin duyệt). Tiền rút do **admin chi bằng tay** (`/payments/admin/payouts`, kiến trúc 3.49) |
| `DatasetImport__AllowedPrivateHosts__0: minio` | Nhập dữ liệu từ S3 chặn mọi IP nội bộ (SSRF); stack demo cho phép riêng host `minio` để E2E nhập từ MinIO như từ S3 |
| `InternalApi__ProjectGrpcUrl` (gate, identity, ledger: `http://project:9102`) | gate-svc kéo mẫu + câu vàng của dự án bật cổng link qua gRPC lúc publish (kiến trúc 3.23); identity đọc số câu được chấp nhận / bảng xếp hạng, ledger đọc tên dự án in hoá đơn (3.24). Dev: `http://localhost:9102` (appsettings.Development.json) |
| `InternalApi__IdentityGrpcUrl` (project: `http://identity:9101`), `InternalApi__QualityGrpcUrl` (project: `http://quality:9201`) | project-svc hỏi identity lúc mời / vào dự án / mở bài, nhờ quality gộp nhãn cho kết quả giao người thuê (3.24). identity mở thêm cổng gRPC `Kestrel__Endpoints__Grpc__Url` (9101); quality `QUALITY_GRPC_PORT` (9201). Dev: `localhost:9101` / `localhost:9201` |
| `QUALITY_PROJECT_GRPC` (`project:9102`), `QUALITY_INTERNAL_API_KEY` | quality-svc đọc đề bài / bài nộp / nhãn qua gRPC nội bộ của project-svc (kiến trúc 3.22). project-svc mở hai cổng: `Kestrel__Endpoints__Http__Url` (8102, REST) và `Kestrel__Endpoints__Grpc__Url` (9102, HTTP/2). Chạy quality ngoài Docker: mặc định `localhost:9102`. Sửa `contracts/grpc/**/*.proto` thì sinh lại stub Python: `services/quality/.venv/Scripts/python services/quality/sinh_grpc.py` |
| `OTEL_SERVICE_NAME`, `OTEL_EXPORTER_OTLP_ENDPOINT` (compose: `http://otel-collector:4317`), `OTEL_TRACES_SAMPLER=parentbased_traceidratio`, `OTEL_TRACES_SAMPLER_ARG=1.0` | Quan sát (kiến trúc 3.76, hợp đồng `docs/giam-sat-va-k8s.md`): mọi service đặt sẵn trong compose. Không đặt endpoint (hoặc Collector chưa dựng) thì service vẫn chạy bình thường, chỉ không xuất trace. Số liệu Prometheus ở `GET /metrics`, kiểm tra sống / sẵn sàng ở `GET /health/live`, `/health/ready` của từng service (cổng nội bộ; gateway không chuyển tiếp). `Health__BrokerRequired=true` (Python `HEALTH_BROKER_REQUIRED=true`): broker sập cũng làm `/health/ready` trả 503 (mặc định chỉ báo `degraded`) |
| `Logging__Console__FormatterName=json` (.NET), `LOG_FORMAT=json` (python) | Log một dòng JSON mỗi bản ghi → Filebeat → Elasticsearch (data stream `crowd-logs`, giữ 7 ngày); xem ở Kibana `http://localhost:15601` (stack demo, kiến trúc 3.27) |
| setting `ops.alert_email` | Email đội kỹ thuật nhận cảnh báo lỗi hệ thống: hàng lỗi (DLQ) có message (kiến trúc 3.29) và từng ca dữ liệu hỏng / code lỗi (`ops.technical_alert`, mỗi ca một email — kiến trúc 3.74). Trống = chỉ ghi log Error. Admin không còn trang "Việc cần xử lý tay" / thẻ "Tình trạng hệ thống": đội kỹ thuật xem hàng lỗi ở RabbitMQ management (cổng 25672 trên stack demo), log ở Kibana (`app.LogLevel : Error`), email thử ở Mailpit (cổng 18025) |

## 0.1b Giám sát và chạy trên Kubernetes

Chi tiết: [deploy/giam-sat/README.md](../deploy/giam-sat/README.md), [deploy/k8s/README.md](../deploy/k8s/README.md), hợp đồng ở [giam-sat-va-k8s.md](giam-sat-va-k8s.md), xử lý từng cảnh báo ở [runbook-canh-bao.md](runbook-canh-bao.md).

```bash
bash deploy/giam-sat/bat.sh      # Prometheus, Grafana, Alertmanager, Tempo, OTel Collector (stack demo phải đang chạy)
bash deploy/giam-sat/tat.sh      # tắt, giữ dữ liệu
```

| Thành phần | Địa chỉ |
|---|---|
| Grafana (thư mục "Đồ án DATN", 4 bảng) | http://127.0.0.1:13000 — xem không cần đăng nhập; sửa bảng: `admin` + mật khẩu trong `deploy/giam-sat/secrets/grafana.env` (`bat.sh` tự đồng bộ) |
| Prometheus / Alertmanager | http://127.0.0.1:19090 / http://127.0.0.1:19093 |
| Email cảnh báo | Mailpit http://127.0.0.1:18025 |
| Số liệu gateway | cổng vận hành `9464` (`Ops:Port`), chỉ trong mạng nội bộ; cổng công khai 18080 trả 404 cho `/metrics`, `/health/*` |

Chạy 13 service trên cụm kind (kho dữ liệu vẫn ở compose), gateway cụm ở http://127.0.0.1:28080:

```bash
bash deploy/k8s/scripts/dung-cum.sh && bash deploy/k8s/scripts/tao-secret.sh && bash deploy/k8s/scripts/nap-image.sh
bash deploy/k8s/scripts/tam-dung-compose.sh && bash deploy/k8s/scripts/cai-dich-vu.sh
E2E_PROFILE=k8s PYTHONIOENCODING=utf-8 python tests/e2e/e2e_k8s.py     # pod chết, rollout, HPA, IP thật, thu hồi phiên
bash deploy/k8s/scripts/go-dich-vu.sh && bash deploy/k8s/scripts/bat-lai-compose.sh   # trả về compose
```

`bat-lai-compose.sh` dùng `docker compose up -d --no-deps`: image đã build lại thì container được tạo lại bằng image mới.

## 0.2 Bộ test E2E và CI

Bộ E2E nằm ở `tests/e2e/`. Mỗi lần chạy, bộ tổng thể tự tạo tài khoản và dự án mới:

```bash
pip install -r tests/e2e/requirements.txt          # chỉ cần requests; e2e_modality cần thêm ffmpeg
python tests/e2e/chay_hoi_quy.py                   # chạy mọi bộ + kiểm DLQ, outbox, đối soát (máy dev)
E2E_PROFILE=demo python tests/e2e/chay_hoi_quy.py  # chạy trên stack demo (docker compose)
python tests/e2e/e2e_tong_the.py                   # hoặc từng bộ riêng
```

| Bộ | Phủ |
|---|---|
| `e2e_du_an_trung_tam.py` | **Luồng chính kiến trúc 3.18** (chạy đầu tiên): giá cả dự án, ngưỡng t là setting chung chốt lúc đăng, làm bài như bài kiểm tra, kết thúc sớm, chấm một lần (đa số + câu vàng), thưởng bài đạt, không còn khiếu nại (API cũ → 404, 3.63), chấm xong chốt NGAY → hoàn suất thừa, < 3 bài chỉ xét câu vàng, huỷ dự án chưa có bài |
| `e2e_cau_tra_loi_mo.py` | Câu trả lời mở chấm theo nghĩa (3.19): cảnh báo readiness, nhúng câu ngay khi bài tới, cùng ý khác chữ → đạt, lạc đề / bỏ trống → trượt, bộ đệm ml_db khoá theo nguyên văn câu (3.58, mỗi câu một dòng, tra qua chỉ mục hash); **dừng container ml** → chờ phân tích → quá hạn chấm bằng so chữ (phần này chỉ chạy với `E2E_PROFILE=demo`) |
| `e2e_tong_the.py` | Xác thực, nạp tiền, vòng đời dự án + ký quỹ theo suất (saga, thiếu tiền, từ chối → hoàn), test đầu vào, làm bài (lưu / sửa / bỏ trống / bỏ bài / hết suất / BOLA), kiểm định dạng lúc nộp (`bai_chua_hop_le` kèm từng câu), chấm cả dự án + không còn khiếu nại + chấm xong là Hoàn thành ngay + hoàn suất thừa, rút tiền, setting x ≤ y, tạm dừng / chặn thành viên / kết thúc sớm / huỷ, span văn bản + so sánh cặp |
| `e2e_settings.py` | Đổi setting lúc chạy (phí, tự duyệt, giới hạn, nạp chuyển khoản, quality nhận setting) |
| `e2e_p2.py` | Cổng link: rút gọn, vượt link, Turnstile, chống trùng IP, hoa hồng, admin tra link theo mã → vô hiệu hoá (không còn báo cáo link, 3.64); gate chỉ giữ mẫu sau khi dự án publish bật cổng (kéo qua gRPC), **tắt project-svc** lúc gate cần kéo mẫu → dự án chờ, project chạy lại thì lên cổng (phần này chỉ với `E2E_PROFILE=demo`) (`chay_hoi_quy` chạy hai lần: chi `perClick` và `batched`). **3.75:** `click.validated` / `gate.solved` đi bằng Kafka — kiểm tiền người chia sẻ và nhãn vào dự án vẫn đọc qua API / CSDL như cũ; các chỗ đọc queue RabbitMQ `ledger-svc.click-validated` / `project-svc.gate-solved` cần đổi sang nhóm Kafka cùng tên (E2E chưa cập nhật) |
| `e2e_modality.py` | Ảnh, văn bản, âm thanh, video, cặp, khung ảnh; media sinh bằng ffmpeg (`tao_media.py`) |
| `ep_race_quality.py` | Ép race: 3 labeler nộp **cùng lúc** bài lấp suất cuối → `attempt.submitted` và `project.collection_finished` tới quality-svc song song; mỗi dự án phải được chấm **đúng một lần** (một `project.graded`, ledger trả thưởng đúng 3 bài) |
| `ep_race_uy_tin.py` | Ép race: K dự án, labeler thứ ba nộp K bài **cùng lúc** → K lần chấm song song cho cùng ba labeler; `reputations.agree_total` phải bằng tổng `comparable_count` trên `project.attempts` (= K) — uy tín tính sau khi project-svc ghi xong kết quả, đọc tổng qua gRPC |
| `e2e_xac_minh_thong_bao.py` | Người thuê xác minh danh tính bằng CCCD (chặn publish `chua_xac_minh_danh_tinh`, từ chối → nộp lại → duyệt → làm mới token → publish được — kiến trúc 3.50), thông báo trong ứng dụng + **email thật qua Mailpit**, tuỳ chọn email, gộp thông báo, khoá / mở khoá tài khoản |
| `e2e_dong_cho_chi.py` | Kịch bản TLA+ tìm ra (NC-B-01) theo mô hình 3.18: dừng container ledger, dự án được chấm và chốt, bật lại. Bài đạt phải được trả thưởng dù `project.completed` tới trước `project.graded` (ký quỹ chờ đủ `PassedAttemptCount` mới đóng; chỉ chạy với `E2E_PROFILE=demo`) |
| `e2e_bao_ve_du_lieu.py` | Link file qua media-svc (không lộ MinIO), mọi vai trò nhận file gốc qua một kiểu phát duy nhất (Range 206), token bị sửa → 403, hết hạn → 410; **cần sửa sau C23** (xem báo cáo C23: bỏ phần watermark, giải mã, tắt bằng setting) |
| `e2e_hoan_thien.py` | Xác thực email (bấm link thật trong Mailpit), quên / đặt lại / đổi mật khẩu, thu hồi phiên ở gateway, hồ sơ + avatar + kỹ năng, cấp độ (theo số câu của bài đạt) / xếp hạng, tự lưu câu trả lời + báo lỗi câu trong bài (không còn tự loại; người thuê bỏ qua / loại theo câu — 3.65), tiến độ, chi phí cả dự án, cảnh báo lệch, xuất YOLO sai loại dự án (nội dung zip YOLO / VOC kiểm ở unit test `HoanThienTests`), thu nhập `projectReward`, API tranh chấp cũ đã gỡ, hồ sơ gian lận theo bài nộp (quá nhanh / chung IP / chung thiết bị; luật một nhãn liên tục đã bỏ) + admin xem từng câu của bài bị nghi, hồ sơ tài khoản (cấp độ, uy tín), tỉ lệ trùng đáp án giữa các tài khoản chung thiết bị + khoá / trừ uy tín, lịch sử request (lần admin khoá tài khoản: đúng người, giữ nguyên lý do gửi lên) + báo cáo + thông báo toàn hệ thống, rate limit 429 |
| `e2e_luu_tru.py` | Lưu trữ & dọn dẹp: một dòng mỗi phiên đăng nhập (làm mới 5 lần vẫn một dòng, dùng lại token cũ → thu hồi phiên), claim `email_verified` / `identity_verified`, không còn `task.leased`, audit không lưu chi tiết `annotation.submitted` nhưng báo cáo vẫn đếm, mẫu lưu một lần (`samples` của project-svc, nhãn chỉ trỏ `sample_id`), gate không giữ mẫu dự án không bật cổng link, **dọn outbox đã gửi ở cả 9 service** (hạ `outbox.retention` xuống 1 giờ), dọn dự án đã đóng ở project-svc + quality-svc (tiến độ, báo cáo chất lượng, mẫu, nhãn và uy tín giữ nguyên) |
| `e2e_cong_cu.py` | Công cụ gán nhãn mở rộng + gộp nhãn (kiến trúc 3.15): ảnh có khung kèm thuộc tính (OCR), điểm mốc, đường gấp khúc, mặt nạ, số, chép chữ, văn bản tự do — nộp sai bị từ chối đúng lý do, quality-svc tính đồng thuận, kết quả gộp và file COCO / CSV / YOLO; điểm mốc lệch nhau → tranh chấp → xin thêm người → người thứ ba phá thế hoà; văn bản có **quan hệ** giữa các đoạn; dữ liệu **danh sách** với xếp hạng (Borda) + thang điểm (trung vị); **theo dõi đối tượng** trong video; bài test đầu vào và câu vàng bằng điểm mốc (chấm theo đường chéo ảnh); đổi ngưỡng ghép bằng setting lúc đang chạy. Cần ffmpeg |
| `e2e_bao_mat_tai_khoan.py` | 2FA (bật, đăng nhập hai bước, sai mã / hết lượt, mã dự phòng, tắt, admin đặt lại), xác minh danh tính + đủ tuổi (một giấy tờ một tài khoản), rate limit dùng chung qua Redis |
| `e2e_cong_thanh_toan.py` | Danh sách cổng (không còn cổng giả lập), chọn cổng không mở / không chọn cổng → 400; VNPay ký URL, IPN giả bị từ chối, lệnh hết hạn (chỉ khi `.env` có khoá VNPay; MoMo tương tự); nạp chuyển khoản: admin từ chối / duyệt, một mã giao dịch ngân hàng chỉ duyệt một lần; quyền vào hàng chờ chi tiền rút |
| `e2e_hoa_don.py` | **Cần viết lại (C30, kiến trúc 3.72):** hoá đơn đã bỏ; thay bằng Thống kê chi tiêu của người thuê — số tổng / bảng theo dự án / chuỗi theo tháng khớp sổ cái, giao dịch lặp không cộng hai lần, xuất bản kê (tối đa 12 tháng, câu "không phải hoá đơn giá trị gia tăng", giới hạn lần / phút), API `/ledger/invoices/*` → 404 |
| `e2e_cong_bo_cau_loai.py` | Cổng link bỏ câu đã loại (kiến trúc 3.50, cách A): hai labeler báo cùng câu, người thuê bấm loại (không còn tự loại, 3.65) → câu bị loại, gate còn 3/4 câu mà không nạp lại cả dự án, phiên mới không còn câu đó; phiên mở trước lúc loại nộp sau → `gate.solved` chỉ đếm câu còn hiệu lực. Câu **vàng** bị loại (3.54): `v_gate_gold` không còn câu đó, gate còn 1 câu vàng, phiên cũ nộp → 409 `cau_hoi_doi`, khách không bị khoá link |
| `e2e_doi_soat.py` | Đối soát bằng job (kiến trúc 3.48): bản sao ClickHouse đủ lần chuyển của ngày đã khép; sửa thẳng số dư → đối chiếu toàn bộ báo lệch + email đội kỹ thuật; payment có lệnh nạp thành công mà sổ cái không ghi → đối soát lại ngày đó báo lệch + một việc tay; lùi giờ lệnh rút chưa được chuyển → admin có một thông báo "Lệnh rút tiền chưa được chuyển" (quét lại không thêm), admin bấm "Đã chuyển" → lệnh hoàn tất (3.66; **bộ này chưa cập nhật theo C17**). **Chạy một mình** (sửa số dư) |
| `e2e_bao_ve_du_an.py` | Nội dung nhạy cảm / NDA / yêu cầu xác minh, ép nghỉ giải lao (429), rời dự án, lời mời (email chưa có tài khoản, cần đồng ý), danh sách ưu tiên / chặn, đánh giá, gợi ý dự án, đơn hết hạn, xoá file sau khi đóng, đơn giá tối thiểu |
| `e2e_nhap_nguon_ngoai.py` | Nhập dữ liệu từ S3 (MinIO), danh sách URL, Google Drive; chặn SSRF |
| `e2e_xuat_mo_rong.py` | Khung xoay, track ẩn / hiện lại, xuất yolo-obb / yolo-seg / voc / coco-keypoints / conll / mot, bộ đệm kết quả gộp |
| `e2e_cham_va_uy_tin.py` | Dự án nhiều loại công cụ chấm xong thì uy tín tính ngay (không còn Dawid–Skene / alpha, kiến trúc 3.42); quality không còn bảng bản sao, tắt project-svc lúc đóng thu bài → yêu cầu chấm nằm chờ, chạy lại thì worker chấm qua gRPC; labeler xem lại bài theo từng câu (việc nền, giữ tạm, quyền xem, câu vàng chỉ đúng / sai — kiến trúc 3.45) |
| `e2e_lich_su_request.py` | Lịch sử request + thống kê ngày (3.56, 3.57) — **chạy riêng** (tắt / bật ClickHouse, Kafka; gửi message hỏng vào topic; giữ khoá tổng hợp): một dòng / request, cột lọc + hai cột JSON `request` / `response`; giữ nguyên header (thứ tự, header lặp) / mật khẩu / nội dung trả về, đúng người gọi, IP dạng IPv4; file và JSON byte hỏng chỉ SHA-256 + kích thước; chữ 17 MiB giữ nguyên văn; email SMTP là bản ghi chiều ra, `transactional_emails.body` còn; ClickHouse dừng → request vẫn chạy, hai trang 503, bật lại vào đủ; Kafka dừng → gateway vẫn trả lời ngay, bật lại bản ghi tới; message hỏng → log Error kèm message gốc; `admin_ch` không sửa / xoá được, TTL 30 ngày trong bảng; thống kê tới hôm qua từ ngày sớm nhất có dữ liệu, không hổng, khớp SQL nguồn, hôm nay không tính, "Tổng hợp ngay" khi đủ không thêm dòng, đang khoá → 409; quyền, bộ lọc, con trỏ |
| `e2e_hang_doi_duyet.py` | Duyệt từng loại đơn ở API của service chủ (xác minh danh tính, dự án, giới thiệu nghi lạm dụng; không còn khiếu nại / báo cáo link — 3.63, 3.64; link: admin tra theo mã `GET /links/admin/by-code/{code}` rồi vô hiệu hoá — hàng đợi chung đã bỏ, 3.33), audit lượt xem giấy tờ (S-07), cổng link chỉ cho công cụ làm nhanh, mẫu bài toán, audit chỉ-ghi-thêm ở mức CSDL, cảnh báo DLQ |
| `e2e_cau_hoi.py` | Câu hỏi theo công cụ (3.34, 3.35): lưu nháp được khi công cụ thiếu câu hỏi nhưng chưa publish được (`chua_co_cau_hoi` + `toolsMissingQuestion`), gửi `labelSchema.question` / `tools[].hint` → 400, câu hỏi công cụ cắt khoảng trắng, nhóm `guideline` không còn, dòng nạp kèm `question` (ngữ cảnh riêng của mẫu), chống trùng theo (nội dung, câu hỏi), `PUT .../samples/{id}/question` (đặt / bỏ / trùng → 409 / sau publish → 409), có câu vàng vẫn sửa được câu hỏi công cụ nhưng không đổi được công cụ, bài làm trả câu riêng của mẫu (không gộp câu chung) + tập nhãn có câu hỏi công cụ, view `v_gate_samples` có cột `question` không còn COALESCE, mẫu bài toán seed có câu hỏi ở mọi công cụ |
| `e2e_bao_loi_theo_cau.py` | Báo lỗi câu gộp theo câu (3.65: C14, C18, C22): hai labeler báo cùng một câu (lý do khác nhau) + một người báo câu khác → danh sách 2 dòng, `reportCount` / `reasons` đúng, `totalReports` = 3, không có id người báo, **không tự loại**; người thuê bỏ qua câu 2 → `dismissed`, loại câu 1 → `excluded`, gọi lại không đổi gì, hành động lạ → 400, labeler / người thuê khác bị chặn, API xử lý từng lượt đã bỏ; dự án có câu bị loại chạy tới Hoàn thành → kết quả + file xuất JSON / CSV không có câu đó; nạp hai file ảnh giống hệt → còn 1 câu, `skippedDuplicates` = 1; `?state=ready|failed|processing|all` (+ `trangThai` cũ); chọn câu vàng là câu lỗi → 400 `mau_chua_san_sang` |
| `e2e_thong_bao_realtime.py` | Ngôn ngữ thông báo, WebSocket qua gateway (vé ký HMAC: dùng lại trong hạn được, sửa thân / quá hạn → mã đóng 4401), thông báo toàn hệ thống lưu một dòng (đọc / đã đọc theo con trỏ, realtime theo vai trò, email bỏ qua người tắt, giới hạn tốc độ — kiến trúc 3.55), email 2FA bắt buộc, thư mời người chưa có tài khoản, email cảnh báo DLQ, hạn giữ thông báo |
| `e2e_grpc_phu_thuoc.py` | Đọc chủ dữ liệu qua gRPC thay bản sao (kiến trúc 3.24): mở bài hỏi identity (tụt uy tín có hiệu lực ngay, không còn `labeler_cache`), kết quả dự án do quality gộp + bảng đệm `sample_results` (lần sau dùng lại), cấp độ / xếp hạng đọc số câu từ `project.attempts`. `E2E_PROFILE=demo`: **tắt identity** lúc mở bài → 503, bài đang làm vẫn mở; **tắt quality** → mẫu đã đệm vẫn xem được, mẫu phải tính lại → 503, chạy lại → 200 |
| `e2e_thanh_vien.py` | Vào dự án (kiến trúc 3.16): mời theo email / userId, một và nhiều người (kết quả từng dòng, giới hạn lô); **VD-S-16**: mời theo email ra cùng một kết quả cho email có / chưa có tài khoản / đã là thành viên / bị chặn, chủ dự án không thấy userId tới khi chấp nhận, lời mời câm, hạn mức email / 24 giờ (429 + `Retry-After`); mã mời (gõ tay, hết lượt, hết hạn, thu hồi, **6 người tranh 3 lượt**, dùng được khi dự án còn Nháp); kiểm cấp độ / uy tín ở `join`, lúc mời, mã mời và **trước** bài test; chế độ `approval` (gửi đơn, trùng, từ chối + thời gian chờ, rút, duyệt, uy tín tụt lúc duyệt, đơn tự đóng khi vào bằng đường khác) và `approval` kèm bài test (đạt → đơn kèm điểm); thông báo cho cả hai phía; nhận task thật sau khi vào. Cấp độ / uy tín đặt thẳng trong `identity_db.labeler_stats` |

Tài khoản người thuê do E2E tự tạo được **xác minh danh tính tự động** (nộp CCCD → admin duyệt → làm mới token; `tro_giup.dang_ky(..., xac_minh=True)`, mặc định) để các bộ cũ publish được như trước. Tương tự, mọi tài khoản E2E tự tạo được **xác thực email** bằng link thật trong Mailpit (`xac_thuc=True`, mặc định) — chưa xác thực thì không rút tiền / publish được.

**Giới hạn tần suất khi chạy E2E.** E2E đăng nhập / đăng ký hàng trăm lần từ một IP, vượt hạn mức mặc định của gateway (20 lần xác thực / phút / IP). `cho_san_sang.py`, `chay_hoi_quy.py` và `tro_giup.py` tự **nâng** các setting `gateway.rate_limit_*` lên rất lớn lúc bắt đầu; `chay_hoi_quy.py` trả về mặc định lúc kết thúc. Chạy lẻ một bộ rồi dừng giữa chừng thì hạn mức có thể còn ở mức cao — đặt lại ở màn hình setting admin nếu cần.

**Đối soát ngày seed.** Mỗi service tự seed, không theo thứ tự: payment-svc có thể đối soát các ngày seed (lùi về quá khứ) trước khi ledger-svc ghi xong lần nạp, nên ngày đó bị ghi "lệch" dù hai bên khớp. Khi mọi service đã sẵn sàng, `cho_san_sang.py` bấm **đối soát lại** các ngày lệch (`POST /payments/admin/reconciliation/run?day=`) và chờ kết quả mới. Lệnh nạp seed được duyệt ở payment và ghi sổ cái cùng một thời điểm (`SeedDeposit.LucThanhCong`), nên hai bên luôn rơi vào cùng một ngày.

Mật khẩu RabbitMQ (để kiểm DLQ) E2E đọc từ biến `E2E_RABBIT_PASSWORD`, hoặc từ `.env` khi `E2E_PROFILE=demo`, mặc định `dev_rabbit_pw` (máy dev).

Kết quả từng bộ ghi vào `tests/e2e/ket-qua/`. Địa chỉ và tên container đọc từ `moi_truong.py` (`E2E_PROFILE`, `E2E_GATEWAY`...).

---

### Test chạy nhiều bản (cần Postgres / Redis tạm)

Một số test chứng minh "hai bản cùng chạy không làm trùng" (khoá tư vấn, hạn thuê nạp mẫu, gửi email giữa lô, yêu cầu đối soát bền, nhận lại mục chờ của relay — kiến trúc 3.77) cần Postgres / Redis **thật**. Chúng bị bỏ qua nếu không đặt biến môi trường nên `dotnet test datn.slnx` / `pytest` vẫn xanh. Chạy bằng container tạm RIÊNG (không đụng stack demo):

```bash
docker run -d --rm --name datn-test-pg -e POSTGRES_PASSWORD=test -p 55432:5432 postgres:16-alpine
docker run -d --rm --name datn-test-pgvector -e POSTGRES_PASSWORD=test -p 55433:5432 pgvector/pgvector:pg16   # chỉ cho test migration của ml
docker run -d --rm --name datn-test-redis -p 56379:6379 redis:7-alpine
docker run -d --rm --name datn-test-es -p 59201:9200 -e discovery.type=single-node -e xpack.security.enabled=false -e ES_JAVA_OPTS="-Xms512m -Xmx512m" docker.elastic.co/elasticsearch/elasticsearch:8.15.3   # chỉ cho test ghi index tìm kiếm (xoá mọi index projects*)

DATN_TEST_PG="Host=127.0.0.1;Port=55432;Username=postgres;Password=test" DATN_TEST_REDIS=127.0.0.1:56379 DATN_TEST_ES=http://127.0.0.1:59201 dotnet test datn.slnx
cd services/quality && DATN_TEST_PG=postgresql://postgres:test@127.0.0.1:55432/postgres .venv/Scripts/python -m pytest tests/test_khoa_khoi_dong.py
cd services/ml      && DATN_TEST_PG=postgresql://postgres:test@127.0.0.1:55433/postgres .venv/Scripts/python -m pytest tests/test_khoa_khoi_dong.py
docker stop datn-test-pg datn-test-pgvector datn-test-redis datn-test-es
```

Mỗi test tự tạo một database riêng rồi xoá.

## 1. Yêu cầu

| Công cụ | Phiên bản | Ghi chú |
|---|---|---|
| Docker Desktop | bản mới | Chạy Postgres, RabbitMQ, MinIO |
| .NET SDK | 10 (xem [global.json](../global.json)) | `dotnet --version` |
| Git Bash | có sẵn khi cài Git | Các lệnh trong tài liệu viết cho bash |
| curl | có sẵn trong Git Bash | Trong **PowerShell 5.1**, `curl` là alias của `Invoke-WebRequest` nên phải gõ `curl.exe` |
| Python | **3.12** | Chạy `quality-svc` (mục 3). Cũng dùng cho mục 6.11 (tạo file ZIP ảnh) |
| FFmpeg (ffprobe) | tùy chọn | Đo thời lượng / kích thước audio, video khi nạp (mục 6.14). Windows: `winget install Gyan.FFmpeg`, mở terminal mới để có trong PATH. Không có thì manifest audio/video phải khai `durationSec` |

---

## 2. Khởi động hạ tầng

```bash
docker compose -f docker-compose.infra.yml --profile p0 --profile p1 --profile p2 --profile p3 --profile p6 up -d
docker ps --format "table {{.Names}}\t{{.Status}}"      # đợi mọi container (healthy)
```

`--profile p0` bật Postgres của identity, project, task, annotation **và admin** (setting hệ thống, mục 6.16). `--profile p1` bật thêm Postgres của ledger và payment. `--profile p2` bật hạ tầng cổng link: Postgres của link và gate, Redis riêng của gate, ClickHouse. `--profile p3` bật Postgres của quality. `--profile p6` bật Postgres của notification. RabbitMQ và MinIO thuộc nhóm core nên luôn được bật. Container `minio-init` chạy một lần để tạo bucket `datasets` rồi tự thoát, đó là bình thường.

| Thành phần | Cổng | Đăng nhập (dev) |
|---|---|---|
| RabbitMQ | 5672, UI **15672** | `datn` / `dev_rabbit_pw` |
| MinIO | 9000, UI **9001** | `datn` / `dev_minio_pw` |
| Postgres identity / project / task / annotation | 5401 / 5402 / 5403 / 5404 | `<tên>_user` / `dev_<tên>_pw` |
| Postgres ledger / payment | 5405 / 5406 | như trên |
| Postgres quality | 5421 | `quality_user` / `dev_quality_pw` |
| Postgres admin | 5411 | `admin_user` / `dev_admin_pw` |
| Postgres notification | 5410 | `notification_user` / `dev_notification_pw` |
| Mailpit (hộp thư giả, nhận mọi email) | SMTP 1025, UI **8025** | không cần. Mở http://localhost:8025 để đọc email thông báo |
| Postgres link / gate | 5407 / 5408 | `link_user` / `dev_link_pw`, `gate_user` / `dev_gate_pw` |
| Redis gate | 6381 | không mật khẩu (dev). `docker exec -it datn-redis-gate redis-cli` |
| ClickHouse gate | HTTP **8123** | `gate_user` / `dev_gate_pw`, database `gate_db`; lịch sử request: `admin_ch` / `dev_ch_request_log_pw`, database `request_log` (demo: mật khẩu `CH_REQUEST_LOG_PASSWORD` trong `.env`) |
| Kafka (KRaft một node) | **9092** (máy dev), `kafka:29092` (trong mạng docker) | không mật khẩu. Topic `request-log`, `gate.click-validated`, `gate.solved` (6 phân vùng) và `gate.click-validated.dlt`, `gate.solved.dlt` (3 phân vùng, giữ 30 ngày) do `kafka-init` tạo (3.56, 3.75). Xem bản ghi lỗi: `kafka-console-consumer.sh --bootstrap-server kafka:9092 --topic gate.solved.dlt --from-beginning --property print.headers=true`; offset nhóm nhận: `kafka-consumer-groups.sh --bootstrap-server kafka:9092 --describe --group ledger-svc.click-validated` (hoặc `project-svc.gate-solved`). Xem: `docker exec -it datn-kafka /opt/kafka/bin/kafka-console-consumer.sh --bootstrap-server localhost:29092 --topic request-log --max-messages 1` |

Ví dụ mở psql: `docker exec -it datn-db-ledger psql -U ledger_user -d ledger_db`

---

## 3. Chạy các service

| Service | Cổng | Lệnh |
|---|---|---|
| gateway (Ocelot) | **8080** | `dotnet run --project services/gateway/Crowd.Gateway.Api` |
| admin-svc | 8111 | `dotnet run --project services/admin/Crowd.Admin.Api` |
| identity-svc | 8101 | `dotnet run --project services/identity/Crowd.Identity.Api` |
| project-svc (gồm làm bài + nhãn) | 8102 | `dotnet run --project services/project/Crowd.Project.Api` |
| ledger-svc | 8105 | `dotnet run --project services/ledger/Crowd.Ledger.Api` |
| payment-svc | 8106 | `dotnet run --project services/payment/Crowd.Payment.Api` |
| link-svc | 8107 | `dotnet run --project services/link/Crowd.Link.Api` |
| gate-svc | 8108 | `dotnet run --project services/gate/Crowd.Gate.Api` |
| notification-svc | 8110 | `dotnet run --project services/notification/Crowd.Notification.Api` |
| assistant-svc (trợ lý trò chuyện; cần Postgres `db-assistant` + Ollama khi có model) | 8113 | `dotnet run --project services/assistant/Crowd.Assistant.Api` |
| quality-svc (Python) | 8201 | `cd services/quality && .venv/Scripts/python -m app.main` |
| media-svc (Python) | 8109 | `cd services/media && .venv/Scripts/python -m app.main` |

**quality-svc lần đầu** cần tạo môi trường Python (một lần):

```bash
cd services/quality
python -m venv .venv
.venv/Scripts/pip install -r requirements.txt      # Linux/macOS: .venv/bin/pip
.venv/Scripts/python -m pytest -q                   # 193 test logic: đồng thuận, gộp nhãn (bộ ví dụ chung với C#), uy tín, hợp đồng envelope, setting
```

**media-svc lần đầu** (phát file mẫu qua token (file gốc, có Range) + bản xem trước dùng chung — **không có database**, chỉ cần RabbitMQ + MinIO):

```bash
cd services/media
python -m venv .venv
.venv/Scripts/pip install -r requirements.txt
.venv/Scripts/python -m pytest -q                   # token chéo C#/Python, phát file gốc + Range + token hết hạn, bản xem trước (ffmpeg thật nếu có trong PATH)
```

Biến `MEDIA_*` chỉ giữ hạ tầng ([app/config.py](../services/media/app/config.py)): RabbitMQ, MinIO, `MEDIA_GRANT_KEY` (phải **trùng** `MediaLinks:GrantKey` của project / task / annotation / gate). Image cần `ffmpeg` (cắt clip xem trước; đã cài trong Dockerfile) — máy chạy tay cần `ffmpeg` / `ffprobe` trong PATH. Từ C23 không còn `MEDIA_WATERMARK_KEY`, bộ đệm `MEDIA_AV_CACHE_*`, font, PyAV / Pillow.

Biến môi trường tiền tố `QUALITY_` chỉ còn giữ phần hạ tầng (chuỗi kết nối, RabbitMQ, JWKS, môi trường — xem [app/config.py](../services/quality/app/config.py)). Production phải đặt `QUALITY_ENVIRONMENT=Production` (tắt seed). Trọng số uy tín, nhịp worker việc chờ… là **setting hệ thống** (mục 6.16).

- **Thứ tự không quan trọng.** Mỗi service tự migrate database của mình khi khởi động (VD-O-03), rồi tự seed (mục 4). Các service không gọi nhau lúc seed.
- **Setting:** mỗi service nạp bản sao setting trong DB của mình rồi xin admin-svc phát lại toàn bộ. admin-svc chưa chạy thì service dùng giá trị mặc định của catalog, khi admin-svc lên sẽ tự đồng bộ (log `Setting: nap N gia tri tu ban sao, da xin admin-svc phat lai`).
- **Mọi request đều đi qua gateway `http://localhost:8080`.** Gọi thẳng cổng 81xx chỉ dùng để debug.
- Khi khởi động lần đầu trên database trống, log mỗi service sẽ có một dòng `Seed ...`:

```text
Setting: khoi tao 83 khoa moi, 83 khoa trong danh muc     (admin-svc, lần đầu)
Seed identity: tao 7 tai khoan, mat khau chung 'Matkhau@123'
Seed project: tao 7 du an, 34 mau
Seed task: 7 du an, 34 task, 14 luot da nop
Seed annotation: tao 14 nhan
Seed ledger: 6 ky quy, 7 lan chi tra
Seed payment: tao 2 lenh nap
Seed quality: them 5 / 5 du an          (log của quality-svc, định dạng Python)
```

Từ lần chạy thứ hai, log sẽ là `Seed ...: da co du lieu seed — bo qua` (identity, payment) hoặc `da du du an seed — bo qua` (project, task, annotation, ledger). DB cũ chỉ có P1–P4 thì lần chạy đầu sau khi cập nhật code sẽ seed thêm P5–P7.

Nếu muốn bật cả 11 service C# trong **một** terminal Git Bash (log ghi ra thư mục `logs/`):

```bash
mkdir -p logs
dotnet run --project services/admin/Crowd.Admin.Api           > logs/admin.log 2>&1 &
dotnet run --project services/identity/Crowd.Identity.Api     > logs/identity.log 2>&1 &
dotnet run --project services/project/Crowd.Project.Api       > logs/project.log 2>&1 &
dotnet run --project services/ledger/Crowd.Ledger.Api         > logs/ledger.log 2>&1 &
dotnet run --project services/payment/Crowd.Payment.Api       > logs/payment.log 2>&1 &
dotnet run --project services/link/Crowd.Link.Api             > logs/link.log 2>&1 &
dotnet run --project services/gate/Crowd.Gate.Api             > logs/gate.log 2>&1 &
dotnet run --project services/notification/Crowd.Notification.Api > logs/notification.log 2>&1 &
dotnet run --project services/gateway/Crowd.Gateway.Api       > logs/gateway.log 2>&1 &
grep -h "Seed " logs/*.log        # đợi ~20 giây rồi xem kết quả seed
```

Thư mục `logs/` chỉ để xem tạm. File `*.log` đã nằm trong `.gitignore`.

---

## 4. Dữ liệu seed

### 4.1 Cơ chế

```text
            shared/seeding/KichBanSeed.cs   ← MỘT kịch bản, nguồn sự thật duy nhất
                          │  (ID tất định: SeedIds.Tu("project:p1") → luôn cùng một Guid)
   ┌──────────┬───────────┼────────────┬─────────────┬────────────┐
identity    project      task       annotation      ledger      payment
tài khoản   dự án, ảnh   task,      nhãn +          ký quỹ,     lệnh nạp
            (MinIO),     lượt nộp   duyệt/khiếu nại chi trả
            câu vàng
```

- **Mỗi service tự ghi phần của mình vào database riêng.** Không service nào ghi vào DB của service khác, đúng nguyên tắc database-per-service.
- **ID khớp nhau giữa các service** vì được tính tất định từ tên. Ví dụ dự án P1 ở project-svc, quality-svc và ledger-svc đều là `3d904a1a-3920-530b-b055-793baae64f1b`.
- **Seed đi qua code nghiệp vụ thật, không ghi bảng bằng tay:**
  - Domain: `LabelingProject.Tao` → `YeuCauPublish` → `Duyet`, `Assignment.Tao` → `Nop`, `LabelAnnotation.Duyet` / `TuChoi` / `KhieuNai`.
  - Service: `MoneyFlowService` của ledger.
  - Processor: ledger phát lại các event nạp tiền, `project.publish_requested`, `project.published`, `project.graded` vào chính processor của mình.
  - gate-svc không seed: dự án bật cổng link lên cổng khi publish (kéo mẫu qua gRPC).
  - Nhờ vậy kịch bản sai luật (ví dụ ngân sách không đủ ký quỹ) sẽ ném lỗi ngay khi seed.
- **quality-svc (Python) không đọc được kịch bản C#**, nên test [QualitySeedSnapshotTests](../shared/test/seeding-tests/QualitySeedSnapshotTests.cs) xuất kết quả chấm của các dự án seed (đề bài / bài nộp / nhãn quality đọc qua gRPC từ project-svc) ra [shared/seeding/quality-seed.json](../shared/seeding/quality-seed.json), quality-svc nạp file này lúc khởi động. Sửa kịch bản thì chạy `UPDATE_SEED_SNAPSHOT=1 dotnet test shared/test/seeding-tests`.
- **Seed không phát event nào ra RabbitMQ.** Code nghiệp vụ có xếp event vào outbox, nhưng seeder gỡ các event đó trước khi lưu (`SeedOutbox.BoEventChuaGui`), vì service nào cũng đã tự seed phần của mình.
- **Ledger seed bằng "đồng hồ lùi về quá khứ"** (`DongHoCoDinh`): mỗi lần chi ghi đúng thời điểm của kịch bản. Tiền vào thẳng ví khả dụng (không treo — kiến trúc 3.52), nên labeler rút được ngay.
- **Chỉ chạy khi môi trường là `Development` và `Seed:Enabled = true`** ([`SeedSwitch`](../shared/seeding/SeedHelpers.cs)). Ở production, quên tắt cờ cũng không seed được.
- **Chạy lại an toàn, theo từng dự án:** dự án nào đã có thì bỏ qua, dự án mới thêm vào kịch bản thì được seed thêm. Ví dụ DB cũ đã có P1–P4 thì lần chạy sau chỉ thêm P5–P7.
- [shared/test/seeding-tests](../shared/test/seeding-tests/KichBanSeedTests.cs) kiểm kịch bản đúng luật: ngân sách ≥ ký quỹ tối thiểu, không vượt redundancy, reviewer không tự duyệt, khiếu nại còn trong hạn…

### 4.2 Tài khoản (mật khẩu chung `Matkhau@123`)

| Key | Email | ID | Vai trò | Dùng để test |
|---|---|---|---|---|
| admin | `admin@crowd.local` | `e142c9aa-4f06-542c-9ac7-7c9bbaa6f65a` | admin | Duyệt dự án, phân xử khiếu nại, đối soát |
| biz1 | `nguoithue1@crowd.local` | `37665dec-c58e-5c8f-a244-476f27222311` | business (Hoàng Minh Tuấn) | Chủ P1–P7, đã nạp 2.000.000đ |
| biz2 | `nguoithue2@crowd.local` | `d3b5a5c5-0232-5935-9e4a-55812983f1a6` | business (Đỗ Thu Hà) | **Chưa có tiền**, có một lệnh nạp 1.000.000đ chưa trả. Chủ P8 |
| biz3 | `nguoithue3@crowd.local` | `486d104d-d5e8-56d0-b86c-cb66afaa58b0` | business (Vũ Quang Huy) | Đã nạp 1.500.000đ (chuyển khoản `VCB-SEED-0003`). Chủ P9, P10, P14 |
| biz4 | `nguoithue4@crowd.local` | `9aaa0415-8b76-5e26-818b-03ee8d60d412` | business (Phan Thị Mai Anh) | Đã nạp 1.000.000đ (`VCB-SEED-0004`). Chủ P11, P12, P13 |
| biz5 | `nguoithue5@crowd.local` | `e707f9a3-0f0f-5671-9b09-e5d753043142` | business (Nguyễn Hoàng Long) | Đã nạp 2.000.000đ. Chủ P15, P18, P21, P23, P31, P32, P33 |
| biz6 | `nguoithue6@crowd.local` | `24bb5aa0-25fb-5f95-a839-219ade97a74f` | business (Trần Khánh Linh) | Đã nạp 2.000.000đ. Chủ P16, P19, P20, P26, P27, P29, P35, P37 |
| biz7 | `nguoithue7@crowd.local` | `f1089c78-83d0-5a5e-a8a9-71a78bd59992` | business (Lý Gia Bảo) | Đã nạp 2.000.000đ. Chủ P17, P22, P24, P25, P28, P30, P34, P36 |
| lab1 | `labeler1@crowd.local` | `1f5e19a7-9f58-589b-8c74-45334ff35d05` | labeler | Có **63.000đ rút được ngay**, 2 nhãn P1 chờ duyệt. Thành viên P1, P5, P6, P7 |
| lab2 | `labeler2@crowd.local` | `0398f264-d694-5176-9614-844201175b74` | labeler | Ở P1: 1 nhãn được duyệt, 1 bị từ chối, 1 đang khiếu nại. Thành viên P1, P5, P7 |
| lab3 | `labeler3@crowd.local` | `14299c5f-f7c3-5075-b65a-cd4fbc2aa194` | labeler | Chưa vào dự án nào, dùng để test tham gia và bài test đầu vào |
| rev1 | `reviewer1@crowd.local` | `0d352aaf-338d-5930-8bd7-e737a04e3ba3` | labeler (**reviewer của P1**) | Duyệt nhãn với tư cách reviewer |
| lab4 | `labeler4@crowd.local` | `c75e294c-683b-5a8b-8c88-51d4bb7621f3` | labeler (Võ Thu Trang) | Có 30.000đ từ P25; bài chờ chấm ở P15, P19, P22, P28, P37 |
| lab5 | `labeler5@crowd.local` | `40ffa716-4503-5f04-bb40-44d802d99fed` | labeler (Đặng Quốc Việt) | Có 65.000đ từ P25 và P35; bài chờ chấm ở P15, P17, P20, P24, P30 |
| lab6 | `labeler6@crowd.local` | `1c500d3e-4d13-5feb-bde1-6c3448490c07` | labeler (Bùi Ngọc Hân) | Có 35.000đ từ P35, trượt P25; bài chờ chấm ở P16, P21, P22, P27, P30, P31 |
| lab7 | `labeler7@crowd.local` | `d8a6a4a4-45ce-5ba5-967b-1aed251180a4` | labeler (Ngô Đức Thịnh) | Có 35.000đ từ P35; bài chờ chấm ở P17, P21, P23, P32, P36 |
| lab8 | `labeler8@crowd.local` | `d5970aaf-0548-5ebf-b24a-92d6739a9ce6` | labeler (Hồ Thanh Tâm) | Bài chờ chấm ở P18, P20, P24, P31, P37 |

`rev1` có vai trò hệ thống là `labeler`. "Reviewer" là vai trò *trong dự án*, do chủ dự án gán.

Bảy người thuê seed đã được **xác minh danh tính** sẵn (`verified`), nên publish được ngay. Người thuê đăng ký mới phải nộp CCCD và chờ admin duyệt (mục 6.18).

### 4.3 Dự án (dữ liệu thật)

Ảnh, ghi âm và văn bản của mọi dự án seed là **dữ liệu thật** lấy từ các bộ dữ liệu công khai (TrashNet, Beans, Oxford-IIIT Pet, VLSP 2020, tiêu đề báo tiếng Việt, bình luận Thế Giới Di Động, cặp câu trả lời Orca DPO bản gốc tiếng Anh). Script [tai_du_lieu.py](../shared/seeding/du-lieu-that/tai_du_lieu.py) (P1–P14) và [tai_du_lieu_them.py](../shared/seeding/du-lieu-that/tai_du_lieu_them.py) (P15–P37) tải một lần, file được commit trong `shared/seeding/du-lieu-that/` (~26 MB) và **nhúng vào assembly** `Crowd.Seeding`, nên seed chạy được khi không có mạng. Nguồn, giấy phép và cách chọn mẫu: [NGUON-DU-LIEU.md](../shared/seeding/du-lieu-that/NGUON-DU-LIEU.md). Đáp án của câu vàng và bài làm của labeler seed lấy từ **nhãn gốc** của bộ dữ liệu.

Tên dự án là tên tiếng Việt thật (không còn tiền tố `[Seed]`); E2E tìm dự án seed theo ID tất định (`seed_id("project:p1")` trong [moi_truong.py](../tests/e2e/moi_truong.py)).

Từ đợt **dự án làm trung tâm** (kiến trúc mục 3.18) mỗi dự án có tiền thưởng **mỗi suất** (`R`), **số suất** (`S`) và **ngưỡng đạt** `t`; ký quỹ = `S × (R + 30% phí)`. Mỗi labeler làm **một bài** gồm mọi câu của dự án.

| Key | ID | Trạng thái | Loại | Thưởng × suất | `t` | Ký quỹ | Đặc điểm |
|---|---|---|---|---|---|---|---|
| **P1** | `3d904a1a-3920-530b-b055-793baae64f1b` | `running` | ảnh | 50.000 × 3 | 80% | 195.000 | *Phân loại rác thải sinh hoạt tại nguồn* — 12 ảnh TrashNet (11 câu + 1 câu vàng). lab1 **đã nộp bài**, lab2 **đang làm dở** (3/11 câu), rev1 là thành viên chưa làm — còn 1 suất trống (lab2 đang giữ một suất) |
| **P2** | `2ae9dc42-5b32-518d-b24f-cdd7da800a96` | `pendingApproval` | ảnh | 20.000 × 3 | 80% | 78.000 | *Nhận diện bệnh trên lá cây đậu* — 9 ảnh Beans (`khoe_manh`, `dom_goc_la`, `gi_sat`). Chờ admin duyệt. **Tự hủy sau 72 giờ** nếu không ai duyệt |
| **P3** | `32cdcbe6-837a-5c7c-929d-607db130deba` | `draft` | văn bản | 30.000 × 3 | 80% | — | *Đánh giá cảm xúc bình luận điện thoại* — 12 bình luận Thế Giới Di Động; `cam_xuc` (chọn một) + `khia_canh` (chọn nhiều). Đã cấu hình đủ, `readiness` = ready. Dùng để test saga publish |
| **P4** | `2fde6d4c-ee31-57ae-8632-b2e6e0721217` | `running` | ảnh | 40.000 × 3 | 80% | 156.000 | *Phân loại rác thải – yêu cầu bài kiểm tra đầu vào* — 8 ảnh + 3 ảnh test. **Bắt buộc test đầu vào**: 3 câu, đậu khi đúng ≥ 60% |
| **P5** | `8dc63fe1-e23e-5097-b891-51fe72b61245` | `running` | văn bản | 20.000 × 3 | 80% | 78.000 | *Gán nhãn cảm xúc và thực thể cho tiêu đề báo* — 9 tiêu đề; `cam_xuc` (classification) + `thuc_the` (span). lab1 đang làm dở |
| **P6** | `8309618e-25b2-5b99-a301-0632197c96e1` | `running` | âm thanh | 25.000 × 3 | 70% | 97.500 | *Chép lời và đánh dấu đoạn ghi âm tiếng Việt* — ghi âm VLSP 2020 37,88 giây cắt 4 đoạn 10 giây + một ghi âm 9 giây; `loi_noi` (transcription) + `doan` (temporalSegment) |
| **P7** | `12d52faa-09b4-5cd1-b21d-16984c952fec` | `completed` | cặp | 30.000 × 3 | 80% | 117.000 | *So sánh câu trả lời của trợ lý AI* — 5 cặp Orca DPO tiếng Anh, thẻ ngôn ngữ `en` (câu tốt hơn xen kẽ ở A/B). Đã chấm 4 ngày trước, hoàn thành 1 ngày trước: lab1, lab2 **đạt** (100%), rev1 **trượt** (0%) → 2 bài được trả 30.000, suất thứ ba hoàn về ví |

**P8** (`00ed5dcd-3888-5f15-a4d8-ab7c5692f5ad`, chủ là **biz2**, `draft`, 40.000 × 3 suất, `t` = 75%): *Khoanh vùng vật thể rác thải* — 6 ảnh TrashNet có vật thể nằm chéo; tập nhãn hình học `khung` (bbox **xoay được**, lớp `chai_lo` / `lon` / `hop`), `vung` (polygon), `diem` (keypoint). Bấm publish để thử cả luồng với khung xoay và các định dạng xuất mới. Ở chế độ dev, admin-svc seed sẵn 4 mẫu bài toán (`GET /templates`).

**P9–P14** — hai người thuê khác (biz3, biz4), để danh sách việc, gợi ý dự án và trang admin có nhiều chủ dự án như thật. Ký quỹ = `S × (R + 30% phí)`; chưa labeler seed nào làm.

| Key | ID | Chủ | Trạng thái | Loại | Thưởng × suất | `t` | Ký quỹ | Đặc điểm |
|---|---|---|---|---|---|---|---|---|
| **P9** | `1d0ddc73-54c2-5a15-b674-124f84f04e8c` | biz3 | `running` | ảnh | 30.000 × 3 | 75% | 117.000 | *Nhận diện giống chó mèo trong ảnh* — 12 ảnh Oxford-IIIT Pet (11 câu + 1 câu vàng), công cụ `giong` với 4 lớp `meo_ba_tu`, `meo_xiem`, `cho_shiba`, `cho_samoyed` |
| **P10** | `b9006daa-9231-5c0e-aac6-f4a12d3e7587` | biz3 | `pendingApproval` | ảnh | 25.000 × 3 | 80% | 97.500 | *Phân loại rác thải sáu nhóm cho máy phân loại tự động* — 12 ảnh TrashNet đủ 6 lớp (thêm `bia_carton`, `rac_khac`), công cụ `nhom`. Chờ admin duyệt |
| **P11** | `d88aebb7-4349-5f1f-a2a2-c3bacf85d39d` | biz4 | `running` | văn bản | 15.000 × 3 | 75% | 58.500 | *Phân loại sắc thái tiêu đề tin xe cộ và đời sống* — 12 tiêu đề báo, công cụ `sac_thai` |
| **P12** | `a9292e79-8c09-5218-ae67-670abcca1ef0` | biz4 | `running` | văn bản | 30.000 × 3 | 70% | 117.000 | *Đánh giá cảm xúc và khía cạnh bình luận điện thoại – đợt 2* — 12 bình luận khác P3; `cam_xuc` + `khia_canh` |
| **P13** | `40bf1f64-4ea8-5780-8228-1cab91291297` | biz4 | `draft` | âm thanh | 20.000 × 3 | 70% | — | *Chép lời ghi âm tiếng Việt chủ đề đời sống* — 6 ghi âm VLSP 2020 nguyên file (4,6–7,3 giây), chép lời cả file |
| **P14** | `0f2b2835-2be6-594c-bb89-b7369e91327b` | biz3 | `running` | cặp | 30.000 × 3 | 80% | 117.000 | *So sánh câu trả lời của trợ lý AI – đợt 2* — 6 cặp Orca DPO tiếng Anh khác P7 |

**P15–P37** — ba người thuê (biz5–biz7) và năm labeler (lab4–lab8), phỏng theo các bài toán gán nhãn thật đã công bố. Cùng P1–P14, kịch bản có đủ **6 loại dữ liệu và 14 công cụ**. Kịch bản nằm ở [KichBanSeed.DuAnThem.cs](../shared/seeding/KichBanSeed.DuAnThem.cs).

| Key | ID | Chủ | Trạng thái | Loại | Thưởng × suất | `t` | Ký quỹ | Đặc điểm | Bài đã nộp |
|---|---|---|---|---|---|---|---|---|---|
| **P15** | `85fbc42b-4e19-5fdc-9be3-a5c25a4d5916` | biz5 | `running` | ảnh | 40.000 × 4 | 75% | 208.000 | *Khoanh biển báo trên ảnh đường phố Việt Nam* — 8 ảnh; `bien` (bbox + thuộc tính `tinh_trang`) | lab4, lab5 |
| **P16** | `ce5d8c79-41a1-52fd-8125-9e8e1d7bd32d` | biz6 | `running` | ảnh | 50.000 × 3 | 75% | 195.000 | *Khoanh và đếm tế bào máu trên ảnh kính hiển vi* — 8 ảnh BCCD; `te_bao` (bbox) + `so_hong_cau` (number) | lab6 |
| **P17** | `58b38959-062c-5e87-a935-1d77ebac65d3` | biz7 | `running` | ảnh | 60.000 × 3 | 70% | 234.000 | *Tô vùng từng món trên đĩa thức ăn* — 8 ảnh FoodSeg103; `mon` (mask) | lab5, lab7 |
| **P18** | `9eb573a0-f43c-5ac1-9618-72417c753946` | biz5 | `running` | ảnh | 35.000 × 3 | 70% | 136.500 | *Vẽ vạch kẻ đường và mép đường* — 7 ảnh BDD100K; `vach` (polyline) | lab8 |
| **P19** | `82951bfc-68ee-5f8f-9886-ed204c71e682` | biz6 | `running` | ảnh | 45.000 × 3 | 75% | 175.500 | *Lấy thông tin trên hoá đơn mua hàng* — 5 hoá đơn SROIE; `truong` (bbox + thuộc tính chữ `noi_dung`) | lab4 |
| **P20** | `6a050fe3-58bb-5789-8215-afb5d1a34356` | biz6 | `running` | ảnh | 30.000 × 3 | 80% | 117.000 | *Chép lại chữ viết tay tiếng Việt* — 10 dòng chữ; `chu` (transcription trên ảnh) | lab5, lab8 |
| **P21** | `94ab6124-98fb-57fd-9f32-eb8c141f3c3c` | biz5 | `running` | ảnh | 45.000 × 5 | 70% | 292.500 | *Mô tả cảnh đường phố cho người khiếm thị* — 8 ảnh; `mo_ta` (freeText) | lab6, lab7 |
| **P22** | `d3886860-789d-5ea5-8e4d-b2bdca87eb3c` | biz7 | `running` | ảnh | 40.000 × 3 | 75% | 156.000 | *Đánh dấu điểm mốc trên cơ thể hổ* — 8 ảnh Tiger-Pose; `diem` (keypoint, 12 điểm) | lab4, lab6 |
| **P23** | `093e196a-b786-5fdb-b429-8f5edccb56dc` | biz5 | `running` | ảnh | 50.000 × 3 | 70% | 195.000 | *Khoanh máy bay, tàu thuyền, xe trên ảnh vệ tinh* — 8 ảnh DOTA; `vat_the` (bbox xoay) | lab7 |
| **P24** | `c089e0ab-ba4e-59f0-b5c2-1790e0e3ab48` | biz7 | `running` | ảnh | 45.000 × 3 | 70% | 175.500 | *Khoanh mái nhà trên ảnh vệ tinh* — 6 ảnh; `mai_nha` (polygon) | lab5, lab8 |
| **P25** | `2c4930ac-26fa-5ccf-88fb-885039b156b6` | biz7 | `completed` | ảnh | 30.000 × 3 | 80% | 117.000 | *Nhận diện bệnh trên lá lúa* — 12 ảnh; `tinh_trang` (classification). lab4, lab5 **đạt** (100%, 91%), lab6 **trượt** (50%) | đã chấm |
| **P26** | `06c008b2-2be0-518d-a8ff-e9ca7e696111` | biz6 | `running` | văn bản | 25.000 × 5 | 75% | 162.500 | *Phân loại ý kiến sinh viên về giảng dạy* — 12 ý kiến UIT-VSFC + 3 câu test đầu vào; `cam_xuc` + `chu_de` (classification) | — |
| **P27** | `cffb7f32-212a-57d1-9be2-df1e2a46c16e` | biz6 | `running` | văn bản | 30.000 × 3 | 75% | 117.000 | *Đánh dấu thông tin trong tin tức y tế* — 8 câu PhoNER; `thuc_the` (span) | lab6 |
| **P28** | `4ca3fa21-b021-5370-9adc-ec3d795f085c` | biz7 | `running` | văn bản | 50.000 × 3 | 70% | 195.000 | *Dịch câu về máy tính từ tiếng Anh sang tiếng Việt* — 8 câu PhoMT; `ban_dich` (freeText) | lab4 |
| **P29** | `487ea898-fd4d-5391-9476-56b77d1f0309` | biz6 | `pendingApproval` | văn bản | 40.000 × 3 | 70% | 156.000 | *Tóm tắt bài viết tiếng Việt* — 6 bài; `tom_tat` (freeText). Chờ admin duyệt | — |
| **P30** | `b3bb31d3-136c-5b32-8d83-f97a65f6bb8c` | biz7 | `running` | cặp | 20.000 × 5 | 70% | 130.000 | *Chấm độ giống nghĩa của hai câu* — 12 cặp STS; `do_giong` (number 0–5) | lab5, lab6 |
| **P31** | `af091e14-9f8a-5188-9b79-198292510349` | biz5 | `running` | âm thanh | 25.000 × 3 | 75% | 97.500 | *Chép lời và phân loại câu nói hằng ngày* — 10 ghi âm FOSD; `loi_noi` (transcription) + `kieu_cau` (classification) | lab6, lab8 |
| **P32** | `70d77e41-9bf2-562b-9088-b7bc932fb56a` | biz5 | `running` | âm thanh | 30.000 × 3 | 75% | 117.000 | *Nhận diện tiếng động trong nhà và ngoài phố* — 12 ghi âm ESC-50; `loai` (classification) + `doan` (temporalSegment) | lab7 |
| **P33** | `1274a4c3-1834-5f2e-bda5-eb9e90bcd46f` | biz5 | `running` | video | 80.000 × 3 | 65% | 312.000 | *Theo dõi xe cộ trong video giao thông* — 2 video cắt 6 đoạn 10 giây; `xe` (track) + `so_xe_may` (number) | — |
| **P34** | `d6ea03d3-3de7-5f2c-94f5-96fb0c371d3f` | biz7 | `running` | video | 60.000 × 3 | 65% | 234.000 | *Đánh dấu hành vi động vật trong video* — 4 video cắt 6 đoạn 20 giây; `hanh_vi` (temporalSegment) + `mo_ta` (freeText) | — |
| **P35** | `e5b94ea8-c614-5b96-a795-d0e3e5624917` | biz6 | `completed` | video | 35.000 × 3 | 80% | 136.500 | *Nhận diện môn thể thao trong video ngắn* — 12 video UCF101; `mon` (classification). Cả ba **đạt** (100%, 100%, 83%) | đã chấm |
| **P36** | `6f86c89c-6baf-570b-b151-c834db85cf1e` | biz7 | `running` | danh sách | 40.000 × 3 | 70% | 156.000 | *Xếp hạng câu trả lời của trợ lý AI* — 5 nhóm UltraFeedback tiếng Anh; `xep_hang` (ranking) | lab7 |
| **P37** | `f3ed1d47-2549-52c9-a4ac-4a19cfe4ae20` | biz6 | `running` | danh sách | 20.000 × 3 | 70% | 78.000 | *Xếp hạng bình luận điện thoại theo mức hài lòng* — 5 nhóm bình luận; `xep_hang` (ranking) | lab4, lab8 |

P1 và P4 dùng tập nhãn có một công cụ phân loại tên `label` với các lớp `giay`, `nhua`, `kim_loai`, `thuy_tinh`. Tên file hiển thị là tên trung tính (`rac-thai-01.jpg`) — tên gốc của TrashNet (`glass11.jpg`) để lộ đáp án.

### 4.4 Bài làm và nhãn lúc vừa seed

- **P1**: bài của lab1 đã nộp → bảng `annotations` (project-svc) có nhãn `submitted` (chờ chấm) cho 11 câu; bài của lab2 `inProgress`. Dự án chưa đóng thu bài (còn suất) — muốn xem chấm điểm thì cho rev1 làm và nộp bài (đủ 3 suất là tự đóng) hoặc người thuê bấm **Kết thúc sớm**.
- **P15–P37**: cột “Bài đã nộp” ở bảng trên; bài ở dự án `running` chờ chấm tới khi đủ suất hoặc người thuê kết thúc sớm.
- **P25, P35**: đã chấm và chốt, ba bài mỗi dự án.
- **P7**: đã chấm và chốt — nhãn của lab1, lab2 `accepted` (vào kết quả gộp), của rev1 `excluded`; quality-svc có kết quả chấm từng bài.

### 4.5 Tiền lúc vừa seed

Ký quỹ của từng dự án ở bảng trên (P7 đã hoàn suất thừa). lab1 và lab2 mỗi người có 30.000 khả dụng từ P7 (thưởng vào thẳng số dư khả dụng — không treo, kiến trúc 3.52). Labeler của P25 và P35 có số dư như bảng tài khoản. Đối soát `GET /ledger/admin/reconciliation` phải `healthy: true`.

> **DB demo có từ trước đợt 3.18** (đã seed theo kịch bản cũ) thì seed **không chạy lại** (mỗi service bỏ qua dự án đã có) — migration đã chuyển dữ liệu cũ sang mô hình mới nhưng số liệu không giống bảng trên. Muốn đúng kịch bản mới: `docker compose -f docker-compose.demo.yml down -v` rồi `up -d` (**xoá toàn bộ dữ liệu demo**).

### 4.6 Tắt seed / seed lại từ đầu

- **Tắt:** đặt `"Seed": { "Enabled": false }` trong `appsettings.Development.json` của service tương ứng.
- **Seed lại từ đầu:** phải xóa dữ liệu. Lệnh dưới **xóa toàn bộ dữ liệu dev**, gồm cả dữ liệu bạn tự tạo, RabbitMQ và MinIO:

```bash
docker compose -f docker-compose.infra.yml --profile p0 --profile p1 down -v
docker compose -f docker-compose.infra.yml --profile p0 --profile p1 up -d
# rồi chạy lại các service
```

- **Sửa kịch bản:** sửa [KichBanSeed.cs](../shared/seeding/KichBanSeed.cs) (đổi mẫu thì sửa danh sách chọn trong [tai_du_lieu.py](../shared/seeding/du-lieu-that/tai_du_lieu.py) và chạy lại script trước), chạy `dotnet test shared/test/seeding-tests`, rồi seed lại từ đầu như trên. Seed chỉ chạy trên DB chưa có bản ghi mốc, nên sửa kịch bản mà không xóa dữ liệu thì không có tác dụng.

---

## 5. Lấy token

Đăng nhập từng tài khoản và copy giá trị `accessToken` trong response. Token sống **15 phút**; hết hạn thì đăng nhập lại.

```bash
curl -s -X POST http://localhost:8080/auth/login -H "Content-Type: application/json" -d '{"email":"admin@crowd.local","password":"Matkhau@123"}'
curl -s -X POST http://localhost:8080/auth/login -H "Content-Type: application/json" -d '{"email":"nguoithue1@crowd.local","password":"Matkhau@123"}'
curl -s -X POST http://localhost:8080/auth/login -H "Content-Type: application/json" -d '{"email":"nguoithue2@crowd.local","password":"Matkhau@123"}'
curl -s -X POST http://localhost:8080/auth/login -H "Content-Type: application/json" -d '{"email":"labeler1@crowd.local","password":"Matkhau@123"}'
curl -s -X POST http://localhost:8080/auth/login -H "Content-Type: application/json" -d '{"email":"labeler2@crowd.local","password":"Matkhau@123"}'
curl -s -X POST http://localhost:8080/auth/login -H "Content-Type: application/json" -d '{"email":"labeler3@crowd.local","password":"Matkhau@123"}'
curl -s -X POST http://localhost:8080/auth/login -H "Content-Type: application/json" -d '{"email":"reviewer1@crowd.local","password":"Matkhau@123"}'
```

Response có dạng:

```json
{"accessToken":"eyJhbGciOiJSUzI1NiIs...","refreshToken":"...","tokenType":"Bearer","expiresIn":900}
```

Phần `eyJ...` của `accessToken` là thứ dán vào chỗ `<token-...>` trong các lệnh bên dưới.

Các mục dưới đây giả định **dữ liệu vừa seed**. Đã chạy thử luồng nào rồi thì số dư và trạng thái sẽ khác bảng kỳ vọng. Muốn về lại trạng thái ban đầu thì làm theo mục 4.6.

---

## 6. Test theo luồng

### 6.1 Xác thực

```bash
curl -s http://localhost:8080/me -H "Authorization: Bearer <token-admin>"           # roles: ["admin"]

curl -s -X POST http://localhost:8080/auth/login -H "Content-Type: application/json" \
  -d '{"email":"admin@crowd.local","password":"sai"}'                               # 401, thông báo chung chung (VD-S-13)

curl -s -o /dev/null -w "%{http_code}\n" http://localhost:8080/projects             # 401: gateway chặn khi thiếu token

# Đăng ký tài khoản mới (không đăng ký được role admin)
curl -s -X POST http://localhost:8080/auth/register -H "Content-Type: application/json" \
  -d '{"email":"moi@test.vn","password":"Matkhau@123","displayName":"Nguoi moi","roles":["labeler"]}'

# Làm mới / đăng xuất: lấy refreshToken từ response của /auth/login
curl -s -X POST http://localhost:8080/auth/refresh -H "Content-Type: application/json" -d '{"refreshToken":"<refreshToken>"}'
curl -s -X POST http://localhost:8080/auth/logout  -H "Content-Type: application/json" -d '{"refreshToken":"<refreshToken>"}'   # luôn 204
```

### 6.2 Xem dữ liệu seed

```bash
curl -s "http://localhost:8080/projects?mine=true" -H "Authorization: Bearer <token-biz1>"        # 7 dự án seed (P1–P7)
curl -s http://localhost:8080/projects/3d904a1a-3920-530b-b055-793baae64f1b -H "Authorization: Bearer <token-biz1>"
curl -s http://localhost:8080/projects/32cdcbe6-837a-5c7c-929d-607db130deba/readiness -H "Authorization: Bearer <token-biz1>"   # ready: true

# fileUrl trong response mở được trên trình duyệt trong 5 phút; metadata có width/height của ảnh
curl -s "http://localhost:8080/projects/3d904a1a-3920-530b-b055-793baae64f1b/samples?page=1&pageSize=20" -H "Authorization: Bearer <token-biz1>"
# Mẫu văn bản (P5): không có fileUrl, nội dung nằm trong "content"
curl -s "http://localhost:8080/projects/8dc63fe1-e23e-5097-b891-51fe72b61245/samples?page=1&pageSize=20" -H "Authorization: Bearer <token-biz1>"

curl -s http://localhost:8080/projects/3d904a1a-3920-530b-b055-793baae64f1b/members -H "Authorization: Bearer <token-biz1>"
curl -s http://localhost:8080/tasks/projects/3d904a1a-3920-530b-b055-793baae64f1b/progress -H "Authorization: Bearer <token-biz1>"
curl -s http://localhost:8080/ledger/me/balance -H "Authorization: Bearer <token-biz1>"
curl -s http://localhost:8080/projects -H "Authorization: Bearer <token-lab3>"                     # labeler thấy dự án công khai
```

### 6.3 Người thuê nạp tiền (payment → ledger)

biz2 có sẵn một lệnh nạp **chuyển khoản thủ công** 1.000.000đ chưa chuyển. Không có cổng giả lập: không cần tài khoản cổng thật để thử luồng nạp.

```bash
curl -s http://localhost:8080/payments/deposits/8d241233-a997-5c1a-9f2f-2924b419164c -H "Authorization: Bearer <token-biz2>"   # status: pending, có transferCode CROWD...

# Người thuê báo đã chuyển khoản → chờ admin đối chiếu sao kê
curl -s -X POST http://localhost:8080/payments/deposits/8d241233-a997-5c1a-9f2f-2924b419164c/transferred -H "Authorization: Bearer <token-biz2>"   # status: awaitingApproval

# Admin thấy lệnh trong hàng chờ rồi duyệt kèm mã giao dịch ngân hàng
curl -s http://localhost:8080/payments/admin/deposits -H "Authorization: Bearer <token-admin>"
curl -s -X POST http://localhost:8080/payments/admin/deposits/8d241233-a997-5c1a-9f2f-2924b419164c/approve -H "Authorization: Bearer <token-admin>" \
  -H "Content-Type: application/json" -d '{"bankTxnRef":"VCB-THU-0001"}'                                                       # status: succeeded

sleep 3
curl -s http://localhost:8080/ledger/me/balance -H "Authorization: Bearer <token-biz2>"                                         # businessAvailableVnd: 1000000
```

Duyệt lại lần nữa thì bị chặn (lệnh đã chốt), không cộng tiền thêm. Dùng lại mã giao dịch ngân hàng cho lệnh khác → **409** `ma_giao_dich_trung`. Từ chối: `POST .../reject {"reason":"..."}` (bắt buộc có lý do).

Tạo lệnh nạp mới. Header `Idempotency-Key` là bắt buộc; gửi hai lần cùng key thì vẫn chỉ có một lệnh, cùng `intentId`:

```bash
curl -s -X POST http://localhost:8080/payments/deposits/manual -H "Authorization: Bearer <token-biz2>" \
  -H "Content-Type: application/json" -H "Idempotency-Key: nap-thu-1" -d '{"amountVnd":500000}'

# Qua cổng (chỉ khi .env có khoá VNPay): trả về checkoutUrl của VNPay
curl -s -X POST http://localhost:8080/payments/deposits -H "Authorization: Bearer <token-biz2>" \
  -H "Content-Type: application/json" -H "Idempotency-Key: nap-thu-2" -d '{"amountVnd":500000,"provider":"vnpay"}'
# Không chọn cổng → 400 thieu_cong; cổng không mở → 400 cong_khong_ho_tro
```

### 6.4 Publish dự án: saga ký quỹ (project → ledger → project)

```bash
curl -s -X POST http://localhost:8080/projects/32cdcbe6-837a-5c7c-929d-607db130deba/publish -H "Authorization: Bearer <token-biz1>"   # status: pendingEscrow
sleep 3
curl -s http://localhost:8080/projects/32cdcbe6-837a-5c7c-929d-607db130deba -H "Authorization: Bearer <token-biz1>"                 # status: pendingApproval
curl -s http://localhost:8080/ledger/me/balance -H "Authorization: Bearer <token-biz1>"                                             # khả dụng −200.000, ký quỹ +200.000
```

Luồng event: `project.publish_requested` → ledger giữ tiền → `escrow.reserved` → project chuyển sang chờ duyệt. Nhánh thiếu tiền (`escrow.rejected`) xem mục 6.11.

### 6.5 Admin duyệt / từ chối dự án

```bash
curl -s http://localhost:8080/projects/pending-approval -H "Authorization: Bearer <token-admin>"     # thấy P2 (và P3 nếu đã làm 6.4)

# Duyệt P2 → running, phát project.published
curl -s -X POST http://localhost:8080/projects/2ae9dc42-5b32-518d-b24f-cdd7da800a96/approve -H "Authorization: Bearer <token-admin>"

# Từ chối P3 → về Nháp kèm lý do (không đóng hẳn), ledger hoàn ký quỹ (project.returned_to_draft); người thuê sửa rồi publish lại = lần gửi 2
# (hoặc người thuê tự rút: POST /projects/{id}/withdraw-submission)
curl -s -X POST http://localhost:8080/projects/32cdcbe6-837a-5c7c-929d-607db130deba/reject -H "Authorization: Bearer <token-admin>" \
  -H "Content-Type: application/json" -d '{"reason":"Anh khong phu hop"}'

sleep 3
curl -s http://localhost:8080/ledger/me/balance -H "Authorization: Bearer <token-biz1>"
```

Labeler thường không được duyệt dự án (**403**):

```bash
curl -s -X POST http://localhost:8080/projects/2ae9dc42-5b32-518d-b24f-cdd7da800a96/approve -H "Authorization: Bearer <token-lab1>"
```

### 6.6 Labeler nhận task, nộp, bỏ qua (task → annotation)

> **Đã thay bằng mục 6.23** (dự án làm trung tâm). Phần dưới mô tả luồng cũ (lease, duyệt từng nhãn), giữ lại để đối chiếu.

**Định dạng nhãn.** Mỗi dự án có một **tập nhãn** gồm một hoặc nhiều **công cụ** ([shared/labeling](../shared/labeling/LabelSchema.cs)), ví dụ P1 có một công cụ phân loại tên `label`. Khi nộp, labeler **chỉ gửi phần dữ liệu** trong trường `payload`: một object, khóa là tên công cụ. Với P1 đó là `{"label": {"labelIds": ["vang"]}}`. Server kiểm hình dạng bằng JSON Schema ([contracts/labeling](../contracts/labeling)) và kiểm nghĩa theo tập nhãn và mẫu (lớp có trong tập nhãn, khung nằm trong ảnh, đoạn thời gian nằm trong đoạn audio...). Response trả nhãn về ở dạng đầy đủ, `taskType` là loại dữ liệu:

```json
{"taskType":"image","schemaVersion":1,"data":{"label":{"labelIds":["vang"]}}}
```

```bash
# 200 kèm assignmentId, modality, fileUrl (xem ảnh để biết màu), metadata (width/height), labelSchema; 204 = hết task cho bạn
curl -s -X POST http://localhost:8080/tasks/projects/3d904a1a-3920-530b-b055-793baae64f1b/next -H "Authorization: Bearer <token-lab1>"

# Nộp nhãn cho assignmentId vừa nhận
curl -s -X POST http://localhost:8080/tasks/assignments/<assignmentId>/submit -H "Authorization: Bearer <token-lab1>" \
  -H "Content-Type: application/json" -d '{"payload":{"label":{"labelIds":["vang"]}}}'

# Hoặc bỏ qua thay vì nộp
curl -s -X POST http://localhost:8080/tasks/assignments/<assignmentId>/release -H "Authorization: Bearer <token-lab1>"

curl -s http://localhost:8080/tasks/assignments/mine -H "Authorization: Bearer <token-lab1>"

# Nhãn vừa nộp (ghi cùng transaction nộp bài)
curl -s "http://localhost:8080/annotations/projects/3d904a1a-3920-530b-b055-793baae64f1b?status=pendingReview" -H "Authorization: Bearer <token-biz1>"
```

Kiểm tra thêm:
- Nộp lại cùng `assignmentId`: bị từ chối `lease_khong_con`.
- Thiếu trường `payload` (ví dụ gửi kiểu cũ `{"labels":["vang"]}`): **400** `thieu_nhan`.
- `payload` sai hình dạng, ví dụ thiếu tên công cụ `{"payload":{"labelIds":["vang"]}}` hoặc thêm công cụ lạ: **400** `nhan_sai_dinh_dang`, `detail` chỉ rõ chỗ sai.
- Chọn hai lớp ở công cụ chỉ cho chọn một, hoặc lớp không có trong tập nhãn: **400** `nhan_khong_hop_le`.
- lab3 nhận task ở P1 khi chưa tham gia: **403** `khong_phai_thanh_vien`.

```bash
curl -s -X POST http://localhost:8080/tasks/projects/3d904a1a-3920-530b-b055-793baae64f1b/next -H "Authorization: Bearer <token-lab3>"
```

### 6.7 Duyệt nhãn → labeler có tiền (annotation → ledger)

> **Đã thay bằng mục 6.23** (dự án làm trung tâm). Phần dưới mô tả luồng cũ (lease, duyệt từng nhãn), giữ lại để đối chiếu.

```bash
# 2 nhãn chờ duyệt của lab1
curl -s "http://localhost:8080/annotations/projects/3d904a1a-3920-530b-b055-793baae64f1b?status=pendingReview" -H "Authorization: Bearer <token-rev1>"

# rev1 duyệt nhãn ảnh 4 của lab1
curl -s -X POST http://localhost:8080/annotations/374fd43c-82c4-55d6-ae35-f7258f7e063b/approve -H "Authorization: Bearer <token-rev1>"

# biz1 từ chối nhãn ảnh 6 của lab1
curl -s -X POST http://localhost:8080/annotations/925b78bf-31e6-5534-b04d-505a00a570f2/reject -H "Authorization: Bearer <token-biz1>" \
  -H "Content-Type: application/json" -d '{"reason":"Thu tu choi"}'

sleep 3
curl -s http://localhost:8080/ledger/me/balance -H "Authorization: Bearer <token-lab1>"     # availableVnd +20000 (vào thẳng, không treo)
curl -s http://localhost:8080/annotations/374fd43c-82c4-55d6-ae35-f7258f7e063b/history -H "Authorization: Bearer <token-biz1>"
```

Kiểm tra thêm:
- Duyệt lại nhãn đã duyệt: **409** `da_duyet`. Một nhãn chỉ sinh tiền một lần (VD-M-02).
- lab1 gọi `approve`: **404**. Người không có quyền duyệt dự án nhận 404 chứ không phải 403, để không lộ việc nhãn đó có tồn tại.

```bash
curl -s -X POST http://localhost:8080/annotations/374fd43c-82c4-55d6-ae35-f7258f7e063b/approve -H "Authorization: Bearer <token-rev1>"   # 409
curl -s -X POST http://localhost:8080/annotations/925b78bf-31e6-5534-b04d-505a00a570f2/approve -H "Authorization: Bearer <token-lab1>"   # 404
```

### 6.8 Khiếu nại (labeler → admin)

> **Đã thay bằng mục 6.23** (dự án làm trung tâm). Phần dưới mô tả luồng cũ (lease, duyệt từng nhãn), giữ lại để đối chiếu.

```bash
# lab2 khiếu nại nhãn ảnh 2 (bị từ chối 2 giờ trước)
curl -s -X POST http://localhost:8080/annotations/0f95272a-8b7a-5b8c-8f78-58f63a562c75/appeal -H "Authorization: Bearer <token-lab2>" \
  -H "Content-Type: application/json" -d '{"message":"Anh nay co sac vang, de nghi xem lai"}'

curl -s http://localhost:8080/annotations/mine -H "Authorization: Bearer <token-lab2>"      # appealedCount: 2

# Admin xem hàng đợi khiếu nại
curl -s "http://localhost:8080/annotations/appeals?page=1&pageSize=20" -H "Authorization: Bearer <token-admin>"

# Chấp nhận khiếu nại ảnh 5 → approved, lab2 được trả 20.000
curl -s -X POST http://localhost:8080/annotations/af8391bc-4df6-5176-ba9a-08d1136bc926/appeal/resolve -H "Authorization: Bearer <token-admin>" \
  -H "Content-Type: application/json" -d '{"accept":true,"note":"Chap nhan"}'

# Bác khiếu nại ảnh 2 → bị từ chối vĩnh viễn
curl -s -X POST http://localhost:8080/annotations/0f95272a-8b7a-5b8c-8f78-58f63a562c75/appeal/resolve -H "Authorization: Bearer <token-admin>" \
  -H "Content-Type: application/json" -d '{"accept":false,"note":"Anh mau do"}'
```

Khiếu nại lần hai trên cùng nhãn: **409**. Nếu khiếu nại trước còn đang chờ thì lỗi là `khong_the_khieu_nai`; nếu đã bị bác thì lỗi là `da_khieu_nai`.

### 6.9 Tham gia dự án và bài test đầu vào

```bash
# P1 không yêu cầu test → tham gia thẳng
curl -s -X POST http://localhost:8080/projects/3d904a1a-3920-530b-b055-793baae64f1b/join -H "Authorization: Bearer <token-lab3>"
curl -s -X POST http://localhost:8080/tasks/projects/3d904a1a-3920-530b-b055-793baae64f1b/next -H "Authorization: Bearer <token-lab3>"   # giờ đã nhận được task

# P4 yêu cầu test → join bị chặn (409), phải làm bài
curl -s -X POST http://localhost:8080/projects/2fde6d4c-ee31-57ae-8632-b2e6e0721217/join -H "Authorization: Bearer <token-lab3>"

# Bắt đầu bài test → attemptId, labelSchema + 3 câu (sampleId, fileUrl, metadata). Server không trả đáp án.
curl -s -X POST http://localhost:8080/projects/2fde6d4c-ee31-57ae-8632-b2e6e0721217/entrance-test/attempts -H "Authorization: Bearer <token-lab3>"
```

Đáp án của 3 câu (ảnh TrashNet: chai thủy tinh, chai nhựa, lon kim loại — nhìn ảnh cũng thấy):

| sampleId | Đáp án |
|---|---|
| `ed26c67c-4ce3-59be-8e22-da5c33930211` | `thuy_tinh` |
| `411232ac-2d62-57e5-bfc5-35930a30f704` | `nhua` |
| `ac7fef6d-3443-5da1-bfeb-4da218e54f6f` | `kim_loai` |

```bash
curl -s -X POST http://localhost:8080/projects/2fde6d4c-ee31-57ae-8632-b2e6e0721217/entrance-test/attempts/<attemptId>/submit \
  -H "Authorization: Bearer <token-lab3>" -H "Content-Type: application/json" -d '{"answers":[
    {"sampleId":"ed26c67c-4ce3-59be-8e22-da5c33930211","payload":{"label":{"labelIds":["thuy_tinh"]}}},
    {"sampleId":"411232ac-2d62-57e5-bfc5-35930a30f704","payload":{"label":{"labelIds":["nhua"]}}},
    {"sampleId":"ac7fef6d-3443-5da1-bfeb-4da218e54f6f","payload":{"label":{"labelIds":["kim_loai"]}}}]}'
# → scorePercent 100, passed true, joinedProject true
# Câu trả lời sai định dạng → 400 nhan_sai_dinh_dang, bài CHƯA bị tính là đã nộp.

# Lịch sử làm bài (tối đa 3 lần)
curl -s http://localhost:8080/projects/2fde6d4c-ee31-57ae-8632-b2e6e0721217/entrance-test/attempts -H "Authorization: Bearer <token-lab3>"
```

### 6.10 Labeler rút tiền (ledger → payment → ledger)

```bash
curl -s http://localhost:8080/ledger/me/balance -H "Authorization: Bearer <token-lab1>"          # availableVnd: 60000

curl -s -X POST http://localhost:8080/ledger/withdrawals -H "Authorization: Bearer <token-lab1>" \
  -H "Content-Type: application/json" -H "Idempotency-Key: rut-001" \
  -d '{"amountVnd":50000,"bankAccount":"VCB-0123456789"}'                                       # state: requested (≤ 2.000.000 nên tự duyệt)

# Admin chi bằng tay: xem hàng chờ chi, chuyển khoản ở ngân hàng, rồi bấm "Đã chuyển" kèm mã giao dịch
curl -s http://localhost:8080/payments/admin/payouts -H "Authorization: Bearer <token-admin>"    # id lệnh chi = id lệnh rút
curl -s -X POST http://localhost:8080/payments/admin/payouts/<id>/paid -H "Authorization: Bearer <token-admin>" \
  -H "Content-Type: application/json" -d '{"bankTxnRef":"VCB-CHI-0001"}'
# hoặc không chuyển được (sai số tài khoản…): toàn bộ tiền về lại ví labeler (không khấu trừ thuế — kiến trúc 3.50)
# curl -s -X POST http://localhost:8080/payments/admin/payouts/<id>/fail -H "Authorization: Bearer <token-admin>" \
#   -H "Content-Type: application/json" -d '{"reason":"Sai số tài khoản"}'

sleep 3
curl -s http://localhost:8080/ledger/withdrawals/mine -H "Authorization: Bearer <token-lab1>"     # state: completed
curl -s "http://localhost:8080/ledger/me/transactions?page=1&pageSize=20" -H "Authorization: Bearer <token-lab1>"
```

Kiểm tra thêm:
- Gửi lại với cùng `Idempotency-Key: rut-001`: trả về đúng lệnh cũ, không trừ tiền lần hai.
- Rút 10.000: **400** `duoi_muc_toi_thieu` (tối thiểu 50.000 — setting `ledger.withdraw_min_vnd`).
- Lệnh vượt `ledger.withdraw_auto_approve_max_vnd` (mặc định 2.000.000) hoặc khi tắt `ledger.withdraw_auto_approve` thì nằm ở `pendingApproval` chờ admin (mục 6.16).
- Bấm "Đã chuyển" lần hai, hoặc "Không chuyển được" sau khi đã chuyển: **409** `lenh_chi_da_chot`. Thiếu mã giao dịch / lý do: **400**.
- Lệnh đã duyệt mà chưa ai chuyển quá `ledger.stuck_payout_after` (1 ngày) → ledger phát `withdrawal.payout_overdue` **một lần**, admin nhận một thông báo chung (link `/admin/chi-tien?id=`), không còn việc tay "rút tiền treo" (kiến trúc 3.66).
- Rút nhiều hơn số dư: **409** `khong_du_so_du`.

```bash
curl -s -X POST http://localhost:8080/ledger/withdrawals -H "Authorization: Bearer <token-lab1>" \
  -H "Content-Type: application/json" -H "Idempotency-Key: rut-nho" -d '{"amountVnd":10000,"bankAccount":"VCB-0123456789"}'      # 400
curl -s -X POST http://localhost:8080/ledger/withdrawals -H "Authorization: Bearer <token-lab1>" \
  -H "Content-Type: application/json" -H "Idempotency-Key: rut-lon" -d '{"amountVnd":5000000,"bankAccount":"VCB-0123456789"}'    # 409
```

### 6.11 Nhánh thiếu tiền: escrow.rejected (cần một file ZIP)

biz2 **chưa trả lệnh nạp** (bỏ qua mục 6.3) thì số dư bằng 0. Tạo dự án, nạp ảnh rồi publish thì ledger sẽ từ chối ký quỹ.

Tạo `anh.zip` gồm 3 ảnh PNG một màu (Python có sẵn `zlib`):

```bash
python - <<'EOF'
import struct, zlib, zipfile
def png(r, g, b, n=64):
    def khoi(t, d): return struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d) & 0xffffffff)
    hang = b"".join(b"\x00" + bytes([r, g, b]) * n for _ in range(n))
    return b"\x89PNG\r\n\x1a\n" + khoi(b"IHDR", struct.pack(">IIBBBBB", n, n, 8, 2, 0, 0, 0)) + khoi(b"IDAT", zlib.compress(hang)) + khoi(b"IEND", b"")
with zipfile.ZipFile("anh.zip", "w") as z:
    for ten, mau in {"do.png": (220, 40, 40), "xanh.png": (40, 170, 60), "vang.png": (235, 200, 40)}.items():
        z.writestr(ten, png(*mau))
EOF
```

```bash
# Tạo dự án → copy "id" trong response
curl -s -X POST http://localhost:8080/projects -H "Authorization: Bearer <token-biz2>" -H "Content-Type: application/json" \
  -d '{"name":"Thu thieu tien","description":"x","modality":"image","visibility":"public"}'

curl -s -X PATCH http://localhost:8080/projects/<id-du-an-moi> -H "Authorization: Bearer <token-biz2>" -H "Content-Type: application/json" \
  -d '{"labelSchema":{"modality":"image","tools":[{"name":"label","kind":"classification","classes":["do","xanh_la","vang"]}]}}'

curl -s -X PATCH http://localhost:8080/projects/<id-du-an-moi> -H "Authorization: Bearer <token-biz2>" -H "Content-Type: application/json" \
  -d '{"guideline":{"markdown":"Chon theo mau.","examples":[]}}'

curl -s -X PATCH http://localhost:8080/projects/<id-du-an-moi> -H "Authorization: Bearer <token-biz2>" -H "Content-Type: application/json" \
  -d '{"pricing":{"unitPriceVnd":10000,"redundancy":1,"budgetVnd":100000,"deadline":"2027-12-31T00:00:00Z"}}'

# ZIP ảnh upload THẲNG lên kho rồi đăng ký phiếu giải nén — giải nén chạy nền (kiến trúc 3.41).
# ① Xin link: ghi lại "key" và "uploadUrl" trong kết quả
curl -s -X POST http://localhost:8080/projects/<id-du-an-moi>/uploads -H "Authorization: Bearer <token-biz2>" -H "Content-Type: application/json" \
  -d "{\"files\":[{\"name\":\"anh.zip\",\"sizeBytes\":$(stat -c %s anh.zip)}]}"
# ② Đẩy file thẳng lên MinIO (không qua backend)
curl -s -X PUT --upload-file anh.zip "<uploadUrl>"
# ③ Đăng ký → 202, phiếu "queued"
curl -s -X POST http://localhost:8080/projects/<id-du-an-moi>/samples/zip -H "Authorization: Bearer <token-biz2>" -H "Content-Type: application/json" \
  -d '{"key":"<key>","name":"anh.zip"}'
# ④ Theo dõi: "zipImports" chuyển queued → processing → done (ready = số ảnh hợp lệ, skipped = bỏ qua)
curl -s http://localhost:8080/projects/<id-du-an-moi>/samples/status -H "Authorization: Bearer <token-biz2>"

# (Tùy chọn) Thêm câu vàng. Lấy "id" của ảnh vang.png từ danh sách mẫu, dán vào <sampleId>.
# expectedPayload chỉ là phần dữ liệu, giống payload khi labeler nộp.
curl -s "http://localhost:8080/projects/<id-du-an-moi>/samples?page=1&pageSize=20" -H "Authorization: Bearer <token-biz2>"
curl -s -X POST http://localhost:8080/projects/<id-du-an-moi>/gold-items -H "Authorization: Bearer <token-biz2>" -H "Content-Type: application/json" \
  -d '{"items":[{"sampleId":"<sampleId>","expectedPayload":{"label":{"labelIds":["vang"]}},"purpose":"qualityCheck"}]}'

curl -s -X POST http://localhost:8080/projects/<id-du-an-moi>/publish -H "Authorization: Bearer <token-biz2>"
sleep 3

# status: draft, statusReason: "So du kha dung 0d, can ky quy 100000d. Hay nap them tien."
curl -s http://localhost:8080/projects/<id-du-an-moi> -H "Authorization: Bearer <token-biz2>"
```

Cùng file ZIP này cũng dùng được để test **upload ZIP** cho bất kỳ dự án **ảnh** nháp nào. Dữ liệu khác ảnh (và ảnh lớn) đi đường upload thẳng rồi đăng ký mẫu, xem mục 6.14.

### 6.12 Quản lý dự án đang chạy

```bash
# Thêm lab3 vào P2 (FP-05) — theo userId HOẶC email; nhiều người một lần, mã mời: mục 6.21
curl -s -X POST http://localhost:8080/projects/2ae9dc42-5b32-518d-b24f-cdd7da800a96/members -H "Authorization: Bearer <token-biz1>" \
  -H "Content-Type: application/json" -d '{"userId":"14299c5f-f7c3-5075-b65a-cd4fbc2aa194","role":"labeler"}'

# Chặn lab2 khỏi P1 (FB-23) → lab2 bị thu hồi lease, nhận task bị 403 bi_chan_khoi_du_an
curl -s -X POST http://localhost:8080/projects/3d904a1a-3920-530b-b055-793baae64f1b/members/0398f264-d694-5176-9614-844201175b74/block -H "Authorization: Bearer <token-biz1>"
curl -s -X POST http://localhost:8080/tasks/projects/3d904a1a-3920-530b-b055-793baae64f1b/next -H "Authorization: Bearer <token-lab2>"
curl -s -X POST http://localhost:8080/projects/3d904a1a-3920-530b-b055-793baae64f1b/members/0398f264-d694-5176-9614-844201175b74/unblock -H "Authorization: Bearer <token-biz1>"

# Tạm dừng P1 → không mở bài mới được (403 du_an_khong_chay) → chạy tiếp
curl -s -X POST http://localhost:8080/projects/3d904a1a-3920-530b-b055-793baae64f1b/pause -H "Authorization: Bearer <token-biz1>"
curl -s -X POST http://localhost:8080/tasks/projects/3d904a1a-3920-530b-b055-793baae64f1b/next -H "Authorization: Bearer <token-lab1>"
curl -s -X POST http://localhost:8080/projects/3d904a1a-3920-530b-b055-793baae64f1b/resume -H "Authorization: Bearer <token-biz1>"

# Câu hỏi vàng: chỉ sửa được khi Nháp hoặc Tạm dừng. Đáp án ở dạng đầy đủ:
# "expectedPayload": {"taskType":"image","schemaVersion":1,"data":{"label":{"labelIds":["vang"]}}}
# Cách thêm câu vàng: xem mục 6.11 (dự án nháp mới).
curl -s http://localhost:8080/projects/3d904a1a-3920-530b-b055-793baae64f1b/gold-items -H "Authorization: Bearer <token-biz1>"

# Kết quả và xuất file (FB-22, FB-25). Kết quả gộp THEO TỪNG CÔNG CỤ trong "tools":
#   classification / pairwise: đa số tuyệt đối (method "majority", final, votes, disputed);
#   bbox / polygon / keypoint / polyline / mask / temporalSegment / track: ghép cụm (method "cluster"); span: "majority";
#   transcription: bản ở giữa ("medoid"); number: trung vị ("median"); ranking: Borda ("borda"); freeText: không gộp ("none"), xem "labels".
#   final = null và disputed = true khi không có kết quả được quá nửa số người ủng hộ (mục 6.20).
# format=coco chỉ dùng cho dự án ảnh có công cụ bbox / polygon (xem mục 6.14).
curl -s http://localhost:8080/annotations/projects/3d904a1a-3920-530b-b055-793baae64f1b/results -H "Authorization: Bearer <token-biz1>"
# Tạo file chạy nền (kiến trúc 3.41): POST → 202 kèm "id" → hỏi trạng thái tới "ready" → tải theo "downloadPath".
curl -s -X POST http://localhost:8080/annotations/projects/3d904a1a-3920-530b-b055-793baae64f1b/exports -H "Authorization: Bearer <token-biz1>" \
  -H "Content-Type: application/json" -d '{"format":"csv"}'
curl -s http://localhost:8080/annotations/projects/3d904a1a-3920-530b-b055-793baae64f1b/exports/<jobId> -H "Authorization: Bearer <token-biz1>"
curl -s http://localhost:8080/annotations/projects/3d904a1a-3920-530b-b055-793baae64f1b/exports/<jobId>/file -H "Authorization: Bearer <token-biz1>" -o ketqua.csv
# Danh sách file đã tạo (mỗi định dạng giữ lần mới nhất):
curl -s http://localhost:8080/annotations/projects/3d904a1a-3920-530b-b055-793baae64f1b/exports -H "Authorization: Bearer <token-biz1>"

# Hoàn thành P4 → ledger trả phần ký quỹ còn dư về biz1 (khả dụng +300.000, vì P4 chưa chi đồng nào).
# Dự án đã chạy phải TẠM DỪNG trước (đang chạy → 409 can_tam_dung_truoc).
curl -s -X POST http://localhost:8080/projects/2fde6d4c-ee31-57ae-8632-b2e6e0721217/pause -H "Authorization: Bearer <token-biz1>"
sleep 2
curl -s -X POST http://localhost:8080/projects/2fde6d4c-ee31-57ae-8632-b2e6e0721217/complete -H "Authorization: Bearer <token-biz1>"
sleep 3
curl -s http://localhost:8080/ledger/me/balance -H "Authorization: Bearer <token-biz1>"
```

**Đóng dự án khi còn việc dở** (xem [kiến trúc 3.4.1](kien-truc-backend.md#341-đóng-dự-án-không-để-labeler-làm-không-công)): hoàn thành / hủy trả **409 `chua_the_dong`** kèm `closeCheck` cho tới khi:
- không còn lượt labeler đang giữ (`con_luot_dang_lam` — chờ họ nộp, hoặc lease hết hạn);
- không còn nhãn chờ duyệt (`con_nhan_cho_duyet`) và khiếu nại đang mở (`con_khieu_nai`);
- nhãn bị từ chối đã qua hạn khiếu nại `annotation.appeal_window`, mặc định 7 ngày (`con_han_khieu_nai`, có `appealWindowEndsAt`). Muốn thử nhanh thì đặt setting này = 0.

Sau khi đóng, duyệt / từ chối / khiếu nại nhãn của dự án đó → 409 `du_an_da_ket_thuc`. Endpoint nội bộ `/internal/...` cần header `X-Internal-Key` (dev: `dev_internal_key`), gateway không định tuyến.

### 6.13 Phân quyền chiều ngang (BOLA)

Truy cập tài nguyên của người khác trả **404** chứ không phải 403, để kẻ dò không biết được tài nguyên đó có tồn tại hay không.

```bash
# 404: biz2 không sửa được dự án P3 của biz1
curl -s -o /dev/null -w "%{http_code}\n" -X PATCH http://localhost:8080/projects/32cdcbe6-837a-5c7c-929d-607db130deba \
  -H "Authorization: Bearer <token-biz2>" -H "Content-Type: application/json" -d '{"guideline":{"markdown":"hack","examples":[]}}'

# 404: biz1 không xem được lệnh nạp của biz2
curl -s -o /dev/null -w "%{http_code}\n" http://localhost:8080/payments/deposits/8d241233-a997-5c1a-9f2f-2924b419164c -H "Authorization: Bearer <token-biz1>"

# 404: labeler không xem được hàng duyệt nhãn
curl -s -o /dev/null -w "%{http_code}\n" "http://localhost:8080/annotations/projects/3d904a1a-3920-530b-b055-793baae64f1b?status=pendingReview" -H "Authorization: Bearer <token-lab1>"

# 403: sai VAI TRÒ (RBAC) thì là 403
curl -s -o /dev/null -w "%{http_code}\n" -X POST http://localhost:8080/projects/2ae9dc42-5b32-518d-b24f-cdd7da800a96/approve -H "Authorization: Bearer <token-lab1>"
```

### 6.14 Nhiều loại dữ liệu: văn bản, âm thanh, video, cặp, khung ảnh

Mỗi dự án chọn **một loại dữ liệu** (`modality`) lúc tạo: `image`, `text`, `audio`, `video`, `pair`, `list`. Tập nhãn là danh sách **công cụ**, mỗi công cụ có `name` (tự đặt, là khóa trong payload) và `kind`:

| kind | Dùng cho | Dữ liệu nộp của công cụ | Server kiểm thêm | Cách gộp kết quả |
|---|---|---|---|---|
| `classification` | mọi loại | `{"labelIds":["a"]}` | lớp có trong tập nhãn; `allowMultiple: false` thì đúng một lớp | đa số tuyệt đối |
| `bbox` | image | `[{"labelId":"xe","x":10,"y":20,"w":50,"h":40}]` | khung nằm trong ảnh (`metadata.width/height`) | ghép cụm theo IoU, trung vị toạ độ |
| `polygon` | image | `[{"labelId":"duong","points":[[0,0],[10,0],[10,10]]}]` | 3–500 đỉnh, nằm trong ảnh | ghép cụm theo IoU, lấy hình ở giữa |
| `span` | text | `[{"labelId":"TEN_NGUOI","start":4,"end":8}]` | `0 ≤ start < end ≤` độ dài văn bản | đoạn được quá nửa số người ghi y hệt |
| `transcription` | audio, video, image | `{"text":"..."}` | dài ≤ `maxLength` (mặc định 5000) | bản chép ở giữa |
| `temporalSegment` | audio, video | `[{"labelId":"nhac","start":0,"end":2.5}]` | nằm trong thời lượng **của đoạn**, tính từ đầu đoạn | ghép cụm theo IoU thời gian, trung vị |
| `pairwise` | pair | `{"choice":"a"}` (`a` / `b` / `tie`) | `tie` bị từ chối khi khai `allowTie: false` (mặc định cho hòa) | đa số tuyệt đối |

Tám công cụ thêm sau (`freeText`, `number`, `keypoint`, `polyline`, `mask`, `track`, `ranking`), thuộc tính của từng đối tượng và dữ liệu `list`: mục 6.20.

Công cụ có `"required": false` thì được bỏ trống. Câu vàng chấm theo từng công cụ: phân loại so tập lớp, bbox theo IoU ≥ 0,5, polygon IoU, span F1, transcription CER ≤ 0,1, temporalSegment IoU thời gian; ngưỡng theo loại công cụ là setting chung của admin (`labeling.threshold.*`), người thuê không tự đặt — `matchThreshold` trong tập nhãn được nhận rồi bỏ qua (3.70).

**Test trên dữ liệu seed P5–P7** (lab1 là thành viên):

```bash
# P5 văn bản: task có "content":{"text":...}, "metadata":{"length":...}, không có fileUrl
curl -s -X POST http://localhost:8080/tasks/projects/8dc63fe1-e23e-5097-b891-51fe72b61245/next -H "Authorization: Bearer <token-lab1>"
curl -s -X POST http://localhost:8080/tasks/assignments/<assignmentId>/submit -H "Authorization: Bearer <token-lab1>" -H "Content-Type: application/json" \
  -d '{"payload":{"cam_xuc":{"labelIds":["tich_cuc"]},"thuc_the":[{"labelId":"TO_CHUC","start":0,"end":8}]}}'
# span vượt độ dài văn bản → 400 nhan_khong_hop_le

# P6 âm thanh: fileUrl nghe được, metadata có durationSec + segmentStart/segmentEnd (đoạn cắt từ file dài)
curl -s -X POST http://localhost:8080/tasks/projects/8309618e-25b2-5b99-a301-0632197c96e1/next -H "Authorization: Bearer <token-lab1>"
curl -s -X POST http://localhost:8080/tasks/assignments/<assignmentId>/submit -H "Authorization: Bearer <token-lab1>" -H "Content-Type: application/json" \
  -d '{"payload":{"loi_noi":{"text":"xin chao"},"doan":[{"labelId":"giong_noi","start":0,"end":2}]}}'
# "end" lớn hơn durationSec của đoạn → 400

# P7 cặp câu trả lời: content có prompt, a, b
curl -s -X POST http://localhost:8080/tasks/projects/12d52faa-09b4-5cd1-b21d-16984c952fec/next -H "Authorization: Bearer <token-lab1>"
curl -s -X POST http://localhost:8080/tasks/assignments/<assignmentId>/submit -H "Authorization: Bearer <token-lab1>" -H "Content-Type: application/json" \
  -d '{"payload":{"tot_hon":{"choice":"a"},"an_toan":{"labelIds":["an_toan"]}}}'

# Kết quả P7: cặp 1 có tools.tot_hon.final = {"choice":"a"}, votes {"a":2}
curl -s http://localhost:8080/annotations/projects/12d52faa-09b4-5cd1-b21d-16984c952fec/results -H "Authorization: Bearer <token-biz1>"
```

**Nạp dữ liệu không phải ZIP: upload thẳng lên MinIO rồi đăng ký mẫu.** File (audio, video, ảnh lớn) không đi qua service. Không có bảng "lô nạp": mỗi file là một mẫu mang tiến trình `ingest_state` (`queued` → `processing` → `ready` | `failed`).

1. `POST /projects/{id}/uploads` xin link: mỗi file nhận một `key` và `uploadUrl` (ký sẵn, sống 1 giờ). Đuôi file được lọc sơ bộ theo loại dữ liệu; tối đa 100 file, mỗi file ≤ 5 GB.
2. `PUT` file lên `uploadUrl`.
3. `POST /projects/{id}/samples` với `rows` (≤ 1.000 dòng mỗi lần; nhiều hơn thì chia nhiều lần). Trả **202**; mỗi file thành một mẫu `queued`, kèm `accepted[].sampleId`.
4. Worker nền (`SampleIngestWorker`) xử lý từng mẫu: đọc file, kiểm **loại thật theo nội dung** (đổi tên `.exe` thành `.png` vẫn bị loại), đo kích thước ảnh, đo thời lượng / kích thước audio-video bằng **ffprobe**, cắt đoạn theo `segmentSeconds` (mẫu gốc giữ đoạn đầu, các đoạn sau thêm mới), bỏ mẫu trùng (mẫu trùng thành `failed`). Theo dõi: `GET /projects/{id}/samples/status` (đếm `queued` / `processing` / `ready` / `failed`) hoặc `GET /projects/{id}/samples?ids=...` (từng mẫu, lý do lỗi ở `ingestError`). `DELETE /projects/{id}/samples/failed` xoá mẫu lỗi để nạp lại.

Mỗi dòng theo loại dữ liệu (dự án văn bản / cặp / danh sách gửi thẳng dòng, `ready` ngay):

| modality | Dòng |
|---|---|
| image, audio, video | `{"file":"<key>","name":"tuy-chon"}`. Không có ffprobe thì audio/video phải khai thêm `"durationSec"` |
| text | `{"text":"...","name":"tuy-chon"}` |
| pair | `{"prompt":"tuy chon","a":"...","b":"..."}` |

Ví dụ trọn vẹn một dự án âm thanh cắt đoạn 10 giây (cần một file WAV, ví dụ tạo bằng `ffmpeg -f lavfi -i "sine=frequency=500:duration=23" -ac 1 -ar 16000 cuoc-goi.wav`):

```bash
curl -s -X POST http://localhost:8080/projects -H "Authorization: Bearer <token-biz1>" -H "Content-Type: application/json" \
  -d '{"name":"Chep loi cuoc goi","description":"x","modality":"audio","visibility":"public"}'
curl -s -X PATCH http://localhost:8080/projects/<id-du-an-moi> -H "Authorization: Bearer <token-biz1>" -H "Content-Type: application/json" \
  -d '{"labelSchema":{"modality":"audio","segmentSeconds":10,"tools":[{"name":"chep","kind":"transcription"},{"name":"doan","kind":"temporalSegment","classes":["noi","im"],"required":false}]}}'

# 1. Xin link upload → copy "key" và "uploadUrl"
curl -s -X POST http://localhost:8080/projects/<id-du-an-moi>/uploads -H "Authorization: Bearer <token-biz1>" -H "Content-Type: application/json" \
  -d '{"files":[{"name":"cuoc-goi.wav","sizeBytes":736078}]}'
# 2. Upload thẳng lên MinIO (dán nguyên uploadUrl, giữ dấu nháy)
curl -s -X PUT --upload-file cuoc-goi.wav "<uploadUrl>"
# 3. Đăng ký file → 202, mẫu queued (accepted[].sampleId)
curl -s -X POST http://localhost:8080/projects/<id-du-an-moi>/samples -H "Authorization: Bearer <token-biz1>" -H "Content-Type: application/json" \
  -d '{"rows":[{"file":"<key>","name":"cuoc-goi.wav"}]}'
# 4. Vài giây sau: ready 3 (file 23 giây → đoạn 0–10, 10–20, 20–23)
curl -s http://localhost:8080/projects/<id-du-an-moi>/samples/status -H "Authorization: Bearer <token-biz1>"
curl -s "http://localhost:8080/projects/<id-du-an-moi>/samples?page=1&pageSize=20" -H "Authorization: Bearer <token-biz1>"
```

Sau đó cấu hình hướng dẫn, giá, publish, admin duyệt, labeler tham gia và nhận task như mục 6.4–6.6.

Dự án **ảnh có khung** dùng tập nhãn như sau; task trả `metadata.width/height` để vẽ khung, và kết quả xuất được COCO:

```bash
curl -s -X PATCH http://localhost:8080/projects/<id-du-an-anh> -H "Authorization: Bearer <token-biz1>" -H "Content-Type: application/json" \
  -d '{"labelSchema":{"modality":"image","tools":[{"name":"loai","kind":"classification","classes":["ngoai_troi","trong_nha"]},{"name":"vat","kind":"bbox","classes":["xe","nguoi"],"required":false},{"name":"vung","kind":"polygon","classes":["duong"],"required":false}]}}'

# Nộp: khung tràn ra ngoài ảnh → 400; polygon dưới 3 đỉnh → 400
curl -s -X POST http://localhost:8080/tasks/assignments/<assignmentId>/submit -H "Authorization: Bearer <token-lab1>" -H "Content-Type: application/json" \
  -d '{"payload":{"loai":{"labelIds":["ngoai_troi"]},"vat":[{"labelId":"xe","x":20,"y":30,"w":100,"h":50}],"vung":[{"labelId":"duong","points":[[0,200],[300,200],[300,150],[0,150]]}]}}'

# Sau khi duyệt: COCO (images có width/height, mỗi đối tượng ĐÃ GỘP từ các nhãn đã duyệt là một annotation)
# (tạo file nền như mục 6.12: POST .../exports {"format":"coco"} → chờ "ready" → GET .../exports/<jobId>/file)
curl -s -X POST http://localhost:8080/annotations/projects/<id-du-an-anh>/exports -H "Authorization: Bearer <token-biz1>" -H "Content-Type: application/json" -d '{"format":"coco"}'
curl -s http://localhost:8080/annotations/projects/<id-du-an-anh>/exports/<jobId>/file -H "Authorization: Bearer <token-biz1>" -o ketqua.coco.json
```

Kiểm tra thêm:
- Upload ZIP cho dự án không phải ảnh: xin link `.zip` → **400** `duoi_file_khong_hop_le`; đăng ký `POST .../samples/zip` → **409** `zip_chi_cho_anh`.
- Xin link file `.wav` cho dự án video, hoặc `.exe` cho dự án ảnh: **400** `duoi_file_khong_hop_le`.
- Dòng manifest trỏ tới file của dự án khác: dòng bị bỏ, `errorSummary` ghi `khong thuoc du an nay`.
- File WAV đổi tên thành `.mp4` nạp vào dự án video: ffprobe thấy không có hình, dòng bị bỏ (`khong phai video`).
- Đang có lô `pending` / `ingesting` thì chưa publish được.

### 6.15 Kiểm soát chất lượng (P3): đồng thuận, redundancy thích ứng, câu vàng kiểm tra, uy tín

> **Đã thay bằng mục 6.23** (dự án làm trung tâm). Phần dưới mô tả luồng cũ (lease, duyệt từng nhãn), giữ lại để đối chiếu.

`quality-svc` (Python) chạy nền, không chặn luồng gán nhãn:

```
(luồng cũ, trước khi gộp task-svc + annotation-svc vào project-svc)
task ──gold.answered────────────► quality-svc ──reputation.changed──► task (lọc minReputation)
annotation ──annotation.submitted─►     │
task ──task.redundancy_reached──►      ├─ khớp      → consensus.reached ──► annotation (cờ khớp/lệch, chỉ gợi ý)
                                       └─ tranh chấp → redundancy.increase_requested ──► task (+1 người, ≤ trần)
```

- **Câu vàng kiểm tra:** câu vàng mục đích `qualityCheck` được trộn vào luồng task theo tỉ lệ `goldCheckPercent` (mặc định 10%). Response giống hệt task thật. Trả lời không tạo nhãn, không trả tiền; task-svc chấm ngay và báo `gold.answered`.
- **Đồng thuận:** khi task đủ người, quality gộp **từng công cụ** của tập nhãn: `classification` / `pairwise` theo đa số tuyệt đối; khung, đa giác, điểm mốc, đường, mặt nạ, đoạn thời gian, chuỗi khung theo ghép cụm; đoạn văn bản, quan hệ theo phần tử trùng hệt; bản chép, số, xếp hạng theo bản ở giữa / trung vị / Borda (mục 6.20). Công cụ `freeText` không gộp; tập nhãn chỉ có `freeText` thì trạng thái là `notApplicable`.
- **Redundancy thích ứng:** tranh chấp mà chưa chạm trần `maxRedundancy` thì quality xin thêm **một** người. task-svc mở lại task, quality tính lại khi đủ người. Ký quỹ tối thiểu tính theo **trần**, nên lượt thêm luôn có tiền; phần không dùng được trả lại khi kết thúc dự án.
- **Duyệt vẫn là việc của người:** đồng thuận chỉ đánh dấu nhãn khớp / lệch (`consensusAgrees`). Người thuê có nút duyệt hàng loạt các nhãn khớp.
- **Uy tín 0–100** cập nhật dần theo từng bài: điểm bài = 60% độ chính xác câu vàng + 40% tỉ lệ giống đa số của bài đó; điểm mới = (1 − α) × điểm cũ + α × điểm bài, α = 0,1 / 0,2 / 0,3 cho bài dưới 10 / từ 10 / từ 50 câu được tính; người mới bắt đầu từ 70. Công thức: [services/quality/app/reputation.py](../services/quality/app/reputation.py).

Dự án seed **P7** (cặp câu trả lời, `12d52faa-09b4-5cd1-b21d-16984c952fec`) có sẵn trần 3. Nhãn seed sẵn không đi qua quality-svc (seed không phát event), nên hãy thử trên **cặp 3** — cặp chưa ai làm trên DB vừa seed: lab1 chọn `a`, lab2 chọn `b` → tranh chấp → task cặp 3 lên redundancy 3 → lab3 tham gia P7 (`POST /projects/12d52faa-09b4-5cd1-b21d-16984c952fec/join`) rồi nhận đúng task đó và phá thế hòa. lab1 nhận phải cặp 2 thì gọi `release` rồi nhận lại (task được chọn ngẫu nhiên). Tự tạo dự án thì làm như sau:

```bash
# Giá: redundancy 2, trần 3 → readiness.estimatedCostVnd tính theo 3 người
curl -s -X PATCH http://localhost:8080/projects/<id-du-an-moi> -H "Authorization: Bearer <token-biz1>" -H "Content-Type: application/json" \
  -d '{"pricing":{"unitPriceVnd":1000,"redundancy":2,"maxRedundancy":3,"budgetVnd":50000,"deadline":"2027-12-31T00:00:00Z"}}'

# Tỉ lệ câu vàng kiểm tra trộn vào task (0–50%). Thêm câu vàng purpose "qualityCheck" như mục 6.11.
curl -s -X PUT http://localhost:8080/projects/<id-du-an-moi>/quality-control -H "Authorization: Bearer <token-biz1>" -H "Content-Type: application/json" \
  -d '{"goldCheckPercent":20}'
```

Sau khi publish và labeler nộp đủ:

```bash
# Nhãn có cờ consensusAgrees (true / false / null = chưa có kết quả hoặc không gộp được)
curl -s "http://localhost:8080/annotations/projects/<id-du-an-moi>?status=pendingReview" -H "Authorization: Bearer <token-biz1>"
curl -s "http://localhost:8080/annotations/projects/<id-du-an-moi>?consensusAgrees=false" -H "Authorization: Bearer <token-biz1>"

# Duyệt hàng loạt mọi nhãn chờ duyệt khớp đồng thuận (tối đa 500 mỗi lần) → { approvedCount, skippedOwnCount }
curl -s -X POST http://localhost:8080/annotations/projects/<id-du-an-moi>/approve-agreed -H "Authorization: Bearer <token-biz1>"

# Kết quả có thêm consensusStatus / consensusFinal theo từng mẫu
curl -s http://localhost:8080/annotations/projects/<id-du-an-moi>/results -H "Authorization: Bearer <token-biz1>"

# Chỉ số chất lượng (chủ dự án / admin)
curl -s http://localhost:8080/quality/projects/<id-du-an-moi>/summary  -H "Authorization: Bearer <token-biz1>"
curl -s http://localhost:8080/quality/projects/<id-du-an-moi>/labelers -H "Authorization: Bearer <token-biz1>"

# Labeler xem điểm của mình (không có số câu vàng — tránh đoán câu nào là câu vàng)
curl -s http://localhost:8080/quality/me -H "Authorization: Bearer <token-lab1>"
```

Xem trong database:

```bash
docker exec datn-db-project psql -U project_user -d project_db -c "select id, excluded_at, excluded_reason from samples where project_id='<id-du-an-moi>'"
docker exec datn-db-quality psql -U quality_user -d quality_db -c "select sample_id, label_count, final from sample_majorities where project_id='<id-du-an-moi>'"
docker exec datn-db-project psql -U project_user -d project_db -c "select user_id, reputation, reputation_at from labeler_cache"
```

Kiểm tra thêm:
- `maxRedundancy` nhỏ hơn `redundancy` hoặc lớn hơn 10: **400** `tran_redundancy_khong_hop_le`.
- `goldCheckPercent` ngoài 0–50: **400** `ti_le_cau_vang_khong_hop_le`.
- Labeler gọi `/quality/projects/{id}/summary`: **404**.
- Câu vàng chỉ được trộn khi labeler **còn task thật** để làm, và mỗi câu vàng mỗi người chỉ gặp một lần.

**Chính sách dừng mua nhãn** (mặc định `majority`). Đổi sang `posterior` hoặc `voi` để gộp có trọng số theo độ chính xác từng labeler ([NC-D-01](thi-nghiem/nc-d-01-redundancy-thich-ung.md)):

```bash
curl -s -X PUT http://localhost:8080/admin/settings/quality.redundancy_policy -H "Authorization: Bearer <token-admin>" \
  -H "Content-Type: application/json" -d '{"value":"posterior","reason":"thu chinh sach hau nghiem"}'
# giá trị khác majority/posterior/voi → 400 gia_tri_khong_hop_le
```

Áp cho task **đủ người sau khi đổi**. Với `posterior`, hai labeler mới (độ chính xác mặc định 0,7) chọn trùng nhau **chưa đủ** τ = 0,95, nên task xin thêm người tới trần. Chạm trần mà vẫn chưa đủ thì `consensus_rounds.status = disputed`, `final` rỗng.

---

### 6.16 Setting hệ thống (admin): phí, tự duyệt, hạn mức

Mọi tham số nghiệp vụ và vận hành nằm trong bảng `settings` của admin-svc (213 khóa, xem [catalog.json](../shared/settings/catalog.json)). Đổi lúc đang chạy, **áp dụng cho thao tác mới** (dự án đã publish giữ phí cũ, lease đang chạy giữ hạn cũ…).

```bash
# Toàn bộ setting: key, group, type, value, defaultValue, min, max, unit, effect, description, version
curl -s http://localhost:8080/admin/settings -H "Authorization: Bearer <token-admin>"
curl -s http://localhost:8080/admin/settings/fee.platform_percent -H "Authorization: Bearer <token-admin>"

# Đổi phí nền tảng 30% → 20% (dự án publish SAU lúc này chịu 20%)
curl -s -X PUT http://localhost:8080/admin/settings/fee.platform_percent -H "Authorization: Bearer <token-admin>" \
  -H "Content-Type: application/json" -d '{"value":20,"reason":"Khuyen mai thang 10"}'
curl -s http://localhost:8080/admin/settings/fee.platform_percent/history -H "Authorization: Bearer <token-admin>"

# Sai kiểu / ngoài giới hạn → 400; min > max (vd payment.deposit_min_vnd > deposit_max_vnd) → bị chặn
curl -s -X PUT http://localhost:8080/admin/settings/fee.platform_percent -H "Authorization: Bearer <token-admin>" \
  -H "Content-Type: application/json" -d '{"value":95}'                                              # 400
```

Mọi service đọc thẳng view `v_settings` của admin_db vào bộ nhớ (kiến trúc 3.32), đọc lại mỗi `settings.reload_interval` (mặc định 5 giây) — đổi xong chờ một chu kỳ là có hiệu lực ở mọi nơi. Xem giá trị nguồn: `docker exec datn-db-admin psql -U admin_user -d admin_db -c "select key, value, version from v_settings where key='fee.platform_percent'"`.

**Tự duyệt dự án** — `project.auto_approve`:

```bash
curl -s -X PUT http://localhost:8080/admin/settings/project.auto_approve -H "Authorization: Bearer <token-admin>" \
  -H "Content-Type: application/json" -d '{"value":true}'
# Publish một dự án nháp (mục 6.4): ký quỹ xong là chuyển thẳng running, không vào hàng đợi admin.
```

**Tự duyệt nhãn khớp đồng thuận** — theo từng dự án: `PUT /projects/{id}/quality-control {"goldCheckPercent":10,"requireReview":false}` khi nháp. Áp cho mọi dự án: setting `annotation.auto_approve_agreed`. Khi quality-svc báo task `agreed`, các nhãn chờ duyệt khớp đồng thuận được hệ thống duyệt luôn (`reviewerId` rỗng, lịch sử `auto_approved`) và labeler được trả tiền. Dự án `requireReview = false` còn tự duyệt cả task `notApplicable` (chỉ câu trả lời mở); nhãn lệch và mẫu tranh chấp vẫn chờ chủ dự án.

**Hàng đợi duyệt rút tiền** — `ledger.withdraw_auto_approve` (bật), `ledger.withdraw_auto_approve_max_vnd` (2.000.000):

```bash
# Số dư seed nhỏ: hạ mức rút tối thiểu xuống 10.000 và ngưỡng tự duyệt xuống 20.000.
# lab2 có 28.000 khả dụng từ thưởng P1 (mục 4.5).
curl -s -X PUT http://localhost:8080/admin/settings/ledger.withdraw_min_vnd -H "Authorization: Bearer <token-admin>" \
  -H "Content-Type: application/json" -d '{"value":10000}'
curl -s -X PUT http://localhost:8080/admin/settings/ledger.withdraw_auto_approve_max_vnd -H "Authorization: Bearer <token-admin>" \
  -H "Content-Type: application/json" -d '{"value":20000}'
curl -s -X POST http://localhost:8080/ledger/withdrawals -H "Authorization: Bearer <token-lab2>" \
  -H "Content-Type: application/json" -H "Idempotency-Key: rut-cho-duyet" \
  -d '{"amountVnd":25000,"bankAccount":"VCB-0123456789"}'                                   # state: pendingApproval, tiền đã bị giữ

curl -s "http://localhost:8080/ledger/admin/withdrawals?state=pendingApproval" -H "Authorization: Bearer <token-admin>"
curl -s -X POST http://localhost:8080/ledger/admin/withdrawals/<id>/approve -H "Authorization: Bearer <token-admin>"   # → requested (chờ admin chi, mục 6.10) → completed
# hoặc từ chối: tiền về lại availableVnd của labeler
curl -s -X POST http://localhost:8080/ledger/admin/withdrawals/<id>/reject -H "Authorization: Bearer <token-admin>" \
  -H "Content-Type: application/json" -d '{"reason":"Sai so tai khoan"}'
```

**Nạp tiền chuyển khoản thủ công** — `payment.manual_transfer_enabled` (bật), `payment.manual_transfer_auto_approve_max_vnd` (0 = luôn chờ admin), `payment.manual_transfer_bank_info` (thông tin tài khoản hiện cho người thuê):

```bash
curl -s -X POST http://localhost:8080/payments/deposits/manual -H "Authorization: Bearer <token-biz1>" \
  -H "Content-Type: application/json" -H "Idempotency-Key: ck-001" -d '{"amountVnd":500000}'
# → status pending, transferCode "CROWD…" (nội dung chuyển khoản), bankInfo, checkoutUrl null

curl -s -X POST http://localhost:8080/payments/deposits/<intentId>/transferred -H "Authorization: Bearer <token-biz1>"   # awaitingApproval

curl -s http://localhost:8080/payments/admin/deposits -H "Authorization: Bearer <token-admin>"                      # hàng đợi đối chiếu
curl -s -X POST http://localhost:8080/payments/admin/deposits/<intentId>/approve -H "Authorization: Bearer <token-admin>" \
  -H "Content-Type: application/json" -d '{"bankTxnRef":"FT26100812345"}'          # succeeded → ledger cộng ví biz1
curl -s -X POST http://localhost:8080/payments/admin/deposits/<intentId>/reject -H "Authorization: Bearer <token-admin>" \
  -H "Content-Type: application/json" -d '{"reason":"Khong thay tien ve"}'
```

Một mã sao kê (`bankTxnRef`) chỉ dùng cho một lệnh nạp — dùng lại → **409** `ma_giao_dich_trung`.

**Còn ở appsettings / biến môi trường** (không phải setting): chuỗi kết nối, RabbitMQ / MinIO, khóa ký JWT, cổng, `Media:FfprobePath`, `Consumers:DeliveryLimit` (topology queue), `Saga:BoQuaKyQuy` (cờ chỉ dùng ở dev), `Seed:Enabled`.

### 6.17 Cổng link (P2): người chia sẻ rút gọn link, khách vượt link, tiền về ví

Chia sẻ link là chức năng của **labeler**, không phải vai trò riêng. Dùng luôn tài khoản seed `labeler1`. Đăng ký với `"roles":["sharer"]` bị từ chối (400). Người thuê / admin tạo link → 403 `khong_duoc_chia_se_link`:

```bash
# đăng nhập labeler1@crowd.local lấy token như mục 5 — dưới đây gọi là <token-labeler>
```

**Người thuê bật cổng link cho dự án.** Chỉ dự án dữ liệu ảnh / văn bản / cặp, công cụ là phân loại chọn một hoặc so sánh cặp, có câu vàng mục đích `qualityCheck`. Ngân sách phải **lớn hơn** mức ký quỹ tối thiểu: cổng link chỉ tiêu phần vượt.

```bash
# Trên một dự án nháp (mục 6.11): bật kênh cổng link, thêm câu vàng qualityCheck, rồi publish và duyệt như mục 6.4–6.5
curl -s -X PATCH http://localhost:8080/projects/<id> -H "Authorization: Bearer <token-biz1>" \
  -H "Content-Type: application/json" -d '{"channels":{"allowProfessional":true,"allowLinkGateway":true,"allowCollaborative":false}}'
# Sau publish: ngân sách cổng = ngân sách − số mẫu × trần redundancy × (đơn giá + phí)
docker exec datn-db-ledger psql -U ledger_user -d ledger_db -c "select project_id, cap_vnd, spent_vnd, cap_vnd - spent_vnd as con_lai from v_gate_budgets"   # tran ngan sach cong + ledger da chi (3.54)
docker exec datn-redis-gate redis-cli --scan --pattern 'gate:issued:*'                          # tong tien gate da phat moi du an (dung chung moi pod)
```

**Người chia sẻ tạo link** (bằng token, API key, Quick Link hoặc hàng loạt):

```bash
curl -s -X POST http://localhost:8080/links -H "Authorization: Bearer <token-labeler>" \
  -H "Content-Type: application/json" -d '{"url":"https://example.com/bai-viet","alias":"bai-viet-1"}'
# → status pendingScan; ~2 giây sau worker quét xong → active. shortUrl = <Links:ShortBaseUrl>bai-viet-1 (trang /g/ của frontend)

curl -s -X POST http://localhost:8080/links/api-key -H "Authorization: Bearer <token-labeler>"      # apiKey "lk_..." (hiện MỘT lần)
curl -s "http://localhost:8080/links/quick?api=<apiKey>&url=https://example.com/x"                # trả về chuỗi link rút gọn
curl -s "http://localhost:8080/links/api-shorten?api=<apiKey>&url=https://example.com/x"          # kiểu link4m: {"status":"success","shortenedUrl":"..."}
curl -s -X POST http://localhost:8080/links/bulk -H "X-Api-Key: <apiKey>" -H "Content-Type: application/json" \
  -d '{"urls":["https://example.org/a","khong-phai-url"]}'                                          # mỗi URL một dòng kết quả

# Link đích độc hại (dev giả lập: tên miền malware.example.test) → bị chặn sau khi quét
curl -s -X POST http://localhost:8080/links -H "Authorization: Bearer <token-labeler>" \
  -H "Content-Type: application/json" -d '{"url":"https://malware.example.test/x"}'                 # vài giây sau: status blocked
```

**Khách vượt link** (không cần đăng nhập). Dev dùng khoá test của Cloudflare Turnstile, token dummy `XXXX.DUMMY.TOKEN.XXXX` luôn đạt:

```bash
curl -s http://localhost:8080/g/bai-viet-1                    # requiresPassword, countdownSeconds, turnstileSiteKey
curl -s -X POST http://localhost:8080/g/bai-viet-1/sessions -H "Content-Type: application/json" \
  -d '{"turnstileToken":"XXXX.DUMMY.TOKEN.XXXX"}'
# → sessionId, answerableAt, labelSchema, questions [{sampleId, modality, content|fileUrl, metadata}]
#   (1 câu vàng + 2 câu thật TRỘN LẪN — response không cho biết câu nào là vàng)

# Đợi hết đếm ngược (setting gate.countdown, mặc định 8 giây), trả lời TẤT CẢ câu:
curl -s -X POST http://localhost:8080/g/sessions/<sessionId>/submit -H "Content-Type: application/json" \
  -d '{"answers":{"<sampleId-1>":{"loai":{"labelIds":["cho"]}},"<sampleId-2>":{"loai":{"labelIds":["meo"]}},"<sampleId-3>":{"loai":{"labelIds":["cho"]}}}}'
# đạt  → {"passed":true,"redirectUrl":"/go/bai-viet-1?t=...","redirectExpiresAt":...}
# trượt → {"passed":false,"failCount":1,"failLimit":3,"attemptsLeft":2}  (mở phiên mới cùng link để làm bài khác; trượt 3 lần → "blocked":true)

curl -s -i "http://localhost:8080/go/bai-viet-1?t=<token>"     # 302 Location: https://example.com/bai-viet
curl -s -i "http://localhost:8080/go/bai-viet-1?t=<token>"     # lần 2: 410 token_da_dung
```

**Tiền và thống kê:**

```bash
curl -s http://localhost:8080/ledger/me/balance -H "Authorization: Bearer <token-labeler>"   # availableVnd += 2 × đơn giá (phí chỉ thu ở người thuê 3.51; không treo 3.52)
curl -s http://localhost:8080/gate/stats/me/daily -H "Authorization: Bearer <token-labeler>"
curl -s http://localhost:8080/gate/stats/me/outcomes -H "Authorization: Bearer <token-labeler>"   # tinhTien / trungIp / tuVuot / truotCauVang / hetNganSach
curl -s "http://localhost:8123/?user=gate_user&password=dev_gate_pw&database=gate_db" --data "SELECT kind, outcome, count() FROM click_events GROUP BY kind, outcome"
```

Kiểm tra thêm:
- Vượt lại **từ cùng máy** đã tạo link: vẫn mở được link nhưng **không** tính tiền (`tuVuot` — cùng IP với lúc tạo link). Vượt hai lần cùng IP trong 24 giờ: lần hai `trungIp`.
- Nhãn khách vượt link nằm ở bảng `annotations` của project-svc với `source: "linkGateway"`. Duyệt nhãn này **không** chi tiền (sharer đã được trả theo lượt).
- Hết ngân sách cổng: tạo phiên trả 409 `het_luot` (kiến trúc 3.53), ledger không chi vượt — ký quỹ dành cho labeler giữ nguyên. Gate so trần `cap_vnd` với `gate:issued:{dự án}` trong Redis, nên mọi pod cùng thấy một số (3.54).
- **Relay sự kiện** (3.54): `docker exec datn-redis-gate redis-cli XINFO GROUPS gate:events` phải thấy hai nhóm `outbox` và `clickhouse`, `pending` về 0 sau vài giây. Mục lỗi mãi nằm ở `gate:events:dead` (`XRANGE gate:events:dead - +`); lượt có nhãn / tiền bị để riêng hiện thành việc "Một lượt vượt link chưa ghi được nhãn hoặc tiền" ở trang Việc cần xử lý tay của admin.
- **Câu vàng bị loại** (3.54): phiên mở trước lúc câu vàng bị loại mà nộp sau → 409 `cau_hoi_doi` (không tính trượt); phiên mới không còn câu đó.
- **Giới thiệu:** `GET /links/referrals/me` lấy mã; tài khoản **mới đăng ký** gọi `POST /links/referrals/claim {"code":"..."}`. Khi người được mời kiếm tiền qua cổng (và đã vượt `link.referral_min_earnings_vnd`), người giới thiệu nhận 10% vào `availableVnd`.
- **Kiểm duyệt:** không còn báo cáo từ khách (kiến trúc 3.64). Admin tra link `GET /links/admin/by-code/<code>` (không có → 404 `khong_tim_thay`), rồi `POST /links/admin/<id>/disable {"reason":"..."}` → trang vượt link 404. Tiền đã trả cho người chia sẻ không thu hồi (kiến trúc 3.52).
- Chặn tên miền: `POST /links/admin/blocked-domains {"domain":"casino.com","reason":"..."}` (`domain` nhận cả link đầy đủ, vd `https://www.casino.com/abc` → `casino.com`) — chặn cả tên miền con, link đang chạy tới đó bị vô hiệu hoá ngay.
- **Chi theo lô:** đặt `ledger.gate_payout_mode = batched` (và `ledger.gate_batch_interval` nhỏ, vd 10 giây, cho dễ thấy). Lượt vượt link giờ chỉ nằm ở `gate_clicks` với `state = Queued`, ví chưa đổi. Sau một chu kỳ thì `state = Paid` và `availableVnd` tăng, số tiền như chế độ theo lượt. Xem: `docker exec datn-db-ledger psql -U ledger_user -d ledger_db -c "select state, count(*), max(settled_at) from gate_clicks group by 1"`.

### 6.18 Người thuê xác minh danh tính (CCCD), thông báo, khoá tài khoản

Người thuê là **cá nhân** — không có hồ sơ doanh nghiệp / mã số thuế / giấy phép (KYB đã bỏ, kiến trúc 3.50). Điều kiện duy nhất để publish là được admin duyệt **xác minh danh tính bằng CCCD**, cùng luồng với labeler.

```bash
# Người thuê mới đăng ký → chưa xác minh; publish bị chặn 409 chua_xac_minh_danh_tinh
curl -s -X POST http://localhost:8080/auth/register -H "Content-Type: application/json" \
  -d '{"email":"nguoithue-moi@crowd.local","password":"Matkhau@123","displayName":"Nguoi thue moi","roles":["business"]}'
# đăng nhập lấy <token-moi> như mục 5
curl -s http://localhost:8080/me/identity-verification -H "Authorization: Bearer <token-moi>"

# Khai họ tên / ngày sinh / số CCCD (12 chữ số; một số giấy tờ chỉ gắn một tài khoản)
curl -s -X PUT http://localhost:8080/me/identity-verification -H "Authorization: Bearer <token-moi>" -H "Content-Type: application/json" \
  -d '{"fullName":"Nguyen Van Moi","dateOfBirth":"1995-03-20","idNumber":"012345678901"}'

# Xin link tải từng mặt ảnh (.png/.jpg, ≤ identity.document_file_max_bytes) → uploadUrl; PUT thẳng lên MinIO; rồi nộp
curl -s -X POST http://localhost:8080/me/identity-verification/upload-url -H "Authorization: Bearer <token-moi>" -H "Content-Type: application/json" \
  -d '{"side":"front","fileName":"front.png","sizeBytes":1234}'
curl -s -X PUT --data-binary @front.png "<uploadUrl>"
#   (lặp lại với "side":"back")
curl -s -X POST http://localhost:8080/me/identity-verification/submit -H "Authorization: Bearer <token-moi>"     # → submitted

# Admin: hàng đợi xác minh danh tính (chung cho mọi vai trò), chi tiết (link ảnh xem được 5 phút), duyệt / từ chối (bắt buộc lý do)
curl -s "http://localhost:8080/users/admin/identity-verifications?status=submitted" -H "Authorization: Bearer <token-admin>"
curl -s http://localhost:8080/users/admin/identity-verifications/<userId> -H "Authorization: Bearer <token-admin>"
curl -s -X POST http://localhost:8080/users/admin/identity-verifications/<userId>/reject -H "Authorization: Bearer <token-admin>" \
  -H "Content-Type: application/json" -d '{"reason":"Anh mat sau bi mo"}'
#   → người thuê sửa + nộp lại, admin duyệt:
curl -s -X POST http://localhost:8080/users/admin/identity-verifications/<userId>/approve -H "Authorization: Bearer <token-admin>"
#   → người thuê LÀM MỚI TOKEN (POST /auth/refresh) để token mang claim identity_verified = true → publish được
#     (token cũ vẫn 409 chua_xac_minh_danh_tinh cho tới khi hết hạn 15 phút)

# Thông báo (mọi vai trò): số chưa đọc, danh sách, đọc, tuỳ chọn email
curl -s http://localhost:8080/notifications/me/unread-count -H "Authorization: Bearer <token-moi>"
curl -s http://localhost:8080/notifications/me -H "Authorization: Bearer <token-moi>"
curl -s -X POST http://localhost:8080/notifications/me/read-all -H "Authorization: Bearer <token-moi>"
curl -s http://localhost:8080/notifications/me/preferences -H "Authorization: Bearer <token-moi>"
curl -s -X PUT http://localhost:8080/notifications/me/preferences -H "Authorization: Bearer <token-moi>" \
  -H "Content-Type: application/json" -d '{"items":[{"type":"du_an","emailEnabled":false}]}'
#   loại bắt buộc (tai_khoan, rut_tien, bao_mat) không tắt được → 400 loai_bat_buoc
# Email: mở http://localhost:8025 (Mailpit) — kết quả xác minh danh tính (loại xac_minh_danh_tinh)...

# Admin khoá / mở khoá tài khoản (không khoá được admin → 409 khong_khoa_admin)
curl -s "http://localhost:8080/users/admin?search=labeler3" -H "Authorization: Bearer <token-admin>"
curl -s -X POST http://localhost:8080/users/admin/14299c5f-f7c3-5075-b65a-cd4fbc2aa194/block -H "Authorization: Bearer <token-admin>" \
  -H "Content-Type: application/json" -d '{"reason":"Thu khoa"}'
#   → lab3 đăng nhập 403, refresh token 401, nhận task 403 tai_khoan_bi_khoa (sau vài giây), có email "Tài khoản bị khoá"
curl -s -X POST http://localhost:8080/users/admin/14299c5f-f7c3-5075-b65a-cd4fbc2aa194/unblock -H "Authorization: Bearer <token-admin>"
```

Xem trong database:

```bash
docker exec datn-db-identity psql -U identity_user -d identity_db -c "select user_id, status, company_name, tax_code, reject_reason from business_profiles"
docker exec datn-db-notification psql -U notification_user -d notification_db -c "select user_id, type, title, merged_count, email_state, created_at from notifications order by created_at desc limit 10"
```

Thông báo loại phát sinh nhiều (`nhan_duyet`, `tien_kha_dung`) được **gộp**: sự kiện mới cộng dồn vào dòng cùng loại còn chưa đọc (`merged_count` tăng), nên sharer có nghìn click / ngày chỉ thấy một dòng "Tiền đã khả dụng".

### 6.19 Lưu trữ và dọn dẹp (kiến trúc mục 3.14)

Mọi hạn giữ là setting (nhóm hạ tầng / dự án), đổi lúc đang chạy:

| Setting | Mặc định | Dọn cái gì |
|---|---|---|
| `outbox.retention` | 7 ngày (tối thiểu 1 giờ) | Event **đã gửi** trong bảng `outbox` của mọi service |
| `consumers.processed_retention` | 14 ngày (tối thiểu 1 ngày) | Dấu vết chống xử lý trùng `processed_events` |
| `outbox.cleanup_interval` | 5 phút | Chu kỳ của các worker dọn (kể cả dọn dự án đã đóng) |
| `quality.fraud_submission_retention` | 7 ngày | Lượt nộp dùng xét gian lận |
| `admin.stats_retry_interval` | 600 giây | Thống kê ngày chưa đủ (nguồn chưa chốt / chưa trả lời) thì job thử lại sau chừng này, không quá 00:00 kế tiếp (3.57). Hạn giữ lịch sử request (30 ngày) là TTL của bảng ClickHouse, không còn là setting |
| `admin.stats_batch_days` | 31 ngày | Mỗi đợt tổng hợp thống kê hỏi bốn nguồn tối đa chừng này ngày (3.57) |
| `project.closed_data_retention` | 90 ngày (0 = không dọn) | Task, lượt giữ, nhãn thô của dự án đã hoàn thành / huỷ |

```bash
# Xem worker dọn chạy: hạ hạn giữ outbox xuống 1 giờ, chu kỳ 10 giây
curl -s -X PUT http://localhost:8080/admin/settings/outbox.retention -H "Authorization: Bearer <token-admin>" \
  -H "Content-Type: application/json" -d '{"value":3600,"reason":"thu don dep"}'
curl -s -X PUT http://localhost:8080/admin/settings/outbox.cleanup_interval -H "Authorization: Bearer <token-admin>" \
  -H "Content-Type: application/json" -d '{"value":10,"reason":"thu don dep"}'
# ~10 giây sau, log mỗi service có dòng "Don ha tang su kien: xoa N event da gui truoc ..."
docker exec datn-db-project psql -U project_user -d project_db -c \
  "select count(*) from outbox where published_at < now() - interval '65 minutes'"      # → 0
# Xong thì đặt lại 604800 và 300.

# Dọn NGAY một dự án đã hoàn thành / huỷ (không đợi 90 ngày) — admin
curl -s -X POST http://localhost:8080/tasks/admin/projects/<projectId>/purge -H "Authorization: Bearer <token-admin>"
#   → {"purgedNow":true,"deletedReports":1,...}; dự án chưa đóng → 409 du_an_chua_dong
curl -s -X POST http://localhost:8080/quality/admin/projects/<projectId>/archive -H "Authorization: Bearer <token-admin>"
#   → {"purgedNow":true,"deleted":{"labels":6,"consensus_rounds":3,"task_targets":3}}
# Sau đó tiến độ và báo cáo chất lượng vẫn xem được (bản chụp), nhãn đã duyệt và uy tín labeler không đổi:
curl -s http://localhost:8080/tasks/projects/<projectId>/progress -H "Authorization: Bearer <token-biz1>"       # frozenAt có giá trị
curl -s http://localhost:8080/quality/projects/<projectId>/summary -H "Authorization: Bearer <token-biz1>"     # archivedAt có giá trị

# Phiên đăng nhập: một dòng mỗi phiên dù làm mới bao nhiêu lần
docker exec datn-db-identity psql -U identity_user -d identity_db -c \
  "select user_id, generation, last_rotated_at, expires_at, revoked_at from login_sessions order by last_rotated_at desc limit 5"
```

**Nâng cấp từ bản trước đợt tối ưu này.** Migration tự chạy lúc khởi động service (identity bỏ `refresh_tokens` → mọi người đăng nhập lại một lần; annotation tách `annotation_samples`; admin dựng `stats_daily` từ nhật ký đang có). Còn hai việc cần dữ liệu của service khác nên nằm trong một script chạy tay **một lần**:

```bash
python deploy/don_du_lieu_cu.py                 # xem trước (không ghi gì)
python deploy/don_du_lieu_cu.py --thuc-hien     # dev;  stack demo: thêm --demo
```

Script xoá mẫu mà gate-svc giữ cho dự án đã publish nhưng không bật cổng link (hoặc cổng đã đóng), và điền mốc đóng (`closed_at`) ở quality-svc cho dự án đã đóng từ trước. Dung lượng file của Postgres chỉ giảm sau `VACUUM FULL` (autovacuum chỉ trả chỗ cho chính bảng đó dùng lại).

---

### 6.20 Công cụ gán nhãn mở rộng và gộp nhãn (kiến trúc mục 3.15)

Tám công cụ thêm sau, dùng y như các công cụ ở mục 6.14 (khai trong tập nhãn, nộp theo `name`). Định dạng đầy đủ, hàm mã hoá mặt nạ và bảng lỗi: [tích hợp frontend](tich-hop-frontend.md) mục 6.3 và ví dụ 11–18.

| kind | Dùng cho | Dữ liệu nộp | Server kiểm thêm | Gộp |
|---|---|---|---|---|
| `freeText` | mọi loại | `{"text":"..."}` | không rỗng khi bắt buộc; ≤ `maxLength` | không gộp, không chấm câu vàng |
| `number` | mọi loại | `{"value":4}` | `min`, `max`, `integer` của công cụ | trung vị; khớp khi lệch ≤ `labeling.number_tolerance_percent` % khoảng `min`–`max` (setting chung; thiếu `min` hoặc `max` thì phải bằng) |
| `keypoint` | image | `[{"labelId":"mui","x":100,"y":85}]` | điểm nằm trong ảnh | ghép cụm (lệch ≤ 2% đường chéo ảnh), trung vị |
| `polyline` | image | `[{"labelId":"vach","points":[[0,140],[200,60]]}]` | 2–500 đỉnh trong ảnh, độ dài > 0 | ghép cụm (lệch trung bình ≤ 3% đường chéo), lấy đường ở giữa |
| `mask` | image | `[{"labelId":"troi","rle":{"size":[cao,rộng],"counts":[...]}}]` | `size` trùng ảnh; tổng `counts` = số pixel; dạng chuẩn | ghép cụm theo IoU, bỏ phiếu từng pixel |
| `track` | video | `[{"labelId":"xe","keyframes":[{"t":0,"x":10,"y":20,"w":60,"h":60},{"t":6,...}]}]` | ≥ 2 keyframe, `t` tăng dần trong thời lượng, khung trong khung hình | ghép cụm theo IoU không-thời gian, lấy chuỗi ở giữa |
| `ranking` | list | `{"order":[2,0,3,1]}` | hoán vị đủ các mục của mẫu | điểm Borda; khớp khi Kendall ≥ 0,8 |

**Thuộc tính của từng đối tượng:** công cụ dạng danh sách khai thêm `"attributes":[{"name":"noi_dung","type":"text","required":true},{"name":"mau","type":"choice","options":["do","xanh"]}]`; mỗi đối tượng nộp kèm `"attributes":{"noi_dung":"CAM DO XE","mau":"do"}`. OCR = `bbox` + thuộc tính `text`.

**Dữ liệu danh sách** (`modality: "list"`, cho `ranking`): dòng manifest `{"prompt":"...","items":["A","B","C","D"]}` (2–50 mục); task trả `content.items` và `metadata.itemCount`.

```bash
# Dự án xếp hạng: tạo dự án list → tập nhãn → nạp một mẫu 4 mục (rồi đặt giá, publish, duyệt như mục 6.11, 6.4, 6.5)
curl -s -X POST http://localhost:8080/projects -H "Authorization: Bearer <token-biz1>" -H "Content-Type: application/json" \
  -d '{"name":"Xep hang cau tra loi","description":"thu","modality":"list","visibility":"public"}'          # → copy "id"
curl -s -X PATCH http://localhost:8080/projects/<projectId> -H "Authorization: Bearer <token-biz1>" -H "Content-Type: application/json" \
  -d '{"labelSchema":{"modality":"list","tools":[{"name":"xep","kind":"ranking"},{"name":"diem","kind":"number","integer":true,"min":1,"max":5}]}}'
curl -s -X POST http://localhost:8080/projects/<projectId>/samples -H "Authorization: Bearer <token-biz1>" -H "Content-Type: application/json" \
  -d '{"rows":[{"prompt":"Cau tra loi nao tot nhat?","items":["Tra loi A","Tra loi B","Tra loi C","Tra loi D"]}]}'

# Labeler nộp (sau khi nhận task như mục 6.6): thứ tự tốt nhất → kém nhất theo chỉ số mục
curl -s -X POST http://localhost:8080/tasks/assignments/<assignmentId>/submit -H "Authorization: Bearer <token-lab1>" -H "Content-Type: application/json" \
  -d '{"payload":{"xep":{"order":[0,1,2,3]},"diem":{"value":4}}}'
#   thiếu mục → 400 nhan_khong_hop_le "phai xep du 4 muc (dang co 3)"; lặp mục → 400 nhan_sai_dinh_dang

# Kết quả gộp (sau khi duyệt): tools.xep = {"method":"borda","final":{"order":[...]},"scores":{...},"agrees":[...]}
curl -s http://localhost:8080/annotations/projects/<projectId>/results -H "Authorization: Bearer <token-biz1>"
```

**Gộp nhãn nhiều người.** Cùng một thuật toán chạy ở hai chỗ: quality-svc gộp nhãn **vừa nộp** (đồng thuận → `consensusAgrees`, xin thêm người khi tranh chấp), project-svc gộp nhãn **đã chấp nhận** (`results`, file xuất). Một người *khớp* kết quả gộp của công cụ dạng danh sách khi F1 giữa các đối tượng của họ và các đối tượng đã gộp ≥ `quality.consensus_min_f1` (0,8); không quá một nửa số người khớp thì công cụ đó tranh chấp (`final: null`).

| Setting | Mặc định | Ý nghĩa |
|---|---|---|
| `labeling.threshold.keypoint` / `.polyline` | 0,98 / 0,97 | Độ giống tối thiểu = 1 − (độ lệch / đường chéo ảnh) |
| `labeling.threshold.mask` / `.track` | 0,5 | IoU tối thiểu (mặt nạ; chuỗi khung theo không-thời gian) |
| `labeling.threshold.ranking` | 0,8 | Tỉ lệ cặp mục xếp cùng chiều |
| `labeling.number_tolerance_percent` | 0 | Công cụ số: lệch tối đa vẫn khớp, % khoảng `min`–`max` của công cụ |
| `quality.consensus_min_f1` | 0,8 | F1 để một người tính là khớp kết quả gộp (công cụ dạng danh sách) |

Các ngưỡng `labeling.threshold.*` và `labeling.number_tolerance_percent` dùng cho **cả** chấm câu vàng lẫn ghép đối tượng khi gộp. Người thuê không đặt các số này; chúng được **chốt vào dự án lúc đăng** nên dự án đang chạy không đổi luật khi admin đổi setting (kiến trúc 3.70).

```bash
# Xem đồng thuận của quality-svc cho một dự án: mỗi task một dòng mỗi vòng (moreRequested = đã xin thêm người)
docker exec datn-db-quality psql -U quality_user -d quality_db -c \
  "select task_id, target, status, label_count, final from consensus_rounds where project_id = '<projectId>' order by decided_at"

# Hai bản cài đặt thuật toán gộp (C# và Python) đối chiếu bằng bộ ví dụ chung contracts/labeling/testdata/gop.vectors.json
dotnet test shared/test/labeling-tests                                   # C#: 59 test
cd services/quality && .venv/Scripts/python -m pytest -q tests/test_gop_vectors.py     # Python: 62 test trên cùng bộ ví dụ
# Sửa thuật toán / thêm ví dụ: sinh lại phần "expected" bằng C#, xem git diff, rồi sửa app/gop.py cho test Python xanh
UPDATE_GOP_VECTORS=1 dotnet test shared/test/labeling-tests

python tests/e2e/e2e_cong_cu.py                                          # E2E qua API thật (cần ffmpeg)
```

**Nâng cấp từ bản trước.** Không có migration ở C#. quality-svc tự chạy `007_gop_nhan.sql` (thêm cột `labels.sample_metadata`). Dự án đang chạy có khung / đa giác / đoạn / chép lời trước đây không có đồng thuận (`notApplicable`), từ bản này được tính — task tranh chấp sẽ được xin thêm người tới `maxRedundancy`. File COCO / YOLO / VOC xuất **khung đã gộp** thay vì khung của từng người.

---

### 6.21 Vào dự án: mời nhiều người, mã mời, đơn xin tham gia (kiến trúc mục 3.16)

Ba chế độ `visibility` (chỉ đổi khi dự án còn Nháp): `public` (labeler tự `join`), `approval` (labeler gửi đơn, chủ dự án duyệt), `private` (chỉ vào khi được mời / có mã mời). Mọi đường vào đều kiểm `minLevel` / `minReputation` ngay lúc vào, cùng mã lỗi với lúc mở bài (`chua_du_cap_do`, `chua_du_uy_tin`, `tai_khoan_bi_khoa`, `khong_phai_labeler`).

```bash
P=3d904a1a-3920-530b-b055-793baae64f1b   # P1 của biz1

# Mời nhiều người một lần theo email và / hoặc userId (tối đa project.member_batch_max = 100)
curl -s -X POST http://localhost:8080/projects/$P/members/batch -H "Authorization: Bearer <token-biz1>" \
  -H "Content-Type: application/json" -d '{"role":"labeler","emails":["labeler3@crowd.local","khong-co@crowd.local","labeler1@crowd.local"]}'
# → {"added":0,"invited":3,"results":[{"input":"labeler3@crowd.local","userId":null,"status":"invited","invitationId":"..."}, ...]}
#   Ba dòng giống hệt (VD-S-16): không biết email nào có tài khoản / đã là thành viên.
#   lab3 thấy lời mời ở GET /projects/invitations/mine và tự chấp nhận; khong-co@ nhận thư mời đăng ký (Mailpit);
#   labeler1 đã là thành viên → lời mời "câm", không nhận gì.
# Theo userId thì kết quả chi tiết (added / da_la_thanh_vien / chua_du_cap_do ...) và thêm thẳng.

# Mã mời: 10 lượt, hạn 48 giờ (không gửi thì 7 ngày, không giới hạn lượt)
curl -s -X POST http://localhost:8080/projects/$P/invite-codes -H "Authorization: Bearer <token-biz1>" \
  -H "Content-Type: application/json" -d '{"maxUses":10,"expiresInHours":48,"note":"nhom K66"}'
# → {"id":"...","code":"K7QX3MWPA9TRHC2N","usedCount":0,"status":"active",...}
curl -s http://localhost:8080/projects/$P/invite-codes -H "Authorization: Bearer <token-biz1>"                     # xem lại, đếm lượt
curl -s -X DELETE http://localhost:8080/projects/$P/invite-codes/<id> -H "Authorization: Bearer <token-biz1>"     # thu hồi

# Labeler nhập mã (chữ thường, gạch, khoảng trắng đều được) → thành viên ngay, kể cả dự án riêng tư
curl -s -X POST http://localhost:8080/projects/join-by-code -H "Authorization: Bearer <token-lab3>" \
  -H "Content-Type: application/json" -d '{"code":"k7qx-3mwp-a9tr-hc2n"}'
# 409 ma_moi_het_luot / ma_moi_het_han / ma_moi_da_thu_hoi / da_la_thanh_vien; 404 mã không tồn tại
```

Chế độ `approval`: tạo dự án với `"visibility":"approval"` (hoặc `PATCH /projects/{id}` nhóm `info` khi còn Nháp), publish như thường.

```bash
# Labeler: join thẳng → 409 can_xin_duyet; gửi đơn
curl -s -X POST http://localhost:8080/projects/<id>/join-requests -H "Authorization: Bearer <token-lab3>" \
  -H "Content-Type: application/json" -d '{"message":"Em đã gán nhãn ảnh 2 năm"}'
curl -s http://localhost:8080/projects/join-requests/mine -H "Authorization: Bearer <token-lab3>"                 # đơn của tôi
curl -s -X DELETE http://localhost:8080/projects/<id>/join-requests/mine -H "Authorization: Bearer <token-lab3>"  # rút đơn

# Chủ dự án (nhận thông báo "Đơn xin tham gia mới"): hàng đợi kèm tên, cấp độ, uy tín
curl -s "http://localhost:8080/projects/<id>/join-requests?status=pending" -H "Authorization: Bearer <token-biz1>"
curl -s -X POST http://localhost:8080/projects/<id>/join-requests/<requestId>/approve -H "Authorization: Bearer <token-biz1>"
curl -s -X POST http://localhost:8080/projects/<id>/join-requests/<requestId>/reject -H "Authorization: Bearer <token-biz1>" \
  -H "Content-Type: application/json" -d '{"reason":"Dự án đã đủ người"}'
# Bị từ chối: gửi lại sau project.join_request_cooldown (mặc định 24 giờ), trước đó 409 chua_duoc_xin_lai
```

Dự án `approval` có bài test đầu vào: không gửi đơn tay được (`can_lam_test`). Làm bài như mục 6.9; đạt thì response có `"joinedProject": false, "joinRequestId": "..."`, và đơn trong hàng đợi của chủ dự án mang `scorePercent`.

### 6.22 Đợt hoàn thiện 10/2026 (thử nhanh bằng tay)

Chi tiết API ở [tích hợp frontend mục 17](tich-hop-frontend.md#17-bổ-sung-đợt-hoàn-thiện-102026); mỗi luồng đều có một bộ E2E ở mục 0.2. Vài lệnh đáng thử trên stack demo (`TOKEN_ADMIN`, `TOKEN_BIZ` lấy như mục 5):

```bash
# (Khong con GET /admin/manual-actions va /admin/system-health — kien truc 3.74: ca ky thuat di qua email ops.alert_email)

# Mẫu bài toán (log lỗi / DLQ: xem Kibana http://localhost:15601 — data view "Crowd logs")
curl -s http://localhost:18080/templates -H "Authorization: Bearer $TOKEN_BIZ"

# Nạp qua VNPay (cần khoá VNPay trong .env): lấy checkoutUrl, mở trên trình duyệt, trả bằng thẻ test của môi trường thử VNPay
curl -s -X POST http://localhost:18080/payments/deposits -H "Authorization: Bearer $TOKEN_BIZ" \
  -H "Idempotency-Key: $(uuidgen)" -H "Content-Type: application/json" -d '{"amountVnd":200000,"provider":"vnpay"}'

# Báo cáo chất lượng của P1
curl -s http://localhost:18080/quality/projects/3d904a1a-3920-530b-b055-793baae64f1b/summary -H "Authorization: Bearer $TOKEN_BIZ"
```

Kiểm phân vùng: `docker exec datn-demo-db-project psql -U project_user -d project_db -c "\d+ annotations"` (64 phân vùng `annotations_p00`…`annotations_p63`; `samples` cũng vậy). Kiểm audit chỉ-ghi-thêm: `UPDATE audit_events ...` trong `admin_db` báo `audit_events chi ghi them`.

### 6.23 Dự án làm trung tâm: làm cả bài → chấm → thưởng → chốt ngay (kiến trúc mục 3.18, 3.63)

Nhanh nhất là chạy bộ E2E riêng (tự tạo tài khoản + dự án mới, ~2 phút, phải ra `51 pass, 0 fail`):

```bash
cd tests/e2e
E2E_PROFILE=demo python e2e_du_an_trung_tam.py
```

Thử tay với P1 (lab1 đã nộp, lab2 đang làm dở, còn 1 suất trống):

```bash
P1=3d904a1a-3920-530b-b055-793baae64f1b
# Suất còn lại + bài của chính người gọi
curl -s http://localhost:8080/tasks/projects/$P1/slots -H "Authorization: Bearer <token-rev1>"

# rev1 bắt đầu bài (gọi lại thì trả về đúng bài đang làm). questions[] xáo trộn theo người, câu vàng nằm lẫn
curl -s -X POST http://localhost:8080/tasks/projects/$P1/attempt -H "Authorization: Bearer <token-rev1>"

# Nháp từng câu nằm ở localStorage của frontend (backend không lưu). Nộp CẢ BÀI một lần: mỗi câu đã trả lời một
# phần tử, câu bỏ trống thì không gửi. Câu sai định dạng → 400 bai_chua_hop_le + invalidAnswers, bài vẫn mở để sửa
curl -s -X POST http://localhost:8080/tasks/attempts/<attemptId>/submit -H "Authorization: Bearer <token-rev1>" \
  -H "Content-Type: application/json" -d '{"answers":[{"sampleId":"<sampleId>","data":{"label":{"labelIds":["do"]}}}]}'

# Người thuê kết thúc sớm (không đợi đủ suất / hết hạn chót) → dự án sang grading, quality-svc chấm
curl -s -X POST http://localhost:8080/projects/$P1/finish -H "Authorization: Bearer <token-biz1>"
curl -s http://localhost:8080/tasks/projects/$P1/progress -H "Authorization: Bearer <token-biz1>"     # phase: finished → settled (chấm xong là chốt ngay)

# Kết quả của tôi: agreementPercent, goldCorrect/goldTotal, passed (kết quả cuối cùng, không còn khiếu nại)
curl -s http://localhost:8080/tasks/me/attempts -H "Authorization: Bearer <token-lab1>"
curl -s http://localhost:8080/ledger/me/balance -H "Authorization: Bearer <token-lab1>"             # bài đạt: +50.000 khả dụng

# Chấm xong dự án sang Completed NGAY (12/2026: bỏ khiếu nại, không còn hạn 3 ngày); ký quỹ thừa hoàn người thuê
curl -s http://localhost:8080/projects/$P1 -H "Authorization: Bearer <token-biz1>"                   # status: Completed
```

Kiểm tra thêm:
- Nộp lại / sửa câu sau khi nộp → 409 `bai_da_nop`. Người thứ `S + 1` bắt đầu bài khi đã đủ suất → `het_suat`; sau khi đóng thu bài → `du_an_da_dong_thu_bai`.
- `PATCH /projects/{id}` nhóm `pricing` gửi `passThresholdPercent` / `fillSlotsMinPercent` → bị bỏ qua (ngưỡng đạt `t` và lấp suất trống là setting chung `project.pass_threshold_percent` / `project.fill_slots_*`, chốt lúc đăng — 3.70); thưởng dưới `project.min_reward_vnd` → bị chặn.
- Huỷ dự án đã có bài nộp → 409 `chua_the_dong` (`da_co_bai_nop`); chưa có bài (đã tạm dừng) → hoàn **toàn bộ** ký quỹ.
- Chấm xong (`project.graded`) → project-svc ghi kết quả và chốt trong cùng transaction → dự án `Completed` + `project.completed` → ledger hoàn ký quỹ của các suất không có bài được thưởng. Không cần chờ: setting `task.appeal_window` đã bỏ (chỉ còn `task.reaper_interval` cho việc đóng thu bài khi hết hạn chót).
- Ít hơn 3 bài nộp: chỉ xét câu vàng (`/quality/projects/{id}/summary` → `majorityUsed: false`).

Trên giao diện (frontend `D:\learn\fe-datn`, cổng 5173): **Chợ dự án** → thẻ hiện thưởng, số câu, dạng gán nhãn, số suất → **Bắt đầu làm bài** → bảng câu hỏi bên trái (xanh = đã trả lời, chấm cam = đánh dấu xem lại, đỏ = chưa hợp lệ), *Tới câu chưa làm*, *Nộp bài* → trang **Bài làm** (`/bai-lam/{id}`) hiện kết quả (không còn ô khiếu nại). Người thuê: tab **Tổng quan** (bài đã nộp / suất, giai đoạn, bài đạt, nút *Kết thúc sớm*), **Chất lượng** (từng bài), **Kết quả**. Admin: **Khiếu nại bài làm** so từng câu của bài với kết quả gộp.

### 6.24 Câu trả lời mở chấm theo nghĩa (kiến trúc mục 3.19)

Stack demo có thêm `ml` (ml-svc, cổng 8202 chỉ trong mạng nội bộ) và `db-ml` (pgvector). Build lần đầu tải mô hình (~0,22 GB) vào image. Máy dev chạy ngoài Docker: `docker compose -f docker-compose.infra.yml --profile p4 up -d db-ml`, rồi `cd services/ml && python -m venv .venv && .venv/Scripts/pip install -r requirements.txt && .venv/Scripts/python -m app.main`; quality-svc cần `QUALITY_ML_URL=http://localhost:8202` và `QUALITY_INTERNAL_API_KEY` trùng `ML_INTERNAL_API_KEY` (dev: `demo_internal_key`). Không cấu hình thì câu trả lời mở chấm bằng so chữ.

Thử bằng tay: tạo dự án văn bản có công cụ `{"name":"mo_ta","kind":"freeText"}`, 3 suất. Checklist hiện cảnh báo `cham_cau_tra_loi_mo_lau`. Ba labeler mô tả cùng một mẫu: hai người viết cùng ý khác chữ ("Con mèo đang ngủ trên ghế sofa" / "Một con mèo nằm ngủ trên ghế"), người thứ ba viết lạc đề. Kết quả: hai người đầu đạt, người thứ ba trượt; `/quality/projects/{id}/summary` → `freeTextAnalysis = {state: done, method: semantic}`.

Dự phòng: `docker stop datn-demo-ml`, admin đặt `quality.freetext_analysis_timeout` = 20 giây, chạy lại kịch bản trên. Dự án dừng ở `pending` (giao diện: "Đang phân tích câu trả lời mở"), quá hạn thì chấm bằng so chữ (`method: lexical`). Bật lại bằng `docker start datn-demo-ml`.

## 7. Kiểm tra tổng sau khi test

```bash
curl -s http://localhost:8080/ledger/admin/reconciliation -H "Authorization: Bearer <token-admin>"
# healthy: true, unbalancedEntries / balanceMismatches / negativeAccounts / brokenChain đều rỗng
```

Chạy lúc nào cũng phải ra `healthy: true`. Nếu không, một luồng tiền nào đó đang sai.

Xem event chạy qua hệ thống: mở RabbitMQ UI tại http://localhost:15672, tab **Queues**. Mỗi queue có tên dạng `<service>.<event>`, ví dụ `ledger-svc.annotation-approved`. Hàng đợi dead-letter nằm ở exchange `datn.dlx`.

---

Muốn chạy toàn bộ kiểm tra tự động thay vì từng lệnh: xem mục 0.2.

## 7.1 Chạy lại thí nghiệm (NC-D-01, NC-B-06, NC-B-01)

**NC-B-01 — TLA+** (cần Java 11+; lần đầu tự tải `tla2tools.jar`):

```bash
python spec/tla/chay_tlc.py            # 6 biến thể: bản đúng không vi phạm, 5 biến thể lỗi phải bị bắt (~40 giây)
python spec/tla/chay_tlc.py hien_tai   # một biến thể; trace rút gọn ở spec/tla/ket-qua/<tên>.trace.txt
```


Mã ở `experiments/`, môi trường Python riêng:

```bash
cd experiments
python -m venv .venv && .venv/Scripts/pip install -r requirements.txt

# NC-D-01 — redundancy thích ứng (không cần hệ thống chạy; tải benchmark vào experiments/.cache/)
.venv/Scripts/python redundancy/chay.py        # ~25 phút → redundancy/ket-qua/ket-qua.json + docs/thi-nghiem/img/nc-d-01-*.png
.venv/Scripts/python redundancy/bao_cao.py     # in các bảng markdown cho báo cáo

# NC-B-06 — cần hệ thống dev đang chạy (mục 3)
cd perf
../.venv/Scripts/python ledger_cpm.py --mode perClick --mode batched                 # ledger cô lập: vhost bench, DB ledger_bench, cổng 8195
../.venv/Scripts/python ledger_cpm.py --mode perClick --mode batched --so-instance 3
../.venv/Scripts/python task_lease.py --muc 10,50,100,200,400 --giay 30 --tien-trinh 8 --ra task-lease.json
../.venv/Scripts/python ve.py                                                        # vẽ lại biểu đồ
```

- `task_lease.py` tạo **dự án mới** (20.000 mẫu) và 400 labeler `bench-*@crowd.local` mỗi lần chạy, trong DB dev. Ký quỹ nạp bằng chuyển khoản thủ công (admin duyệt).
- Kiểm `cpu_client_max` trong kết quả: gần 1,0 nghĩa là bộ sinh tải đã bão hoà. Khi đó tăng `--tien-trinh`, vì con số đo được là trần của client chứ không phải của service ([NC-B-06 mục 2.3](thi-nghiem/nc-b-06-hieu-nang.md#23-sai-lầm-phương-pháp-đã-sửa)).
- Đang chạy service thì build sẽ lỗi khoá DLL. Dừng service trước khi build.

## 8. Sự cố thường gặp

| Hiện tượng | Nguyên nhân / cách xử lý |
|---|---|
| Service báo lỗi kết nối Postgres | Chưa bật đúng profile. Ledger và payment cần `--profile p1` |
| `401` dù vừa đăng nhập | Token hết hạn sau 15 phút. Đăng nhập lại (mục 5) |
| `401` ngay lập tức | Còn sót dấu `< >` khi dán token, hoặc dán nhầm `refreshToken` |
| `curl` trong PowerShell báo lỗi tham số | Dùng `curl.exe`, hoặc dùng Git Bash |
| Log `Seed ... da du du an seed — bo qua` nhưng dữ liệu khác bảng ở mục 4 | DB đã bị thay đổi bởi các lần test trước. Seed lại từ đầu theo mục 4.6 |
| Seed ném lỗi khi khởi động (ví dụ `khong_du_so_du`, `chuyen_trang_thai_khong_hop_le`) | Kịch bản bị sửa sai luật. Chạy `dotnet test shared/test/seeding-tests` để biết sai ở đâu |
| `fileUrl` trả 403 / hết hạn | Link MinIO chỉ sống 5 phút (S-07). Gọi lại API để lấy link mới |
| Lô manifest `failed`, `errorSummary` ghi `khong doc duoc thoi luong` | project-svc không tìm thấy ffprobe. Cài FFmpeg, hoặc đặt `Media:FfprobePath` trong appsettings, hoặc khai `durationSec` trong dòng manifest |
| Đổi setting mà service không thấy giá trị mới | Service đọc lại view `v_settings` mỗi `settings.reload_interval`. Quá một chu kỳ vẫn cũ → xem log service: `chua doc duoc setting tu admin-svc` (sai mật khẩu role `settings_reader` trong `.env`, hoặc admin_db tắt — service giữ giá trị đã nạp). Lúc khởi động mà chưa đọc được thì service chưa mở cổng (warm-up) |
| `/admin/...` trả 502 | admin-svc chưa chạy, hoặc chưa bật `--profile p0` (Postgres admin) |
| `/links/...`, `/g/...`, `/go/...` trả 502 | link-svc / gate-svc chưa chạy, hoặc chưa bật `--profile p2` |
| Link đứng mãi ở `pendingScan` | link-svc không chạy (worker quét nằm trong nó), hoặc Safe Browsing lỗi mạng (khi có `UrlSafety:GoogleApiKey`) — xem log `Quet link loi` |
| `GET /g/<code>` trả 404 dù link `active` | gate chưa nhận `link.activated` (gate tắt lúc link được kích hoạt sẽ nhận khi bật lại), hoặc link hết hạn |
| Tạo phiên trả 409 `het_luot` ("Hiện đã hết lượt…") | Không có dự án nào phục vụ được (kiến trúc 3.53): chưa bật kênh cổng link, có công cụ ngoài setting `gate.allowed_tools`, thiếu câu vàng `qualityCheck`, câu đã đủ `gate.max_labels_per_sample` nhãn, hoặc hết ngân sách cổng (`select * from v_gate_budgets` trong ledger_db). Xem `GET :18108/internal/catalog` (header `X-Internal-Key`) để biết gate đang giữ dự án nào |
| `/g/...` hoặc `/go/...` trả 503 `cong_tam_ngung` | Kiến trúc 3.54 (fail-closed): gate không đọc lại được view của project / ledger / link quá `gate.catalog_max_age` (mặc định 15 giây) nên tạm ngừng thay vì phục vụ dữ liệu cũ; `/health/ready` cũng 503 `stale`. Xem log gate `Nap lai du lieu cong link loi`, bật lại DB nguồn là tự phục vụ tiếp. Nếu chỉ một dự án bị và log ghi `mat bo dem tien da phat trong Redis` thì Redis gate vừa mất dữ liệu: dự án đó chờ `gate.budget_reseed_wait` + outbox gate gửi hết rồi tự khởi tạo lại |
| `turnstile_that_bai` | Thiếu `turnstileToken`, hoặc gate không gọi được `challenges.cloudflare.com` (cần mạng). Offline thì đặt `Gate:Turnstile:Enabled = false` trong appsettings.Development.json của gate. Đã điền khoá Turnstile **thật** vào `.env` (`TURNSTILE_SITE_KEY` / `TURNSTILE_SECRET_KEY`) thì token giả của E2E bị từ chối — chạy E2E với hai biến này để trống (khoá test) |
| `/quality/...` trả 502 | quality-svc chưa chạy (mục 3) hoặc chưa bật `--profile p3` |
| Log quality `Bo qua dong thuan task ...: chua co ban sao du an` | Dự án publish **trước khi** quality-svc chạy lần đầu (không phải dự án seed): quality không có tập nhãn và trần redundancy nên bỏ qua. Dự án publish sau đó được tính bình thường |
| Lô manifest đứng mãi ở `pending` | project-svc không chạy (worker nạp dữ liệu chạy bên trong nó). Bật lên là lô được xử lý; lô `ingesting` dở dang được làm lại từ đầu |
| `docker compose up` báo `minio Error ... failed to resolve` / `no such manifest` / `pull access denied` | Đang dùng bản compose cũ trỏ tới `quay.io/minio/minio`: MinIO đã gỡ image chính thức khỏi cả Docker Hub lẫn quay.io, máy nào chưa có sẵn image trong cache đều không kéo được. `git pull` bản mới — compose dùng `pgsty/minio` (bản dựng từ mã nguồn MinIO do cộng đồng duy trì, ghim phiên bản, đọc được volume cũ) |
| Lỗi bucket `datasets` không tồn tại | `minio-init` chưa chạy. Chạy lại `docker compose ... up -d` |
| Bài đạt nhưng labeler chưa thấy tiền | ledger-svc chưa chạy, hoặc event `project.graded` đang nằm trong outbox của quality. Bật ledger lên thì event sẽ được giao (at-least-once) |
| Mời thành viên / `join` / mã mời / đơn xin tham gia trả 503 `dich_vu_khong_san_sang` | project-svc không gọi được identity-svc (đang tắt), hoặc `InternalApi:IdentityUrl` / `InternalApi:Key` của project và identity không khớp. Không tra được hồ sơ thì project-svc **không** cho vào dự án (kiến trúc 3.16) |
| P2 tự chuyển sang `cancelled` | Đúng thiết kế: dự án chờ duyệt quá `project.approval_timeout` (mặc định 72 giờ) thì tự hủy và hoàn ký quỹ (compensation của saga) |
