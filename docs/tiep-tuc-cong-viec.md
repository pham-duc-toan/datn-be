# Tiếp tục công việc — file bàn giao duy nhất (12/12/2026)

File này thay cho 3 file kế hoạch đã xoá: `ke-hoach-sua-giao-dien-dot-2.md` (C1–C30), `ke-hoach-bo-sung-bao-cao.md` (G0–G10),
`ke-hoach-sua-giao-dien-va-thong-diep.md` (B1–B12, đã xong; phần DLQ nằm ở [tong-hop-dlq.md](tong-hop-dlq.md)).
Mọi quyết định thiết kế **đã làm** nằm ở [kien-truc-backend.md](kien-truc-backend.md) mục 3.61–3.75 — đọc mục đó trước khi sửa code liên quan.
Phiên mới: đọc hết file này, rồi làm theo **mục 4 (việc còn lại)** từ trên xuống.

---

## 1. Luật làm việc (bắt buộc giữ)

| Luật | Chi tiết |
|---|---|
| Ngôn ngữ | Trả lời người dùng bằng **tiếng Việt** |
| Git | **Không bao giờ** commit / stage / amend / push. Chỉ đề xuất thông điệp commit, người dùng tự commit |
| C# | Viết tường minh: **không** primary constructor, không `is not` / `is {}`, không collection expression `[...]` — viết kiểu dài |
| API | Controllers (không Minimal API). Service đơn giản: Controllers/Services/Helpers; phức tạp: DDD |
| Không bịa luật | Trích đúng luật trong `kien-truc-backend.md`; "không gọi đồng bộ" chỉ áp cho đường nóng, việc nền được gọi gRPC |
| Quy mô | Thiết kế cho hệ lớn, **không quét toàn bảng trên đường request**. Ngoại lệ duy nhất: thuế (để hướng phát triển) |
| Đọc chéo dịch vụ | VIEW của chủ dữ liệu + role chỉ đọc; không bảng replica; RAM + warm-up nếu nóng |
| Dữ liệu | DB chỉ chứa seed: đổi schema → drop + seed lại (seed = dataset công khai thật ở `shared/seeding/du-lieu-that`) |
| Admin | Lời lẽ nghiệp vụ, không tên queue/worker/service/JSON; chi tiết kỹ thuật gập trong "dành cho đội kỹ thuật" |
| Người thuê | Cá nhân, chỉ xác minh CCCD, không KYB/MST, không thuế |
| Thành phần mới | Trình phương án + đánh đổi + đề xuất trước, người dùng chọn rồi mới làm |
| Giải thích | Theo luồng nghiệp vụ: bình thường → chỗ hỏng → hệ quả, có số ví dụ; không nói tên queue/class |
| Không hỏi lại | Mục đã chốt (ghi trong file này / kien-truc) thì không hỏi lại; "làm hết" = cứ làm tiếp |
| EOL | Sửa file bằng script Python trên Windows dễ đổi LF ↔ CRLF → kiểm `git diff --stat` sau khi sửa |
| Email người dùng | Riêng tư, không đưa ra dịch vụ ngoài |

**Cách chia việc:** giao cho agent Sonnet theo loại — `datn-backend`, `datn-frontend`, `datn-kiem-thu`; mình rà code, build, chạy test.
Chạy tối đa **3–4 agent cùng lúc** (giới hạn 5 giờ của Sonnet); agent dừng giữa chừng thì gửi tiếp bằng SendMessage (không tạo agent mới).

## 2. Lệnh hay dùng

**Build + unit test**
```bash
cd /d/datn && dotnet build datn.slnx            # mốc gần nhất: 0 lỗi / 0 cảnh báo
dotnet test <thư mục test>                       # từng project test
cd services/quality && ./.venv/Scripts/python.exe -m pytest   # tương tự media, ml
cd /d/learn/fe-datn && npx tsc --noEmit && npx eslint .
```

**Dựng lại stack demo + seed lại** (chạy ở `D:\datn`)
```bash
docker compose -f docker-compose.demo.yml build
docker compose -f docker-compose.demo.yml down -v
# volume rabbit mới tinh sau down -v → chưa có cookie: ghi cookie có nội dung (file rỗng → "Too short cookie string"), chủ 100:101, quyền 600
MSYS_NO_PATHCONV=1 docker run --rm -v datn-demo_rabbitdata:/v alpine sh -c \
  'test -s /v/.erlang.cookie || head -c 32 /dev/urandom | od -An -tx1 | tr -d " \n" > /v/.erlang.cookie; chown 100:101 /v/.erlang.cookie; chmod 600 /v/.erlang.cookie'
docker compose -f docker-compose.demo.yml up -d
python tests/e2e/cho_san_sang.py
```
Gateway không có route `/health` (đúng thiết kế, 404 là bình thường) — kiểm sống bằng route thật, vd `POST /auth/login`.

