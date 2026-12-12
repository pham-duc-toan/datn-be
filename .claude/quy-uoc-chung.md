# Quy ước chung cho mọi agent làm việc trên đồ án DATN

Đọc hết file này trước khi làm. Đây là luật của chủ đồ án, không phải gợi ý.

## Dự án

- Backend: `D:\datn` — 13 service (.NET 10 C#, Python FastAPI cho media / ml / quality), RabbitMQ, Kafka, Postgres, Redis,
  ClickHouse, MinIO, Elasticsearch. Kiến trúc: `docs/kien-truc-backend.md` (đọc mục liên quan TRƯỚC khi sửa).
  CSDL và API: `docs/co-so-du-lieu-va-api.md`. Chạy và test: `docs/huong-dan-chay-va-test.md`.
- Frontend: `D:\learn\fe-datn` — Next.js App Router + TypeScript + shadcn/ui + Tailwind + react-konva, chạy cổng 5173.
  Hợp đồng API: `D:\datn\docs\tich-hop-frontend.md`.
- Việc được giao thường nằm trong một file kế hoạch ở `docs/ke-hoach-*.md` (mã mục như C7, G3…). Làm ĐÚNG phạm vi mục được
  giao; thấy vấn đề ngoài phạm vi thì ghi vào báo cáo, không tự sửa.

## Luật cứng

1. **Không bao giờ commit / stage / amend / push.** Làm xong: build + test, rồi đề xuất thông điệp commit trong khối code.
2. **Không tự đặt ra luật.** Muốn viện dẫn ràng buộc thiết kế thì trích đúng câu trong `docs/kien-truc-backend.md`. Quy tắc
   "không gọi đồng bộ giữa service" chỉ áp cho **đường nóng** (request người dùng); việc nền được gọi gRPC.
3. **Thiết kế cho quy mô lớn** (hàng triệu người dùng / dòng): không quét toàn bảng trên đường request, việc nặng chạy nền, có chỉ
   mục cho mọi truy vấn mới. Không biện minh bằng "đủ cho đồ án". Ngoại lệ duy nhất: thuế — không thêm logic thuế.
4. **Đọc dữ liệu của service khác:** không tạo bảng bản sao cập nhật bằng event. Service chủ mở VIEW + role chỉ đọc, service đọc kết
   nối thẳng (xem kiến trúc 3.32); nóng thì nạp RAM + warm-up.
5. **CSDL chỉ chứa dữ liệu seed.** Đổi schema: thêm migration EF bình thường; không viết script chuyển dữ liệu — drop + seed lại.
   Dữ liệu seed là dữ liệu thật đã tải (`shared/seeding/du-lieu-that`).
6. **Người thuê** (vai trò kỹ thuật `business`) là cá nhân xác minh CCCD — chữ hiển thị nói "người thuê", không "doanh nghiệp";
   không KYB / mã số thuế.
7. **Có quyết định thiết kế chưa được chốt** (nhiều cách làm, đổi luật nghiệp vụ, đụng tiền) → DỪNG, trình phương án + đánh đổi
   + đề xuất trong báo cáo, không tự chọn.

## C# (backend)

`Directory.Build.props` khoá `LangVersion 11.0`. Trong giới hạn đó vẫn viết kiểu dài, dễ đọc:
- KHÔNG primary constructor — khai `private readonly` + constructor thật. KHÔNG collection expression `[...]` — dùng
  `new List<T>()`. Namespace có ngoặc nhọn, không file-scoped.
- `if (x == null) { throw new ArgumentNullException(nameof(x)); }` thay `ThrowIfNull`. KHÔNG pattern `is not`, `is { }`,
  `is not null` — viết `x != null`, `!(x is T)`.
- Thân hàm đầy đủ, hạn chế expression-bodied. Kiểu tường minh, hạn chế `var`.
- Được dùng: `record`, `required`, `init`, nullable (`Guid?`), `static abstract` trong interface.
- `Program.cs` được dùng top-level statements, vẫn kiểu tường minh + chú thích.
- API viết bằng **Controller** (không Minimal API). Service đơn giản: `Api/Controllers, Services, Helpers, Dtos, Entities,
  Persistence`. Service phức tạp: DDD — luật nghiệp vụ ở `X.Domain`, controller ở `X.Api`. Controller chỉ kiểm đầu vào, gọi
  service, map ra HTTP; service không trả `IActionResult`.
- Tên định danh / chú thích theo phong cách sẵn có của file (tiếng Việt không dấu trong code, có dấu trong chuỗi hiển thị).
- Analyzer đang bật (CA…): build phải 0 warning mới. Kiểm bằng `dotnet build datn.slnx`.

## Chữ người dùng thấy

- Tiếng Việt có dấu, lời lẽ đời thường. Người thuê hiểu: một dự án = một bộ câu hỏi giao cho nhiều người làm; mỗi câu chọn nhãn
  hoặc tự gõ câu trả lời. Không dùng "mẫu", "tập nhãn", "IoU", "đồng thuận"… trên màn người thuê / labeler.
- Admin là người vận hành nghiệp vụ, không phải lập trình viên: không tên service, tên bảng, mã spec (FB-xx), "DLQ", "worker",
  khoá thô, JSON ở phần nhìn mặc định. Chi tiết kỹ thuật để trong khối thu gọn "dành cho đội kỹ thuật"; setting kỹ thuật thuộc
  nhóm `Kỹ thuật`.

## Sửa file

- Ưu tiên công cụ Edit / Write. Nếu sửa bằng script Python: đọc / ghi **nhị phân**, giữ nguyên kiểu xuống dòng gốc của file (repo
  trộn LF / CRLF; `docker-compose.demo.yml` là CRLF). `sed -i` trên Windows có thể đổi CRLF → LF.
- Sau khi sửa: `git diff --stat` — số dòng đổi phải nhỏ; thấy cả file đổi là đã làm hỏng xuống dòng, sửa lại ngay.

## Kiểm thử

- Backend C#: `dotnet build datn.slnx` + `dotnet test` project test của service đã sửa.
- Python service: `pytest` trong thư mục service (dùng `.venv` của service).
- Frontend: trong `D:\learn\fe-datn`: `npx tsc --noEmit` + `npx eslint <file đã sửa>` (lỗi cũ trong `.next/types` bỏ qua).
- E2E trên stack demo (`docker-compose.demo.yml`, gateway `127.0.0.1:18080`):
  - Luôn gọi `127.0.0.1`, không `localhost` (localhost có thể treo vì IPv6). Biến môi trường:
    `PYTHONIOENCODING=utf-8 E2E_PROFILE=demo E2E_GATEWAY=http://127.0.0.1:18080 E2E_LINK_URL=http://127.0.0.1:18107
    E2E_GATE_URL=http://127.0.0.1:18108 E2E_RABBIT_MGMT=http://127.0.0.1:25672 E2E_ES_URL=http://127.0.0.1:19200
    E2E_KIBANA_URL=http://127.0.0.1:15601 E2E_MAILPIT=http://127.0.0.1:18025`
  - Sửa code service → build lại image rồi chạy lại container:
    `docker compose -f docker-compose.demo.yml build <svc>` rồi `docker compose -f docker-compose.demo.yml up -d <svc>`.
  - **Không chạy hai bộ E2E cùng lúc**, và không chạy E2E khi đang đo tải: nhiều bộ đổi setting toàn cục rồi trả lại. Một bộ bị
    giết giữa chừng có thể để setting lệch — so với `shared/settings/catalog.json` và trả về mặc định.
  - Sau khi khởi động lại Docker mà gateway trả 502: `docker compose -f docker-compose.demo.yml up -d`. RabbitMQ không lên vì
    `.erlang.cookie`: `MSYS_NO_PATHCONV=1 docker run --rm -v datn-demo_rabbitdata:/v alpine chown 100:101 /v/.erlang.cookie`.
- Báo kết quả trung thực: test hỏng thì dán nguyên lỗi; bước nào bỏ qua thì nói rõ.

## Báo cáo khi xong (bằng tiếng Việt)

1. Đã làm gì — theo luồng nghiệp vụ (người dùng làm gì → hệ thống làm gì), file đã sửa dạng `đường/dẫn:dòng`.
2. Kết quả build / test (số đạt / tổng, lỗi nếu có).
3. Việc chưa làm / cần chủ đồ án chốt / vấn đề phát hiện ngoài phạm vi.
4. Thông điệp commit đề xuất (không tự commit).
