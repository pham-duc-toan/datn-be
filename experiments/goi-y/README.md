# Mô phỏng thuật toán gợi ý (G2)

Thí nghiệm cho báo cáo đồ án: 2.000 labeler ảo có sở thích ẩn lướt chợ dự án 30 ngày; so ba cách gợi ý trên **cùng một thế giới**
(cùng hạt ngẫu nhiên): "Mới nhất", G1 (công thức) và logistic (học từ dữ liệu chạy G1). Thiết kế thuật toán:
`docs/kien-truc-backend.md` mục 3.39, 3.40, 3.61.

## Chạy

```
py -3.12 experiments/goi-y/chay.py
```

Một lệnh: build console C#, chạy 7 cấu hình × 3 hạt (song song 4 tiến trình), tính AUC, ghi `ket-qua/` rồi xoá file tạm
(`--giu-tam` để giữ file đặc trưng nhị phân; `--hat 1 2` đổi hạt; `--song-song N`). Cần .NET 10 SDK và Python 3.12 có `numpy`,
`matplotlib`, `scikit-learn`. LightGBM chỉ chạy nếu cài `lightgbm` **và** đủ ngưỡng của `reco_hoc.nen_hoc_lightgbm` — máy này không có
`lightgbm` nên phần đó bị bỏ qua (nhánh này chưa từng được chạy thử trong thí nghiệm).

Chạy một chính sách đơn lẻ:

```
dotnet run -c Release --project experiments/goi-y/MoPhongGoiY -- --chinh-sach g1 --ten g1 --ra experiments/goi-y/ket-qua
```

`--chinh-sach moi-nhat | g1 | logistic`; tham số thế giới ở `MoPhongGoiY/ThamSo.cs` (CLI ghi đè được: `--labeler`, `--ngay`, `--hat`,
`--du-an-moi-moi-ngay`, `--kham-pha-moi`, `--nguong-du-an-moi`, ...).

## Có gì trong thư mục

| Đường dẫn | Việc |
|---|---|
| `MoPhongGoiY/` | Console C# (không nằm trong `datn.slnx`), tham chiếu thẳng `services/reco/Crowd.Reco.Domain`. `TheGioi.cs` dựng thế giới ẩn, `MoPhong.cs` là vòng mô phỏng, `KhoDacTrung.cs` ghi vector đặc trưng + nhãn |
| `hoc_mo_hinh.py` | Nạp `services/ml/app/reco_hoc.py` (không chép lại), học logistic cho hai câu hỏi (bắt đầu, đạt), xuất file mô hình JSON cho `MoHinhHocMay.Doc` |
| `chay.py` | Điều phối, gộp kết quả, AUC, bảng, biểu đồ |
| `ket-qua/ket-qua.json`, `bang.md`, `*.png` | Kết quả (xem `bang.md` trước) |
| `ket-qua/chay/*.json` | Số liệu từng lượt chạy (theo ngày, độ phủ, vị trí thẻ được bấm) |

## Không đụng stack demo

Mô phỏng chạy hoàn toàn trong bộ nhớ: không kết nối Postgres / Redis / ClickHouse / RabbitMQ / MinIO, không có container hay
database mô phỏng nào phải dọn. File duy nhất ngoài `ket-qua/` là file nhị phân tạm trong `ket-qua/tam/` (tự xoá cuối lượt chạy).
Không sửa mã sản phẩm của reco-svc hay ml-svc; các biến thể "tắt khám phá / tắt hệ số dự án mới / tắt phạt lướt qua" chỉ đổi giá trị
`ThongSoGoiY` (`KhamPhaMoi = 0`, `NguongDuAnMoi = 0`, `NgayHoiPhucLuotQua = 0`).

## Cách đọc kết quả cho đúng

- Sở thích, kỹ năng, độ nhạy với tiền của labeler là **tham số ta tự đặt** (`ThamSo.cs`, `TheGioi.cs`, `MoPhong.cs` mục "hành vi ẩn").
  Mô phỏng cho biết thuật toán hành xử thế nào *trong thế giới giả định đó*, không phải dự báo số liệu hệ thống thật.
- Mỗi hạt là một thế giới khác; bảng báo trung bình và khoảng thấp nhất–cao nhất qua 3 hạt, đừng đọc chênh lệch nhỏ hơn khoảng đó.
- Danh sách hạn chế đầy đủ nằm cuối `ket-qua/bang.md`.
