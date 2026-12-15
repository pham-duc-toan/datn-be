# Kế hoạch: trợ lý trò chuyện (chatbot) cho người thuê, labeler, admin

> Lập 15/12/2026, sửa cùng ngày (bỏ ml-svc, thêm ngữ cảnh trang + công cụ mở trang). Theo dõi trạng thái ở `docs/tiep-tuc-cong-viec.md`
> bước 9; file này giữ thiết kế + hợp đồng API + chia việc. Làm xong giai đoạn nào thì đánh dấu ở bảng mục 8 và ghi kết quả ngắn.

## 1. Quyết định đã chốt (không hỏi lại)

| # | Câu hỏi | Chốt |
|---|---|---|
| Q1 | Trợ lý làm gì | Trả lời câu hỏi về **nghiệp vụ của đúng vai** người hỏi, **gọi API GET** hợp với vai đó để lấy số liệu của chính họ, và **đưa người dùng tới trang cần**. Việc cần POST / PATCH / DELETE thì trợ lý không làm, chỉ hiện thẻ dẫn tới trang đó để người dùng tự làm |
| Q2 | Mô hình | **Miễn phí, chạy trên máy:** Ollama + `qwen3.5:4b`. Báo cáo ghi: triển khai thật chọn model lớn hơn trên máy chủ GPU (vd vLLM) — chỉ đổi `Llm:BaseUrl` / `Llm:Model`, cùng API chuẩn OpenAI `/v1/chat/completions` |
| Q3 | Ngôn ngữ dịch vụ | **.NET**, kiểu đơn giản: Controllers / Services / Helpers (giống link-svc, notification-svc) |
| Q4 | Hiện câu trả lời | **Trả cả câu một lần** (không stream). FE hiện "Đang trả lời…" trong lúc chờ |
| Q5 | Lịch sử | **Lưu 30 ngày** theo setting `assistant.retention_days`, worker dọn theo lô như notification-svc |
| Q6 | Kiến thức nghiệp vụ | **Không dùng ml-svc** (không nhúng vector, không lưu gì thêm ở ml). Kiến thức là **file kiến thức theo vai + theo trang** nằm trong assistant-svc, nạp vào RAM lúc khởi động |
| Q8 | Kho lịch sử | **PostgreSQL riêng, bảng `messages` chia phân vùng theo ngày** (UTC). Xoá cũ = bỏ nguyên phân vùng quá hạn, không xoá từng dòng. Đã so với ClickHouse: ngang nhau ở xoá theo phân vùng, nhưng ClickHouse không có transaction / UNIQUE / cập nhật có điều kiện (giữ lượt, chống gửi trùng), ghét nhiều lần ghi nhỏ, và phải thêm một ClickHouse mới — không chọn |
| Q9 | Câu đầu chậm | **Nạp model trước:** worker của assistant-svc nạp model lúc khởi động và nhắc lại mỗi 10 phút (`keep_alive` 30 phút). Tắt stack thì sau 30 phút Ollama tự nhả RAM |
| Q7 | Ngữ cảnh | **Ưu tiên trang người dùng đang đứng.** FE gửi đường dẫn trang (kèm tab / bộ lọc trên URL); assistant-svc đưa kiến thức của trang đó + dữ liệu đối tượng đang mở vào lời dặn. Vd admin đứng ở "Cài đặt hệ thống" hỏi "cái này để làm gì?" → trợ lý hiểu là hỏi về setting, ưu tiên công cụ đọc setting |

## 2. Luồng nghiệp vụ một câu hỏi

1. **Người dùng mở khung "Trợ lý"** (nút tròn góc dưới phải, mọi trang trong nhóm `(app)` của FE) và gõ câu hỏi. FE gửi
   `POST /assistant/conversations/{id}/messages` kèm `clientMessageId` (UUID FE tự sinh), `page` = đường dẫn + query của trang đang mở
   (vd `/admin/cai-dat?group=Cổng link`, `/du-an/3f2…?tab=thanh-vien`) và token đăng nhập như mọi API khác.
2. **Gateway** chuyển tới assistant-svc (route `/assistant/{everything}`, bắt buộc Bearer, chờ tối đa 90 giây).
3. **Kiểm chủ:** cuộc trò chuyện không phải của người gọi → 404. `clientMessageId` trùng `conversations.last_client_message_id` và
   đã có câu trả lời → trả lại cặp tin đã lưu, không gọi model.
4. **Giữ lượt:** `UPDATE conversations SET busy_until = now + 90 s WHERE id = … AND (busy_until IS NULL OR busy_until < now)`.
   0 dòng → 409 `dang_tra_loi`. Đúng khi chạy nhiều bản (kiểu hạn thuê 3.77), không giữ transaction trong lúc chờ model.