**E2E** — chạy **một mình** trên stack demo (không chạy gì khác song song), gọi `127.0.0.1` (localhost bị treo qua IPv6 của wslrelay):
```bash
export PYTHONIOENCODING=utf-8 E2E_PROFILE=demo E2E_GATEWAY=http://127.0.0.1:18080 E2E_LINK_URL=http://127.0.0.1:18107 \
  E2E_GATE_URL=http://127.0.0.1:18108 E2E_RABBIT_MGMT=http://127.0.0.1:25672 E2E_ES_URL=http://127.0.0.1:19200 \
  E2E_KIBANA_URL=http://127.0.0.1:15601 E2E_MAILPIT=http://127.0.0.1:18025
python tests/e2e/<bo>.py            # hồi quy đầy đủ: python tests/e2e/chay_hoi_quy.py
```
Bộ `e2e_settings` bị ngắt giữa chừng → setting lệch, đặt lại từ `catalog.json`.

**Báo cáo** (`bao-cao/nguon-sinh`, cần `py -3.12` vì có python-docx)
```bash
py -3.12 tao_bao_cao.py <out.docx> ; powershell -File word_pdf.ps1 -CapNhat
# hình: py -3.12 hinh/sinh_a.py, sinh_b.py, sinh_c.py → hinh/ghi_de.py → plantuml jar ở D:\z\shop
```
Kiểu khối nội dung: `h1/h2/h3, p, li, lb, lbi, d, b, b2, n, img, tbl, tltk, ct` (công thức canh giữa, không parse markup),
`ma` (danh sách dòng mã giả, Consolas 10pt). `runs()` hiểu `*`/`**` là nghiêng/đậm → dấu sao thật phải viết `∗`.

**Frontend**: `D:\learn\fe-datn`, `npm run dev` cổng 5173.

## 3. Hiện trạng

### 3.1. Code — đợt 2 (C1–C30) đã xong toàn bộ

| Mục | Nội dung | Ghi ở kien-truc |
|---|---|---|
| C1, C3, C4, C5, C19 | Lỗi giao diện / bộ lọc | (chỉ FE + lý do `het_han` ở payment) |
| C20 | Bỏ khiếu nại kết quả bài | 3.63 |
| C21 | Bỏ báo cáo link vi phạm | 3.64 |
| C18, C14, C22 | Chỉ người thuê loại câu, gộp theo câu, file trùng bỏ hẳn | 3.65 |
| C17, C12 | Lệnh rút quá hạn → báo admin; đối soát lệch → email, bỏ màn Đối soát | 3.66 |
| C6, C11, C13 | Chặn tên miền nhận cả link, mẫu bài toán tự sinh mã, màn chi hiện trạng thái khoá TK (chỉ cột trạng thái) | 3.67 |
| C26, C25 | Chặn khi chưa kết thúc → huỷ cả bài đã nộp (`VoidedByOwner`); đang chấm → 409 | 3.68 |
| C2 | Cổng link: bài là bài, link là link | 3.69 |
| C8, C10 | Cách chấm là setting admin chốt vào dự án; bỏ công cụ "Quan hệ giữa đoạn" (15 → 14 công cụ) | 3.70 |
| C15, C16 | Từ chối / huỷ gửi duyệt → Nháp; ký quỹ theo từng lần gửi duyệt | 3.71 |
| C30 | Thống kê chi tiêu thay Hoá đơn; xuất PDF (QuestPDF) khi bấm | 3.72 |
| C23, C24 | Bỏ watermark server; frontend vẽ "mã người xem" + chế độ phòng thi | 3.73 |
| C27, C28 (đổi) | **Bỏ** trang "Việc cần xử lý tay" và thẻ "Tình trạng hệ thống"; chặn qua "Danh sách labeler" cùng luật C26; chốt ngưỡng đồng thuận vào dự án | 3.74 |
| C7, C9, C29 | Lời lẽ màn tạo dự án, tab công cụ, ô ngày giờ có lịch | (FE) |

