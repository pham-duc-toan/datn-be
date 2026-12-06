# Nguồn dữ liệu thật của kịch bản seed

Ảnh, ghi âm và văn bản của 14 dự án seed ([KichBanSeed.cs](../KichBanSeed.cs)) lấy từ các bộ dữ liệu công khai dưới đây. Script [tai_du_lieu.py](tai_du_lieu.py) tải **đúng các mẫu đã chọn** (theo chỉ số dòng cố định), ghi file vào thư mục này và sinh [danh-muc.json](danh-muc.json) (nhãn gốc, kích thước, thời lượng, vị trí trong bộ gốc của từng mẫu). File được commit và nhúng vào assembly `Crowd.Seeding`, nên seed không cần mạng.

```bash
pip install requests
python shared/seeding/du-lieu-that/tai_du_lieu.py      # tải lại, kết quả giống hệt
```

| Bộ dữ liệu | Dùng cho | Số mẫu | Giấy phép | Nguồn |
|---|---|---|---|---|
| **TrashNet** (Gary Thung, Mindy Yang — Stanford) | P1, P4 (phân loại rác), P8 (khung xoay, đa giác, điểm), P10 (rác sáu nhóm) | 41 ảnh 512×384 | MIT | [github.com/garythung/trashnet](https://github.com/garythung/trashnet) · [HF garythung/trashnet](https://huggingface.co/datasets/garythung/trashnet) |
| **Beans** (Makerere AI Lab, Uganda) | P2 (bệnh lá đậu) | 9 ảnh 500×500 | MIT | [HF AI-Lab-Makerere/beans](https://huggingface.co/datasets/AI-Lab-Makerere/beans) |
| **Oxford-IIIT Pet** (Parkhi, Vedaldi, Zisserman, Jawahar — Oxford VGG) | P9 (giống chó mèo) | 12 ảnh (4 giống × 3, split test) | CC BY-SA 4.0 | [robots.ox.ac.uk/~vgg/data/pets](https://www.robots.ox.ac.uk/~vgg/data/pets/) · [HF timm/oxford-iiit-pet](https://huggingface.co/datasets/timm/oxford-iiit-pet) |
| **Vietnamese newspaper titles sentimental labeled** | P5 (cảm xúc + thực thể), P11 (sắc thái) | 21 tiêu đề | MIT | [HF phong02468/Vietnamese_newspaper_titles_sentimental_labeled](https://huggingface.co/datasets/phong02468/Vietnamese_newspaper_titles_sentimental_labeled) |
| **Vietnamese electronics product reviews** (Thế Giới Di Động) | P3, P12 (cảm xúc + khía cạnh) | 24 bình luận | Apache-2.0 | [HF p-storm/vietnamese-electronics-product-reviews](https://huggingface.co/datasets/p-storm/vietnamese-electronics-product-reviews) |
| **VLSP 2020 — VinAI 100h** | P6 (chép lời, đánh dấu đoạn), P13 (chép lời nguyên file) | 8 ghi âm (37,88 s, 9 s và 6 ghi âm 4,6–7,3 s) | CC BY 4.0 | [HF doof-ferb/vlsp2020_vinai_100h](https://huggingface.co/datasets/doof-ferb/vlsp2020_vinai_100h) |
| **Orca DPO pairs** (Intel) — bản gốc tiếng Anh, giữ nguyên văn | P7, P14 (so sánh câu trả lời, thẻ ngôn ngữ `en`) | 11 cặp | Apache-2.0 | [HF Intel/orca_dpo_pairs](https://huggingface.co/datasets/Intel/orca_dpo_pairs) |

Tải qua Hugging Face: TrashNet tải file `dataset-resized.zip` (43 MB) rồi lấy 41 ảnh; các bộ còn lại đọc từng dòng qua API `datasets-server.huggingface.co/rows`, không tải cả bộ.

## Cách chọn mẫu

- **Nhãn là nhãn gốc của bộ dữ liệu**, đổi sang mã lớp của tập nhãn seed: TrashNet `glass / plastic / metal / paper / cardboard / trash` → `thuy_tinh / nhua / kim_loai / giay / bia_carton / rac_khac`; Oxford-IIIT Pet `persian / siamese / shiba_inu / samoyed` → `meo_ba_tu / meo_xiem / cho_shiba / cho_samoyed`; Beans `healthy / angular_leaf_spot / bean_rust` → `khoe_manh / dom_goc_la / gi_sat`; tiêu đề báo `POS / NEG / NEU` → `tich_cuc / tieu_cuc / trung_tinh`; bình luận: 1–2 sao `tieu_cuc`, 3 sao `trung_tinh`, 4–5 sao `tich_cuc` (nhãn gợi ý từ số sao). Câu vàng và bài làm của labeler seed dùng các nhãn này.
- **Chỉ lấy mẫu trung tính.** Loại tin chính trị, tin về đời tư người nổi tiếng; loại bình luận có tên nhân viên cửa hàng (người thật); bộ VLSP 2020 phần lớn là bản tin thời sự nên chỉ lấy hai đoạn về món phở và lễ kỷ niệm văn hoá ở Bến Tre.
- **Ảnh rõ một vật thể**, xen kẽ các lớp. P8 chọn vật thể nằm chéo để có ý nghĩa khi vẽ khung xoay.
- **Tên file hiển thị trung tính** (`rac-thai-01.jpg`): tên gốc TrashNet (`glass11.jpg`) để lộ đáp án cho người gán nhãn.
- Văn bản chuẩn hoá Unicode NFC (vị trí span NER tính theo ký tự); tiêu đề bỏ đuôi “ - Báo VnExpress”; cặp câu trả lời đổi `""` thành `"`. Không sửa nội dung khác — kể cả lỗi chính tả trong bình luận thật.
- Câu trả lời tốt hơn (`chosen`) của P7 đặt xen kẽ ở A / B để người làm không đoán theo vị trí.
- P7 chọn 5 cặp ngắn, chủ đề trung tính, trong đó câu `rejected` sai rõ ràng (sai đáp án, sai sự thật hoặc trả lời kiểu nói với trẻ con) để người làm phân biệt được; dữ liệu giữ nguyên tiếng Anh như bộ gốc.

## Trích dẫn

- Thung, G., Yang, M. (2016). *Classification of Trash for Recyclability Status*. CS229 Project Report, Stanford University.
- Makerere AI Lab (2020). *Bean disease dataset*. https://github.com/AI-Lab-Makerere/ibean
- Parkhi, O. M., Vedaldi, A., Zisserman, A., Jawahar, C. V. (2012). *Cats and Dogs*. IEEE Conference on Computer Vision and Pattern Recognition (CVPR).
- VinAI Research (2020). *VLSP 2020 ASR shared task — 100 giờ dữ liệu tiếng nói tiếng Việt*.
- Intel (2023). *orca_dpo_pairs*. https://huggingface.co/datasets/Intel/orca_dpo_pairs