5. **Dựng ngữ cảnh trang** (mục 3.2):
   - khớp `page` với danh sách trang **của vai đó** → lấy mục kiến thức của trang (trang này để làm gì, luật nghiệp vụ, các tab, câu hỏi hay gặp);
   - trang có mã đối tượng (vd `/du-an/{id}`, `/cho/{id}`, `/bai-lam/{id}`) → gọi API GET của đối tượng đó **bằng token người dùng** lấy vài
     trường (tên, trạng thái…). Không xem được (403 / 404) thì bỏ qua, không báo lỗi;
   - trang không thuộc vai đó hoặc không khớp → chỉ dùng phần tổng quan của vai.
6. **Gọi model** với lời dặn hệ thống gồm:
   - vai + tổng quan nghiệp vụ của vai;
   - **trang đang đứng + kiến thức trang + đối tượng đang mở** (ghi rõ: câu hỏi mơ hồ thì hiểu theo trang này);
   - ngày hôm nay;
   - quy tắc trả lời: tiếng Việt, ngắn, không bịa số liệu, việc cần thay đổi dữ liệu thì dùng `mo_trang`; với admin thêm luật ngôn ngữ nghiệp vụ.

   Kèm theo là 6 tin gần nhất và danh sách công cụ **của vai đó** (mục 4). Tắt suy nghĩ (`reasoning_effort: "none"`).
7. **Model gọi công cụ** → assistant-svc kiểm tham số theo lược đồ (kiểu, enum, khoảng); sai thì trả lỗi cho model sửa **một lần**.
   - Công cụ đọc gọi API GET có sẵn của dịch vụ chủ **bằng chính token người dùng**. Vì vậy chống BOLA (3.8) giữ nguyên.
   - Kết quả lọc theo **danh sách trường được phép** (bỏ email, SĐT, số CCCD, mã nội bộ), tối đa 10 dòng.
   - Tối đa **3 vòng** công cụ.
8. **Thẻ hành động** có hai nguồn, đều chỉ là đường dẫn nội bộ đã kiểm:
   - model gọi `mo_trang(trang, du_an?)`: `trang` là enum các trang của vai, backend dựng `href` thật;
   - backend tự thêm theo công cụ đọc đã dùng (vd đã gọi `xem_don_rut` → "Mở trang rút tiền" `/vi?tab=rut-tien`).

   Trùng `href` thì gộp, tối đa 3 thẻ.
9. **Lưu câu trả lời** (chữ + thẻ + tên công cụ đã gọi; **không** lưu dữ liệu công cụ trả về), xoá `busy_until`, cập nhật `last_message_at`.
10. **Model không trả lời được** (Ollama tắt, quá 75 giây) → 503 `tro_ly_ban`, xoá `busy_until`. Câu hỏi đã lưu; FE gửi lại cùng
    `clientMessageId` thì chỉ sinh lại câu trả lời.

**Ghi chú luật kiến trúc.** Luật 2 (`kien-truc-backend.md` dòng 13): "Không gọi HTTP đồng bộ giữa các service trong đường nóng". Trợ lý
không nằm trên đường nóng nghiệp vụ nào (không phải mở bài, nộp bài hay ghi sổ cái). Nó gọi đúng API công khai của **chủ dữ liệu** bằng
token người dùng, giống FE gọi. Lập luận này ghi vào kiến trúc 3.80, cùng kiểu ngoại lệ có kiểm soát ở dòng 294.

## 3. assistant-svc

| Mục | Giá trị |
|---|---|
| Thư mục | `services/assistant/Crowd.Assistant.Api` + `Crowd.Assistant.Tests` (thêm vào `datn.slnx`) |
| Cổng | `8113`, ops `/metrics` + `/health/*` qua `MapCrowdOps` như dịch vụ khác |
| CSDL | Container mới `db-assistant` (Postgres, cùng mẫu `db-link`), `assistant_db` / `assistant_user`, `Maximum Pool Size=10`. Mật khẩu `DB_ASSISTANT_PASSWORD` thêm vào `deploy/tao_env.py` |
| Gọi model | `Llm__BaseUrl: http://host.docker.internal:11434/v1`, `Llm__Model: qwen3.5:4b`, `Llm__TimeoutSeconds: 75` (cấu hình hạ tầng, không phải setting admin). **75 giây là hạn TỔNG cho cả một câu** (mọi lần gọi model + gọi công cụ cộng lại), không phải hạn từng lần gọi: mỗi lần gọi model / dịch vụ chủ chỉ được phần thời gian còn lại. Hạn tổng phải nhỏ hơn hạn giữ lượt 90 s (`HoiThoaiService.ThoiHanGiuLuot`) và `Timeout` 90 s của route gateway; nếu không, lượt hết hạn giữa chừng và một câu khác có thể chen vào cùng cuộc |
| Gọi dịch vụ chủ | `HttpClient` có tên cho từng dịch vụ, địa chỉ theo biến `InternalApi__<Ten>Url` như link-svc (vd `http://identity:8101`). Gọi thẳng dịch vụ, không vòng qua gateway; chuyển nguyên header `Authorization` |
| Xác thực | `AddCrowdJwtAuthentication(cfg)`; vai lấy từ claim role (`business` / `labeler` / `admin`) |
| Setting | `AddCrowdSettings(cfg, "assistant-svc")`, key mới ở `shared/settings/catalog.json`, nhóm "Trợ lý" |
| Gateway | `ocelot.json`: `/assistant/{everything}` → `assistant:8113`, `AuthenticationProviderKeys: ["Bearer"]`, `QoSOptions.TimeoutValue: 90000` |
| Không phụ thuộc | ml-svc, RabbitMQ, Redis — dịch vụ chỉ cần Postgres của mình + Ollama + API GET của dịch vụ chủ |

