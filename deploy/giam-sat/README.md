# Bộ giám sát (Prometheus + Grafana + Alertmanager + Tempo)

Kế hoạch và hợp đồng số liệu: `docs/giam-sat-va-k8s.md`. Cách xử lý từng cảnh báo: `docs/runbook-canh-bao.md`.

```bash
bash deploy/giam-sat/bat.sh              # bật (stack demo phải đang chạy); chạy lại an toàn
bash deploy/giam-sat/bat.sh --khong-cum  # không đụng tới cụm kind
bash deploy/giam-sat/tat.sh              # tắt, giữ dữ liệu  (--xoa-du-lieu: xoá volume giám sát; --go-cum: gỡ phần trong cụm)
```

`bat.sh` làm: sinh mật khẩu / token vào `deploy/giam-sat/secrets/` (ngoài git), tạo role chỉ đọc `giam_sat` (nhóm `pg_monitor`) trên 11 Postgres,
nếu cụm kind đang chạy thì cài kube-state-metrics + Filebeat vào cụm và ghi token chỉ đọc, rồi `docker compose -f docker-compose.giam-sat.yml up -d`.

## Cổng và đăng nhập

| Thành phần | Địa chỉ | Ghi chú |
|---|---|---|
| Grafana | http://127.0.0.1:13000 | Vào thẳng, chỉ xem (ẩn danh). Sửa bảng: `admin` + mật khẩu trong `deploy/giam-sat/secrets/grafana.env` |
| Prometheus | http://127.0.0.1:19090 | Targets, Alerts, Rules |
| Alertmanager | http://127.0.0.1:19093 | Email cảnh báo gửi vào Mailpit http://127.0.0.1:18025 (`quan-tri@crowd.local`) |
| OTLP (từ máy) | 127.0.0.1:14317 (gRPC) / 14318 (HTTP) | Trong mạng compose: `otel-collector:4317` / `:4318` |
| Tempo, exporter | chỉ trong mạng nội bộ | Grafana đọc Tempo qua `tempo:3200` |

## Bảng điều khiển (thư mục "Đồ án DATN")

| Bảng | Xem gì |
|---|---|
| Tổng quan dịch vụ | Yêu cầu/giây, tỉ lệ lỗi 5xx, độ trễ p95/p99 từng dịch vụ; CPU/RAM; chọn "Nơi chạy" = compose hoặc cụm |
| Luồng nghiệp vụ | Nộp bài, bài chờ chấm, hộp thư đi (số tồn + tuổi), tin nhận ok/retry/dead, hàng đợi RabbitMQ + hàng lỗi, Kafka lag, lượt vượt link, SLO |
| Tiền | Nạp tiền theo kênh/kết quả, trả thưởng, số ngày đối soát lệch (sổ cái / cổng thanh toán), SLO nạp tiền |
| Cụm Kubernetes | Pod theo trạng thái, khởi động lại, số bản theo HPA, CPU/RAM pod |

Từ log (nguồn "Nhật ký (Elasticsearch)") có liên kết `app.trace_id` → Tempo; từ span trong Tempo có liên kết sang log theo `app.trace_id`.

## Cây thư mục

```
docker-compose.giam-sat.yml        (gốc repo)
deploy/giam-sat/
  bat.sh  tat.sh  cai-vao-cum.sh
  prometheus/prometheus.yml        scrape: 13 service compose, pod trong cụm, kube-state-metrics, API server, cAdvisor, exporter
  prometheus/rules/*.yml           dich-vu, nghiep-vu, ha-tang, cum, slo
  alertmanager/                    alertmanager.yml + mau-email.tmpl
  otel-collector/config.yaml       lấy mẫu theo đuôi: 100 % trace lỗi/5xx/chậm > 1 s, 10 % còn lại
  tempo/tempo.yaml                 giữ 3 ngày
  grafana/provisioning, grafana/dashboards
  secrets/                         (ngoài git) grafana.env, postgres.pw, postgres_exporter.yml, minio.token
deploy/k8s/ha-tang/kube-state-metrics.yaml, filebeat-cum.yaml
```

## Nhãn thống nhất

Số liệu mang `service` (identity, project, gateway, …) và `runtime` (`compose` | `kind`), nên một bảng dùng cho cả hai nơi chạy.
Log cụm vào cùng data stream `crowd-logs` với `service.name`, `container.labels.com_docker_compose_service` = tên dịch vụ và `labels.runtime: kind`.

## Ghi chú vận hành

- Target dịch vụ compose DOWN (404) khi image chưa có `/metrics` — chờ image mới của phần 1a; cảnh báo `DichVuNgung` sẽ bắn cho tới lúc đó.
- Postgres exporter trả HTTP 200 kể cả khi không nối được DB: dùng `pg_up` (cảnh báo `KhoDuLieuMatKetNoi`), không dùng `up`.
- ClickHouse chưa có số liệu Prometheus (cần bật `<prometheus>` trong cấu hình, phải khởi động lại ch-gate).
- RabbitMQ không cần plugin thêm: image đã bật `rabbitmq_prometheus` (cổng 15692); không sửa `docker-compose.demo.yml`.
- Giới hạn RAM từng container nằm ở `mem_limit` trong `docker-compose.giam-sat.yml`. Prometheus giữ 7 ngày (tối đa 3 GB), Tempo 3 ngày.
- Lấy mẫu theo đuôi cần mọi span của một trace tới cùng một Collector; chạy nhiều Collector thì thêm loadbalancing exporter ở tầng trước.
