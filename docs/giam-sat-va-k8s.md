# Giám sát + Kubernetes — kế hoạch và hợp đồng chung (13/12/2026)

Người dùng đã chốt theo đề xuất. File này là **hợp đồng** giữa các phần việc chạy song song: tên số liệu, đường kiểm tra sống,
biến môi trường, file nào phần nào được sửa. Đổi hợp đồng thì sửa file này trước.

## 1. Quyết định đã chốt

| # | Chốt |
|---|---|
| D1 | Cụm **kind**: 1 nút điều khiển + 2 nút chạy việc (`kind`, `helm` đã cài bằng winget; WSL được cấp 20 GB RAM) |
| D2 | **Lai**: 13 service ứng dụng chạy trong cụm; Postgres, RabbitMQ, Kafka, Redis, ClickHouse, MinIO, Elasticsearch (log + tìm kiếm), Mailpit vẫn chạy bằng `docker-compose.demo.yml` |
| D3 | **Prometheus + Grafana + Alertmanager + Tempo** (trace qua OpenTelemetry Collector); log **giữ ELK**; **bỏ Jaeger** khỏi `docker-compose.infra.yml` |
| D4 | Cảnh báo gửi **email vào Mailpit** |
| D5 | Phạm vi **lõi**. Nâng cao (Argo Rollouts canary, Calico NetworkPolicy) chỉ làm sau khi lõi xong và người dùng đồng ý |

Lịch sử request giữ ở **ClickHouse** (không chuyển sang Elasticsearch). Log (ELK) và lịch sử request nối với nhau bằng `correlationId` / `trace_id`.

## 2. Hợp đồng

### 2.1 Kiểm tra sống (mọi service, cùng cổng HTTP của service)

| Đường | Trả 200 khi | Ghi chú |
|---|---|---|
| `GET /health/live` | Tiến trình còn chạy | **Không** kiểm phụ thuộc ngoài (DB sập không được làm pod bị giết) |
| `GET /health/ready` | DB của service (và broker nếu service dùng) kết nối được, warm-up (nếu có) đã xong | 503 + JSON ngắn lý do khi chưa sẵn sàng. gate / reco giữ logic warm-up hiện có. **Ghi chú 1a (13/12):** broker (RabbitMQ / Kafka) sập chỉ báo `"status":"degraded"` kèm lý do nhưng vẫn **200** (outbox / stream giữ tin, pod vẫn phục vụ được); đặt `Health__BrokerRequired=true` (Python `HEALTH_BROKER_REQUIRED=true`) nếu muốn 503. Mỗi phép kiểm hạn 2 giây → `timeoutSeconds` của readinessProbe nên đặt ≥ 3 |

Python (`quality`, `ml`, `media`): giữ `/health` cũ, thêm hai đường trên. Gateway (Ocelot) **không** chuyển tiếp `/health/*`, `/metrics` ra ngoài.

### 2.2 Số liệu (Prometheus, `GET /metrics` trên cổng HTTP của service)

Xuất bằng OpenTelemetry → Prometheus exporter. **Cấm** nhãn có lực lượng không giới hạn (userId, projectId, sampleId, email, đường dẫn thô có id): số chuỗi số liệu không được tăng theo số người dùng / dự án.

Chuẩn kỹ thuật (theo semantic conventions, có sẵn từ instrumentation):
- `http_server_request_duration_seconds` (histogram; `http_route`, `http_request_method`, `http_response_status_code`)
- `http_client_request_duration_seconds`, `rpc_server_duration` / `rpc_client_duration` (gRPC), số liệu runtime .NET / process.

Số liệu nghiệp vụ (tiền tố `crowd_`; nhãn `service` do Prometheus gắn theo job):