### 3.1. Bảng

```
conversations(id uuid PK, user_id uuid, role text, title text NULL, created_at timestamptz, last_message_at timestamptz,
              last_seq int NOT NULL DEFAULT 0,
              busy_until timestamptz NULL,
              last_client_message_id uuid NULL,      -- chống gửi trùng (mỗi cuộc chỉ xử lý một câu một lúc → một cột là đủ)
              last_question_seq int NULL,            -- seq của câu hỏi ứng với last_client_message_id
              last_reply_seq int NULL)               -- NULL = câu hỏi đó chưa có câu trả lời (lần trước 503) → gửi lại thì sinh lại
  INDEX (user_id, last_message_at DESC, id)          -- danh sách của tôi, phân trang keyset
  INDEX (last_message_at)                            -- worker dọn cuộc trò chuyện hết hạn

messages(id uuid, conversation_id uuid, seq int, sender text CHECK IN ('user','assistant'),
         text text, page text NULL, actions jsonb NULL, tools_used text[] NULL, created_at timestamptz NOT NULL)
  PARTITION BY RANGE (created_at)                    -- mỗi ngày UTC một phân vùng: messages_pYYYYMMDD
  PRIMARY KEY (id, created_at)                       -- khoá của bảng chia phân vùng phải chứa cột phân vùng
  INDEX (conversation_id, seq)                       -- tạo trên bảng cha → mỗi phân vùng có chỉ mục riêng
```

- **Không có khoá ngoại** từ `messages` sang `conversations` (bỏ phân vùng không phải kiểm khoá ngoại; xoá cuộc trò chuyện thì xoá tin bằng
  `DELETE … WHERE conversation_id = …` trong cùng transaction).
- **`seq` duy nhất trong một cuộc** nhờ giữ lượt: chỉ một yêu cầu được ghi vào một cuộc tại một lúc, `last_seq` tăng trong cùng transaction
  ghi tin. Không cần UNIQUE xuyên phân vùng.
- **EF Core không tự tạo bảng chia phân vùng:** migration tạo `messages` bằng `migrationBuilder.Sql(...)` (bảng cha + chỉ mục), entity
  vẫn map bình thường (`HasKey(x => new { x.Id, x.CreatedAt })`). Phân vùng theo ngày do worker tạo (mục 3.4), không nằm trong migration.
- **Không có phân vùng DEFAULT:** tin rơi vào đó sẽ không bao giờ được dọn bằng cách bỏ phân vùng. Thay vào đó luôn tạo sẵn phân vùng
  trước 3 ngày, và tạo ngay lúc khởi động trước khi mở cổng HTTP.
- `title` = câu hỏi đầu tiên cắt 60 ký tự, không gọi model.
- **Hệ quả cần biết:** xoá theo **tuổi từng tin**. Cuộc trò chuyện kéo dài hơn 30 ngày sẽ mất các tin đầu; danh sách tin vẫn đúng vì
  phân trang theo `seq`.

### 3.2. File kiến thức (thay cho câu hỏi thường gặp + vector)

`services/assistant/Crowd.Assistant.Api/KienThuc/{business,labeler,admin}.json` được copy vào image và nạp vào RAM một lần lúc khởi động.
Sai cấu trúc thì dừng khởi động, báo rõ file và dòng.

```json
{
  "vai": "admin",
  "tongQuan": "Admin vận hành nền tảng: duyệt dự án, xác minh danh tính, duyệt và chi tiền rút, …",
  "trang": [
    {
      "ma": "cai_dat",                       // giá trị enum của mo_trang / xem_huong_dan_trang
      "duongDan": "/admin/cai-dat",          // mẫu khớp; có thể có {id}, vd "/du-an/{id}"
      "ten": "Cài đặt hệ thống",
      "noiDung": "Trang này chỉnh các thông số vận hành … Mỗi thông số có khoảng cho phép … Đổi xong áp cho …",
      "tab": { "lich-su": "Lịch sử thay đổi của từng thông số …" },
      "doiTuong": null,                      // hoặc { "api": "GET /projects/{id}", "truong": ["title","status"] }
      "congCuUuTien": ["xem_cai_dat"],
      "cauHoiMau": ["Thông số này dùng để làm gì?", "Ai đổi thông số này gần nhất?"]
    }
  ]
}
```

- **Nội dung soạn từ nguồn thật:**
  - nghiệp vụ: `docs/kien-truc-backend.md`, `docs/vi-du-luong-du-an.md`, `docs/huong-dan-chay-va-test.md`;
  - tên trang, tab: `src/lib/nav.ts` + các `page.tsx` của FE;
  - setting: tên + đơn vị ở `shared/settings/catalog.json`.

  Mỗi `noiDung` khoảng 80–200 từ, viết bằng lời người dùng (không tên dịch vụ / hàng đợi / bảng).