Sửa thêm sau đợt (đã có unit test): hạn link xem media sống tới hết phiên bài test / phiên cổng link (tối đa 1 giờ) —
`shared/storage/MediaLinks.cs` (`TinhHetHan`, `MotGioToiDa`), test `shared/test/building-blocks-tests/Storage/HanLinkXemTests.cs`.

### 3.2. Các mục G (báo cáo + hệ thống)

| Mục | Trạng thái |
|---|---|
| G0 bỏ web-bff | Xong |
| G1 lý thuyết giao tiếp (báo cáo 2.2) | Xong — `nd_c2.py` mục 2.2.1–2.2.7, bảng `bang_so_sanh_kenh` |
| G2 thuật toán gợi ý | Lý thuyết 2.8 + thiết kế 3.3.5 + 6 luồng nghiệp vụ lỗi 3.3.6 **đã viết**. Mô phỏng **đã chạy** (`experiments/goi-y/`), **chưa đưa số vào báo cáo** |
| G3 đo tải | Đo nền 1 bản xong (`experiments/tai/ket-qua/nen-1-ban/bang.md`). `broker.md` **không tin được** (máy đang tải nặng lúc đo). Còn: đo lại broker, 3 bản, trước/sau G4 |
| G4 gate → Kafka | **Code xong** (phương án A, kien-truc 3.75), unit test kafka-events 20 + gate 31 qua; **chưa** tự build lại toàn solution để kiểm, **chưa** E2E |
| G5 dữ liệu phình | Script `experiments/du-lieu/do_byte.py` xong; số hiện có đo trên seed **cũ** → đo lại sau seed lại; chưa làm mô hình tăng trưởng |
| G6 thẻ 13 dịch vụ + mục 3.5 | Chưa làm |
| G7 hoàn thiện báo cáo | Đang dở (xem 4.4) |
| G8 tìm kiếm ES | Xong (kien-truc 3.62) |
| G9 hồ sơ sở thích một dòng | Xong (kien-truc 3.61); Redis reco đã `volatile-lru` |
| G10 đóng gói | Chưa |

**Kết quả mô phỏng gợi ý** (ngày 11–30, `experiments/goi-y/ket-qua/bang.md`, hình `ti-le-bat-dau-theo-ngay.png`, `do-phu-du-an-moi.png`, nhận xét ở `nhan-xet.md`):

| Chỉ số | Mới nhất | G1 | Logistic |
|---|---|---|---|
| Thấy → bắt đầu | 5,9 % | 8,9 % | 11,2 % |
| Tiền / phút (đ) | 3037 | 4353 | 4217 |
| Dự án mới ≥ 100 người thấy trong 24 h | 95 % | 42 % | 37 % |

AUC: G1 0,61–0,64; logistic 0,67–0,69. Độ nhạy: hệ số ưu tiên dự án mới 1,5 quyết định độ phủ. LightGBM chưa chạy (chưa cài).

### 3.3. Kiểm thử — mốc gần nhất

Sau C27, trước G4: build toàn solution 0/0; .NET test qua hết (admin 48, gate 27, gateway 23, ledger 82, link 60, reco 54, payment 36,
contracts 7, notification 63, persistence 21, request-log 27, identity 113, building-blocks 72, labeling 61, project 274, seeding 15);
pytest quality 196, media 32, ml 18 (1 skip). **E2E cho đợt 3–5 và G4 chưa chạy.**

### 3.4. Stack demo — đang hỏng, cần xử lý trước

- **Đã xử lý (12/12):** ổ C đầy làm migration project quá 30 giây → container project thoát mã 139. Toàn bộ dữ liệu Docker đã chuyển
  sang **`D:\DockerData`** (`disk\docker_data.vhdx`, `main\ext4.vhdx`; cấu hình `"CustomWslDistroDir": "D:\\DockerData"` trong
  `%APPDATA%\Docker\settings-store.json`, bản cũ `.bak-truoc-chuyen-D`), swap WSL ở `D:\DockerData\wsl-swap.vhdx` (`~/.wslconfig`).
  C còn ~81 GB trống. Đã xoá image / volume / network của **dự án khác**; chỉ còn của `datn-demo`, `datn-infra`, image đo tải
  (k6, perf-test, curl, alpine), `dotnet/aspnet:10.0` và `mcp/github` (MCP GitHub trong VS Code dùng). Đã thu nhỏ vhdx 74 → 25,8 GB.
  File chỉ phình, không tự co: muốn thu nhỏ lại thì PowerShell admin: `wsl --shutdown` rồi diskpart
  `select vdisk file=D:\DockerData\disk\docker_data.vhdx` → `attach vdisk readonly` → `compact vdisk` → `detach vdisk`.
