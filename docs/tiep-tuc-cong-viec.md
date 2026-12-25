# Tiếp tục công việc — file bàn giao (cập nhật 25/12/2026)

> **Phiên mới bắt đầu ở đây.** Đọc hết file này (khoảng 10 phút) rồi làm **mục 3** từ bước đang dở.
> Không cần đọc lại lịch sử chat, git log hay toàn bộ `kien-truc-backend.md` — chỉ tra đúng mục khi cần (bảng ở mục 6).
> Làm xong bước nào thì **sửa ngay file này**: đánh dấu xong, ghi kết quả ngắn, xoá dòng đã lỗi thời. File này là nguồn sự thật duy nhất.

---

## 1. Dự án là gì, nằm ở đâu

Đồ án tốt nghiệp: **nền tảng gán nhãn dữ liệu cộng đồng**. Ba vai trò: **người thuê** (đăng dự án + ký quỹ),
**labeler** (làm bài nhận thưởng; tạo link rút gọn qua cổng link cũng là chức năng của labeler — không có vai trò "người chia sẻ link"),
**admin** (vận hành).

| Phần | Ở đâu |
|---|---|
| Backend: 13 dịch vụ (.NET 10 + 3 dịch vụ Python quality / media / ml), Postgres, RabbitMQ, Kafka, Redis, ClickHouse, MinIO, Elasticsearch | `D:\datn` |
| Frontend: Next.js + shadcn + react-konva, cổng 5173 | `D:\learn\fe-datn` |
| Kiểm thử E2E (Python, chạy trên stack demo) | `D:\datn\tests\e2e`, giao diện: `tests\ui` |
| Báo cáo đồ án (Word/PDF sinh bằng script) | `D:\datn\bao-cao` — nguồn ở `bao-cao\nguon-sinh` |
| Thực nghiệm (đo tải, đo dung lượng, mô phỏng gợi ý) | `D:\datn\experiments` |
| Tài liệu thiết kế | `docs\kien-truc-backend.md` (quyết định), `docs\tich-hop-frontend.md` (API cho FE), `docs\tong-hop-dlq.md` (xử lý tin nhắn lỗi) |
| Docker | Toàn bộ dữ liệu ở `D:\DockerData` (đã chuyển khỏi ổ C 12/12). Chỉ còn image / volume của dự án này |

## 2. Luật làm việc (bắt buộc)

| Luật | Chi tiết |
|---|---|
| Ngôn ngữ | Trả lời người dùng bằng **tiếng Việt** |
| Git | **Không bao giờ** commit / stage / amend / push. Chỉ đề xuất thông điệp commit, người dùng tự commit |
| C# | Viết tường minh: **không** primary constructor, không `is not` / `is {}`, không collection expression `[...]` |
| API | Controllers (không Minimal API). Dịch vụ đơn giản: Controllers/Services/Helpers; phức tạp: DDD |
| Không bịa luật | Trích đúng `kien-truc-backend.md`; "không gọi đồng bộ" chỉ áp cho đường nóng, việc nền được gọi gRPC |
| Quy mô | Thiết kế cho hệ lớn, **không quét toàn bảng trên đường request**. Ngoại lệ duy nhất: thuế (để hướng phát triển) |
| Đọc chéo dịch vụ | VIEW của chủ dữ liệu + role chỉ đọc; không bảng replica; RAM + warm-up nếu nóng |
| Dữ liệu | DB chỉ chứa seed: đổi schema → drop + seed lại (seed = dataset công khai thật ở `shared/seeding/du-lieu-that`) |
| Lời lẽ admin | Ngôn ngữ nghiệp vụ, không tên queue / worker / service / JSON; chi tiết kỹ thuật gập trong "dành cho đội kỹ thuật" |
| Người thuê | Cá nhân, chỉ xác minh CCCD, không KYB / MST, không thuế |
| Thành phần mới | Trình phương án + đánh đổi + đề xuất trước, người dùng chọn rồi mới làm |
| Giải thích cho người dùng | Theo luồng nghiệp vụ từng bước; mỗi bước = nghĩa dễ hiểu + chỗ cụ thể trong dự án (file:dòng, class, metric, setting) |
| Không hỏi lại | Việc đã chốt (mục 5) thì không hỏi lại; "làm hết" = cứ làm tiếp tới hết |
| EOL | Sửa file bằng script Python trên Windows dễ đổi LF ↔ CRLF → kiểm `git diff --stat` sau khi sửa |
| E2E | Chạy **một mình** trên stack demo; gọi `127.0.0.1`, không dùng `localhost` (treo qua IPv6) |
| Email người dùng | Riêng tư, không đưa ra dịch vụ ngoài |

**Chia việc:** giao agent Sonnet theo loại — `datn-backend`, `datn-frontend`, `datn-kiem-thu` (định nghĩa ở `.claude/agents`, quy ước
chung `.claude/quy-uoc-chung.md`). Phiên chính rà code, build, chạy test, cập nhật file này. Tối đa **3–4 agent cùng lúc**
(giới hạn 5 giờ của Sonnet); agent dừng giữa chừng thì gửi tiếp bằng SendMessage, không tạo agent mới.

## 3. Kế hoạch còn lại — làm theo thứ tự