- **Danh sách trang của vai** = các mục `NAV` + `ACCOUNT_NAV` của vai đó trong `nav.ts`, thêm các trang chi tiết (`/du-an/{id}`,
  `/cho/{id}`, `/bai-lam/{id}`…). Trang không có trong file của vai thì `mo_trang` không dẫn tới được.
- **Khớp trang:** so đường dẫn (bỏ query) với `duongDan`, mẫu dài nhất thắng. Tab lấy từ `?tab=`; bộ lọc khác trên query (vd `group`)
  đưa nguyên văn vào lời dặn ("đang lọc nhóm: Cổng link").
- **Ngữ cảnh đưa vào mỗi lần gọi** = `tongQuan` của vai + mục của trang đang đứng (kèm tab đang mở). Trang khác thì model tự lấy qua
  `xem_huong_dan_trang`. Vì vậy lời dặn luôn nhỏ, vừa ngữ cảnh 8192 token.

### 3.3. Setting mới (`catalog.json`, nhóm "Trợ lý")

| Key | Tên hiện cho admin | Mặc định | Khoảng |
|---|---|---|---|
| `assistant.retention_days` | Giữ lịch sử trò chuyện | 30 ngày | 1–365 |
| `assistant.cleanup_interval` | Chu kỳ dọn lịch sử cũ | theo mẫu `notification.cleanup_interval` | như mẫu |

### 3.4. Worker phân vùng + dọn

`PhanVungWorker`, cách chờ theo setting chép mẫu `services/notification/Crowd.Notification.Api/Workers/RetentionWorker.cs`
(`ChoTheoSetting.ChoAsync(..., assistant.cleanup_interval)`). Mỗi lượt chạy dưới `pg_try_advisory_xact_lock` (nhiều bản chỉ một bản làm,
bản khác bỏ lượt):
1. **Tạo trước:** `CREATE TABLE IF NOT EXISTS messages_pYYYYMMDD PARTITION OF messages FOR VALUES FROM ('ngày 00:00 UTC') TO ('ngày sau 00:00 UTC')`
   cho hôm nay → hôm nay + 3.
2. **Bỏ phân vùng quá hạn:** đọc danh sách phân vùng con của `messages` (`pg_inherits`), phân vùng nào có ngày < (hôm nay UTC −
   `assistant.retention_days`) thì `DROP TABLE`. Chỉ đụng tên đúng mẫu `messages_p` + 8 chữ số.
3. **Dọn cuộc trò chuyện hết hạn:** `DELETE FROM conversations WHERE id IN (SELECT id … WHERE last_message_at < mốc LIMIT n FOR UPDATE SKIP LOCKED)`
   lặp tới khi hết (tin của chúng đã nằm trong các phân vùng vừa bỏ).

Lúc khởi động, trước khi mở cổng HTTP, chạy bước 1 một lần (cùng chỗ migration, dưới khoá tư vấn khởi động như 3.77). Số liệu:
`assistant_partitions_created_total`, `assistant_partitions_dropped_total`. Tạo phân vùng thất bại → log Error (ghi tin vào ngày chưa có
phân vùng sẽ lỗi, nên đây là lỗi phải thấy ngay).

### 3.5. Nạp model trước (Q9)

`NapModelWorker` (giai đoạn 2):
- Lúc khởi động và mỗi 10 phút gửi `POST {gốc Ollama}/api/generate` với body `{ "model": Llm:Model, "keep_alive": "30m" }` (không có `prompt` → Ollama
  chỉ nạp model). Gốc Ollama = `Llm:BaseUrl` bỏ đuôi `/v1`.
- Lỗi thì log Warning, lần sau thử lại. **Không** chặn khởi động, **không** làm `/health/ready` đỏ (model chưa sẵn chỉ làm câu hỏi trả 503).
- Có cấu hình `Llm:WarmUp` (mặc định `true`) để tắt khi chạy unit test / môi trường không có model.

### 3.6. Số liệu Prometheus

| Số liệu | Nhãn / ghi chú |
|---|---|
| `assistant_replies_total{role,outcome}` | ok / loi_model / het_gio / dang_tra_loi |
| `assistant_llm_seconds` | histogram mỗi lần gọi model |
| `assistant_tool_calls_total{tool,outcome}` | ok / tham_so_sai / loi_dich_vu |
| `assistant_page_context_total{role,matched}` | trang có khớp file kiến thức không, để biết trang nào còn thiếu |

Thêm một ô vào bảng Grafana "Dịch vụ" có sẵn; không thêm luật cảnh báo.

## 4. Công cụ theo vai

Mỗi vai có hai công cụ chung, cộng các công cụ đọc riêng (tối đa 9 công cụ một vai, để model 4B chọn đúng).