- `cho_san_sang.py` lần gần nhất **quá hạn 600 giây** ở bước "đăng nhập (identity + seed tài khoản)": identity chỉ có 9 user → seed chưa
  chạy hết sau lần sập / tạo lại container. Gateway `/health` trả 404 (có thể không phải route thật — kiểm lại route health đúng).
- Image đang chạy build **trước** G4, còn compose đã là bản sau G4 (có `kafka-init`, `KafkaEvents__Bootstrap`) → phải build lại.
- Dev server FE có thể vẫn đang chạy ở 5173.

## 4. Việc còn lại (làm theo thứ tự)

### 4.1. Dựng lại stack — **xong 12/12**

Build 0/0; .NET test qua hết (gate 31, kafka-events 20, còn lại bằng mốc 3.3); pytest quality 196, media 32, ml 18 (1 skip).
Image build lại sau G4, `down -v` → `up -d` → `cho_san_sang.py` qua trong 56 giây; Kafka đủ topic `gate.click-validated(.dlt)`,
`gate.solved(.dlt)`, `request-log`.

1. Nhắc người dùng giải phóng ổ C (mục 3.4) — không tự xoá volume của dự án khác.
2. `dotnet build datn.slnx` + toàn bộ unit test .NET + pytest 3 service Python (kiểm lại sau G4).
3. Build lại toàn bộ image → `down -v` → sửa cookie RabbitMQ → `up -d` → `cho_san_sang.py`. Nếu vẫn kẹt ở seed tài khoản: xem log
   identity + seeding, kiểm migration project chạy hết.

### 4.2. E2E (giao `datn-kiem-thu`, chạy một mình trên stack)

**Tiến độ 12/12:** đã viết xong cả hai phần (py_compile qua). Bộ cũ đã sửa theo danh sách dưới; ngưỡng đạt dùng `chon_nguong` trong
`tro_giup.py` (đặt setting trước publish, `atexit` trả lại). Bộ mới: `e2e_chan_labeler`, `e2e_gui_duyet_lai`, `e2e_chi_rut_va_han_link`,
`e2e_kafka_cong_link`, `e2e_kafka_pha_hoai` (phá hoại, cuối hồi quy), helper `e2e_kafka_helpers`; `e2e_p2` thêm C2 [13] + C6;
`experiments/perf/ledger_cpm.py` theo Kafka (cần `confluent-kafka` trong venv experiments, chạy trên cụm infra, không phải demo).
Đã đăng ký vào `chay_hoi_quy.py`. **Đang chạy thật** từng bộ cũ; sau đó chạy bộ mới + `e2e_p2`, rồi UI script, rồi hồi quy đầy đủ.

**Bỏ / viết lại bộ cũ vì tính năng đã đổi:**
- Bỏ `e2e_watermark_av` và dòng của nó trong `chay_hoi_quy.py` (~dòng 79). Viết lại `e2e_bao_ve_du_lieu` theo C23/C24 (không còn đường
  phát watermark; publish dự án video không phải chờ; file gốc hỗ trợ `Range`; token hết hạn → 410).
- `e2e_modality`: kiểm P6 FLAC, `videoPreparingCount`. `tro_giup.py`: `preparingVideo`, `cho_video_san_sang`.
- `e2e_dlq_tung_case`: case 5a/5b, case 10, phần việc tay. `e2e_ba_loai_loi`: `video.prepared`, manual-actions, `system-health`,
  queue `click-validated` (giờ là Kafka). `e2e_log_elasticsearch`: hàng việc tay.
- `e2e_doi_soat`: bảng `manual_actions` đã bỏ; lệnh rút quá hạn → thông báo admin.
- `e2e_hang_doi_duyet`: `system-health`; mã mẫu bài toán tự sinh; từ chối → Nháp.
- `e2e_goi_y` dòng ~244: `watermarkText`. `tests/ui/ra_soat_giao_dien.py` dòng ~190: `/admin/watermark`.
- `e2e_bao_ve_du_an` dòng ~153/165, `e2e_thanh_vien` dòng ~378: chặn qua danh sách giờ chặn cả dự án Hoàn thành / Đã huỷ.
- `e2e_du_an_quan_tri` dòng ~54. `e2e_hoa_don`: viết lại cho thống kê chi tiêu + PDF; tăng `gateway.rate_limit_export_per_minute`
  trong `tai_khoan_e2e`.