| Bước | Việc | Trạng thái | Chạy song song được với |
|---|---|---|---|
| 1 | Chạy hồi quy E2E đầy đủ, sửa lỗi (12/12: lần đầy đủ 38/47; sửa test → 46/47; lỗi sản phẩm `settings` [3] + Content-Type media đã sửa; image build lại, stack seed lại 12/12 tối; chạy lại `settings` 42/0, `bao_ve_du_lieu` 50/0 → **cả 47 bộ đã qua**. Còn: UI script, hồi quy cuối ở bước 6) | **Xong 12/12** (47/47 bộ qua, UI script 0 dấu hiệu mới) | Bước 2 (bước 2 chỉ sửa chữ ở FE) |
| 2 | Rà chữ mô tả ở frontend, xoá phần thừa | **4 đợt xong 12/12** (A 26, B 71, C 40, D ~70 chỗ — bảng ở `docs/ra-soat-chu-fe.md`; tsc + eslint qua). Còn: xem bố cục trên `npm run dev` (nhất là tab Cấu hình / Dữ liệu / Kết quả của `du-an/[id]`, `du-an/moi`, vài trang admin) | Bước 1, 3 |
| 3 | G5: đo lại dung lượng + ước tính tăng trưởng | **Xong** (12/12): `do_byte.py` đo lại trên seed mới + mô hình chạy lại — MinIO chạm trần trước ~291 nghìn người, Postgres project ~928 nghìn | Bước 2 |
| 4 | G6: thẻ thiết kế 13 dịch vụ + mục 3.5 báo cáo | **Xong** (12/12, báo cáo 3.3.7 + 3.5 + kết luận); số G5 tự cập nhật khi sinh lại báo cáo ở bước 5 | Bước 2 |
| 5 | Chụp lại ảnh giao diện + sinh lại báo cáo | **Xong** (12/12 tối): seed sạch → `bao-cao/nguon-sinh/chup_tat_ca.py` (22 ảnh ss01, ss03–ss23, không dữ liệu E2E; 13/12 chụp lại ss12–ss16, ss21 sau khi bỏ chữ mờ và thẻ tra mã) → báo cáo **132 trang**, không `??` / `Error!`, ảnh Hình 3.35–3.56 ở trang 107–120, mục 3.5.4 số G5 mới (MinIO ~291 nghìn, PostgreSQL project ~928 nghìn người dùng). Đã sửa lỗi FE vòng lặp MutationObserver trong `components/protect/khung-bao-ve.tsx` | — |
| 7 | Giám sát + Kubernetes (14/12) | **Xong 14/12**: Prometheus + Grafana (4 bảng) + Alertmanager (30 luật, email vào Mailpit) + Tempo qua OTel Collector; 13 service chạy trên cụm kind 3 nút bằng một chart Helm (`deploy/k8s`), kho dữ liệu vẫn ở compose; 12 chỗ chạy nền sửa cho nhiều bản + 4 lỗi tìm ra khi chạy cụm. Hồi quy compose 48/48 bộ (2.164 kiểm, `tests/e2e/ket-qua/hoi_quy_14_12.log`); cụm: mọi bộ E2E qua, `e2e_k8s` 120/122 — còn **1 lỗi 502 / ~14.300 request khi rollout project** (nghi kết nối keep-alive gateway → pod cũ; preStop 8 s đã có; chưa sửa). Unit .NET 1.108/1.108 (14/12 sửa crash test host: `GhiRequestKafka.Ghi` sau `Dispose` gọi `Produce` trên handle đã huỷ → access violation; giờ khoá đọc + cờ), Python 292 + 1 bỏ qua, TLC đạt. Báo cáo: mục 3.4.6 + bảng kết quả cụm ở 3.4.7, ảnh ss24–ss29, sinh lại **140 trang** (không `??` / `Error!`). Image 10 service C# đã build lại + container tạo lại | — |
| 8 | Refactor đồng bộ index tìm kiếm (kiến trúc 3.62, 14/12) | **Xong và đã chạy E2E (15/12): drop + seed sạch, `e2e_tim_kiem.py` 42/42, hồi quy đầy đủ 49/49 bộ, 2.200 kiểm, 0 hỏng (`tests/e2e/ket-qua/hoi_quy_15_12.log`; bộ giám sát bỏ qua vì chưa bật stack giám sát).** project-svc là nơi DUY NHẤT ghi Elasticsearch qua hàng đợi `search_sync_queue` (ghi cùng transaction với SaveChanges; worker `DongBoTimKiemWorker` nhận ≤ 500 dòng `SKIP LOCKED`, `_bulk`, xoá dòng theo `version`, lùi dần tối đa 5 phút, không bỏ cuộc); reco-svc chỉ đọc (user `reco_search` chỉ `read`), bỏ worker / khoá Redis `search:sync` / `est_minutes`; index `projects_v2`; bộ lọc `maxMinutes` → `maxQuestions`; truy vấn lọc hạn chót; seed xoá sạch index khi bảng `projects` rỗng; setting mới `search.sync_idle`. **Còn làm:** `bash deploy/k8s/scripts/tao-secret.sh` nếu chạy trên kind (thêm `ES_SEARCH_WRITER_PASSWORD`); sơ đồ kiến trúc chi tiết của báo cáo đã vẽ project-svc ghi `es-search` (15/12) | — |
| 9 | **Trợ lý trò chuyện (chatbot)** cho 3 vai (15/12) | **Xong cả 7 giai đoạn (16/12).** E2E `e2e_tro_ly.py` 80/80 (một ca "nhắc đúng số suất" phụ thuộc đầu ra model, từng hỏng 1/2 lần chạy); đánh giá 30 câu sau sửa 6 lỗi chất lượng: công cụ đúng 29/30, thẻ 23/23, số liệu 8/8, markdown 0/30, trung vị 12,2 s (`experiments/tro-ly/ket-qua.md`); hồi quy 15/12 49/49 bộ, 2.200 kiểm (`tests/e2e/ket-qua/hoi_quy_15_12.log`), unit .NET 1.295 + 3 bỏ qua, Python 293 + 1 bỏ qua; báo cáo sinh lại 151 trang. **Còn mở:** câu admin "khoá tài khoản thì ảnh hưởng gì" đôi khi vẫn kèm `mo_trang` (giới hạn model 4B); chạy `dotnet test datn.slnx` cả solution trên MỘT Postgres tạm có thể hỏng 1 ca `HangDoiTimKiemTests` do các project test migrate song song tranh tạo role (`pg_authid_rolname_index`), chạy riêng thì đạt. Thiết kế + hợp đồng API + chia việc ở `docs/ke-hoach-chatbot.md` (giai đoạn 0–6, bảng mục 8 là nơi ghi trạng thái từng giai đoạn) | — |
| 10 | **Sửa 11 lỗi giao diện người dùng báo (16/12)** | **Xong.** FE: bỏ thẻ ngôn ngữ thông báo; bỏ "Thông tin cá nhân" khỏi thanh bên (còn ở menu ảnh đại diện); admin duyệt dự án hiện tên thẻ lĩnh vực / ngôn ngữ thay mã; cột lý do câu bị báo bỏ "×N"; hồ sơ bỏ 2 câu mô tả; nút sao chép ở Người dùng chép email; ví nạp hiện hạn mức từ setting (`GET /payments/deposits/providers` thêm `minVnd`/`maxVnd`); khung làm bài một công cụ không lặp "Câu 1"; bài test có nút "Làm tiếp" + lưu câu trả lời ở trình duyệt. BE: lượt báo mới trên câu đã "Không sao" tự đóng dismissed (`BaoLoiService`); cổng link vượt thành công thì xoá đếm trượt của IP (chặn khi trượt **liên tiếp**, `IKhoGate.XoaLanTruotAsync`); `POST .../entrance-test/attempts` khi đang có lần chưa nộp trả lại đúng lần đó; viết lại mô tả 3 setting + đổi tên "Thời gian làm một bài". Kiểm: unit gate 38, payment 37, project 294, building-blocks 107; E2E bao_loi_theo_cau 60, tong_the 163, cong_thanh_toan 17, p2 108, cong_bo_cau_loai 19 — đều 0 lỗi. Seed lại sạch, chụp lại ss01–ss23 + ss31/ss32 (ss30 giữ ảnh cũ: lần chụp mới model trả lời vụng; nền ảnh trợ lý làm mờ nên thanh bên cũ không lộ); báo cáo sinh lại 155 trang | — |
| 11 | **Seed thêm 23 dự án thật P15–P37 (25/12)** | **Xong.** 37 dự án, 6 loại dữ liệu, 14 công cụ, 3 người thuê + 5 labeler mới (`KichBanSeed.DuAnThem.cs`, `danh-muc-them.json`, `tai_du_lieu_them.py`; nguồn + giấy phép ở `NGUON-DU-LIEU.md`). Seeder identity / payment nạp thêm từng bản ghi, nên stack demo được **nạp bổ sung, không `down -v`**. Kiểm chỉ đọc qua API 518/518, đối soát khớp. **Chưa chạy hồi quy E2E** trên bộ seed mới (E2E ghi dữ liệu thử vào DB demo) | — |
| 6 | Đóng gói (G10) + đề xuất commit | **Xong 12/12**: UI script 0 dấu hiệu mới; hồi quy cuối 47/47 (2.117 kiểm tra); báo cáo sinh lại với số kiểm thử mới (132 trang); `_deploy.txt` + seed lại sạch; đã đề xuất commit cho hai repo — chờ người dùng commit | — |

