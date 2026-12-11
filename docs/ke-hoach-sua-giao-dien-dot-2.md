# Kế hoạch sửa giao diện và luồng — đợt 2 (C1–C21)

Nguồn: danh sách góp ý ngày 11/12/2026 sau khi chạy thử trên giao diện, và phần chốt cùng ngày (C2 theo mô tả của bạn, C8 + C13
theo đề xuất, thêm C15 + C16). Mỗi mục ghi: hiện trạng (đã rà code), cách sửa, phần đụng tới (FE = `D:\learn\fe-datn`,
BE = service). Phần 2 ghi lại các quyết định đã chốt.

## 1. Danh sách việc

### Nhóm A — Lỗi (sửa thẳng, không cần chốt)

| # | Góp ý | Hiện trạng (nguyên nhân) | Cách sửa | Đụng tới |
|---|---|---|---|---|
| C1 | Làm xong bài test đầu vào, bấm làm bài → "Bạn đã là thành viên (hoặc đã bị chặn khỏi) dự án này" | Đạt test thì hệ thống đã thêm thành viên, nhưng trang bài test **vẫn hiện nút "Bắt đầu làm bài"** (nút làm LẠI bài test) cạnh dòng chữ nhỏ "Bắt đầu làm". Bấm nút to → gọi bắt đầu bài test → bị chặn vì đã là thành viên | Đạt + đã vào dự án: ẩn khung "Sẵn sàng?", thay bằng nút chính **"Vào làm bài"** dẫn tới trang làm bài. Mở trang bài test khi đã là thành viên → tự chuyển sang trang dự án. Đạt nhưng dự án cần duyệt → hiện "Đang chờ chủ dự án duyệt", không có nút làm lại | FE `(work)/cho/[id]/bai-test/page.tsx` |
| C4 | Admin → Nạp chuyển khoản → chọn "Hết hạn" → lỗi "status không hợp lệ" | Bộ lọc FE có trạng thái `expired`, backend payment chỉ có Chờ thanh toán / Chờ đối chiếu / Thành công / Thất bại / Bị từ chối. Lệnh quá hạn (`payment.deposit_expire_after`) được ghi là **Thất bại** | Bỏ "Hết hạn" khỏi bộ lọc; lệnh thất bại vì quá hạn hiện nhãn "Hết hạn" theo lý do (nếu backend có ghi lý do — chưa có thì thêm lý do `het_han` lúc worker đóng lệnh) | FE `admin/nap-tien`, `lib/labels.ts`; BE payment (lý do) |
| C3 | Ô tìm trong Cài đặt hệ thống bị trễ khi gõ | Mỗi phím gõ lọc lại ~200 setting và **mở mọi nhóm**, vẽ lại toàn bộ hàng (mỗi hàng là một form) | Ô gõ cập nhật ngay, phần lọc dùng giá trị trễ (`useDeferredValue`) + ghi nhớ hàng (`memo`) để chỉ vẽ lại hàng đổi; nhóm chỉ mở nhóm có kết quả | FE `admin/cai-dat/page.tsx` |
| C6 | Admin → Link: không nhập được `https://…` khi chặn tên miền | Ô "Tên miền" chỉ nhận dạng `casino.com` | Nhận cả link đầy đủ: tự tách tên miền (`https://www.casino.com/abc` → `casino.com`, bỏ `www.`), hiện trước "Sẽ chặn: casino.com". Backend cũng chuẩn hoá như vậy (gọi API trực tiếp vẫn đúng) | FE `admin/link`; BE link (chuẩn hoá tên miền) |
| C5 | Admin → Người dùng: cột Danh tính hiện "—"; bộ lọc còn "Người chia sẻ link" | "—" khi chưa có hồ sơ CCCD. Chia sẻ link đã là **chức năng của mọi tài khoản**, không còn là vai trò | Cột Danh tính ghi chữ: "Không cần" (chỉ là labeler), "Chưa gửi giấy tờ" (người thuê chưa gửi), "Chờ duyệt" / "Đã xác minh" / "Bị từ chối". Bỏ `sharer` khỏi danh sách vai trò (cả bộ lọc người dùng, chọn đối tượng thông báo, hồ sơ) | FE `lib/labels.ts`, `admin/nguoi-dung`, `admin/thong-bao` |

