# Chạy 13 service ứng dụng trên Kubernetes (kind + Helm) — mô hình lai

Kế hoạch và hợp đồng chung: `docs/giam-sat-va-k8s.md` (D1: cụm kind 1 + 2 nút; D2: mô hình lai).

- **Trong cụm kind:** 13 service ứng dụng (admin, identity, notification, project, ledger, payment, link, gate, reco, quality, ml, media, gateway).
- **Ngoài cụm, vẫn do `docker-compose.demo.yml` chạy:** Postgres ×11, RabbitMQ, Kafka, Redis ×3, ClickHouse, MinIO, Elasticsearch (log + tìm kiếm), Mailpit, Kibana, Filebeat.

Công cụ: `kind`, `helm` (winget), `kubectl` (Docker Desktop). Script là bash, chạy trong Git Bash; `scripts/lib.sh` tự thêm kind / helm vào PATH.

## Dựng và chạy

```bash
# 0. Kho dữ liệu của compose phải đang chạy (và có .env: python deploy/tao_env.py)
docker compose -f docker-compose.demo.yml up -d

bash deploy/k8s/scripts/dung-cum.sh          # cụm kind + nối mạng compose + metrics-server + ingress-nginx
bash deploy/k8s/scripts/tao-secret.sh        # Secret từ .env + khoá ký JWT từ volume identity-keys
bash deploy/k8s/scripts/nap-image.sh         # kind load docker-image datn/<svc>:demo vào 2 nút worker
bash deploy/k8s/scripts/tam-dung-compose.sh  # DỪNG 13 container app của compose (xem "Vì sao phải dừng")
bash deploy/k8s/scripts/cai-dich-vu.sh       # helm upgrade --install 13 release, chờ rollout xong
```

Gateway trong cụm: **http://127.0.0.1:28080** (compose giữ 18080). link / gate gọi thẳng để E2E: `127.0.0.1:28107` / `127.0.0.1:28108`.

Trả về như cũ (`bat-lai-compose.sh` tạo lại container nếu image đã build lại):

```bash
bash deploy/k8s/scripts/go-dich-vu.sh        # helm uninstall 13 release (giữ cụm, ingress, metrics-server, Secret)
bash deploy/k8s/scripts/bat-lai-compose.sh   # docker compose up -d --no-deps 13 container app
bash deploy/k8s/scripts/huy-cum.sh           # (tuỳ chọn) xoá hẳn cụm; không đụng container / volume của compose
```

Cập nhật image: `docker compose -f docker-compose.demo.yml build <svc>` → `scripts/nap-image.sh <svc>` → `kubectl --context kind-datn -n datn rollout restart deploy/<svc>`.
Đổi `.env`: chạy lại `tao-secret.sh` rồi `rollout restart` (Secret đổi không tự khởi động lại pod).

### Vì sao phải dừng 13 container app của compose

Mỗi service nhận tin RabbitMQ / Kafka và chạy việc nền. Hai bộ (compose + cụm) cùng chạy sẽ cùng đọc một hàng đợi và cùng chạy job.
`cai-dich-vu.sh` từ chối cài khi còn container compose tương ứng đang chạy. Chỉ **dừng** (`stop`), không `down`, không xoá volume.

## Cây thư mục

```
deploy/k8s/
  README.md
  kind/kind-config.yaml            3 nút, ánh xạ cổng 28080 / 28107 / 28108, pod CIDR 10.244.0.0/16 cố định
  ha-tang/ingress-nginx-values.yaml
  charts/dich-vu/                  MỘT chart dùng chung (Deployment, Service, ConfigMap, PDB, HPA, Ingress)
  values/_dotnet.yaml              khối x-dotnet-env của compose (10 service C#)
  values/_python.yaml              quality / ml / media
  values/_probe-hop-dong.yaml      ghi đè probe sang httpGet theo hợp đồng (khi image mới có /health/live)
  values/<service>.yaml ×13        cổng, môi trường, tài nguyên, HPA riêng của từng service
  scripts/                         dung-cum, huy-cum, ket-noi-mang, tao-secret, nap-image, cai-dich-vu, go-dich-vu,
                                   tam-dung-compose, bat-lai-compose, kiem-tra, tao-token-prometheus
  ha-tang/prometheus-rbac.yaml     quyền ĐỌC cho Prometheus chạy ngoài cụm (phần 1b)
```

## Mạng lai: pod trong kind tới kho dữ liệu của compose

