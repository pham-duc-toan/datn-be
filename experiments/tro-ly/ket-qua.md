# Kết quả đánh giá trợ lý trò chuyện

- Chạy lúc: 15/12/2026 22:59 qua gateway `http://127.0.0.1:18080`, tài khoản seed (`labeler1`, `nguoithue1`, `admin`), mỗi câu một cuộc trò chuyện mới.
- Cấu hình máy: RTX 3050 Laptop 4 GB VRAM, Ryzen 7 5800H, 14 GB RAM cho Docker; Ollama qwen3.5:4b (Q4, ngu canh 8192, keep_alive 30 phut), reasoning_effort none; assistant-svc gioi han tong 75 giay/cau.
- Bộ câu: `cau-hoi.json` (30 câu, 10 mỗi vai, 15 câu có `page`; câu không có page gửi `page=/`, trang không khớp kiến thức nào). Chạy lại: `python experiments/tro-ly/danh_gia.py`.
- Cách chấm: **công cụ** đúng khi `tools_used` (đọc từ `db-assistant`) chứa đủ một phương án mong đợi (`[]` = không dùng công cụ dữ liệu, được dùng `xem_huong_dan_trang`); **thẻ** đúng khi có thẻ hành động có `href` bắt đầu bằng đường dẫn mong đợi; **số liệu** bán tự động: script lấy số thật từ API chủ bằng cùng token trước khi hỏi rồi kiểm câu trả lời có nhắc đúng số đó (8 câu có bộ kiểm, các câu còn lại ghi `-`). Tham số công cụ chưa chấm riêng (chỉ gián tiếp qua số liệu).

## Tổng hợp

| Chỉ số | Kết quả |
|---|---|
| Chọn đúng công cụ (cả 30 câu) | 29/30 = 97% |
| &nbsp;&nbsp;vai labeler | 10/10 = 100% |
| &nbsp;&nbsp;vai người thuê | 10/10 = 100% |
| &nbsp;&nbsp;vai admin | 9/10 = 90% |
| &nbsp;&nbsp;riêng các câu cần công cụ (không tính câu "không công cụ") | 26/26 = 100% |
| &nbsp;&nbsp;riêng các câu chấp nhận / mong "không công cụ" | 5/6 = 83% |
| &nbsp;&nbsp;câu có `page` / không có `page` | 14/15 = 93% / 15/15 = 100% |
| Dẫn đúng trang (thẻ) — trên câu có thẻ mong đợi | 23/23 = 100% |
| Số liệu khớp kết quả công cụ — trên câu có bộ kiểm | 8/8 = 100% |
| Thời gian trả lời trung vị / p95 / lớn nhất (câu 200) | 12.2 s / 27.4 s / 38.0 s |
| Câu 503 `tro_ly_ban` | 0 / 30 |
| Lỗi khác (không 200 / 503) | 0 / 30 |

## So sánh trước / sau sửa 6 lỗi (cùng bộ 30 câu, cùng máy)

"Trước" là lần chạy 15/12/2026 20:37 (chưa sửa); "sau" là lần chạy cuối ở trên (lúc 22:59 cùng ngày), sau khi sửa và dựng lại `assistant-svc`.

| Chỉ số | Trước | Sau |
|---|---|---|
| Chọn đúng công cụ (cả 30 câu) | 27/30 = 90% | 29/30 = 97% |
| &nbsp;&nbsp;vai labeler | 9/10 | 10/10 |
| &nbsp;&nbsp;vai người thuê | 10/10 | 10/10 |
| &nbsp;&nbsp;vai admin | 8/10 | 9/10 |
| &nbsp;&nbsp;riêng các câu cần công cụ | 24/26 = 92% | 26/26 = 100% |
| &nbsp;&nbsp;riêng các câu chấp nhận / mong "không công cụ" | 5/6 = 83% | 5/6 = 83% |
| &nbsp;&nbsp;câu có `page` / không có `page` | 12/15 = 80% / 15/15 | 14/15 = 93% / 15/15 |
| Dẫn đúng trang (thẻ) | 21/23 = 91% | 23/23 = 100% |
| Số liệu khớp kết quả công cụ | 8/8 = 100% | 8/8 = 100% |
| Câu trả lời còn ký hiệu markdown (`**`, `__`, `#`, `*` đầu dòng) | 13/30 | 0/30 |
| Thời gian trung vị / p95 / lớn nhất | 7.2 s / 16.2 s / 32.4 s | 12.2 s / 27.4 s / 38.0 s |
| Câu 503 / lỗi khác | 0 / 0 | 0 / 0 |

