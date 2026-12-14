# Doc log hoi quy E2E + so lieu kiem thu don vi -> ket_qua_kiem_thu.json cho nd_c3c.
import json
import os
import re
import sys

GOC = os.path.dirname(os.path.abspath(__file__))
log = open(sys.argv[1], encoding="utf-8", errors="replace").read()
don_vi = json.loads(sys.argv[2]) if len(sys.argv) > 2 else {}

bo = []
for m in re.finditer(r"^(\S+)\s+pass=\s*(\d+) fail=\s*(\d+)", log, re.M):
    bo.append((m.group(1), int(m.group(2)), int(m.group(3))))
tong_pass = sum(b[1] for b in bo)
tong_fail = sum(b[2] for b in bo)

MO_TA = {
    "du_an_trung_tam": "Vòng đời dự án: ngưỡng đạt, ký quỹ theo suất, nộp bài, chấm đa số và câu vàng, trả thưởng, hoàn suất thừa",
    "tong_the": "Luồng tổng thể nhiều vai trò; kiểm tra nhãn theo từng công cụ trên mọi loại dữ liệu",
    "modality": "Dữ liệu mẫu thật (ảnh, văn bản NER, ghi âm, cặp câu trả lời) và dự án mới nhiều công cụ",
    "bao_mat_tai_khoan": "Đăng ký, xác thực email, xác thực hai lớp, quên mật khẩu, thu hồi phiên",
    "cong_thanh_toan": "Nạp tiền qua cổng thanh toán thử nghiệm, webhook có chữ ký, chống ghi trùng",
    "hang_doi_duyet": "Duyệt xác minh danh tính, duyệt dự án, duyệt rút tiền",
    "bao_ve_du_lieu": "Bảo vệ dữ liệu mẫu: link xem ký hạn ngắn (sửa → 403, hết hạn → 410), phát theo đoạn",
    "grpc_phu_thuoc": "Hành vi đúng khi dịch vụ được gọi qua gRPC tạm ngừng",
    "hoa_don": "Thống kê chi tiêu theo dự án và tháng, xuất bảng kê phí dịch vụ PDF có giới hạn số lần",
    "goi_y": "Feed chợ dự án cá nhân hoá, thích dự án, phạt mềm dự án đã lướt qua",
    "p2_cong_link_perClick": "Cổng vượt link: rút gọn, giải câu vàng, chống trùng IP, chi trả theo lượt",
    "cau_tra_loi_mo": "Chấm câu trả lời mở theo nghĩa bằng vector nhúng, dự phòng so chữ khi ml-svc tắt",
    "chan_labeler": "Chặn labeler theo từng trạng thái dự án: bài bị chặn không vào kết quả, không thưởng; đang chấm thì từ chối; một thông báo gộp",
    "gui_duyet_lai": "Từ chối về Nháp, gửi duyệt lại với ký quỹ theo từng lần, rút gửi duyệt, quá hạn duyệt",
    "kafka_cong_link": "Cổng link qua Kafka: khoá phân vùng, message hỏng vào hàng lỗi kèm một email kỹ thuật, message trùng chỉ trả tiền một lần",
    "kafka_pha_hoai": "Tắt rồi bật cơ sở dữ liệu ledger, project và Kafka giữa lúc khách vượt link: không mất lượt, sổ cái vẫn khớp",
    "giam_sat": "Số liệu nghiệp vụ tăng đúng sau thao tác thật, dấu vết nộp bài nối qua nhiều dịch vụ và log, kiểm tra sẵn sàng khi cơ sở dữ liệu tắt, email cảnh báo dịch vụ ngừng",
    "lich_su_request":"Lịch sử request giữ nguyên nội dung hai chiều, chỉ thêm, không mất khi ClickHouse hoặc Kafka tạm dừng; thống kê ngày đã chốt khớp dịch vụ chủ",
}
e2e = []
for ten, so, loi in bo:
    if ten in MO_TA:
        e2e.append([ten, MO_TA[ten], so])

tong_hop = []


def nghin(x):
    return "{:,}".format(int(x)).replace(",", ".")


for k, v in don_vi.items():
    tong_hop.append([k, v[0], v[1]])
tong_hop.append(["Kiểm thử đầu-cuối (E2E)", "%d bộ kịch bản qua API Gateway trên hệ thống Docker Compose" % len(bo),
                 "%s kiểm tra đạt, %d không đạt" % (nghin(tong_pass), tong_fail)])
# argv[3]: log cua spec/tla/chay_tlc.py
if len(sys.argv) > 3:
    tlc = open(sys.argv[3], encoding="utf-8", errors="replace").read()
    dung = re.search(r"^(DAT|SAI)\s+dung\s+(khong vi pham|vi pham \S+)\s+(\d+) trang thai / (\d+) phan biet", tlc, re.M)
    bt = re.findall(r"^(DAT|SAI)\s+(hien_tai|loi_\w+)\s", tlc, re.M)
    if not dung:
        raise SystemExit("khong doc duoc ket qua bien the dung trong log TLC")
    ket = ("Mô hình đúng: không vi phạm bất biến nào (%s trạng thái phân biệt); %d/%d biến thể lỗi bị phát hiện"
           % (nghin(dung.group(4)), sum(1 for b in bt if b[0] == "DAT"), len(bt))) if dung.group(1) == "DAT" else "Có vi phạm (xem log)"
    tong_hop.append(["Kiểm chứng hình thức", "Đặc tả TLA+ dòng tiền khi đóng dự án, 10 bất biến, kiểm bằng TLC", ket])
json.dump({"e2e": e2e, "tong_hop": tong_hop, "bo": bo}, open(os.path.join(GOC, "ket_qua_kiem_thu.json"), "w", encoding="utf-8"),
          ensure_ascii=False, indent=1)
print(len(bo), "bo,", tong_pass, "pass,", tong_fail, "fail")
