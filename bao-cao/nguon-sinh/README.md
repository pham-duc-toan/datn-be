# Sinh lại báo cáo đồ án

Báo cáo `../Bao-cao-do-an-tot-nghiep.docx` được sinh bằng script, dùng file báo cáo mẫu PTIT
(`../../Nguyễn Cảnh Huỳnh - B20DCCN338.docx`) làm khuôn: giữ nguyên styles, đánh số, chân trang, trang bìa
của file mẫu, chỉ thay nội dung. Sửa trực tiếp trong Word cũng được; chỉ cần sinh lại khi muốn sửa
hàng loạt nội dung hay hình.

## Cấu trúc

| Đường dẫn | Nội dung |
|---|---|
| `nd_dau.py` | Trang bìa, lời cảm ơn, danh mục chữ viết tắt, MỞ ĐẦU |
| `nd_c1.py`, `nd_c2.py` | Chương 1, Chương 2 (công nghệ sử dụng) |
| `nd_c3a.py`, `nd_c3b.py`, `nd_c3c.py` | Chương 3 (yêu cầu, phân tích, thiết kế, kết quả cài đặt, kiểm thử), KẾT LUẬN, tài liệu tham khảo |
| `tao_bao_cao.py` | Dựng file .docx từ các khối nội dung trên |
| `ket_qua_kiem_thu.json` | Số liệu kiểm thử cho Bảng 3.10, 3.11 (sinh bởi `tong_hop_kiem_thu.py`) |
| `hinh/sinh_*.py`, `hinh/ghi_de.py` | Sinh mã PlantUML của các hình vẽ vào `../hinh/puml/` |
| `chup_tat_ca.py` (gọi `chup.py`, `chup_lai.py`, `chup_lich_su_request.py`, `cat_anh.py`) | Chụp lại toàn bộ ảnh giao diện bằng Playwright (cần stack demo vừa seed sạch + frontend đang chạy), cắt phần trống |
| `word_pdf.ps1` | Mở bằng Word, cập nhật mục lục / danh mục hình / bảng, xuất PDF |

Khối nội dung là các tuple: `("h2", "3.4. ...")` tiêu đề, `("p", "...")` đoạn văn, `("d", "...")` câu dẫn có
gạch đầu dòng, `("b", "...")` gạch đầu dòng, `("img", "tep.png", rong_inch, "khoa", "chú thích")` hình,
`("tbl", ...)` bảng. Tham chiếu `{H:khoa}` / `{B:khoa}` được thay bằng "Hình x.y" / "Bảng x.y".

## Lệnh

Cần Python 3.12 với `python-docx`, `Pillow`, `PyMuPDF` (thêm `playwright`, `requests` nếu chụp lại giao diện),
Java 11+ và `plantuml.jar` (đã dùng bản 1.2025.4) nếu vẽ lại hình, Microsoft Word để cập nhật mục lục.

```powershell
# 1. (khi sửa hình) sinh .puml rồi xuất PNG — chép plantuml.jar vào ..\hinh\ trước
python hinh/sinh_a.py; python hinh/sinh_b.py; python hinh/sinh_c.py; python hinh/ghi_de.py
cd ..\hinh; java "-Djava.awt.headless=true" -jar plantuml.jar -tpng -charset UTF-8 -o ..\png puml\h*.puml; cd ..\nguon-sinh

# 2. (khi chạy lại kiểm thử) tổng hợp số liệu: log hồi quy E2E, JSON kiểm thử đơn vị, log TLC
python tong_hop_kiem_thu.py <hoi_quy.log> "<json kiểm thử đơn vị>" <tlc.log>

# 3. dựng docx, rồi để Word cập nhật mục lục và xuất PDF (đường dẫn tuyệt đối)
python tao_bao_cao.py ..\bao-cao-moi.docx
powershell -File word_pdf.ps1 -Vao D:\datn\bao-cao\bao-cao-moi.docx -Ra D:\datn\bao-cao\bao-cao-moi.pdf -CapNhat
```

Bước 3 bắt buộc chạy `word_pdf.ps1 -CapNhat`: python-docx không tính được số trang cho mục lục, và lần lưu
của Word bỏ luôn các ảnh thừa của file mẫu (file giảm từ ~23 MB xuống ~11 MB).