**Công cụ chung:**
- `xem_huong_dan_trang(trang)` — `trang` là enum mã trang của vai; trả `noiDung` + tab của trang đó.
- `mo_trang(trang, du_an?, tab?)` — tạo thẻ hành động. Dùng khi người dùng muốn **làm** việc gì: tạo, sửa, duyệt, rút, nạp, chặn…

Tham số `du_an` là **tên hoặc một phần tên**. assistant-svc đổi sang mã bằng danh sách dự án mà người gọi xem được (model không chép GUID).
Khớp 0 → báo "không thấy dự án tên …"; khớp nhiều → trả danh sách tên để model hỏi lại. Người dùng đang đứng ở trang một dự án mà không
nói tên → dùng dự án đó.

**Labeler**

| Công cụ đọc | API | Trường giữ lại | Thẻ tự thêm |
|---|---|---|---|
| `xem_so_du` | `GET /ledger/me/balance` | số dư khả dụng, đang chờ | `/vi` |
| `xem_thu_nhap(khoang: hom_nay\|tuan_nay\|thang_nay)` | `GET /ledger/me/earnings` | tổng tiền, số bài | `/vi` |
| `xem_don_rut` | `GET /ledger/withdrawals/mine` | số tiền, trạng thái, ngày | `/vi?tab=rut-tien` |
| `xem_bai_lam(trang_thai?)` | `GET /annotations/mine` | tên dự án, trạng thái, điểm, ngày | `/viec-cua-toi` |
| `xem_cap_do` | `GET /me/level` | cấp, điểm, mốc tiếp theo | `/cap-do` |
| `tim_du_an(tu_khoa?, thuong_toi_thieu?, so_cau_toi_da?)` | `GET /projects/search` | tên, thưởng/câu, số câu, hạn | `/cho/{id}` (tối đa 3) |
| `xem_yeu_cau_tham_gia` | `GET /projects/join-requests/mine` | tên dự án, trạng thái | `/viec-cua-toi` |

**Người thuê** (`business`)

| Công cụ đọc | API | Trường giữ lại | Thẻ tự thêm |
|---|---|---|---|
| `xem_du_an_cua_toi(trang_thai?)` | `GET /projects` | tên, trạng thái, ngày tạo | `/du-an/{id}` |
| `xem_tien_do(du_an)` | `GET /tasks/projects/{id}/progress` | đã xong / tổng, đang chấm | `/du-an/{id}` |
| `xem_san_sang(du_an)` | `GET /projects/{id}/readiness` | các mục còn thiếu để gửi duyệt | `/du-an/{id}` |
| `xem_chi_phi_du_an(du_an)` | `GET /ledger/projects/{id}/cost` | ký quỹ, đã chi, còn lại | `/chi-tieu` |
| `xem_chi_tieu(khoang: thang_nay\|12_thang)` | `GET /ledger/me/spending/summary` / `monthly` | tổng theo tháng | `/chi-tieu` |
| `xem_yeu_cau_tham_gia(du_an)` | `GET /projects/{id}/join-requests` | số yêu cầu chờ, ngày cũ nhất (không tên / email người xin) | `/du-an/{id}?tab=thanh-vien` |
| `xem_so_du` | `GET /ledger/me/balance` | số dư | `/vi` |

**Admin** — chỉ trả **số đếm + thời gian chờ lâu nhất**, không trả danh sách người (dữ liệu cá nhân nằm ở màn duyệt). Lời lẽ theo luật
"admin nói ngôn ngữ nghiệp vụ".

| Công cụ đọc | API | Trường giữ lại | Thẻ tự thêm |
|---|---|---|---|
| `xem_tong_quan` | `GET /admin/stats/overview` | các số tổng quan | `/admin` |
| `xem_du_an_cho_duyet` | `GET /projects/pending-approval` | số dự án, chờ lâu nhất | `/admin/du-an` |
| `xem_rut_tien_cho_duyet` | `GET /ledger/admin/withdrawals` | số lệnh, tổng tiền, chờ lâu nhất | `/admin/rut-tien` |
| `xem_xac_minh_cho_duyet` | `GET /users/admin/identity-verifications` | số hồ sơ, chờ lâu nhất | `/admin/xac-minh` |
| `xem_nap_tien_cho_xu_ly` | `GET /payments/admin/deposits` | số giao dịch, tổng tiền | `/admin/nap-tien` |
| `xem_cai_dat(nhom?, ten?)` | `GET /admin/settings?group=` (+ `GET /admin/settings/{key}/history` khi hỏi lịch sử một thông số) | tên hiện, giá trị, đơn vị, khoảng, lần đổi gần nhất (không key thô) | `/admin/cai-dat` |
| `xem_doi_soat` | `GET /ledger/admin/reconciliation` | lệch hay khớp, số tiền lệch | `/admin/chi-tien` |

Query string chính xác của từng API (tên tham số, phân trang) đọc ở controller tương ứng khi làm. Bảng trên chỉ chốt **API nào** và
**trường nào được giữ**. Mỗi công cụ đọc gắn sẵn vai được phép. Model có lỡ gọi tên công cụ của vai khác thì backend trả "không có công cụ
này", không gọi API.