**Cách chọn:** nối 3 container nút kind vào mạng docker của compose (`datn-demo_default`, `10.88.0.0/24`) bằng
`docker network connect` (`scripts/ket-noi-mang.sh`, chạy trong `dung-cum.sh`, chạy lại an toàn). Các nút có thêm một giao diện
mạng trên mạng compose; pod đi ra theo NAT của nút nên tới được `db-identity:5432`, `rabbitmq:5672`, `kafka:9092`, `minio:9000`…
CoreDNS chuyển truy vấn tên ngoài cụm cho DNS của Docker, DNS này phân giải theo tên container / bí danh service của compose.
Nhờ vậy **không phải đổi tên host nào** trong cấu hình: values dùng đúng `db-identity`, `rabbitmq`, `kafka`… như compose.

**Vì sao không chọn cách khác:**
- Đặt cụm kind thẳng vào mạng compose (`KIND_EXPERIMENTAL_DOCKER_NETWORK`): tính năng thử nghiệm, và mất mạng `kind` riêng.
- Publish cổng kho dữ liệu ra máy rồi dùng `host.docker.internal`: phải sửa compose (mở cổng Postgres ×11, Kafka…) và Kafka
  advertise `kafka:9092` nên client vẫn đòi phân giải tên `kafka`.
- `ExternalName` Service cho từng kho: 20+ Service chỉ để đổi tên, không thêm giá trị.

**Những chỗ phải kiểm khi gateway chạy trong cụm:**

| Chỗ | Kết quả |
|---|---|
| Kafka `KAFKA_ADVERTISED_LISTENERS=PLAINTEXT://kafka:9092` | Giữ nguyên: pod phân giải `kafka` → `10.88.0.x`, broker trả đúng tên đó nên metadata dùng được |
| Link xem / tải file MinIO (`ObjectStorage__PublicUrl`) | Giữ `http://localhost:19000`: là địa chỉ **trình duyệt** tới được, MinIO vẫn mở cổng đó của compose; pod chỉ dùng `minio:9000` nội bộ |
| Link xem mẫu qua media (`MediaLinks__PublicUrl`) | **Đổi** `http://localhost:28080`: link ký cho trình duyệt phải trỏ vào gateway **trong cụm** (28080), không phải 18080 của compose |
| `ForwardedHeaders__TrustedNetworks` (gateway, project, payment, link, gate) | **Đổi** `10.244.0.0/16`. Gateway-trong-cụm nằm sau ingress-nginx (một pod): gateway tin `X-Forwarded-For` của pod ingress để lấy IP khách thật (giới hạn đăng nhập 20/phút theo IP, chống gian lận theo IP); project / payment / link / gate tin `X-Forwarded-For` mà gateway ghi (gateway cũng là pod, IP nguồn nằm trong dải pod, không phải `10.88.0.0/24`). Compose không khai cho gateway nên giữ hành vi cũ |
| Địa chỉ giữa các service (`http://identity:8101`, gRPC `project:9102`…) | Mỗi service là một Service K8s trùng tên + cùng cổng với compose nên giữ nguyên; DNS cụm ưu tiên hơn DNS Docker |
| Gateway Ocelot `DownstreamHosts__<cổng>` | Giữ nguyên tên (`identity`, `project`…) |
| Link đăng ký payment / Cors / `Links__ShortBaseUrl` | Địa chỉ giao diện `localhost:5173`, không đổi |

Nếu compose tạo lại mạng (`down` rồi `up`) hoặc Docker khởi động lại: chạy lại `scripts/ket-noi-mang.sh`.
`docker compose down` khi các nút kind còn nối vào mạng sẽ báo "network has active endpoints": huỷ cụm trước (`huy-cum.sh`)
hoặc `docker network disconnect datn-demo_default <nút>`.

## Chart `dich-vu`

Mỗi service là một Helm release (tên release = tên service) của cùng chart:

| Thành phần | Chi tiết |
|---|---|
| Deployment | ≥ 2 bản (riêng ml 1 bản, lý do ghi trong `values/ml.yaml`); RollingUpdate `maxUnavailable: 0`; rải đều qua 2 worker (`topologySpreadConstraints`); `preStop` ngủ 8 giây trước khi nhận SIGTERM để Service gỡ pod trước ⇒ cập nhật cuốn chiếu không rớt request |
| Probe | startup + liveness + readiness. Mặc định `httpGet` `/health/live` (sống, startup) và `/health/ready` (sẵn sàng) theo hợp đồng mục 2.1. `probes.mode: tcp` hoặc đổi đường dẫn cho image cũ |
| Cấu hình | ConfigMap `<svc>-config` (envFrom) cho biến thường; biến nào có `$(TEN)` đi qua `env` và `TEN` lấy từ Secret `datn-secrets` — mật khẩu không nằm trong values, ConfigMap, manifest |
| PDB | `minAvailable: 1` (tắt ở ml) |
| HPA | gateway, reco, gate, project: 2–4 bản, CPU 70 % của request (cần metrics-server, đã cài) |
| Ingress | chỉ gateway (ingress-nginx, `proxy-body-size: 0`, timeout 3600 giây cho tải file + WebSocket) |
| Prometheus | annotation pod `prometheus.io/scrape: "true"`, `prometheus.io/port` (cổng http), `prometheus.io/path: /metrics`; nhãn `app.kubernetes.io/name=<service>` |
| `enableServiceLinks: false` | không nhét `GATE_PORT=tcp://…` vào pod: service Python đọc `ML_*` / `QUALITY_*` / `MEDIA_*` từ môi trường nên `ML_PORT` do K8s sinh sẽ đè cấu hình thật |