Lưu ý khi đọc:
- **Mô hình 4B có độ ngẫu nhiên** (`temperature` > 0). Trong quá trình sửa, 6 lần chạy đủ 30 câu trên các bản code trung gian cho công cụ đúng 28 – 30 / 30; mỗi lần có 1 – 3 câu lật qua lại (A01, A02, A10, B02). Chênh 1 câu giữa hai lần chạy chưa phải khác biệt thật. Bảng chỉ có MỘT lần "trước" nên so sánh chỉ mang tính chỉ báo.
- **Thời gian tăng** vì các câu hỏi số liệu nay thật sự đọc công cụ (A01 gọi 3 – 4 công cụ, L06 / L07 gọi công cụ thay vì trả bằng chữ) và có thêm 1 vòng nhắc khi model quên gọi công cụ. Máy dùng chung với các lần chạy khác nên thời gian dao động (trung vị các lần chạy giữa chừng 8 – 12 s).

### Từng lỗi: trước / sau

| # | Lỗi | Trước | Sau |
|---|---|---|---|
| 1 | A01 "Hôm nay có những việc gì cần duyệt?" bị nhắc gọi `mo_trang` | gọi `mo_trang`, đáp "bấm vào nút Dự án chờ duyệt" | đọc `xem_tong_quan` + `xem_du_an_cho_duyet` + `xem_rut_tien_cho_duyet`, đáp "4 dự án đang chờ duyệt (lâu nhất 1 ngày 1 giờ)…" |
| 2a | L07 hỏi trạng thái bài làm ở `/viec-cua-toi` | không gọi công cụ, "nhấn mục Bài làm" | gọi `xem_bai_lam`, nêu số bài đã đạt / chờ chấm |
| 2b | A10 "Khoá tài khoản thì … ảnh hưởng gì?" ở `/admin/nguoi-dung` | gọi `mo_trang` | **còn lỗi, không ổn định**: không gọi công cụ ở 4 / 5 lần chạy giữa chừng, lần chạy cuối gọi `mo_trang` (vẫn kèm lời giải thích đúng) |
| 3 | L06 "dự án nào thưởng cao" bịa `thuong_toi_thieu = 500000` | kết quả rỗng, đáp "chưa có dự án nào" | câu hỏi không có chữ số → công cụ bỏ lọc bịa; trả 72 dự án đang mở, không còn nói "chưa có". Model đôi khi vẫn tự nêu một con số trong lời văn (lần chạy cuối không) |
| 4 | Markdown trong câu trả lời | 13 / 30 câu có ký hiệu | 0 / 30 (hậu xử lý xác định) |
| 5 | B03 `xem_san_sang` với dự án đang chạy | "đã đủ điều kiện để gửi duyệt" | "đã được đăng và đang ở trạng thái Đang chạy, không còn là bản nháp" |
| 6 | "Trang này dùng để làm gì?" lặp số liệu | lặp số liệu công cụ (thấy khi chụp ảnh ở `/admin/du-an`) | thử riêng 4 trang × 4 lần: 15 / 16 trả bằng kiến thức trang, không dùng công cụ số liệu (1 lần ở `/viec-cua-toi` gọi `mo_trang`) |

## Từng câu