## 5. Hợp đồng API cho FE (FE làm song song từ giai đoạn 1)

| Method | Đường dẫn | Vào | Ra |
|---|---|---|---|
| POST | `/assistant/conversations` | — | 201 `{ id, title: null, createdAt }` |
| GET | `/assistant/conversations?cursor=&limit=20` | | `{ items: [{ id, title, lastMessageAt }], nextCursor }` |
| GET | `/assistant/conversations/{id}/messages?beforeSeq=&limit=30` | | `{ items: [Message], hasMore }` (cũ → mới) |
| POST | `/assistant/conversations/{id}/messages` | `{ clientMessageId, text (1–1000 ký tự), page }` | 200 `{ question: Message, reply: Message }` |
| DELETE | `/assistant/conversations/{id}` | | 204 |
| GET | `/assistant/suggestions?page=` | | `{ items: [string] }` — `cauHoiMau` của trang đang đứng (không khớp → của trang tổng quan vai) |

- `Message = { id, seq, sender: "user"|"assistant", text, actions: [{ label, href }], createdAt }`.
- `page` = `pathname + search` của FE (vd `/admin/cai-dat?group=Cổng%20link`). Chỉ nhận chuỗi bắt đầu bằng `/`, tối đa 300 ký tự.
- Lỗi theo dạng chung như các dịch vụ khác: 400 `cau_hoi_rong` / `cau_hoi_qua_dai`, 404 `khong_tim_thay`, 409 `dang_tra_loi`,
  503 `tro_ly_ban`.

## 6. Frontend (`D:\learn\fe-datn`)

- **Vị trí:** nút tròn góc dưới phải trong `src/app/(app)/layout.tsx` (cả ba vai). **Không** đặt trong `(work)` (màn làm bài, có khung
  bảo vệ) và `(public)`.
- **Khung:** bấm nút mở `Sheet` (shadcn) bên phải.
  - Đầu khung: nút "Cuộc trò chuyện mới" + danh sách cuộc cũ (tiêu đề + thời gian, xoá được).
  - Thân: các tin.
  - Dưới: ô nhập (Enter gửi, Shift+Enter xuống dòng).
- **Gửi `page`:** mỗi lần gửi lấy `pathname + search` hiện tại (`usePathname` + `useSearchParams`). Khung vẫn mở khi chuyển trang, nên câu
  sau luôn mang trang mới.
- **Câu hỏi mẫu:** cuộc trò chuyện trống thì hiện câu hỏi mẫu từ `/assistant/suggestions?page=…`, bấm là gửi. Đổi trang thì tải lại.
- **Đang chờ:** tin "Đang trả lời…", khoá ô nhập. 409 / 503 hiện đúng chữ ở mục 5, nút "Gửi lại" dùng lại `clientMessageId` cũ.
- **Thẻ hành động:** nút `Link` của Next. **Chỉ nhận `href` bắt đầu bằng `/`** (không mở link ngoài). Bấm thì chuyển trang, khung giữ
  nguyên để hỏi tiếp.
- **Hiện chữ model:** văn bản thuần (giữ xuống dòng, gạch đầu dòng `-`); không render HTML / markdown tuỳ ý.
- **Gọi API:** qua `src/lib/api.ts`; kiểu dữ liệu thêm vào `src/lib/types.ts`.
- **Chữ giao diện:** tiêu đề khung "Trợ lý", không thêm đoạn mô tả (luật "FE không chữ giải thích").

## 7. Kiểm thử

**Unit** (`Crowd.Assistant.Tests`, model giả bằng `HttpMessageHandler` trả lời theo kịch bản):
- mỗi vai chỉ thấy đúng bộ công cụ và enum trang của mình; gọi tên công cụ vai khác → bị từ chối, không gọi API;
- khớp trang:
  - `/admin/cai-dat?group=X` → mục `cai_dat` + "đang lọc nhóm X";
  - `/du-an/{id}?tab=thanh-vien` → mục chi tiết dự án + tab + tên dự án từ API giả;
  - trang lạ → chỉ tổng quan;
  - labeler gửi `page=/admin/...` → không nạp kiến thức admin;
- lời dặn gửi model chứa kiến thức trang đang đứng, không chứa trang khác;
- `mo_trang`: dựng `href` đúng; trang ngoài enum → lỗi tham số; dự án theo tên 0 / 1 / nhiều kết quả; không nói tên khi đang đứng ở trang dự án → dùng dự án đó;
- tham số sai → trả lỗi cho model đúng một lần, lần hai sai thì dừng;
- danh sách trường được phép: kết quả giả có `email`, `phone`, `cccd` → không lọt vào tin gửi model;
- token người dùng được chuyển nguyên sang dịch vụ chủ;
- giữ lượt `busy_until` (hai yêu cầu cùng lúc → một cái 409; hết hạn thì nhận lại được); `clientMessageId` trùng không gọi model lần
  hai, trùng mà lần trước chưa có câu trả lời thì sinh lại không ghi thêm câu hỏi;