### Nhóm B — Lời lẽ và màn tạo dự án (người thuê)

Nguyên tắc chung: người thuê hiểu **một dự án là một bộ câu hỏi giao cho nhiều người làm; mỗi câu chọn nhãn hoặc tự gõ câu trả lời**.
Họ chỉ quan tâm *bài toán cần gán nhãn* và *tiền thưởng* — không cần biết cách chấm.

| # | Góp ý | Cách sửa | Đụng tới |
|---|---|---|---|
| C7 | Bỏ câu "Trang làm bài có tour hướng dẫn… không cần viết hướng dẫn riêng"; bỏ chữ "mẫu" | Bỏ câu đó. Rà **mọi chữ người thuê nhìn thấy** (~70 chỗ trong màn dự án): "mẫu" → "câu" / "câu hỏi"; "tập nhãn" → "cách trả lời"; "labeler" → "người làm" | FE `components/project/*`, trang dự án của người thuê, tour tạo dự án |
| C8 | Người thuê không cần biết / chỉnh cách chấm **[đã chốt — 2.2]** | Bỏ khỏi màn người thuê: ô "Ngưỡng khớp", "Lệch cho phép", "Ngưỡng đạt t", "Lấp suất trống", mọi đoạn giải thích cách chấm (so đa số, IoU…). Các thông số này thành **setting chung** ở admin — xem 2.2 | FE schema-editor, config-tab, param-help, tool-guide, publish-checklist; BE project + quality (đọc từ setting) |
| C9 | Hướng dẫn soạn tập nhãn → tab Các loại công cụ: bỏ "Chấm:", thay bằng loại dự án dùng được | Mỗi công cụ ghi "Dùng cho dự án: Ảnh · Video" (lấy từ bảng công cụ theo loại dữ liệu đang có) thay dòng "Chấm" | FE `tool-guide.tsx` |
| C10 | Bỏ công cụ "Quan hệ giữa đoạn" | Bỏ khỏi danh sách chọn, hướng dẫn, bài học tour, trường "Công cụ đoạn gốc". Backend: không cho **tạo mới** dự án dùng công cụ này (lỗi rõ ràng); dự án seed đang dùng thì đổi seed. Bỏ setting ngưỡng của nó, bỏ nhánh gộp trong quality | FE labels, schema-editor, tool-guide, tool-lessons; BE `shared/labeling` (RelationTool), quality `gop.py`, catalog setting, seed |
| C14 | Màn câu bị báo lỗi (dự án đang chạy): bỏ tên người báo, gom theo câu; câu bị loại thì bỏ khỏi file kết quả | Xem 2.5 | FE `reports-tab.tsx`; BE project (`BaoLoiService`, `AnnotationService.KetQuaCuaDuAnAsync`) |
| C18 | Bỏ tự loại câu khi đủ người báo (`task.report_auto_exclude`) | Chỉ **người thuê** quyết định loại câu. Bỏ setting, bỏ nhánh tự loại trong `BaoLoiService`, bỏ câu "Đủ số người báo thì câu tự bị loại" trên giao diện | BE project, catalog setting, FE |

### Nhóm C — Admin