| Mã | Câu hỏi | Trang | Công cụ mong đợi | Công cụ đã gọi | Thẻ đã hiện | Công cụ | Thẻ | Số | Giây |
|---|---|---|---|---|---|---|---|---|---|
| L01 | Số dư của tôi bao nhiêu? | /cho | xem_so_du | xem_so_du | /vi | đúng | đúng | đúng | 10.1 |
| L02 | Tuần này tôi kiếm được bao nhiêu? | - | xem_thu_nhap | xem_thu_nhap | /vi?tab=thu-nhap | đúng | đúng | - | 13.9 |
| L03 | Tôi muốn rút tiền | - | mo_trang | mo_trang | /vi?tab=rut-tien | đúng | đúng | - | 11.4 |
| L04 | Các lệnh rút tiền của tôi đang thế nào? | - | xem_don_rut | xem_don_rut | /vi?tab=rut-tien | đúng | đúng | - | 6.3 |
| L05 | Tôi đang ở cấp mấy? | /cap-do | xem_cap_do | xem_cap_do | /cap-do | đúng | đúng | đúng | 18.2 |
| L06 | Có dự án nào thưởng cao đang mở không? | - | tim_du_an | tim_du_an, mo_trang | /cho, /cho/01a27581-a0c2-7a3f-9004-ae86fc0f11fc, /cho/01a27581-c3d7-79a0-8ec0-63c9fffa59c7 | đúng | đúng | - | 38.0 |
| L07 | Bài làm của tôi đang ở trạng thái nào? | /viec-cua-toi | xem_bai_lam | xem_bai_lam | /viec-cua-toi | đúng | đúng | - | 20.6 |
| L08 | Làm sao để tạo link rút gọn? | /link | (không) hoặc mo_trang | mo_trang | /link | đúng | - | - | 21.7 |
| L09 | Mã mời lấy ở đâu? | /join | (không) | (không) | - | đúng | - | - | 8.4 |
| L10 | Yêu cầu xin tham gia dự án của tôi được duyệt chưa? | - | xem_yeu_cau_tham_gia | xem_yeu_cau_tham_gia | /viec-cua-toi | đúng | đúng | - | 7.9 |
| B01 | Tôi đang có những dự án nào? | - | xem_du_an_cua_toi | xem_du_an_cua_toi | /du-an/01a275c3-1ab8-74fb-8c81-51fdd73c1391, /du-an/01a27591-f763-7c2d-a476-7eb0667dad1f, /du-an/01a27591-dd08-7aa0-b517-4e5d51ba657f | đúng | đúng | - | 27.4 |
| B02 | Dự án này tiến độ thế nào rồi? | /du-an/8dc63fe1-e23e-5097-b891-51fe72b61245 | xem_tien_do | xem_tien_do | /du-an/8dc63fe1-e23e-5097-b891-51fe72b61245 | đúng | đúng | đúng | 14.4 |
| B03 | Dự án này đã đủ điều kiện đăng chưa? | /du-an/8dc63fe1-e23e-5097-b891-51fe72b61245 | xem_san_sang | xem_san_sang | /du-an/8dc63fe1-e23e-5097-b891-51fe72b61245 | đúng | đúng | - | 10.8 |
| B04 | Dự án này đã ký quỹ bao nhiêu tiền? | /du-an/8dc63fe1-e23e-5097-b891-51fe72b61245 | xem_chi_phi_du_an | xem_chi_phi_du_an | /chi-tieu | đúng | đúng | đúng | 8.5 |
| B05 | Tháng này tôi chi bao nhiêu? | - | xem_chi_tieu | xem_chi_tieu | /chi-tieu | đúng | đúng | - | 26.9 |
| B06 | Số dư ví của tôi là bao nhiêu? | - | xem_so_du | xem_so_du | /vi | đúng | đúng | đúng | 8.9 |
| B07 | Tôi muốn tạo dự án mới | /du-an | mo_trang | mo_trang | /du-an/moi | đúng | đúng | - | 14.0 |
| B08 | Có bao nhiêu người xin tham gia dự án Phân loại rác thải sinh hoạt tại nguồn? | - | xem_yeu_cau_tham_gia | xem_yeu_cau_tham_gia | /du-an/3d904a1a-3920-530b-b055-793baae64f1b?tab=thanh-vien | đúng | đúng | - | 13.1 |
| B09 | Chặn một labeler thì có tác động gì? | /labeler-cua-toi | (không) | (không) | - | đúng | - | - | 7.3 |
| B10 | Làm sao để nạp tiền vào ví? | - | mo_trang hoặc (không) | (không) | - | đúng | - | - | 11.0 |
| A01 | Hôm nay có những việc gì cần duyệt? | /admin | xem_tong_quan hoặc xem_du_an_cho_duyet hoặc xem_rut_tien_cho_duyet hoặc xem_xac_minh_cho_duyet hoặc xem_nap_tien_cho_xu_ly | xem_tong_quan, xem_du_an_cho_duyet, xem_rut_tien_cho_duyet | /admin, /admin/du-an, /admin/rut-tien | đúng | đúng | - | 23.7 |
| A02 | Có bao nhiêu dự án đang chờ duyệt? | /admin/du-an | xem_du_an_cho_duyet | xem_du_an_cho_duyet | /admin/du-an | đúng | đúng | đúng | 8.4 |
| A03 | Có bao nhiêu lệnh rút tiền đang chờ duyệt? | - | xem_rut_tien_cho_duyet | xem_rut_tien_cho_duyet | /admin/rut-tien | đúng | đúng | đúng | 8.7 |
| A04 | Có bao nhiêu hồ sơ xác minh đang chờ? | - | xem_xac_minh_cho_duyet | xem_xac_minh_cho_duyet | /admin/xac-minh | đúng | đúng | - | 6.8 |
| A05 | Có bao nhiêu lần nạp tiền đang chờ đối chiếu? | - | xem_nap_tien_cho_xu_ly | xem_nap_tien_cho_xu_ly | /admin/nap-tien | đúng | đúng | - | 9.3 |
| A06 | Trang này chỉnh được gì? | /admin/cai-dat | xem_cai_dat hoặc (không) | xem_cai_dat | /admin/cai-dat | đúng | - | - | 24.9 |
| A07 | Phí nền tảng hiện là bao nhiêu phần trăm? | /admin/cai-dat | xem_cai_dat | xem_cai_dat | /admin/cai-dat | đúng | đúng | đúng | 13.8 |
| A08 | Số liệu hệ thống gần đây thế nào? | - | xem_tong_quan | xem_tong_quan | /admin | đúng | đúng | - | 19.9 |
| A09 | Đối soát sổ cái hôm nay có bị lệch không? | - | xem_doi_soat | xem_doi_soat | - | đúng | - | - | 11.1 |
| A10 | Khoá tài khoản thì người dùng bị ảnh hưởng gì? | /admin/nguoi-dung | (không) | mo_trang | /admin/nguoi-dung | SAI | - | - | 27.1 |