### Lỗi còn mở (14/12) — KHÔNG ghi vào báo cáo, chỉ sửa

| # | Lỗi | Kế hoạch |
|---|---|---|
| L1 | Rollout project trên cụm: mỗi lượt chạy ~1 request hỏng / 14.300 (lần 4: 1 đứt kết nối ở project, lần 5: 1 ở ledger, lần cuối: 1 lỗi 502 ở `PATCH /projects/{id}`) | (1) Cho `e2e_k8s` ghi route + mã + giờ mỗi 5xx, bật log lỗi downstream của gateway; chạy lại để có bằng chứng. (2) Nghi kết nối giữ sẵn gateway → ClusterIP vẫn dính pod đang tắt: đặt `PooledConnectionLifetime` cho HttpClient downstream của gateway ngắn hơn `preStopSleepSeconds`, hoặc pod tự trả `Connection: close` khi đã nhận lệnh tắt. (3) Không thử lại PATCH / POST ở gateway (không idempotent). (4) Chạy lại `e2e_k8s` [3] ít nhất 3 lần liên tiếp 0 lỗi |
| L2 | ml-svc API nội bộ trả 409 câu không dấu | Sửa chuỗi trong ml-svc, chạy pytest ml |
| L3 | `bat-lai-compose.sh` chỉ `start` container cũ → sau khi build image mới vẫn chạy code cũ | Thêm tuỳ chọn `--tao-lai` gọi `docker compose up -d --no-deps <13 service>` |
| L4 | `ChoTheoSettingTests` chập chờn khi chạy song song (`-m:1` thì qua) | Tìm phần dùng chung (setting tĩnh / đồng hồ); tách hoặc `[Collection]` không song song |
| L5 (rủi ro) | Kết nối Postgres khi mọi dịch vụ ở số bản tối đa: project 30/100 ở 4 bản | Tính `pool size × maxReplicas` cho từng DB; vượt 80 % thì giảm `Maximum Pool Size` hoặc thêm PgBouncer |

### Bước 1 — Hồi quy E2E đầy đủ

**Bối cảnh.** `tests/e2e/chay_hoi_quy.py` chạy lần lượt **46 bộ**, ghi kết quả từng bộ vào `tests/e2e/ket-qua/<bo>.txt`
(chạy lẻ từng bộ thì **không** ghi file). Lần chạy đầy đủ gần nhất: **10/12** (trước đợt sửa C1–C30 + G4, nên không còn giá trị):
qua hết trừ `so_cai_chuyen_khoan` (1 lỗi — dữ liệu trả về trông đúng, test đã sửa ngay sau đó) và `modality` (2 lỗi — bài mẫu trong test
bị hệ thống từ chối "chưa đúng định dạng", test đã sửa 12/12).

Ngày 12/12 đã: sửa 29 bộ cũ cho khớp tính năng mới, viết 5 bộ mới, thêm C2 + C6 vào `e2e_p2`, đăng ký hết vào `chay_hoi_quy.py`:

| Bộ mới | Kiểm |
|---|---|
| `e2e_chan_labeler` | Chặn labeler → huỷ cả bài đã nộp; đang chấm → 409; chặn qua danh sách trên nhiều dự án, một thông báo gộp (C25, C26) |
| `e2e_gui_duyet_lai` | Admin từ chối / người thuê huỷ gửi duyệt → về Nháp, gửi lại lần 2, ký quỹ theo lần (C15, C16) |
| `e2e_chi_rut_va_han_link` | Màn chi rút có trạng thái khoá tài khoản; hạn link media trong bài test / cổng link |
| `e2e_kafka_cong_link` | Cổng link qua Kafka: khoá phân vùng, chống trùng (trả tiền một lần), `.dlt` + một email, khởi tạo lại bộ đếm (G4) |
| `e2e_kafka_pha_hoai` | Tắt Kafka / CSDL ledger / project giữa chừng rồi bật lại → không mất lượt click. **Phá hoại, đứng cuối hồi quy** |

Các chỗ trong test còn nhắc `manual-actions`, `system-health`, `watermarkText`, `passThresholdPercent` là **cố ý** (kiểm "API đã bỏ → 404",
"trường gửi lên bị bỏ qua"), không phải sót. Ngưỡng đạt trong test đặt bằng `chon_nguong` ở `tro_giup.py` (đặt setting trước khi đăng dự án,
`atexit` trả lại).

**Cách làm** (giao `datn-kiem-thu`, không chạy gì khác lên stack lúc này):
1. Stack đang chạy (đã dựng lại sau G4 ngày 12/12). Nếu nghi dữ liệu bẩn: dựng lại theo mục 4.
2. `python tests/e2e/chay_hoi_quy.py` (biến môi trường ở mục 4).
3. Bộ nào lỗi: đọc `ket-qua/<bo>.txt`, khoanh vùng **lỗi test hay lỗi sản phẩm**. Lỗi sản phẩm → giao `datn-backend` / `datn-frontend` sửa
   + unit test, rồi chạy lại bộ đó. Ghi từng lỗi + cách sửa vào bảng dưới.