| # | Góp ý | Cách sửa | Đụng tới |
|---|---|---|---|
| C11 | Mẫu bài toán: mã (code) không cho nhập, hệ thống tự sinh | Bỏ ô "Mã (code)" khỏi form. Backend sinh mã từ tên (bỏ dấu, nối gạch: "Phân loại cảm xúc" → `phan-loai-cam-xuc`, trùng thì thêm `-2`). Sửa mẫu không đổi mã | FE `admin/mau`; BE admin (VanHanhDtos / service mẫu) |
| C12 | Bỏ màn Đối soát tiền khỏi admin; đối soát lệch thì mail cho dev | Bỏ trang `admin/doi-soat`, mục menu, thẻ đối soát ở Tổng quan admin. Ledger: lần đối soát **vẫn lệch sau khi chép lại** (hiện chỉ log Error) → phát cảnh báo kỹ thuật như DLQ → notification gửi email tới `ops.alert_email` (đã có sẵn đường này). Nhắc lại tối đa mỗi ngày một lần cho cùng một ngày lệch | FE admin; BE ledger (`DoiSoatSoCaiService`), contracts, notification (consumer cảnh báo) |
| C13 | Màn chi rút tiền: cột trạng thái tài khoản; nút "Không chuyển được" → "Không chuyển", bấm thì hoàn tiền cho người rút **[đã chốt — 2.3]** | Thêm cột **"Trạng thái"**: "Đang hoạt động" / **"Bị khoá"** (đỏ, rê chuột xem lý do khoá). Đổi chữ nút → **"Không chuyển"**, hộp thoại: "Không chuyển — hoàn {số tiền} về ví người rút" + ô lý do (người rút thấy lý do trong thông báo). Hiện tại bấm nút này **đã** hoàn tiền về ví (ledger nhận `payout.failed` → trả lại ví khả dụng, notification báo người rút) — giữ nguyên, chỉ đổi chữ và nói rõ việc hoàn tiền ngay trên nút / hộp thoại | FE `admin/chi-tien`; BE identity (view) + payment (ghép trạng thái) |
| C17 | Lệnh rút đã duyệt mà lâu chưa chuyển: **bắn thông báo cho admin**, không đưa vào "Việc cần xử lý tay" | Hiện tại: quá `ledger.stuck_payout_after` (24 giờ) → tạo việc "Lệnh rút tiền đã duyệt nhưng chưa được chuyển khoản" trong Việc cần xử lý tay | Ledger phát event `withdrawal.payout_overdue` (lệnh, số tiền, duyệt lúc) **một lần mỗi lệnh**; notification tạo **thông báo cho vai trò admin** (một dòng, mọi admin đọc chung — kiểu thông báo toàn hệ thống hiện có): "Lệnh rút 5.000.000 đ duyệt lúc 09:00 10/12 chưa chuyển — vào Chi tiền rút". Bấm thông báo → mở màn Chi tiền rút lọc đúng lệnh. Bỏ loại việc `rut_tien_treo` khỏi Việc cần xử lý tay | BE ledger (`DoiSoatSoCaiService.QuetTienTreoAsync`), contracts, notification; FE link thông báo |

### Nhóm F — Bỏ tính năng, sửa đồng bộ

| # | Góp ý | Hiện trạng (đã rà code) | Cách sửa |
|---|---|---|---|
| C19 | Trang Dự án đã thích: bỏ tim → dự án mất, nhưng quay lại chợ vẫn thấy tim; quay lại trang đã thích thì dự án hiện lại | Backend **đúng**: bỏ thích xoá ngay trong CSDL. Lỗi ở frontend: mỗi danh sách (chợ "Dành cho bạn", "Mới nhất", "Đã thích") được **giữ trong bộ nhớ tạm 5 phút**; thẻ chỉ đổi trạng thái tim của riêng nó, không báo cho các danh sách khác → quay lại thì thấy bản cũ | Thích / bỏ thích xong: sửa ngay trạng thái tim của dự án đó trong **mọi** danh sách đang giữ (chợ, tìm kiếm, chi tiết dự án); danh sách "Đã thích" bỏ hẳn dự án (bỏ thích) hoặc tải lại (thích) — FE `feed-card.tsx`, `luot-du-an.tsx`, trang tìm kiếm. E2E giao diện: bỏ tim ở Đã thích → sang chợ → tim tắt → về Đã thích → không còn |
| C20 | Bỏ **khiếu nại kết quả bài** và toàn bộ code liên quan | Labeler trượt được khiếu nại trong 3 ngày (`task.appeal_window`); admin phân xử; chấp nhận → nhãn vào kết quả + trả thưởng + tính lại uy tín. **Dự án chỉ Hoàn thành sau khi hết 3 ngày khiếu nại** và không còn khiếu nại mở — tiền ký quỹ còn thừa cũng chờ tới lúc đó mới hoàn người thuê | Xem 2.6 |
| C21 | Bỏ **báo cáo link vi phạm** và code liên quan | Khách bấm "Báo cáo link vi phạm" ở trang vượt link → đủ 3 IP → vào hàng đợi "Link bị báo cáo" của admin → vô hiệu hoá / bỏ qua | Xem 2.7 |