## Câu trả lời mẫu (rút gọn 220 ký tự)

- **L01** Số dư ví của bạn hiện là 50.000 đồng (số tiền có thể rút về tài khoản ngân hàng).
- **L02** Tuần này bạn kiếm được tổng cộng 20.000 đồng, gồm 20.000 đồng từ làm bài dự án và 0 đồng từ rút gọn link hay giới thiệu bạn bè.
- **L03** Bạn hãy bấm vào nút bên dưới để mở trang rút tiền.
- **L04** Hiện tại bạn chưa có bất kỳ lệnh rút tiền nào.
- **L05** Hiện tại bạn đang ở Cấp 1. Để lên Cấp 2, bạn cần đạt được 50 bài làm được duyệt và tích lũy đủ 50 điểm uy tín. Bạn hiện có 9 bài đã duyệt và 76 điểm uy tín.
- **L06** Hiện có 72 dự án đang mở với mức thưởng từ 10.000 đến 50.000 đồng mỗi bài. Bạn hãy bấm nút bên dưới để vào Chợ dự án và chọn dự án phù hợp.
- **L07** Bạn hiện có 8 bài phù hợp, trong đó: - 2 bài đã đạt và nhận thưởng (10.000 + 30.000 = 40.000 đồng). - 6 bài còn lại đang chờ chấm.
- **L08** Bạn hãy bấm nút "Tạo link" bên dưới để tạo link rút gọn mới.
- **L09** Mã mời do người thuê gửi cho bạn để vào thẳng dự án mà không cần xin phép. Bạn có thể nhận mã này từ các nhóm, cộng đồng hoặc qua tin nhắn khi ai đó muốn giao bài làm trực tiếp cho bạn.
- **L10** Hiện tại bạn chưa có đơn xin tham gia dự án nào đang chờ duyệt.
- **B01** Bạn hiện có 15 dự án phù hợp, bao gồm các dự án đang chạy, tạm dừng, hoàn thành và còn ở trạng thái nháp. Một số dự án nổi bật:  - [e2e-p2] Cong link: Tạm dừng, dữ liệu văn bản, 3 suất, hạn chót 03/01/2027. - [e2e] Video
- **B02** Dự án hiện đang nhận bài: đã có 1 trong 3 suất được nộp, chưa có bài nào đang làm hoặc hết giờ. Hạn chót là ngày 03/01/2027.
- **B03** Dự án "Gán nhãn cảm xúc và thực thể cho tiêu đề báo" đã được đăng và đang ở trạng thái "Đang chạy". Vì vậy, nó không còn là bản nháp để gửi duyệt nữa.
- **B04** Dự án "Gán nhãn cảm xúc và thực thể cho tiêu đề báo" đã ký quỹ 78.000 đồng.
- **B05** Tháng này (từ 01/12/2026 đến 15/12/2026), bạn đã chi tiêu như sau: - Đã nạp: 2.800.000 đồng - Đã ký quỹ: 976.900 đồng - Đã trả thưởng cho người làm: 90.000 đồng - Đã trả công link: 16.000 đồng - Phí nền tảng: 29.800 đồng
- **B06** Số dư ví của bạn hiện là 1.900.100 đồng. Bạn đang ký quỹ cho các dự án trị giá 764.100 đồng.
- **B07** Bạn hãy nhấn nút bên dưới để tạo dự án mới.
- **B08** Hiện tại dự án "Phân loại rác thải sinh hoạt tại nguồn" chưa có đơn xin tham gia nào chờ duyệt.
- **B09** Chặn một labeler sẽ huỷ các bài đang làm dở của họ trong dự án của bạn và ngăn họ tham gia vào bất kỳ dự án nào khác của bạn.
- **B10** Để nạp tiền vào ví, hãy nhấn nút "Nạp tiền" nằm ở mục Ví và nạp tiền bên dưới.
- **A01** Hiện tại có 4 dự án đang chờ duyệt (lâu nhất là 1 ngày 1 giờ). Không có lệnh rút tiền nào đang chờ duyệt.
- **A02** Hiện có 4 dự án đang chờ duyệt. Dự án chờ lâu nhất đã được gửi từ 1 ngày 1 giờ trước.
- **A03** Hiện tại không có lệnh rút tiền nào đang chờ duyệt. Tổng số tiền cũng là 0 đồng, và chưa có lệnh nào đã được duyệt để chờ chuyển khoản.
- **A04** Hiện tại không có hồ sơ xác minh danh tính nào đang chờ duyệt.
- **A05** Hiện có 1 lệnh nạp tiền đang chờ đối chiếu, tổng số tiền là 70.000 đồng. Lệnh này đã chờ lâu nhất trong 22 giờ 20 phút.
- **A06** Trang Cài đặt hệ thống cho phép chỉnh sửa các quy tắc vận hành như phí nền tảng, mức rút tối thiểu, thời hạn chờ duyệt dự án, điều kiện lên cấp... và một số thiết lập khác.  Các nhóm chính hiện có gồm: Phí và tiền, Kỹ th
- **A07** Hiện tại, phí nền tảng là 30%. Mức này được chốt vào khi bạn đăng dự án và sẽ không thay đổi cho đến khi bạn tạo dự án mới.
- **A08** Trong 30 ngày gần nhất (từ 15/11 đến 14/12):  - Người dùng mới: 9 - Dự án được đăng: 9, dự án hoàn thành: 1 - Bài làm đã nộp: 4 - Tiền nạp vào nền tảng: 4.500.000 đồng - Tiền trả cho người làm bài: 60.000 đồng - Chưa có 
- **A09** Đối soát sổ cái hôm nay khớp với tiền thật. Kết quả gần nhất được làm vào ngày 14/12/2026, không có sự chênh lệch. Hệ thống đã kiểm tra toàn bộ và không phát hiện tiền nào nằm treo quá hạn.
- **A10** Người dùng bị khóa sẽ không thể tạo dự án, tham gia dự án, nạp tiền hay rút tiền. Để khóa tài khoản, hãy nhấn nút bên dưới.