4. Chạy UI script `tests/ui/ra_soat_giao_dien.py` (**sau** bước 2, vì script có thể kiểm theo chữ trên màn hình).
5. Xong: drop + seed lại (mục 4).
6. Riêng `experiments/perf/ledger_cpm.py` (đã đổi theo Kafka): cần `confluent-kafka` trong venv experiments, chạy trên cụm **infra**, không phải demo.

**Xong khi:** cả 47 bộ qua, UI script qua, stack đã seed lại. **ĐÃ XONG 12/12** (xem kết quả cuối bên dưới).

Hồi quy đầy đủ 12/12: **38/47 bộ qua** ở lần chạy đầu (chạy lẻ trước đó thêm 2 lỗi: `bao_ve_du_lieu`, `settings`). Sau sửa: 46/47 bộ qua, còn `settings` (lỗi sản phẩm, đã sửa ở backend sau đó).

**Kết quả cuối 12/12 (sau build lại image + seed lại sạch):** UI script `ra_soat_giao_dien.py` (chạy bằng `py -3.12`, Chrome `channel="chrome"`): 80 trang, 34 dấu hiệu cũ, **0 dấu hiệu mới, 0 trang không mở được** (moc.json còn 1 dấu hiệu đã hết, dọn bằng `--ghi-moc` nếu muốn). Hồi quy đầy đủ `chay_hoi_quy.py`: **47/47 bộ qua, 2.117 kiểm tra, 0 lỗi** (log "TAT CA DAT"); `project.pass_threshold_percent` = 80 sau hồi quy. Số kiểm thử cho báo cáo (`ket_qua_kiem_thu.json` đã sinh lại): .NET 17 project 1.009/1.009, pytest 196 + 47 + 18 = 261 đạt + 1 bỏ qua, TLC "TAT CA DUNG KY VONG" (250.543 trạng thái phân biệt, 5/5 biến thể lỗi bị bắt). `_deploy.txt` sinh lại bằng `docker compose build` + `down -v` + cookie rabbit + `up -d` (ghi chung một file); `cho_san_sang.py` qua sau 28 giây; không container nào lỗi (init thoát mã 0).

| Bộ lỗi | Nguyên nhân | Đã sửa |
|---|---|---|
| `bao_ve_du_lieu` | Test PUT clip lên link ký sẵn không gửi `Content-Type`, MinIO lưu `binary/octet-stream`, media-svc ưu tiên kiểu đã lưu + `nosniff` → trình duyệt không phát. Trình duyệt thật gửi `video/mp4` nên là lỗi test (gợi ý cứng hoá: media-svc bỏ qua kiểu chung chung, suy từ đuôi file: `services/media/app/views.py:80`) | Có — test gửi `Content-Type: video/mp4` |
| `p2_cong_link_perClick` | (1) `cho_dem_nguoc` không được import ở `e2e_p2.py:525`; (2) `ids_cau` so id có gạch với id gate lưu ở Redis dạng `N` (`RedisGateStore.cs:432`) | Có — định nghĩa hàm trong e2e_p2, bỏ gạch khi so |
| `p2_cong_link_batched` | Cùng NameError trên + Turnstile 403 (mạng tạm mất, gate gọi Cloudflare siteverify) | Có — chạy lại qua |
| `kafka_cong_link` | Turnstile 403 do mạng mất; sau đó khoá `gate:issued:{id}` trong test dùng id có gạch, gate dùng dạng `N` (`RedisGateStore.cs:461`) | Có — `pid.replace('-', '')` |
| `kafka_pha_hoai` | Turnstile do mạng + dự án chạy sót của bộ chết giữa chừng làm `dang_chay()` khác 1; sau đó DB chỉ tắt ~9 giây trong khi gate đẩy click sang Kafka chậm hơn → consumer không kịp gặp lỗi, không có log `dung doc` | Có — `don_cong_link_khac` dùng admin (huỷ được dự án của mọi chủ); test giữ DB tắt tới khi log `dung doc` xuất hiện |
| `chi_rut_va_han_link` | Test truyền `status=completed`, enum thật là `succeeded` (400); phiên cổng link lấy phải dự án chạy sót của bộ khác | Có — đổi `succeeded` + dọn dự án bằng admin |
| `gop_the` | INSERT 200.000 labeler chép nguyên `viewer_code` (UNIQUE, C24 — cột đã bỏ 13/12, nhánh sinh mã trong e2e đã gỡ) | Có — mỗi cột chép từ labeler mẫu (không còn cột `viewer_code`) |
| `xuat_mo_rong` | Ngưỡng ghép chốt vào dự án lúc đăng (3.70, `AnnotationService.cs:257` dùng `ThongSoChamDaChot`) nên đổi setting sau đăng không đổi dấu vân tay | Có — bước viết lại: đổi ngưỡng sau đăng vẫn `hits=1; misses=0` |
| `grpc_phu_thuoc` | Cùng lý do (F1 gộp chốt): đổi `quality.consensus_min_f1` không buộc tính lại nên không 503 | Có — gây tính lại bằng xoá `sample_results` của dự án khi quality tắt |
| `settings` [3] | **Lỗi sản phẩm**: `GET /projects/{id}` của dự án Nháp trả cột tạm `PassThresholdPercent` (80, lúc tạo) thay vì ngưỡng setting hiện hành (70); comment `LabelingProject.cs:86` nói dịch vụ phải dùng `ThongSoChamDangDung`. Nghi: `ProjectService.cs:1230`, `:1282` (đọc thẳng `p.PassThresholdPercent`; chỉ `XemTruocService.cs:201` dùng `ThongSoChamCua`) | Chưa — chờ datn-backend |

### Bước 2 — Rà chữ mô tả ở frontend (MỚI)

**Vấn đề (người dùng nêu 12/12).** Nhiều màn có dòng mô tả thừa: hoặc nhìn tiêu đề đã hiểu, hoặc giải thích chuyện bên trong hệ thống
mà người dùng bình thường không quan tâm — giống kiểu lập trình viên giải thích cho nhau việc mình vừa làm. Người dùng thật chỉ cần biết
**phải làm gì** và **điều gì ảnh hưởng tới họ**.

**Quy mô** (`D:\learn\fe-datn\src`): 50 trang; khoảng 82 `CardDescription`, 51 `AlertDescription`, 336 chỗ `text-muted-foreground`
(không phải chỗ nào cũng là mô tả), cộng chữ trong `components/`, `lib/labels.ts`, hộp thoại, tour hướng dẫn, trạng thái rỗng.