### Nhóm D — Luồng cổng link

| # | Góp ý | Hiện trạng | Cách sửa |
|---|---|---|---|
| C2 | Khách làm sai, làm bài khác đúng → phải ra **link đích ban đầu** | Bài và link **đã tách** sẵn: mỗi lần mở phiên, gate bốc ngẫu nhiên một dự án + bộ câu (người khác vượt cùng link cũng nhận bộ khác). Chỗ sai nằm ở **xử lý trượt**: trượt thì khoá *link này* với IP đó (`link_da_truot`) và đưa khách sang **link của người chia sẻ khác** → đạt ở đó thì ra đích của link kia | Xem 2.1 |

### Nhóm E — Duyệt dự án (người thuê ↔ admin)

| # | Góp ý | Hiện trạng | Cách sửa |
|---|---|---|---|
| C15 | Admin từ chối → dự án về **Nháp** | Từ chối → **Đã huỷ** (đóng hẳn) + hoàn ký quỹ; người thuê phải tạo dự án mới từ đầu | Từ chối → **Nháp** kèm lý do (hiện to ở đầu trang dự án: "Admin từ chối: …, sửa rồi gửi duyệt lại") + hoàn ký quỹ. Xem 2.4 |
| C16 | Người thuê được huỷ khi đang **Chờ admin duyệt**, huỷ xong về **Nháp** để sửa | Người thuê bấm huỷ lúc chờ duyệt → **Đã huỷ** (đóng hẳn) | Nút **"Huỷ gửi duyệt"** ở trạng thái Chờ duyệt → về **Nháp** + hoàn ký quỹ, sửa xong publish lại. Nút "Huỷ dự án" (đóng hẳn) vẫn giữ ở trạng thái Nháp. Xem 2.4 |

## 2. Quyết định đã chốt

### 2.1. C2 — bài là bài, link là link

Luật mới: **mỗi lần vượt = một bài mới bốc ngẫu nhiên; link chỉ quyết định đích đến và ai được trả tiền.**

Ví dụ: khách mở link của chị A (đích: bài báo X).

1. Mở phiên → bài 1 (bốc ngẫu nhiên, có thể của dự án P hoặc Q). Trả lời sai câu kiểm tra → "Chưa đạt — làm bài khác".
2. Bấm làm bài khác → **vẫn link của chị A**, bài 2 bốc ngẫu nhiên mới (khác bài 1). Đạt → mở **bài báo X**, chị A nhận tiền.
3. Người khác mở cùng link chị A → nhận bài riêng của họ, không liên quan bài của khách trên.

Giữ nguyên luật chống phá đã có: trượt đủ `gate.max_fails_before_block` lần (mặc định 3) thì chặn IP trong `gate.block_duration`;
đạt cùng link cùng IP trong `gate.ip_dedupe_window` thì vẫn mở đích nhưng không trả tiền lần nữa.

Sửa:
- gate: bỏ khoá link theo IP khi trượt và bỏ chọn link khác (`ChonLinkKhacAsync`, `NextLinkCode/Url`, mã `link_da_truot`); trượt chỉ tăng đếm lần trượt của IP. Phiên mới luôn bốc bài mới; không phát lại câu vừa làm ở phiên trước (nhớ id câu của phiên trượt gần nhất theo IP, TTL bằng thời gian chặn) để khách không gặp lại đúng bài cũ.
- FE `/g/[code]`: trượt → "Chưa đạt — còn N lần thử" + nút "Làm bài khác" (mở phiên mới cùng link); hết lượt → thông báo bị chặn tạm.
- E2E `e2e_p2.py`: đổi các kiểm tra "link_da_truot" / chuyển link sang: trượt → phiên mới cùng link, bộ câu khác → đạt → đích ban đầu, tiền về đúng người chia sẻ ban đầu; trượt 3 lần → chặn.
- `kien-truc-backend.md` mục 3.53 + mục mới ghi luật này.

