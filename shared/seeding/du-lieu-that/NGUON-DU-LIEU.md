# Nguồn dữ liệu thật của kịch bản seed

Ảnh, ghi âm, video và văn bản của 37 dự án seed lấy từ các bộ dữ liệu công khai dưới đây: P1–P14 ([KichBanSeed.cs](../KichBanSeed.cs)) ở phần đầu, P15–P37 ([KichBanSeed.DuAnThem.cs](../KichBanSeed.DuAnThem.cs)) ở mục [Bộ dữ liệu thêm](#bộ-dữ-liệu-thêm-p15p37). Script [tai_du_lieu.py](tai_du_lieu.py) tải **đúng các mẫu đã chọn** (theo chỉ số dòng cố định), ghi file vào thư mục này và sinh [danh-muc.json](danh-muc.json) (nhãn gốc, kích thước, thời lượng, vị trí trong bộ gốc của từng mẫu). File được commit và nhúng vào assembly `Crowd.Seeding`, nên seed không cần mạng.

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

## Bộ dữ liệu thêm (P15–P37)

Script [tai_du_lieu_them.py](tai_du_lieu_them.py) tải các bộ này và sinh [danh-muc-them.json](danh-muc-them.json). Cần thêm Pillow và `ffmpeg` vì ảnh, ghi âm, video được co nhỏ trước khi commit.

```bash
pip install requests pillow
python shared/seeding/du-lieu-that/tai_du_lieu_them.py             # tất cả
python shared/seeding/du-lieu-that/tai_du_lieu_them.py mon_an ho   # chỉ vài bộ
```

| Dự án | Bộ dữ liệu | Số mẫu | Giấy phép ghi ở nguồn | Nguồn |
|---|---|---|---|---|
| P15 biển báo | Vietnam Traffic Sign | 8 ảnh | CC BY-SA 3.0 | [HF thanhhiepvos/vietnam_traffic_sign](https://huggingface.co/datasets/thanhhiepvos/vietnam_traffic_sign) |
| P16 tế bào máu | BCCD (bản Roboflow 100) | 8 ảnh | CC | [HF Francesco/bccd-ouzjz](https://huggingface.co/datasets/Francesco/bccd-ouzjz) |
| P17 món ăn | FoodSeg103 | 8 ảnh | Apache-2.0 | [HF EduardoPacheco/FoodSeg103](https://huggingface.co/datasets/EduardoPacheco/FoodSeg103) |
| P18 vạch đường | BDD100K | 7 ảnh | BSD (trang HF); ảnh gốc theo điều khoản BDD100K của UC Berkeley | [HF dgural/bdd100k](https://huggingface.co/datasets/dgural/bdd100k) |
| P19 hoá đơn | ICDAR 2019 SROIE | 5 ảnh | CC BY 4.0 | [HF jsdnrs/ICDAR2019-SROIE](https://huggingface.co/datasets/jsdnrs/ICDAR2019-SROIE) |
| P20 chữ viết tay | Vietnamese handwriting line OCR | 10 ảnh | **Không ghi** | [HF HenryBui/vietnamese_handwriting_line_ocr](https://huggingface.co/datasets/HenryBui/vietnamese_handwriting_line_ocr) |
| P21 mô tả cảnh | HCMUS Vietnamese image captioning for visually impaired | 8 ảnh | MIT | [HF pqthinh232/…](https://huggingface.co/datasets/pqthinh232/HCMUS-Vietnamese-Image-captioning-for-visually-impaired) |
| P22 dáng hổ | Tiger-Pose (Ultralytics) | 8 ảnh | AGPL-3.0 | [ultralytics/assets](https://github.com/ultralytics/assets/releases) |
| P23 ảnh từ trên cao | DOTA (bản DOTA128 của Ultralytics) | 8 ảnh | **Chỉ dùng cho học thuật** | [captain-whu.github.io/DOTA](https://captain-whu.github.io/DOTA/) |
| P24 mái nhà | Satellite building segmentation | 6 ảnh | **Không ghi** ở trang HF | [HF merve/satellite-building-segmentation](https://huggingface.co/datasets/merve/satellite-building-segmentation) |
| P25 lá lúa | Rice leaf disease (Bangladesh, AgML) | 12 ảnh | CC BY 4.0 | [HF Project-AgML/rice_leaf_disease_classification_bd](https://huggingface.co/datasets/Project-AgML/rice_leaf_disease_classification_bd) |
| P26 ý kiến sinh viên | UIT-VSFC | 15 câu | **Không ghi** ở trang HF (bộ nghiên cứu của UIT) | [HF hkab/vietnamese_students_feedback](https://huggingface.co/datasets/hkab/vietnamese_students_feedback) |
| P27 tin y tế | PhoNER_COVID19 (VinAI) | 8 câu | **Không ghi** ở trang HF (VinAI: nghiên cứu, giáo dục) | [HF phucdev/PhoNER_COVID19](https://huggingface.co/datasets/phucdev/PhoNER_COVID19) |
| P28 dịch Anh – Việt | PhoMT (bản đã kiểm) | 8 câu | Apache-2.0 | [HF tronghuynguyen/PhoMT_verified](https://huggingface.co/datasets/tronghuynguyen/PhoMT_verified) |
| P29 tóm tắt | Vietnamese summarization dataset 0001 | 6 bài | MIT | [HF LakoreAI/vietnamese-summarization-dataset-0001](https://huggingface.co/datasets/LakoreAI/vietnamese-summarization-dataset-0001) |
| P30 độ giống nghĩa | STS Benchmark bản tiếng Việt | 12 cặp | Apache-2.0 | [HF nemixo/stsbenchmark-sts-vietnamese](https://huggingface.co/datasets/nemixo/stsbenchmark-sts-vietnamese) |
| P31 câu nói | FPT Open Speech Dataset | 10 ghi âm | CC BY 4.0 | [HF doof-ferb/fpt_fosd](https://huggingface.co/datasets/doof-ferb/fpt_fosd) |
| P32 tiếng động | ESC-50 | 12 ghi âm 5 giây | **CC BY-NC (phi thương mại)** | [github.com/karolpiczak/ESC-50](https://github.com/karolpiczak/ESC-50) |
| P33 xe cộ, P34 động vật | Wikimedia Commons | 6 video (12 đoạn) | Xem bảng dưới | [commons.wikimedia.org](https://commons.wikimedia.org) |
| P35 thể thao | UCF101 (tập con) | 12 video | Apache-2.0 (trang HF); video gốc từ YouTube, dùng cho nghiên cứu | [HF sayakpaul/ucf101-subset](https://huggingface.co/datasets/sayakpaul/ucf101-subset) |
| P36 câu trả lời AI | UltraFeedback | 5 nhóm | MIT | [HF openbmb/UltraFeedback](https://huggingface.co/datasets/openbmb/UltraFeedback) |
| P37 bình luận điện thoại | Vietnamese electronics product reviews | 5 nhóm | Apache-2.0 | [HF p-storm/vietnamese-electronics-product-reviews](https://huggingface.co/datasets/p-storm/vietnamese-electronics-product-reviews) |

Video Wikimedia Commons (tên file gốc nằm ở cột `source` của danh mục):

| Video | Tác giả | Giấy phép |
|---|---|---|
| Giao thông Sài Gòn | Karel Bilek | CC BY-SA 4.0 |
| Vòng xuyến London | Vcohen | CC BY-SA 4.0 |
| Chim hoét mớm mồi | Bobjgalindo | CC BY 4.0 |
| Vẹt kākā | Mcbeath k | CC BY-SA 4.0 |
| Đàn ngựa | Field of Dreams | CC BY 3.0 |
| Chim sẻ núi | Calandrella | CC BY-SA 3.0 |

> **Phạm vi dùng.** Các bộ in đậm chỉ hợp với đồ án và nghiên cứu. Triển khai thương mại thì phải thay P20, P22, P23, P24, P26, P27, P32, P35 bằng dữ liệu có giấy phép phù hợp.

### Đáp án

- **Lấy từ chú giải gốc**, chỉ đổi tên lớp sang tiếng Việt: P16, P17, P19–P28, P30, P35, và lời chép ở P31.
- **Suy ra từ điểm số gốc**: P36 xếp theo điểm tổng của bộ gốc, P37 xếp theo số sao, P30 làm tròn điểm giống nghĩa về số nguyên.
- **Gắn tay khi dựng seed, không phải chú giải gốc**: khung và nhóm biển ở P15 (bộ gốc chỉ có ảnh), đường vạch ở P18, kiểu câu ở P31. Khoảng có tiếng ở P32 đo tự động theo độ to.
- **Chưa có đáp án**: P33, P34 — để trống cho người làm.
- Bài làm thứ hai của labeler seed (`answer2`) là đáp án gốc **làm lệch nhẹ** (khung xê vài điểm ảnh, vài câu khác lớp) để có hai người làm khác nhau.
- Mẫu có tên người thật (một hoá đơn, hai tin) đã được thay bằng mẫu khác.

## Trích dẫn

- Thung, G., Yang, M. (2016). *Classification of Trash for Recyclability Status*. CS229 Project Report, Stanford University.
- Makerere AI Lab (2020). *Bean disease dataset*. https://github.com/AI-Lab-Makerere/ibean
- Parkhi, O. M., Vedaldi, A., Zisserman, A., Jawahar, C. V. (2012). *Cats and Dogs*. IEEE Conference on Computer Vision and Pattern Recognition (CVPR).
- VinAI Research (2020). *VLSP 2020 ASR shared task — 100 giờ dữ liệu tiếng nói tiếng Việt*.
- Intel (2023). *orca_dpo_pairs*. https://huggingface.co/datasets/Intel/orca_dpo_pairs
- Wu, X. et al. (2021). *A Large-Scale Benchmark for Food Image Segmentation* (FoodSeg103). ACM Multimedia.
- Yu, F. et al. (2020). *BDD100K: A Diverse Driving Dataset for Heterogeneous Multitask Learning*. CVPR.
- Huang, Z. et al. (2019). *ICDAR2019 Competition on Scanned Receipt OCR and Information Extraction* (SROIE). ICDAR.
- Xia, G.-S. et al. (2018). *DOTA: A Large-Scale Dataset for Object Detection in Aerial Images*. CVPR.
- Nguyen, K. V. et al. (2018). *UIT-VSFC: Vietnamese Students' Feedback Corpus for Sentiment Analysis*. KSE.
- Truong, T. H., Dao, M. H., Nguyen, D. Q. (2021). *COVID-19 Named Entity Recognition for Vietnamese* (PhoNER). NAACL.
- Doan, L. et al. (2021). *PhoMT: A High-Quality and Large-Scale Benchmark Dataset for Vietnamese-English Machine Translation*. EMNLP.
- Piczak, K. J. (2015). *ESC: Dataset for Environmental Sound Classification*. ACM Multimedia.
- Soomro, K., Zamir, A. R., Shah, M. (2012). *UCF101: A Dataset of 101 Human Actions Classes From Videos in The Wild*. CRCV-TR-12-01.
- Cui, G. et al. (2023). *UltraFeedback: Boosting Language Models with High-quality Feedback*. arXiv:2310.01377.