### Khoá ký JWT của identity

Compose để khoá RSA ở volume `identity-keys` (`/app/secrets/signing-key.pem`); `SigningKeyProvider` chỉ **đọc** file nếu đã có, chưa có mới sinh + ghi.
Nhiều bản identity bắt buộc dùng **cùng một** khoá (khác khoá ⇒ token bản này bị bản kia từ chối). Cách chọn: Secret `identity-keys`
(tạo từ chính volume của compose bằng `tao-secret.sh`) gắn **chỉ đọc** vào `/app/secrets` của mọi bản.
Lý do: (1) mọi bản đọc cùng một nội dung, không cần PVC `ReadWriteMany` (kind chỉ có `local-path`, không hỗ trợ RWX); (2) token đang lưu hành
vẫn hợp lệ và khi quay lại compose vẫn đúng khoá cũ; (3) đúng hướng production (khoá lấy từ secret manager). Hệ quả: nếu volume chưa có khoá
thì `tao-secret.sh` báo lỗi và yêu cầu chạy identity bằng compose một lần.

## Probe: image hiện tại và image mới

| Service | Image hiện tại | Probe đang dùng |
|---|---|---|
| gate, reco | có `/health/live`, `/health/ready` | httpGet theo hợp đồng |
| quality, ml, media | chỉ có `/health` | httpGet `/health` (tạm) |
| admin, identity, notification, project, ledger, payment, link, gateway | chưa có | `tcp` (tạm) |

Khi build image mới (phần 1a): `bash deploy/k8s/scripts/nap-image.sh` rồi `bash deploy/k8s/scripts/cai-dich-vu.sh --probe-hop-dong`
(ghi đè tất cả sang httpGet hợp đồng), sau đó xoá các dòng `probes:` tạm trong `values/*.yaml`.

## Kiểm tra nhanh

`bash deploy/k8s/scripts/kiem-tra.sh` — pod sẵn sàng, đăng nhập qua gateway trong cụm, API đọc, xoá một pod project,
`rollout restart` có vòng curl đếm lỗi. Không chạy bộ E2E hồi quy.

## Prometheus (phần 1b) vào cụm thế nào

Prometheus chạy trong compose (`docker-compose.giam-sat.yml`), pod nằm ở dải `10.244.0.0/16` không route được từ compose. Cách khuyên dùng,
không cần route và không cần chạy Prometheus trong cụm:

1. `bash deploy/k8s/scripts/tao-token-prometheus.sh` — tạo ServiceAccount chỉ-đọc (`ha-tang/prometheus-rbac.yaml`) và ghi token vào
   `deploy/k8s/secrets/prometheus.token` (thư mục `secrets/` nằm trong `.gitignore`).
2. Container Prometheus phải nằm trong mạng `datn-demo_default` (nút kind cũng nằm trong mạng này) để gọi API server ở
   `https://datn-control-plane:6443` (kiểm: trả 200 cho `/api/v1/namespaces/datn/pods`).
3. Job trong `prometheus.yml` dùng `kubernetes_sd_configs` (`role: pod`, `api_server: https://datn-control-plane:6443`,
   `namespaces: [datn]`, `authorization.credentials_file`, `tls_config.insecure_skip_verify: true`) và đi qua **API proxy** của
   API server (không đi thẳng pod IP):

```yaml
relabel_configs:
  - { source_labels: [__meta_kubernetes_pod_annotation_prometheus_io_scrape], regex: "true", action: keep }
  - { source_labels: [__meta_kubernetes_pod_annotation_prometheus_io_path], target_label: __metrics_path__, regex: "(.+)" }   # /metrics
  - { source_labels: [__meta_kubernetes_pod_label_app_kubernetes_io_name], target_label: service }                           # nhãn service = tên service
  - { source_labels: [__meta_kubernetes_pod_name], target_label: pod }
  - { source_labels: [__meta_kubernetes_namespace, __meta_kubernetes_pod_name, __meta_kubernetes_pod_annotation_prometheus_io_port, __meta_kubernetes_pod_annotation_prometheus_io_path],
      regex: "(.+);(.+);(.+);(.+)", replacement: "/api/v1/namespaces/$1/pods/$2:$3/proxy$4", target_label: __metrics_path__ }
  - { target_label: __address__, replacement: "datn-control-plane:6443" }
scheme: https
```