- phân vùng (Postgres thật bằng Testcontainers như các dịch vụ khác, hoặc tách hàm tính tên / ngày để test thuần): tạo đủ hôm nay → +3,
  chạy hai lần không lỗi; bỏ đúng phân vùng quá hạn theo `assistant.retention_days`, không đụng bảng tên lạ; dọn cuộc trò chuyện hết hạn;
- file kiến thức sai cấu trúc → khởi động báo lỗi rõ.

**E2E** `tests/e2e/e2e_tro_ly.py` (chạy một mình, có Ollama), đăng ký vào `chay_hoi_quy.py`:
- phần chắc chắn:
  - tạo / liệt kê / xoá cuộc trò chuyện; người B đọc cuộc của A → 404;
  - gửi trùng `clientMessageId`; gửi trong lúc đang trả lời → 409;
  - `/assistant/suggestions?page=/admin/cai-dat` trả câu hỏi mẫu của trang cài đặt;
  - đổi `assistant.retention_days` rồi chạy dọn;
- phần có model:
  - labeler hỏi "Số dư của tôi bao nhiêu?" → `tools_used` có `xem_so_du`, có thẻ `/vi`;
  - labeler hỏi "Tôi muốn rút tiền" → có thẻ `/vi?tab=rut-tien`, **không** có lời gọi API ghi nào (đếm request ghi ở sổ cái trước / sau);
  - admin đứng ở `/admin/cai-dat` hỏi "trang này chỉnh được gì?" → trả lời nhắc tới thông số / cài đặt.

**Đánh giá chất lượng** (cho báo cáo) `experiments/tro-ly/danh_gia.py`: 30 câu (10 mỗi vai, một nửa có `page` để thử ngữ cảnh trang)
kèm công cụ / trang mong đợi. Đo:
- tỉ lệ chọn đúng công cụ;
- tỉ lệ tham số đúng;
- tỉ lệ dẫn đúng trang;
- thời gian trả lời trung vị / p95.

Ghi vào `experiments/tro-ly/ket-qua.md`.

## 8. Giai đoạn + chia việc