### 2.2. C8 — thông số chấm chuyển về admin

| Thông số | Hiện tại | Đề xuất |
|---|---|---|
| Ngưỡng khớp theo công cụ (khung, đa giác…) | Setting chung `labeling.threshold.*` **đã có**; người thuê được ghi đè từng công cụ | Bỏ ghi đè ở màn người thuê; backend **bỏ qua** `matchThreshold` trong tập nhãn (dự án cũ có giá trị cũng không dùng) |
| Lệch cho phép (công cụ số) | Người thuê nhập | Thành setting chung `labeling.number_tolerance_percent` (lệch cho phép = % khoảng Nhỏ nhất–Lớn nhất), vì "lệch 1" chỉ có nghĩa khi biết khoảng |
| Ngưỡng đạt t (%) | Người thuê chọn trong [min, max] admin đặt | Một setting `project.pass_threshold_percent` cho mọi dự án; bỏ ô ở màn tạo dự án |
| Lấp suất trống | Người thuê bật / chọn % | Một setting chung (bật / % tối thiểu) |

Chốt: bỏ hẳn khỏi màn người thuê. Hệ quả: dự án đang chạy giữ con số đã chốt lúc publish (đã ghi trong dự án) — chỉ dự án publish sau mới dùng
setting mới, để không đổi luật giữa chừng với người đã nộp bài.

### 2.3. C13 — trạng thái khoá tài khoản ở màn chi

Chốt: identity mở VIEW `v_user_status` (id, đã khoá, lý do) + role chỉ đọc cho payment (đúng quy tắc 3.32); payment ghép vào
danh sách lệnh chi theo trang → cột "Đang hoạt động" / "Bị khoá", thêm bộ lọc "chỉ tài khoản bị khoá". Nút "Không chuyển" giữ đúng
luồng hoàn tiền hiện có (tiền về ví khả dụng của người rút ngay khi bấm).

### 2.4. C15 + C16 — từ chối / huỷ gửi duyệt quay về Nháp

**Chỗ phải sửa kỹ: tiền ký quỹ.** Ledger hiện coi mỗi dự án chỉ ký quỹ **một lần trong đời** (một dòng ký quỹ theo mã dự án, mã giao
dịch `escrow:{dự án}` / `refund:{dự án}`). Nếu chỉ đổi trạng thái về Nháp rồi người thuê publish lại thì ledger thấy "đã ký quỹ từ
trước — bỏ qua" → dự án kẹt ở **Chờ ký quỹ** mãi. Vì vậy:

| Bước | Sửa |
|---|---|
| Đếm lần gửi duyệt | Dự án có số **lần gửi duyệt** (1, 2, 3…); mỗi lần publish tăng 1, kèm trong event yêu cầu ký quỹ |
| Ledger | Ký quỹ theo (dự án, lần gửi): mã giao dịch `escrow:{dự án}:{lần}`, `refund:{dự án}:{lần}`; bảng ký quỹ thêm cột lần gửi, chỉ **một** ký quỹ đang giữ mỗi dự án. Event đến lại cùng lần → bỏ qua như cũ; lần mới → giữ tiền mới |
| Về Nháp | Event mới `project.returned_to_draft` (dự án, lần gửi, lý do, ai làm: admin từ chối / người thuê huỷ) → ledger trả ký quỹ của đúng lần đó về ví khả dụng. Không dùng `project.cancelled` vì các nơi khác (reco, gate, tìm kiếm, thông báo) hiểu nó là "đóng hẳn" |
| Người thuê | Thông báo + email "Dự án bị từ chối: {lý do} — đã về Nháp, tiền ký quỹ đã hoàn" (từ chối); huỷ thì chỉ toast |
| Quá hạn chờ duyệt | Worker tự huỷ khi quá hạn chờ duyệt cũng chuyển về **Nháp** + hoàn ký quỹ (cùng luật, người thuê sửa rồi gửi lại được) |
| Admin | Hộp thoại từ chối đổi chữ: "Từ chối — dự án về Nháp để người thuê sửa" |