- C8: `e2e_cong_cu`, `du_an_trung_tam` dòng 120–135, `e2e_settings` 105–112, `tong_the` 328–335, mọi bộ còn gửi `passThresholdPercent`.

**Bộ mới:**
- C25/C26 + chặn qua danh sách: 3 labeler nộp → chặn 1 → kết thúc → bài bị chặn không vào kết quả / không thưởng, 2 bài còn lại chấm đúng;
  chặn lúc đang chấm → 409; "Bài làm của tôi" vẫn có dòng, tên dự án `null`. Chặn qua danh sách trên 3 dự án (Đang chạy / Đang chấm /
  Hoàn thành) → đúng luật từng trạng thái, labeler nhận **một** thông báo gộp.
- C15/C16: từ chối → Nháp → gửi duyệt lại (lần 2, ký quỹ theo lần); người thuê rút gửi duyệt; quá hạn; huỷ sai trạng thái → 409.
- `e2e_p2` cho C2 (làm sai rồi làm bài khác cùng link → ra link đích ban đầu, `attemptsLeft`, `gate:failq`) và C6 (chặn tên miền bằng link đầy đủ).
- Chi rút tiền: `accountLocked` / `lockedOnly` / `?id`. Tra mã người xem (admin). Hạn link media trong bài test / cổng link.
- **G4 Kafka**: message hỏng → topic `.dlt` + đúng một email kỹ thuật; tắt rồi bật DB ledger / project → không mất lượt click; tắt rồi bật
  Kafka; message trùng → chỉ trả tiền một lần; khoá phân vùng (`click.validated` theo `sharerId`, `gate.solved` theo `projectId`);
  khởi tạo lại bộ đếm. Cập nhật `chay_hoi_quy.py` và `experiments/perf/ledger_cpm.py`.

Sau đó: UI script `tests/ui/ra_soat_giao_dien.py` → hồi quy đầy đủ `chay_hoi_quy.py` (một mình) → drop + seed lại.

### 4.3. Đo (G3, G5) — **đã đổi 12/12 (người dùng chốt)**

- **G3: không đo thêm.** Mục 3.5 dùng số `experiments/tai/ket-qua/nen-1-ban/bang.md` (6 kịch bản, 1 bản mỗi dịch vụ). Bỏ hẳn
  `broker.md` (không tin được), bỏ đo 3 bản và đo trước/sau G4 — so sánh RabbitMQ ↔ Kafka cho cổng link chỉ phân tích lý thuyết.
- **G5: chỉ ước tính**, không sinh user ảo. `do_byte.py` đo byte/dòng trên seed (vài giây, chạy lại sau seed lại), phần 10 nghìn /
  100 nghìn / 1 triệu người dùng tính bằng mô hình trên giấy (script), giả định hành vi ghi rõ thành bảng.

Bản kế hoạch cũ (giữ để tham khảo, không làm nữa):

- **G3**: chạy lại `experiments/tai/do_broker.py` (RabbitMQ perf-test, Kafka producer/consumer perf-test); đo 3 bản mỗi dịch vụ; kịch bản
  `cong_link` trước G4 (image cũ) và sau G4, dùng số consumer lag Kafka. 6 kịch bản: đăng nhập, mở feed, nộp bài, vượt link → chi tiền,
  thông báo, tìm kiếm. k6 `grafana/k6:0.54.0`, kịch bản ở `experiments/tai/kich-ban`. Đo xong: trả setting về `setting_goc.json`, drop + seed lại.
- **G5**: sau seed lại chạy `py -3.12 experiments/du-lieu/do_byte.py` (ra `ket-qua/do-byte.json` + `.md`) → mô hình tăng trưởng theo
  hành vi × hạn giữ cho 10 nghìn / 100 nghìn / 1 triệu người dùng, sau 1 tháng / 1 năm → kho nào chạm giới hạn trước → phương án theo
  thứ tự chi phí.
- Ghi rõ trong báo cáo: một máy 16 luồng / 28 GB chạy cả bộ sinh tải + 13 dịch vụ → số tuyệt đối thấp hơn máy chủ thật.

### 4.4. Báo cáo (G6, G7)

- **G6**: thẻ thiết kế cho 13 dịch vụ (trách nhiệm · lưu gì, ở đâu, vì sao · giao tiếp · đường nóng · tải đo được · phình dữ liệu ·
  giới hạn và phương án) + mục mới **3.5 "Đánh giá hiệu năng và khả năng mở rộng"** (Kết luận chương thành 3.6), dùng số G3/G5.