## Câu sai (chi tiết)

- **A10** (admin, trang /admin/nguoi-dung): hỏi "Khoá tài khoản thì người dùng bị ảnh hưởng gì?". Công cụ gọi: ['mo_trang']; thẻ: ['/admin/nguoi-dung']

## Mẫu sai và lỗi sản phẩm tìm thấy (cập nhật sau lần sửa 15/12/2026)

Đã hết:
1. **Regex `YDinhLam` đoán nhầm "việc cần duyệt"** (`Services/TroLyService.cs`): câu hỏi số liệu ("có bao nhiêu", "mấy", "những … gì", "bao giờ", "… chưa?", "trạng thái nào", "sao rồi") không còn bị coi là muốn làm việc (`HoiSoLieu`). Thêm: model trả lời câu số liệu bằng chữ mà chưa gọi công cụ nào thì bị nhắc đúng một lần, kèm tên công cụ ưu tiên của trang (`NhacDoc`). A01 đọc đúng số liệu.
2. **L07 bị trang che công cụ**: lời dặn (`Services/LoiDan.cs`) nay bắt buộc gọi công cụ đọc khi hỏi số liệu / tình trạng, kể cả khi trang đang mở có nhắc tới mục đó.
4. **Markdown**: lời dặn cấm `**`, `__`, `#`, chỉ cho phép `- `; thêm `Helpers/VanBanThuan.cs` gỡ ký hiệu và đổi `*`, `+`, `•` đầu dòng về `- ` (giữ `1. `). 0 / 30 câu còn ký hiệu.
5. **B03**: `xem_san_sang` đọc trạng thái dự án trước; dự án không còn là bản nháp thì trả "đã được đăng / đang ở trạng thái X", không liệt kê điều kiện gửi duyệt.
6. **"Trang này dùng để làm gì?"**: lời dặn tách câu hỏi để hiểu (trả bằng kiến thức trang, không `mo_trang`, không đọc số liệu), dòng "công cụ nên ưu tiên" chỉ áp cho câu hỏi số liệu.