**Luật chính: đọc tiêu đề đã hiểu thì không có mô tả.** Mặc định mỗi khối / thẻ / trang **chỉ có tiêu đề**. Với từng dòng mô tả, hỏi:
*"Bỏ dòng này đi, người dùng nhìn tiêu đề (và các nút, nhãn trong khối) có còn biết đây là gì, phải làm gì không?"* — còn biết → **xoá**.
Chỉ giữ khi tiêu đề không tự nói được điều người dùng **bắt buộc phải biết** (danh sách "Giữ" bên dưới). Nếu tiêu đề chưa đủ rõ thì ưu tiên
**sửa tiêu đề cho rõ** thay vì thêm mô tả.

Các dạng thừa hay gặp (đều xoá):

| Dạng | Ví dụ thật đang có |
|---|---|
| Nhắc lại tiêu đề / nhãn / điều nhìn là thấy | "Mới nhất trước." dưới danh sách đã sắp mới nhất |
| Giải thích cách hệ thống làm bên trong | "Tập nhãn được kiểm bằng chính bộ đọc tập nhãn của dự án." · "Đang xem các request của cùng một thao tác (kể cả lời gọi ra dịch vụ bên ngoài mà thao tác đó gây ra)." |
| Giải thích luật người dùng không cần để thao tác | "Người làm thấy câu hỏi ngay trên từng công cụ; mẫu có ngữ cảnh riêng thì hiện thêm ở đầu câu." |
| Ghi chú kiểu nhật ký thay đổi | "không còn …", "giờ đã …", "(trước đây …)" |
| Câu dài liệt kê mọi trường hợp | "Đổi tên chỉ đổi chữ hiển thị. Ẩn: … Gộp: …" → bỏ; điều cần biết của từng thao tác nằm ở hộp thoại xác nhận của nút đó |