| Tên | Loại | Nhãn | Ở đâu |
|---|---|---|---|
| `crowd_outbox_pending` | gauge | — | mọi service có outbox |
| `crowd_outbox_oldest_age_seconds` | gauge | — | mọi service có outbox (0 khi rỗng) |
| `crowd_event_consumed_total` | counter | `event`, `result` = `ok` \| `retry` \| `dead` | nơi nhận tin RabbitMQ / Kafka (`event` = tên loại sự kiện, tập hữu hạn) |
| `crowd_attempts_submitted_total` | counter | `result` = `ok` \| `rejected` \| `error` | project |
| `crowd_grading_pending` | gauge | — | nơi giữ hàng chờ chấm |
| `crowd_reconciliation_mismatch_days` | gauge | `kind` = `ledger` \| `payment` | ledger, payment (số ngày đang lệch trong cửa sổ đối soát) |
| `crowd_deposits_total` | counter | `provider`, `result` | payment |
| `crowd_gate_solves_total` | counter | `result` = `passed` \| `failed` \| `blocked` | gate |
| `crowd_payouts_total` | counter | `result` | ledger (trả thưởng) |

Gauge đọc DB phải rẻ (đếm theo chỉ mục, cache vài giây), không quét bảng. Không có chỗ tương ứng trong code thì ghi rõ ở báo cáo của phần việc, không bịa.

### 2.3 Truy vết

- Biến môi trường chuẩn OpenTelemetry: `OTEL_SERVICE_NAME` (`identity-svc`, `project-svc`, … `gateway`), `OTEL_EXPORTER_OTLP_ENDPOINT` (compose: `http://otel-collector:4317`), `OTEL_TRACES_SAMPLER=parentbased_traceidratio`, `OTEL_TRACES_SAMPLER_ARG=1.0` ở demo (Collector mới là nơi lấy mẫu theo đuôi: giữ 100 % trace lỗi / chậm, 10 % còn lại).
- Không đặt endpoint thì service vẫn chạy bình thường (không xuất trace), unit test không cần Collector.
- Span cho: HTTP vào / ra, gRPC, EF Core / Npgsql, Redis, **gửi và nhận tin RabbitMQ / Kafka** — ngữ cảnh W3C `traceparent` đi trong header tin; `correlationId` hiện có giữ nguyên và gắn thêm làm thuộc tính span `crowd.correlation_id`.
- Log JSON có thêm `trace_id`, `span_id` để từ Kibana nhảy sang Tempo và ngược lại.

### 2.4 Cổng ra máy (compose)

Prometheus `127.0.0.1:19090`, Grafana `127.0.0.1:13000`, Alertmanager `127.0.0.1:19093`, Tempo chỉ trong mạng nội bộ (Grafana đọc).

## 3. Phân việc và quyền sửa file

| Phần | Agent | Được sửa | Không được sửa |
|---|---|---|---|
| 1a — đo trong service | datn-backend | `shared/building-blocks/**`, `services/*/…/Program.cs` + file mới cho health / metrics trong từng service, `services/{quality,ml,media}/app/**` + `requirements.txt`, `Directory.Packages.props`, khối biến môi trường dùng chung trong `docker-compose.demo.yml` (chỉ thêm `OTEL_*`) | `deploy/k8s/**`, worker / migration |
| 2a — kiểm chạy nhiều bản | datn-backend | **Đợt 1 chỉ đọc**, viết báo cáo; sửa sau khi 1a xong | — |
| 2b — cụm + Helm | datn-backend | `deploy/k8s/**` (mới), `docker-compose.demo.yml` (chỉ mạng / cổng để pod trong kind tới được kho dữ liệu), `deploy/tao_env.py` (sinh secret cho cụm) | code C# / Python |
| 1b — bộ giám sát | datn-backend | `docker-compose.giam-sat.yml` (mới), `deploy/giam-sat/**` (mới), bỏ `jaeger` khỏi `docker-compose.infra.yml` | code service (trừ khi 1a để thiếu số liệu — ghi lại) |
| 1c, 2c — kiểm thử | datn-kiem-thu | `tests/**` | code sản phẩm |

Quy tắc chung: không commit, C# viết tường minh (không primary constructor, không `[...]` collection expression, không `is not` / `is {}`),
giữ ký tự xuống dòng gốc của file, `dotnet build datn.slnx` 0 cảnh báo / 0 lỗi + unit test xanh.