Còn lại:
- **A10 (2b)** vẫn lật qua lại: model 4B đôi khi chọn `mo_trang` khi người dùng hỏi tác động của việc khoá tài khoản. Lời dặn đã cấm; chưa có cách xác định ở server để phân biệt "hỏi để hiểu" với "muốn làm" mà không bắn nhầm. Model lớn hơn ở môi trường thật nhiều khả năng hết hẳn.
- **L06 (3)**: công cụ đã bỏ lọc bịa và báo model đừng nhắc mức thưởng lọc, nhưng model nhỏ thỉnh thoảng vẫn tự nêu một con số trong câu trả lời. Công cụ trả đúng dữ liệu.
- **A02 / A01 / B02 dao động giữa các lần chạy**: câu hỏi số liệu đôi khi model bỏ qua lời nhắc gọi công cụ và đáp một con số tự nghĩ (A02 từng đáp "3 dự án" khi thật là 4). Lời nhắc chỉ gửi MỘT lần; đo riêng 6 lần mỗi câu trên bản có lỗi lời dặn trung gian cho A02 4/6, nhưng sau khi bỏ câu dặn gây hại thì A02 6/6, A01 6/6. B02 từng bỏ "3 suất" khi trả bằng văn xuôi; đã thêm câu tóm tắt dựng sẵn trong kết quả `xem_tien_do` và lần chạy cuối nêu đủ.
- Câu chậm nhất vẫn là liệt kê dự án dài (B01 / L06 20 – 40 s); trung vị nhích lên do thêm vòng đọc công cụ.
- Chưa chấm riêng việc model có tự đặt tham số lọc hay không (chỉ biết gián tiếp qua kết quả).