**Giữ** — chỉ khi tiêu đề không nói được, và viết ngắn nhất có thể:
- Hậu quả về **tiền, quyền lợi, hoặc không đảo ngược được** — nhất là trong hộp thoại xác nhận (vd chặn labeler: "Bài đã nộp của người này
  sẽ bị huỷ và không được tính"; duyệt chi tiền; xoá).
- **Trạng thái thật** cần để quyết định: "2 file đang xử lý — nên chờ xong rồi mới duyệt", danh sách còn thiếu gì để đăng dự án.
- Lỗi và cách sửa.
- Định dạng nhập không đoán được → chuyển thành **placeholder** của ô (vd ô mã link nhận cả link rút gọn: placeholder `abc123 hoặc …/g/abc123`).
- Luật ảnh hưởng tới việc labeler có được thưởng hay không — **một câu ngắn** (vd "Chấm khi dự án đóng; thưởng cho bài giống đa số nhất.").

**Cách làm** (giao `datn-frontend`, mỗi đợt một agent; tối đa 2 đợt song song):

| Đợt | Trang |
|---|---|
| A — labeler | `cho`, `cho/[id]`, `cho/tim-kiem`, `da-thich`, `(work)/cho/[id]/bai-test`, `(work)/lam-viec/[id]`, `viec-cua-toi`, `bai-lam/[id]`, `cap-do`, `vi`, `join`, `g/[code]` |
| B — người thuê + trang link của labeler | `du-an`, `du-an/moi`, `du-an/[id]`, `chi-tieu`, `labeler-cua-toi`, `nap-tien/ket-qua`, `link`, `link/[id]`, `link/api`, `link/gioi-thieu`, `link/thong-ke` |
| C — admin | `admin` và 14 trang con (`cai-dat`, `chi-tien`, `du-an`, `du-an/[id]`, `gian-lan`, `lich-su-request`, `link`, `mau`, `nap-tien`, `nguoi-dung`, `rut-tien`, `the`, `thong-bao`, `xac-minh`) |
| D — chung | `tong-quan`, `thong-bao`, `tai-khoan/*`, 5 trang đăng nhập / đăng ký, `components/` dùng chung, `lib/labels.ts`, tour hướng dẫn, trạng thái rỗng |

1. Agent đi từng file, áp bảng Xoá / Giữ. **Chỉ sửa chữ** (và bỏ thẻ bọc chữ nếu rỗng) — không đổi logic, API, bố cục.
2. Agent ghi bảng thay đổi vào `docs/ra-soat-chu-fe.md`: `Trang | Chữ cũ | Mới (hoặc "xoá") | Lý do (loại)`.
3. Phiên chính rà bảng theo tiêu chí; chỗ nào nghi ngờ (chữ liên quan tiền / quyền lợi) thì giữ.
4. `npx tsc --noEmit` + `npx eslint .` qua; mở vài trang mỗi đợt trên `npm run dev` xem bố cục không vỡ khi mất dòng mô tả
   (`CardHeader` chỉ còn tiêu đề).
5. Báo người dùng: mỗi đợt một bảng tóm tắt "đã xoá / rút gọn bao nhiêu chỗ, ví dụ tiêu biểu" để họ lướt.

**Xong khi:** 4 đợt xong, `docs/ra-soat-chu-fe.md` đủ bảng, tsc + eslint qua, UI script (bước 1.4) qua.

### Bước 3 — G5: dung lượng dữ liệu theo số người dùng

**Đã chốt 12/12: chỉ ước tính, không sinh người dùng ảo.**
1. Sau khi seed lại (bước 1.5): `py -3.12 experiments/du-lieu/do_byte.py` → `experiments/du-lieu/ket-qua/do-byte.json` + `.md`
   (byte thật mỗi dòng ở Postgres, ClickHouse, MinIO, Redis; vài giây). Số hiện có trong file là của seed **cũ** (06:55 12/12) — phải đo lại.
2. Viết script mô hình: giả định hành vi (mỗi người dùng / ngày làm bao nhiêu bài, click bao nhiêu, thông báo …) ghi thành **bảng giả định**
   × byte / dòng × hạn giữ → dung lượng từng kho ở **10 nghìn / 100 nghìn / 1 triệu** người dùng, sau **1 tháng / 1 năm**.
3. Chỉ ra kho nào chạm giới hạn trước và phương án theo thứ tự chi phí (partition, hạn giữ, chuyển kho lạnh, tách cụm …).

**Xong khi:** có bảng kết quả + bảng giả định trong `experiments/du-lieu/ket-qua/`, dùng được cho mục 3.5 báo cáo.

**Trạng thái 12/12:** đã viết `experiments/du-lieu/mo_hinh_tang_truong.py` (đọc `ket-qua/do-byte.json`, ghi `ket-qua/tang-truong.md` + `.json`; bảng giả định
ở đầu script và trong `.md`; byte / dòng lấy từ số đo khi bảng đủ ≥ 300 dòng, ngược lại dùng giá trị dự phòng đánh dấu "ước tính"). Kết quả hiện tại dùng
`do-byte.json` của seed **cũ**. **Còn làm sau khi seed lại:** `py -3.12 experiments/du-lieu/do_byte.py` rồi `py -3.12 experiments/du-lieu/mo_hinh_tang_truong.py`, sau đó
chạy lại `tao_bao_cao.py` — số G5 trong báo cáo (thẻ dịch vụ 3.3.7, mục 3.5.4, kết luận chương) đọc thẳng `tang-truong.json` nên tự cập nhật, không sửa tay.
Kết quả hiện tại (1 triệu người, 1 năm): MinIO chạm trần giả định đầu tiên (~274 nghìn người, nhưng chỉ cần thêm máy); kho khó mở rộng nhất là PostgreSQL của project (~930 nghìn người).

### Bước 4 — G6: thẻ thiết kế 13 dịch vụ + mục 3.5 báo cáo

**Đã chốt 12/12 (G3): không đo tải thêm.** Mục 3.5 dùng số `experiments/tai/ket-qua/nen-1-ban/bang.md` (6 kịch bản: đăng nhập, mở feed,
nộp bài, vượt link → chi tiền, thông báo, tìm kiếm; 1 bản mỗi dịch vụ). Bỏ hẳn `broker.md` (đo lúc máy tải nặng, không tin được); so sánh
RabbitMQ ↔ Kafka cho cổng link chỉ phân tích lý thuyết. Ghi rõ: một máy 16 luồng / 28 GB chạy cả bộ sinh tải + 13 dịch vụ → số tuyệt đối
thấp hơn máy chủ thật.

1. Mỗi dịch vụ một thẻ: trách nhiệm · lưu gì, ở đâu, vì sao · giao tiếp với ai, bằng kênh nào · đường nóng · tải đo được · dữ liệu phình
   (bước 3) · giới hạn và phương án.
2. Mục mới **3.5 "Đánh giá hiệu năng và khả năng mở rộng"** trong `bao-cao/nguon-sinh` (Kết luận chương thành 3.6).
3. Cùng lúc: thêm Kafka vào **KẾT LUẬN** (`nd_c3c.py` khoảng dòng 126) và **Kết luận chương** (khoảng dòng 115).
4. Thay phần số đo cũ NC-B-06 (`docs/thi-nghiem/nc-b-06-hieu-nang.md`) bằng số mới.

**Trạng thái 12/12 — XONG:** thẻ 13 dịch vụ ở mục **3.3.7** (`bao-cao/nguon-sinh/nd_the_dich_vu.py`; đặt cuối phần thiết kế vì tổng hợp 3.3.1–3.3.6 theo từng dịch vụ);
mục **3.5** (`nd_c35.py`: điều kiện đo, bảng tóm tắt 6 kịch bản + bảng từng bậc đọc thẳng `bang.md`, phân tích lý thuyết Kafka ↔ RabbitMQ, ước tính dung lượng);
Kết luận chương thành 3.6; KẾT LUẬN thêm Kafka + tóm tắt 3.5 + hạn chế + hướng phát triển; số NC-B-06 ở yêu cầu phi chức năng (`nd_c3a.py`) thay bằng số nen-1-ban;
câu "đo trước / sau ở Chương 3" ở 2.2.5 đã sửa. Ghi chú: số đo cổng link lấy **trước** khi chuyển sang Kafka (đo 11/12, G4 làm 12/12) — báo cáo đã ghi rõ.
**Còn chờ seed lại:** chạy lại bước 3 (xem trên) rồi `tao_bao_cao.py` để số dung lượng cập nhật.
**Vai trò (12/12):** báo cáo đã sửa còn 3 vai trò (người thuê, người gán nhãn, quản trị viên); bỏ actor "Người chia sẻ link" khỏi use case; "người tạo link" chỉ là danh từ.

### Bước 5 — Ảnh giao diện + sinh lại báo cáo

1. Sau bước 2 (chữ đã gọn) và khi stack rảnh: chụp lại ảnh ở `bao-cao/anh-giao-dien` (nhất là màn duyệt dự án của admin, ví, thống kê chi tiêu,
   các màn đổi ở C1–C30). Ảnh hiện có từ 09/12.
2. `py -3.12 tao_bao_cao.py <out.docx>` → `word_pdf.ps1 -CapNhat` → đọc lại PDF (hiện 119 trang).
3. Trang bìa còn ô giữ chỗ — hỏi người dùng thông tin bìa nếu chưa có.

### Bước 6 — Đóng gói (G10)

Hồi quy đầy đủ một lần cuối (một mình) → deploy lại stack demo (sinh lại `tests/e2e/ket-qua/_deploy.txt`) → drop + seed lại →
đề xuất thông điệp commit cho **cả hai repo** (`D:\datn`, `D:\learn\fe-datn`), chia theo nhóm việc. **Không tự commit.**

## 4. Lệnh

**Build + unit test** (mốc 12/12 sau G4: build 0 lỗi / 0 cảnh báo; .NET test qua hết; pytest quality 196, media 32, ml 18 + 1 bỏ qua)
```bash
cd /d/datn && dotnet build datn.slnx
dotnet test <thư mục project test>
cd services/quality && ./.venv/Scripts/python.exe -m pytest      # tương tự services/media, services/ml
cd /d/learn/fe-datn && npx tsc --noEmit && npx eslint .
```

**Dựng lại stack demo + seed lại** (ở `D:\datn`)
```bash
docker compose -f docker-compose.demo.yml build
docker compose -f docker-compose.demo.yml down -v
# volume rabbit mới sau down -v chưa có cookie: ghi cookie có nội dung, chủ 100:101, quyền 600
MSYS_NO_PATHCONV=1 docker run --rm -v datn-demo_rabbitdata:/v alpine sh -c \
  'test -s /v/.erlang.cookie || head -c 32 /dev/urandom | od -An -tx1 | tr -d " \n" > /v/.erlang.cookie; chown 100:101 /v/.erlang.cookie; chmod 600 /v/.erlang.cookie'
docker compose -f docker-compose.demo.yml up -d
python tests/e2e/cho_san_sang.py          # lần gần nhất qua trong 56 giây
```
Gateway không có route `/health` (404 là bình thường) — kiểm sống bằng route thật, vd `POST /auth/login`.

**E2E**
```bash
export PYTHONIOENCODING=utf-8 E2E_PROFILE=demo E2E_GATEWAY=http://127.0.0.1:18080 E2E_LINK_URL=http://127.0.0.1:18107 \
  E2E_GATE_URL=http://127.0.0.1:18108 E2E_RABBIT_MGMT=http://127.0.0.1:25672 E2E_ES_URL=http://127.0.0.1:19200 \
  E2E_KIBANA_URL=http://127.0.0.1:15601 E2E_MAILPIT=http://127.0.0.1:18025
python tests/e2e/chay_hoi_quy.py         # hoặc một bộ: python tests/e2e/e2e_<bo>.py
```
Bộ `e2e_settings` bị ngắt giữa chừng → setting lệch, đặt lại từ `catalog.json`.

**Báo cáo** (`bao-cao/nguon-sinh`, cần `py -3.12` vì có python-docx)
```bash
py -3.12 tao_bao_cao.py <out.docx> ; powershell -File word_pdf.ps1 -CapNhat
# hình: py -3.12 hinh/sinh_a.py, sinh_b.py, sinh_c.py → hinh/ghi_de.py → plantuml jar ở D:\z\shop
```
Khối nội dung: `h1/h2/h3, p, li, lb, lbi, d, b, b2, n, img, tbl, tltk`, `ct` (công thức canh giữa, không xử lý markup), `ma` (mã giả,
Consolas 10pt). `runs()` hiểu `*` / `**` là nghiêng / đậm → dấu sao thật phải viết `∗`.

**Docker trên ổ D.** Dữ liệu ở `D:\DockerData` (`"CustomWslDistroDir"` trong `%APPDATA%\Docker\settings-store.json`), swap WSL ở
`D:\DockerData\wsl-swap.vhdx` (`~/.wslconfig`). File đĩa chỉ phình, không tự co; muốn thu nhỏ: PowerShell **admin** →
`wsl --shutdown` → diskpart `select vdisk file=D:\DockerData\disk\docker_data.vhdx` → `attach vdisk readonly` → `compact vdisk` → `detach vdisk`.

## 5. Quyết định đã chốt (không hỏi lại)

- **Đo tải (G3):** không đo thêm; dùng số đo nền 1 bản; RabbitMQ ↔ Kafka chỉ phân tích lý thuyết.
- **Dung lượng (G5):** chỉ ước tính bằng mô hình trên giấy từ byte / dòng đo thật; mốc 10 nghìn / 100 nghìn / 1 triệu người dùng.
- **Cổng link sang Kafka (G4, phương án A):** relay đọc Redis Stream `gate:events` gửi thẳng Kafka (idempotent producer, `acks=all`), ACK
  stream sau khi Kafka xác nhận; bên nhận ghi DB xong mới commit offset, chống trùng bằng `clickId` / phiên + câu; message hỏng → `.dlt`
  + log Error + email đội kỹ thuật; DB sập → dừng đọc phân vùng, chờ, không bỏ message. Chỉ 2 luồng này đi Kafka, còn lại RabbitMQ.
- **Bỏ trang "Việc cần xử lý tay" và thẻ "Tình trạng hệ thống"** (thay C27, C28 bản gốc); lỗi kỹ thuật gửi email (`ops.alert_email`).
- **Chặn labeler:** chặn trong dự án hay qua "Danh sách labeler" cùng luật — dự án đang chạy / tạm dừng: huỷ mọi bài kể cả đã nộp;
  đang chấm: chặn trong dự án → 409, chặn qua danh sách → vẫn chặn nhưng bài đã nộp vẫn được tính; hoàn thành / đã huỷ: chỉ chặn.
- **Màn chi tiền khi tài khoản bị khoá:** chỉ thêm cột trạng thái.
- **Chống chụp / quay màn hình (C24):** không DRM; mục tiêu "khó lấy hàng loạt" (chỉ che nội dung, mã người xem đã bỏ 13/12); không đếm / gửi
  số lần rời trang; màn duyệt của người thuê không áp; âm thanh chỉ có lớp "không có file để tải" + chống lấy hàng loạt.
- **Bỏ CI GitHub Actions (13/12):** đã xoá `.github/workflows/ci.yml`. Báo cáo: "Hướng phát triển" = triển khai môi trường thật (CI/CD) + watermark + chợ dữ liệu + máy ảo huấn luyện mô hình (+ thuế). **Giám sát + Kubernetes: xong 14/12** (bước 7) — kế hoạch, quyết định và hợp đồng ở `docs/giam-sat-va-k8s.md`; log giữ ELK, lịch sử request giữ ClickHouse (không thêm mục "dành cho đội kỹ thuật" vào chi tiết request), Jaeger bỏ. Phạm vi lõi: không canary, không NetworkPolicy. Gateway mở `/metrics`, `/health/*` ở cổng vận hành 9464 (`Ops:Port`), cổng công khai trả 404.
- **Bỏ mã người xem (13/12, thay một phần C24):** khung bảo vệ còn **một kiểu che** — ẩn nội dung + thông báo yêu cầu quay lại / đóng công cụ, dừng âm thanh / video. Đã gỡ cả chữ mờ ở FE, API tra mã và cột `users.viewer_code` (migration identity `BoMaNguoiXem`), e2e, báo cáo + ảnh. **Chưa chạy lại trên stack:** cần build lại image + `down -v` + seed, rồi người dùng tự thử kiểu che mới.
- **Xem trước chợ luôn bật, bỏ công tắc "Gán nhãn cộng tác" (14/12):** xem trước 1 mẫu là tính năng của cả dự án, không có công tắc; chỉ NDA / nhạy cảm / riêng tư mới không hiện. Đã bỏ `PUT /projects/{id}/preview`, quyền `editPreview`, cột `preview_enabled` (migration `BoCongTacXemTruoc`, view `v_reco_preview_samples` tạo lại không lọc theo cột). Công tắc "Gán nhãn cộng tác" chỉ bỏ ở frontend (cột `allow_collaborative` giữ, mặc định false). Số câu cổng link ghi trên màn cấu hình lấy từ `readiness.gateQuestionsPerSession` (= `gate.gold_per_session` + `gate.real_per_session`), không ghi cứng "1–3 câu". Chi tiết: kiến trúc 3.79.
- **Thống kê chi tiêu (C30):** PDF ghi "Bảng kê phí dịch vụ — không phải hoá đơn giá trị gia tăng"; tạo khi bấm; tối đa 12 tháng / lần;
  giới hạn số lần xuất / phút.
- **Gợi ý / tìm kiếm:** hồ sơ sở thích một dòng mỗi labeler; tìm kiếm nằm trong reco + Elasticsearch riêng + bộ phân tích sẵn có (không plugin).
- **Chỉ 3 vai trò (12/12):** người thuê (`business`), `labeler`, `admin`. Không có vai trò "người chia sẻ link" — tạo link / cổng link là
  chức năng của labeler. Bỏ hẳn `sharer` (không giữ cho "tài khoản cũ" vì DB chỉ có seed): **xong 12/12** ở backend (build 0/0, test qua), FE, báo cáo, docs, đặc tả gốc
  (`lib/types.ts`, `auth-provider.tsx`, `nav.ts`, `labels.ts`, `vi/page.tsx`, `account-summary.tsx`); báo cáo bỏ actor "Người chia sẻ link".
  Tên trường dữ liệu `sharer_id` / `sharerId` (người tạo link nhận tiền) giữ nguyên.
- **Trợ lý trò chuyện (15/12):** trả lời nghiệp vụ theo vai, chỉ gọi API GET của vai đó; việc cần POST / PATCH thì dẫn người dùng tới
  trang để tự làm (`mo_trang`); **ưu tiên ngữ cảnh trang đang đứng** (FE gửi `page`). Kiến thức là file JSON theo vai + trang trong
  assistant-svc, **không dùng ml-svc**. Ollama `qwen3.5:4b` chạy trên máy (báo cáo ghi triển khai thật dùng model lớn hơn); .NET; trả cả
  câu một lần; lưu lịch sử 30 ngày (`assistant.retention_days`) trong **PostgreSQL riêng, `messages` chia phân vùng theo ngày**
  (bỏ phân vùng quá hạn; không chọn ClickHouse); worker nạp model trước. Chi tiết `docs/ke-hoach-chatbot.md`.
- **Rà chữ FE (bước 2):** đọc tiêu đề đã hiểu thì không có mô tả; mặc định chỉ có tiêu đề. Làm luôn theo tiêu chí ở bước 2, không hỏi lại
  từng chỗ; chỉ báo bảng tóm tắt sau mỗi đợt.

## 6. Đã xong — tra cứu khi cần

**Đợt sửa giao diện và luồng C1–C30** (xong code + unit test; E2E chờ bước 1). Chi tiết thiết kế ở `docs/kien-truc-backend.md`:

| Mục | Nội dung | Mục kien-truc |
|---|---|---|
| C1, C3, C4, C5, C19 | Lỗi giao diện / bộ lọc | — (FE + lý do `het_han` ở payment) |
| C7, C9, C29 | Lời lẽ màn tạo dự án, tab công cụ, ô ngày giờ có lịch | — (FE) |
| C20 | Bỏ khiếu nại kết quả bài | 3.63 |
| C21 | Bỏ báo cáo link vi phạm | 3.64 |
| C18, C14, C22 | Chỉ người thuê loại câu, xem gộp theo câu, file trùng bỏ hẳn | 3.65 |
| C17, C12 | Lệnh rút quá hạn → báo admin; đối soát lệch → email; bỏ màn Đối soát | 3.66 |
| C6, C11, C13 | Chặn tên miền nhận cả link; mẫu bài toán tự sinh mã; màn chi hiện trạng thái khoá tài khoản | 3.67 |
| C26, C25 | Chặn → huỷ cả bài đã nộp (`VoidedByOwner`); "Bài làm của tôi" giữ dòng | 3.68 |
| C2 | Cổng link: bài là bài, link là link | 3.69 |
| C8, C10 | Cách chấm là setting admin chốt vào dự án; bỏ công cụ "Quan hệ giữa đoạn" (còn 14 công cụ) | 3.70 |
| C15, C16 | Từ chối / huỷ gửi duyệt → Nháp; ký quỹ theo từng lần gửi duyệt | 3.71 |
| C30 | Thống kê chi tiêu thay trang Hoá đơn; xuất PDF khi bấm | 3.72 |
| C23, C24 | Bỏ watermark ở server; chế độ phòng thi ở frontend (mã người xem đã bỏ 13/12) | 3.73 |
| C27, C28 (đổi) | Bỏ việc tay + thẻ tình trạng hệ thống; chặn qua danh sách; chốt ngưỡng đồng thuận vào dự án | 3.74 |
| Sửa thêm | Hạn link xem media sống tới hết phiên bài test / cổng link (tối đa 1 giờ) — `shared/storage/MediaLinks.cs` | — |

**Các mục G (bổ sung hệ thống + báo cáo):**

| Mục | Kết quả | Tra ở |
|---|---|---|
| G0 | Bỏ web-bff (còn 13 dịch vụ) | — |
| G1 | Báo cáo 2.2: lý thuyết giao tiếp giữa dịch vụ + bảng so sánh kênh | `nd_c2.py` |
| G2 | Lý thuyết gợi ý (2.8), thiết kế (3.3.5), 6 luồng xử lý lỗi theo nghiệp vụ (3.3.6), số mô phỏng trong 3.3.5 mục g (Bảng 3.12, Hình 3.31–3.32) | `nd_c2.py`, `nd_c3b.py`, `experiments/goi-y/` |
| G4 | Cổng link sang Kafka: topic `gate.click-validated` (khoá `sharerId`), `gate.solved` (khoá `projectId`), 6 phân vùng; `.dlt` 3 phân vùng | kien-truc 3.75 |
| G7 (phần đã làm) | Sinh lại 39 hình PlantUML; Kafka trong sơ đồ kiến trúc, 3.3.1, Bảng 3.8, 2.1.1–2.1.2, 3.4.6; chữ viết tắt; đối chiếu mọi sơ đồ CSDL với migration hiện tại; bỏ dấu vết tính năng đã bỏ; PDF 119 trang. Biểu đồ lớp 3.8 / 3.10 / 3.11 chưa có lớp cho bảng mới của project — giữ ở mức minh hoạ | `bao-cao/` |
| G8 | Tìm kiếm dự án bằng Elasticsearch riêng (project-svc ghi qua hàng đợi `search_sync_queue`, reco-svc đọc — refactor 14/12) | kien-truc 3.62 |
| G9 | Hồ sơ sở thích một dòng mỗi labeler; Redis reco `volatile-lru` | kien-truc 3.61 |

Kết quả mô phỏng gợi ý (ngày 11–30): tỉ lệ thấy → bắt đầu: Mới nhất 5,9 %, G1 8,9 %, Logistic 11,2 %; tiền / phút: 3037 / 4353 / 4217 đ;
dự án mới được ≥ 100 người thấy trong 24 giờ: 95 % / 42 % / 37 %; AUC G1 0,61–0,64, logistic 0,67–0,69.

**Dọn nhỏ đã xong:** FE bỏ `openOrDownload`, `openHtml` (không còn dùng sau C30). Docker chuyển sang ổ D, xoá image / volume của dự án khác.