| GĐ | Việc | Ai | Phụ thuộc | Trạng thái |
|---|---|---|---|---|
| 0 | Ollama: biến User `OLLAMA_CONTEXT_LENGTH=8192`, `OLLAMA_KEEP_ALIVE=30m`, khởi động lại Ollama. Đo VRAM. Thử gọi Ollama **từ trong container** qua `host.docker.internal:11434`; không được thì `OLLAMA_HOST=0.0.0.0` | phiên chính | — | **Xong 15/12**: biến đã đặt; ngữ cảnh 8192 → model 3,9 GB (52 % CPU / 48 % GPU), VRAM 2.529 / 4.096 MiB; container gọi được `host.docker.internal:11434/v1/models` khi Ollama vẫn nghe `127.0.0.1` (không cần mở `0.0.0.0`); lượt có công cụ 5–7 s, ~9 token/s |
| 1 | Khung assistant-svc: project + slnx, bảng + migration (`messages` chia phân vùng), `db-assistant` + compose + `tao_env.py`, route gateway, 2 setting, `PhanVungWorker`, controller hội thoại (chưa gọi model: trả câu cố định), giữ lượt + chống gửi trùng, số liệu | `datn-backend` | — | **Xong 15/12**: `services/assistant` (Api + Tests, cổng 8113), migration `KhoiTao` (bảng `messages` chia phân vùng bằng SQL), `QuanLyPhanVung` + `PhanVungWorker`, controller 6 đường dẫn, giữ lượt + chống gửi trùng, `ITraLoi` (bản tạm `TraLoiTam`), 2 setting, route gateway (`Timeout` 90 giây thay cho QoSOptions), compose + `tao_env.py` + Prometheus. Unit 31/31 (có Postgres thật), gateway 33/33, admin 53/53; thử qua gateway trên stack demo đạt (tạo, gửi, gửi trùng, 400/404/401, liệt kê, xoá, phân vùng 15–18/12) |
| 2 | Vòng hội thoại: client model, `NapModelWorker`, nạp + khớp file kiến thức, dựng ngữ cảnh trang, vòng công cụ ≤ 3, kiểm tham số, công cụ mục 4 + lọc trường + đổi tên dự án, `mo_trang` + thẻ tự thêm, giữ lượt, gửi lại, 503, `/assistant/suggestions` | `datn-backend` | 1 | **Xong 15/12**: `Services/{LlmClient,HanTong,TroLyService,LoiDan,NguCanhTrang,DichVuChu}.cs`, `Workers/NapModelWorker.cs`, `CongCu/*` (2 công cụ chung + 7 công cụ riêng mỗi vai, ≤ 9), `KienThuc/{KienThucStore,KhopTrang}.cs`. Một hạn tổng 75 giây cho cả câu (model + dịch vụ chủ); vòng công cụ ≤ 3 rồi gọi lần cuối không kèm công cụ; sai tham số trả lại model đúng một lần. Thêm so với kế hoạch: (1) nhắc model gọi `mo_trang` đúng một lần khi người dùng muốn làm việc / model hứa "nút bên dưới" mà chưa có nút (model 4B hay chỉ hướng dẫn bằng chữ); (2) `xem_bai_lam` dùng `/tasks/me/attempts` (có tên dự án) thay `/annotations/mine`; (3) `tab` của `mo_trang` là enum gộp mọi tab, kèm bảng trang → tab. Test 131 đạt (có Postgres thật), chạy thử Ollama thật xem báo cáo của agent |
| 3 | Soạn 3 file kiến thức (mọi trang của 3 vai, mục 3.2) | `datn-backend` (cùng agent GĐ 2) | 1 | **Xong 15/12**: `services/assistant/Crowd.Assistant.Api/KienThuc/{business,labeler,admin}.json` — người thuê 12 trang, labeler 19 trang, admin 20 trang (menu + trang chi tiết + tài khoản + thông báo); mỗi trang có nội dung, tab thật của FE, 1–3 câu hỏi mẫu; trang dự án / bài làm có `doiTuong` đọc bằng token người dùng. Sai cấu trúc → dừng khởi động, báo file + dòng |
| 4 | FE khung trò chuyện (mục 6) | `datn-frontend` | hợp đồng mục 5 (song song GĐ 2–3) | **Xong 15/12**: `src/components/tro-ly/` (tro-ly, khung-tin, o-nhap, danh-sach-cuoc, van-ban) gắn vào `(app)/layout.tsx`; kiểu ở `types.ts`, 8 mã lỗi ở `errors.ts`. tsc + eslint sạch; chạy thử 3 vai trên stack demo + thử 503 / gửi lại / thẻ hành động bằng giả lập. Chưa thử với câu trả lời thật (chờ GĐ 2) |
| 5 | E2E `e2e_tro_ly.py` + đánh giá 30 câu | `datn-kiem-thu` | 2, 3, 4 | **Xong 15/12**: `tests/e2e/e2e_tro_ly.py` 80/80 (đã đăng ký trong `chay_hoi_quy.py` sau `lich_su_request`; chạy cả hồi quy chưa làm). Giao diện thật (Edge headless trên `npm run dev`, `bao-cao/nguon-sinh/chup_tro_ly.py`) 24/24: mỗi vai bấm thẻ → URL đổi, khung vẫn mở, câu sau mang `page` mới; ảnh `bao-cao/anh-giao-dien/ss30..ss32_tro_ly_*.png`. Đánh giá 30 câu (`experiments/tro-ly/`), **sau khi sửa 6 lỗi chất lượng 15/12** (trước → sau): công cụ đúng 27/30 (90 %) → 29/30 (97 %), thẻ đúng 21/23 (91 %) → 23/23 (100 %), số liệu khớp 8/8 → 8/8, câu còn ký hiệu markdown 13/30 → 0/30, trung vị 7,2 s → 12,2 s / p95 16,2 s → 27,4 s, 0 câu 503; E2E `e2e_tro_ly.py` vẫn 80/80, unit test `Crowd.Assistant.Tests` 163 đạt. Mô hình 4B ngẫu nhiên: các lần chạy trung gian cho 28 – 30/30. Còn lại: A10 (hỏi "khoá tài khoản thì sao") đôi khi vẫn gọi `mo_trang`; xem `experiments/tro-ly/ket-qua.md` mục "Mẫu sai" và bảng so sánh trước / sau |
| 6 | Tài liệu: kiến trúc 3.80 (thiết kế + lập luận luật 2), `tich-hop-frontend.md` (API), `co-so-du-lieu-va-api.md` (bảng), báo cáo (mục trợ lý + hình kiến trúc thêm assistant-svc + "triển khai thật dùng model lớn hơn" + số đánh giá GĐ 5 + ảnh khung trò chuyện) | phiên chính | 5 | **Xong 16/12**: tài liệu 3.80 / API / CSDL / FE mục 23; báo cáo: 1.3, mục 2.9 lý thuyết LLM (gọi công cụ, tri thức theo trang thay RAG, Ollama / vLLM, tài liệu [46]–[54]), 3.1 yêu cầu + use case, 3.2 phân rã + bảng dịch vụ, 3.3.2 CSDL assistant, 3.3.4 e) sơ đồ tuần tự Hỏi trợ lý (h3_29c), thẻ dịch vụ, 3.4.6 ảnh ss30–ss32, 3.4.8 Bảng đánh giá 30 câu, kết luận (kết quả / hạn chế / hướng phát triển vLLM); số dịch vụ compose 14, Helm giữ 13; PDF 151 trang, không `??` / `Error!` |

- GĐ 1–3 cùng một dịch vụ → giao **cùng một agent** nối tiếp. Tối đa 2 agent cùng lúc (backend + frontend).
- **Chạy thử:** Docker 14 GB (`~/.wslconfig`), dừng cụm kind (`docker stop datn-control-plane datn-worker datn-worker2`), stack demo +
  Ollama trên Windows. Không đo cụm k8s cùng lúc.
- assistant-svc **chưa** đưa vào chart Helm (`deploy/k8s`). Làm sau nếu cần; model vẫn ở ngoài cụm.