Kiểm thử: unit domain (Chờ duyệt → Nháp hai đường; publish lại tăng lần gửi), unit ledger (ký quỹ lần 2 sau khi trả lần 1; event lặp
không giữ tiền hai lần), E2E: publish → từ chối → về Nháp, ví hoàn đủ → sửa → publish lại → ký quỹ lần 2 → duyệt → chạy; người thuê
huỷ gửi duyệt → Nháp, ví hoàn đủ.

### 2.5. C14 + C18 — màn câu bị báo lỗi

Ví dụ: dự án 200 câu, 4 người báo câu số 17 ("ảnh hỏng" ×3, "câu hỏi không rõ" ×1), 1 người báo câu số 52.

| Trước | Sau |
|---|---|
| Mỗi báo cáo một dòng: tên người báo, lý do, số báo cáo, lúc, trạng thái → câu 17 chiếm 4 dòng | **Mỗi câu một dòng**: xem trước câu (chữ / ảnh thu nhỏ / đoạn âm thanh, video — dùng lại khung xem trước của trang làm bài), **số lượt báo**, lý do gộp ("Ảnh hỏng ×3 · Câu hỏi không rõ ×1"), báo gần nhất lúc, trạng thái. **Không có tên người báo** |
| Xử lý từng báo cáo | Xử lý **cả câu**: "Không sao" (đóng mọi báo của câu) / "Loại câu" |
| Câu đủ 3 người báo tự bị loại | Bỏ (C18) — chỉ người thuê loại |

Dòng tóm tắt trên bảng: "5 lượt báo trên 2 câu". Sắp xếp: câu chưa xử lý trước, nhiều lượt báo trước. Phân trang theo câu.

**Lỗi phát hiện khi rà:** câu đã bị loại **vẫn nằm trong file kết quả** — phần chấm đã bỏ câu đó, nhưng bước gộp kết quả
(`AnnotationService.KetQuaCuaDuAnAsync`) lấy mọi câu có nhãn mà không lọc câu đã loại. Sửa: bỏ câu đã loại khỏi kết quả và mọi định
dạng xuất; dấu vân tay kết quả đổi theo nên file cũ tự được tạo lại. E2E: báo + loại câu → kết thúc dự án → file JSON / CSV không có câu đó.

Backend: API danh sách gom theo câu (một truy vấn `GROUP BY sample_id` có chỉ mục theo dự án + trạng thái), API xử lý theo câu
`POST /tasks/projects/{dự án}/samples/{câu}/reports/resolve {"action": "dismiss|exclude"}`; response không còn id người báo.

### 2.6. C20 — bỏ khiếu nại kết quả bài

**Đổi luật nghiệp vụ:** chấm xong là **chốt luôn** — dự án sang Hoàn thành ngay, tiền ký quỹ còn thừa hoàn người thuê ngay (không chờ 3
ngày). Labeler trượt không còn đường khiếu nại; kết quả chấm là cuối cùng.

Ví dụ: dự án chấm xong lúc 10:00 ngày 1. Trước: Hoàn thành + hoàn tiền thừa lúc 10:00 ngày 4. Sau: Hoàn thành + hoàn tiền thừa ngay sau
khi chấm.

Phạm vi bỏ (đã rà):