Annotation có sẵn trên mọi pod: `prometheus.io/scrape: "true"`, `prometheus.io/port` (cổng http của service: 8101, 8102…), `prometheus.io/path: /metrics`.
Đã thử bằng curl: danh sách pod trả 200 và proxy `pods/<tên>:8101/proxy/metrics` tới được pod (404 vì image cũ chưa có `/metrics`).
Số liệu cụm (CPU / RAM pod, trạng thái pod, HPA) lấy thêm từ kubelet / cAdvisor qua `nodes/proxy` hoặc cài kube-state-metrics (chưa làm).

## Chạy nhiều bản và quy tắc triển khai

Chi tiết cách làm và bảng khoá: `docs/kien-truc-backend.md` mục 3.77; báo cáo rà soát: `docs/kiem-nhieu-ban.md`.

- **Khởi động nhiều pod cùng lúc an toàn.** Migration + role đọc chéo + seed chạy nối tiếp dưới một khoá tư vấn trên DB của service (pod đến sau chờ, không crash). `ASPNETCORE_ENVIRONMENT=Development` (mọi pod seed) **giữ nguyên** vì seed đã idempotent và giờ có khoá — chọn cách ít đổi nhất; khi bỏ `Development` (production thật) seed không chạy nữa.
- **`startupProbe` đủ dài** (mặc định 72 × 5 giây): pod chờ khoá khởi động của pod khác vẫn ở trạng thái "chưa sẵn sàng" mà không bị giết.
- **Probe:** mọi `readinessProbe` có `timeoutSeconds ≥ 3` (phép kiểm health trong service có hạn 2 giây); template Helm từ chối giá trị nhỏ hơn.
- **Bí mật phải giống nhau ở mọi bản** (`Realtime:TicketKey`, `Privacy:IpSalt`, `InternalApi:Key`, khoá dữ liệu...) lấy từ Secret chung `datn-secrets`; không dùng `randAlphaNum` trong template pod.

### Quy tắc triển khai khi đổi hợp đồng sự kiện hoặc schema

Cuốn chiếu (`maxUnavailable: 0`) luôn có một khoảng **hai phiên bản cùng chạy**. Payload sự kiện giữ `UnmappedMemberHandling = Disallow` (quyết định D-12, có chủ đích): thêm bất kỳ trường nào là bản nhận cũ đẩy tin vào DLQ. Vì vậy:

1. **Bên nhận lên trước, bên phát lên sau.** Đợt 1: chỉ bên nhận (hiểu trường mới, trường mới tuỳ chọn); chờ cuốn chiếu xong. Đợt 2: bên phát. Đổi kiểu / bỏ trường: tăng `Version` của sự kiện và phát song song hai phiên bản tới khi mọi bên nhận đã lên.
2. **Migration "mở rộng rồi thu hẹp".** Bản N chỉ *thêm* (cột nullable hoặc có mặc định, bảng, chỉ mục); bỏ / đổi tên cột, `NOT NULL` không mặc định để bản N+1, khi không còn pod bản N-1. Không trộn với đổi hợp đồng sự kiện trong cùng một đợt.
3. **Cài theo thứ tự:** `bash deploy/k8s/scripts/cai-dich-vu.sh --tuan-tu <bên nhận...>` rồi `--tuan-tu <bên phát...>` — mỗi service chờ rollout xong mới tới service kế. Không tham số + `--tuan-tu` dùng thứ tự "bên nhận trước, cổng vào (gateway) sau cùng". Không `--tuan-tu` thì 13 release được cài rồi cùng cuốn chiếu song song (đủ cho lần cài đầu, KHÔNG dùng khi đổi hợp đồng sự kiện).
4. `helm rollback` an toàn với hai quy tắc trên: bản cũ khởi động lại không còn xoá khoá setting của bản mới và không dọn mẫu đang nạp.

## Việc để phần sau

- Log của pod chưa vào ELK: Filebeat của compose chỉ gom container có nhãn `co.elastic.logs/enabled` trong docker. Cần Filebeat DaemonSet
  hoặc thu log nút kind (`/var/log/containers`) nếu muốn xem log cụm trong Kibana.
- IP khách thật qua ingress: gateway đã `UseForwardedHeaders` (tin dải pod). Phải kiểm trên cụm: ingress-nginx (`use-forwarded-headers: "true"` trong `ha-tang/ingress-nginx-values.yaml`) chỉ thấy IP khách thật nếu Service của ingress giữ nguồn (`externalTrafficPolicy: Local`) hoặc có LB phía trước chuyển `X-Forwarded-For` (kiểm: 25 lần `POST /auth/login` từ hai máy — không bị 429 chung; log gate ghi hai IP khác nhau). Với kind + `hostPort` có thể vẫn thấy IP cầu nối docker; không sửa `ha-tang/` ở phần này.