- **G7**:
  - **Xong 12/12:** số mô phỏng gợi ý vào 3.3.5 mục g (Bảng 3.12, Hình 3.31–3.32); sinh lại 39 hình PlantUML; Kafka trong sơ đồ kiến trúc,
    3.3.1, Bảng 3.8, 2.1.1–2.1.2, 3.4.6; câu outbox gate (chỉ còn `ops.technical_alert`); chữ viết tắt (AOF, AUC, DLT, ISR, PEL, ROC, UCB);
    bỏ dấu vết báo cáo link vi phạm / use case Đối soát / khiếu nại; mọi sơ đồ CSDL đối chiếu lại với snapshot / migration hiện tại
    (thêm bảng thiếu ở identity, project — tách thêm hình thành viên / đánh giá, ledger + khối ClickHouse, payment, quality, link/gate,
    notification/admin, hình mới reco + ml). PDF 119 trang. Biểu đồ lớp (3.8, 3.10, 3.11) chưa có lớp cho các bảng mới của project —
    giữ ở mức minh hoạ.
  - Còn: **chụp lại ảnh giao diện** (`bao-cao/anh-giao-dien`, nhất là màn duyệt admin, ví / chi tiêu) khi stack rảnh;
    KẾT LUẬN (`nd_c3c.py` ~126) và Kết luận chương (~115) chưa nhắc Kafka — sửa cùng lúc viết 3.5.
  - Thay phần số đo cũ NC-B-06 (`docs/thi-nghiem/nc-b-06-hieu-nang.md`) bằng số mới.
  - KẾT LUẬN, bảng chữ viết tắt, tài liệu tham khảo (đã có [35] Kleppmann … [40] Fawcett), rồi `tao_bao_cao.py` → `word_pdf.ps1 -CapNhat`
    → đọc lại PDF. Trang bìa vẫn còn ô giữ chỗ.

### 4.5. Dọn nhỏ

- ~~FE: `openOrDownload` trong `src/lib/api.ts` không còn dùng → xoá.~~ Xong 12/12 (xoá cả `openHtml`, cũng không còn ai dùng sau C30).

### 4.6. Cuối cùng (G10)

Hồi quy đầy đủ (một mình) → deploy lại stack demo (sinh lại `tests/e2e/ket-qua/_deploy.txt`) → drop + seed lại → đề xuất thông điệp
commit cho cả hai repo (`D:\datn` ~390 file đổi, `D:\learn\fe-datn` ~75 file đổi). **Không tự commit.**

## 5. Quyết định đã chốt (không hỏi lại)

- C27, C28 bản gốc bỏ → thay bằng "bỏ trang việc tay / thẻ tình trạng hệ thống"; lỗi kỹ thuật gửi email đội kỹ thuật (`ops.alert_email`).
- Chặn qua "Danh sách labeler" cùng luật C26; riêng dự án **đang chấm** thì vẫn chặn nhưng bài đã nộp vẫn được tính.
- Màn chi tiền khi tài khoản bị khoá: chỉ thêm cột trạng thái.
- G4 = phương án A: relay đọc Redis Stream `gate:events` gửi thẳng Kafka (idempotent producer, `acks=all`), ACK stream sau khi Kafka xác nhận;
  bên nhận ghi DB xong mới commit offset, chống trùng bằng `clickId` / phiên + câu; message hỏng → `.dlt` + log Error + email;
  DB sập → dừng đọc phân vùng, chờ, không bỏ message.
- Q1 chỉ chuyển 2 luồng cổng link sang Kafka, còn lại RabbitMQ. Q2 ví dụ số tay + mô phỏng labeler ảo (DB riêng, xong xoá).
  Q3 6 đường nóng. Q4 mốc 10 nghìn / 100 nghìn / 1 triệu. Q5 hồ sơ sở thích một dòng (B). Q6 tìm kiếm trong reco + ES riêng + analyzer sẵn có.
- C24: không DRM; mục tiêu "khó lấy hàng loạt + lộ thì biết ai"; không đếm / gửi số lần rời trang; màn duyệt của người thuê không áp lớp bảo vệ;
  âm thanh chỉ có lớp không-file-tải + chống lấy hàng loạt.
- C30: PDF ghi "Bảng kê phí dịch vụ — không phải hoá đơn giá trị gia tăng"; tạo khi bấm; tối đa 12 tháng / lần; giới hạn số lần xuất / phút.