| Nơi | Bỏ |
|---|---|
| project | API khiếu nại (labeler) + hàng đợi / phân xử (admin); trường khiếu nại trên bài (`appeal_state`, `appealed_at`, `appeal_resolved_at`, nội dung); mốc hạn khiếu nại trên đợt thu (`AppealDeadline`) → chốt ngay trong cùng bước nhận kết quả chấm; worker chốt dự án theo hạn khiếu nại; nhánh "khiếu nại được chấp nhận" khi tính nhãn vào kết quả và thống kê labeler; số liệu `appeals_opened` cho thống kê admin; chỉ mục `ix_attempts_khieu_nai`. Migration (CSDL chỉ có seed → drop + seed lại) |
| contracts | `attempt.appeal_opened`, `attempt.appeal_resolved` |
| ledger | consumer trả thưởng khi khiếu nại được chấp nhận |
| identity | consumer tính lại cấp độ / uy tín sau khiếu nại |
| notification | consumer + loại thông báo kết quả khiếu nại |
| admin | ô "khiếu nại mới" ở thống kê ngày / tổng quan |
| quality | trường `appeal_state` đọc từ project |
| setting | `task.appeal_window` |
| FE | trang admin Khiếu nại + mục menu; nút / trạng thái khiếu nại ở trang bài làm, Việc của tôi, tab Tổng quan dự án; mã lỗi, nhãn, kiểu dữ liệu |
| Test | unit domain / notification liên quan; e2e `e2e_cau_tra_loi_mo.py`, `e2e_dlq_tung_case.py` (case khiếu nại), mọi e2e đang chờ hết hạn khiếu nại mới thấy Hoàn thành |
| Tài liệu | `kien-truc-backend.md` (luồng thu bài → chấm → chốt), `co-so-du-lieu-va-api.md`, CATALOG sự kiện |

### 2.7. C21 — bỏ báo cáo link vi phạm

Bỏ: nút "Báo cáo link vi phạm" ở trang vượt link; API `POST /links/r/{mã}/report`; bảng báo cáo link, bộ đếm báo cáo và cờ "cần kiểm duyệt"
trên link; API bỏ qua báo cáo; event `link.review_requested` / `link.review_dismissed`; setting `link.report_review_threshold`; tab
"Link bị báo cáo" ở admin; phần e2e tương ứng (`e2e_p2.py`, `e2e_hang_doi_duyet.py`).

Giữ: **chặn tên miền** (chặn là vô hiệu hoá ngay mọi link tới tên miền đó) và tab **giới thiệu nghi lạm dụng**. Đề xuất giữ thêm khả năng
admin **vô hiệu hoá một link cụ thể** (ô tìm theo mã link ở màn Kiểm duyệt link → nút Vô hiệu hoá): không còn hàng đợi báo cáo thì đây là
cách duy nhất chặn một link xấu mà không chặn cả tên miền (ví dụ link tới một trang lừa đảo trên tên miền dùng chung như `sites.google.com`).

## 3. Thứ tự làm

```
Nhóm A (C1, C3, C4, C5, C6, C19)  ─► Bỏ tính năng (C20, C21, C18)  ─► Nhóm C (C11, C12, C13, C17)
  ─► Nhóm B (C7, C9, C10, C14, rồi C8)  ─► C15 + C16  ─► C2
```

Nhóm A là lỗi, sửa trước. Bỏ tính năng làm sớm để các mục sau không phải sửa code sắp bỏ (C14 sau C18, màn admin sau C20 / C21). C8, C15 + C16, C2 đổi luật nghiệp vụ (C15 + C16 đụng tiền ký quỹ) nên làm sau, mỗi mục kèm E2E riêng. Mỗi nhóm xong: tsc + eslint (FE),
`dotnet build` + unit (BE), e2e liên quan (`e2e_p2.py` cho C2, e2e duyệt dự án cho C15 + C16, e2e tạo dự án / chấm cho C8 và C10, `e2e_settings.py` cho setting mới),
chạy lại `tests/ui/ra_soat_giao_dien.py`, cuối đợt hồi quy đầy đủ chạy một mình rồi drop + seed lại.

## 4. Song song: đo tải G3

Đo nền (1 bản mỗi dịch vụ) đã chạy xong, kết quả ở `experiments/tai/ket-qua/nen-1-ban/bang.md`; setting đo tải đã trả về giá trị gốc.
Còn lại của G3: đo trần broker, đo 3 bản, phân tích. Đợt sửa giao diện này chạy trên stack demo nên **không chạy song song** với đo tải.
