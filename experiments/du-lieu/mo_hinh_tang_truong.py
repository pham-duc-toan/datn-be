"""Mo hinh tang truong du lieu (G5) — UOC TINH thuan so hoc, KHONG sinh nguoi dung ao, KHONG cham vao kho nao.

Cong thuc cho moi bang:   so dong  =  tan suat hanh vi (bang gia dinh)  x  so ngay  (toi da bang han giu cua bang do)
                          dung luong  =  so dong  x  byte / dong

Byte / dong lay tu ket-qua/do-byte.json (do that tren stack demo sau khi seed). Bang nao trong seed chua du dong
de do (< MIN_DONG_DO, kich thuoc bi nhieu boi trang 8 KB cua Postgres) thi dung gia tri du phong trong DU_PHONG
(uoc tinh theo kieu cot + chi muc) va duoc danh dau "uoc tinh" trong ket qua.

Chay lai sau khi seed lai + chay do_byte.py: khong can sua tay.
    py -3.12 experiments/du-lieu/mo_hinh_tang_truong.py
Ket qua: ket-qua/tang-truong.md + ket-qua/tang-truong.json
"""
import json
import os
import sys

GOC = os.path.dirname(os.path.abspath(__file__))
KQ = os.path.join(GOC, "ket-qua")
GIB = 1024.0 ** 3
TIB = 1024.0 ** 4

NGUOI_DUNG = [10000, 100000, 1000000]
THOI_GIAN = [("1 tháng", 30), ("1 năm", 365)]
MIN_DONG_DO = 300          # it hon thi coi so do bi nhieu boi trang 8 KB -> dung du phong
TRAN_LAM_NHIEU = 10.0      # dinh / trung binh trong ngay (he so gia dinh)

# ---------------------------------------------------------------------------------------------------------------
# 1. BANG GIA DINH HANH VI (moi dong: khoa, gia tri, don vi, can cu)
# ---------------------------------------------------------------------------------------------------------------
GIA_DINH = [
    ("dau", 0.10, "tỉ lệ", "Người dùng hoạt động mỗi ngày trên tổng số đăng ký (DAU / MAU điển hình của nền tảng công việc theo nhu cầu)"),
    ("ty_le_labeler", 0.95, "tỉ lệ", "Người gán nhãn / tổng số đăng ký (đăng ký chọn một trong hai vai: người thuê hoặc người gán nhãn)"),
    ("ty_le_chia_se", 0.25, "tỉ lệ", "Người gán nhãn có tạo link kiếm tiền (chức năng của người gán nhãn, không phải vai riêng) / tổng số đăng ký"),
    ("ty_le_thue", 0.05, "tỉ lệ", "Người thuê (đăng dự án) / tổng số đăng ký"),
    ("request_ngay", 120, "request / người hoạt động / ngày", "Mọi request qua gateway; mỗi request là một dòng lịch sử request (chiều vào)"),
    ("request_ra", 0.02, "tỉ lệ", "Lượt gọi ra bên thứ ba (cổng thanh toán, Turnstile, Safe Browsing, email) trên mỗi request vào; mỗi lượt cũng một dòng lịch sử"),
    ("bai_nop_ngay", 2, "bài / labeler hoạt động / ngày", "Số bài (attempt) một labeler nộp mỗi ngày hoạt động"),
    ("nhan_moi_bai", 10, "nhãn / bài", "Số câu trả lời (annotation) trong một bài nộp"),
    ("ty_le_tu_do", 0.10, "tỉ lệ", "Bài nộp có một câu trả lời chữ tự do (sinh một vector 384 chiều ở quality + một dòng bộ đệm ở ml)"),
    ("click_ngay", 30, "lượt / người tạo link hoạt động / ngày", "Lượt vượt link hợp lệ do người xem phát sinh trên link của một người tạo link"),
    ("hanh_vi_ngay", 40, "sự kiện / người hoạt động / ngày", "Sự kiện gợi ý (xem / mở / thích / lướt qua) gửi lên reco"),
    ("feed_ngay", 6, "lượt / người hoạt động / ngày", "Số lần mở feed (mỗi lần ghi một dòng feed_served)"),
    ("thong_bao_ngay", 4, "dòng / người hoạt động / ngày", "Thông báo cá nhân tạo cho người đó (thông báo phát chung chỉ một dòng, bỏ qua)"),
    ("email_ngay", 0.3, "email / người hoạt động / ngày", "Email giao dịch (xác thực, thông báo tiền, kết quả)"),
    ("lap_lai", 3, "lượt / mẫu", "Số labeler cùng làm một mẫu (redundancy); số dự án suy ra từ khối lượng bài nộp: bài / dự án = mẫu × lặp lại ÷ nhãn mỗi bài"),
    ("mau_du_an", 300, "mẫu / dự án", "Số mẫu của một dự án (ảnh / văn bản / video)"),
    ("thanh_vien_du_an", 20, "người / dự án", "Số thành viên (project_members) trung bình mỗi dự án"),
    ("tai_khoan_nguoi", 2, "tài khoản sổ cái / người", "Ví khả dụng + ví hoa hồng; mỗi dự án thêm một tài khoản ký quỹ"),
    ("rut_ngay", 0.01, "lệnh rút / người hoạt động / ngày", "Lệnh rút tiền (ledger.withdrawals + payment.payouts)"),
    ("nap_ngay", 0.005, "lệnh nạp / người hoạt động / ngày", "Lệnh nạp tiền (payment.payment_intents)"),
    ("so_xac_minh", 0.30, "tỉ lệ", "Người có hồ sơ xác minh CCCD (2 ảnh / hồ sơ ở MinIO)"),
    ("phien_moi_nguoi", 1.5, "dòng / người", "Số phiên đăng nhập (login_sessions) còn lưu mỗi người"),
    ("token_moi_nguoi", 2.0, "dòng / người", "Mã xác thực email / đặt lại mật khẩu (account_tokens) còn lưu mỗi người"),
    ("link_moi_nguoi", 5, "link / người tạo link", "Số link một người tạo link tạo ra"),
    ("su_kien_bai", 3, "event / bài", "Event outbox phát ra cho mỗi bài nộp (project 2 + ledger 1)"),
    ("su_kien_du_an", 8, "event / dự án", "Event outbox phát ra suốt vòng đời một dự án (đăng, ký quỹ, đóng, chấm, quyết toán, …)"),
    ("su_kien_nhan_ngay", 6, "event / người hoạt động / ngày", "Event mà các service khác nhận về (processed_events) trên mỗi người hoạt động, cộng chung mọi service"),
    ("nguoi_xem_du_an", 2000, "người / dự án", "Số người xem trung bình tới khi dự án đóng (khoá seen:{dự án} của reco, không hạn)"),
    ("du_an_dang_mo_ngay", 30, "ngày", "Một dự án ở trạng thái đang nhận bài trung bình bao lâu (để đếm khoá Redis / tài liệu ES của dự án đang mở)"),
    ("log_dong_request", 0.5, "dòng log / request", "Dòng log kỹ thuật (stdout JSON → Filebeat → Elasticsearch) trên mỗi request"),
    ("log_byte_dong", 600, "byte / dòng", "Một dòng log JSON thô"),
    ("es_nhan_log", 1.3, "hệ số", "Elasticsearch giữ bản log lớn hơn bản thô (_source + chỉ mục đảo)"),
    ("dung_luong_goc_request", 1.0, "hệ số", "Nhân với kích thước dòng lịch sử request đo được (đo trên request nhỏ; request có thân lớn thì tăng)"),
    ("kafka_nen", 0.35, "hệ số", "Tỉ lệ nén lz4 của JSON trong topic Kafka"),
    ("kafka_phong_bao_cong", 700, "byte", "Một bản ghi click.validated / gate.solved (phong bì JSON, chưa nén)"),
    ("anh_dai_dien", 0.5, "tỉ lệ", "Người dùng có ảnh đại diện (~13 KB / ảnh)"),
    ("du_an_video", 0.05, "tỉ lệ", "Dự án dạng video (chỉ lưu file gốc — không chuyển mã, kien-truc 3.73)"),
    ("video_mau", 100, "video / dự án video", "Số video của một dự án video"),
    ("video_byte", 15 * 1024 * 1024, "byte / video", "Một file video gốc (phát theo đoạn bằng Range, không có bản HLS)"),
    ("xuat_du_an", 1.0 * 1024 * 1024, "byte / dự án", "File xuất kết quả (một lần mỗi dự án; bucket exports)"),
]
A = dict((k, v) for (k, v, _d, _c) in GIA_DINH)

# Han giu (ngay) theo thiet ke: None = giu mai. Nguon: kien-truc-backend.md muc 3.14 (L1, L5), 3.56-3.57, 3.75, cau hinh ILM.
HAN = {
    "outbox": 7,                 # outbox.retention (event da gui)
    "processed": 14,             # consumers.processed_retention
    "request_log": 30,           # TTL cua bang admin.request_log
    "click_events": 13 * 30,     # TTL 13 THANG cua click_events
    "reco": 90,                  # TTL 90 NGAY cua reco_events, feed_served
    "thong_bao": 180,            # notification.retention_days
    "kafka_chinh": 7,            # retention 7 ngay cua topic request-log / gate.click-validated / gate.solved
    "es_log": 7,                 # ILM xoa sau 7 ngay
}

# ---------------------------------------------------------------------------------------------------------------
# 2. GIOI HAN GIA DINH CUA TUNG KHO (mot nut, may chu pho thong 8–16 nhan, 32–64 GB RAM, NVMe)
# ---------------------------------------------------------------------------------------------------------------
GIOI_HAN = {
    "pg_dung_luong": (500 * GIB, "Một CSDL Postgres một nút: dung lượng vẫn sao lưu / VACUUM / khôi phục trong thời gian chấp nhận được"),
    "pg_ghi_giay": (3000, "Dòng ghi / giây bền (commit có fsync, có chỉ mục) trên một nút, ghi theo lô nhỏ"),
    "ch_dung_luong": (2 * TIB, "ClickHouse một nút, đĩa NVMe 2 TiB (dữ liệu nén)"),
    "es_log_dung_luong": (1 * TIB, "Elasticsearch log một nút, đĩa 1 TiB"),
    "es_log_doc_giay": (5000, "Tài liệu log / giây một nút bền vững"),
    "es_tim_kiem": (25 * GIB, "Elasticsearch tìm kiếm: heap 512 MB × tỉ lệ đĩa:heap 50:1 (theo hướng dẫn của Elastic)"),
    "redis_ram": (24 * GIB, "Redis một instance: máy 32 GiB, chừa chỗ cho hệ điều hành, fork AOF / RDB"),
    "minio": (20 * TIB, "MinIO: một máy 20 TiB dữ liệu hữu dụng"),
    "kafka": (2 * TIB, "Một broker, đĩa 2 TiB"),
    "kafka_ghi_giay": (20000, "Bản ghi / giây một phân vùng-broker với acks=all, lô nhỏ"),
    "rabbit_msg_giay": (2000, "Tin / giây trên hàng đợi quorum một nút (có xác nhận + fsync)"),
}

# ---------------------------------------------------------------------------------------------------------------
# 3. BYTE / DONG DU PHONG (da gom chi muc; dung khi seed chua du dong de do)
# ---------------------------------------------------------------------------------------------------------------
DU_PHONG = {
    "identity.users": 700, "identity.login_sessions": 450, "identity.account_tokens": 400,
    "identity.identity_verifications": 900, "identity.outbox": 1000, "identity.processed_events": 400,
    "project.projects": 1500, "project.project_members": 200, "project.samples": 900, "project.annotations": 330,
    "project.attempts": 600, "project.sample_results": 400, "project.outbox": 1200, "project.processed_events": 450,
    "ledger.transfers": 300, "ledger.accounts": 300, "ledger.earnings": 250, "ledger.withdrawals": 450,
    "ledger.project_escrows": 300, "ledger.outbox": 1300, "ledger.processed_events": 600,
    "payment.payment_intents": 700, "payment.payouts": 600, "payment.outbox": 1000,
    "quality.project_gradings": 800, "quality.fraud_cases": 1000, "quality.freetext_vectors": 1700,
    "quality.outbox": 1500, "quality.processed_events": 800,
    "ml.embedding_cache": 1800,
    "notification.notifications": 700, "notification.transactional_emails": 1400, "notification.processed_events": 380,
    "link.links": 600, "link.referrals": 300, "link.outbox": 1000,
    "gate.processed_events": 400,
    "reco.labeler_profile": 700, "reco.processed_events": 340,
    "admin.settings": 430, "admin.outbox": 1000,
}
DU_PHONG_CH = {
    "admin.request_log": 253.4, "ledger.transfers": 70.0, "ledger.so_du_ngay": 50.0, "gate_db.click_events": 80.0,
    "reco.reco_events": 37.0, "reco.feed_served": 258.0, "admin.thong_ke_ngay": 340.0,
}


class KichThuoc:
    """Tra byte / dong: do that neu du dong, nguoc lai du phong. Ghi lai nguon de bao cao."""

    def __init__(self, do):
        self.pg = {}
        for dv, ds in do["postgres"].items():
            gom = {}
            for b in ds:
                ten = b["bang"]
                # bang con phan vung samples_p00..p63 -> gom ve "samples"; annotations_pXX -> "annotations"
                if "_p" in ten and ten.rsplit("_p", 1)[1].isdigit():
                    ten = ten.rsplit("_p", 1)[0]
                g = gom.setdefault(ten, {"dong": 0, "byte": 0, "so_phan": 0})
                g["dong"] += max(b["dong"], 0)
                g["byte"] += b["byte_tong"]
                g["so_phan"] += 1
            self.pg[dv] = gom
        self.ch = {}
        for b in do["clickhouse"]:
            self.ch[b["bang"]] = b
        self.minio = {}
        for b in do["minio"]:
            self.minio[b["bucket"]] = b
        self.redis = do["redis"]
        self.nguon = {}

    def pg_byte(self, dv, bang):
        khoa = dv + "." + bang
        g = self.pg.get(dv, {}).get(bang)
        if g is not None and g["dong"] >= MIN_DONG_DO * max(1, g["so_phan"]) and g["byte"] > 0:
            self.nguon[khoa] = "đo"
            return g["byte"] / g["dong"], "đo"
        self.nguon[khoa] = "ước tính"
        if khoa not in DU_PHONG:
            # outbox / processed_events cua service chua co so rieng: lay muc chung
            DU_PHONG[khoa] = 1200 if bang == "outbox" else 400
        return float(DU_PHONG[khoa]), "ước tính"

    def ch_byte(self, bang):
        b = self.ch.get(bang)
        if b is not None and b["dong"] >= 100:
            self.nguon["ch:" + bang] = "đo"
            return b["byte_dia"] / b["dong"], "đo"
        self.nguon["ch:" + bang] = "ước tính"
        return DU_PHONG_CH[bang], "ước tính"

    def ch_chua_nen(self, bang):
        b = self.ch.get(bang)
        if b is not None and b["dong"] >= 100:
            return b["byte_chua_nen"] / b["dong"]
        return 2900.0   # du phong: request nho


# ---------------------------------------------------------------------------------------------------------------
# 4. MO HINH
# ---------------------------------------------------------------------------------------------------------------
def tan_suat_ngay(n, a):
    """Tan suat moi ngay cua tung loai hanh vi o quy mo n nguoi dung dang ky."""
    dau = n * a["dau"]
    lab = n * a["ty_le_labeler"] * a["dau"]
    chia = n * a["ty_le_chia_se"] * a["dau"]
    bai = lab * a["bai_nop_ngay"]
    du_an = bai / (a["mau_du_an"] * a["lap_lai"] / float(a["nhan_moi_bai"]))
    click = chia * a["click_ngay"]
    request = dau * a["request_ngay"]
    # chuyen tien: moi bai 2 dong (thuong + phi), moi click 1 dong, moi du an 3 dong ky quy / hoan, nap + rut 1 dong
    chuyen = bai * 2 + click + du_an * 3 + dau * (a["rut_ngay"] + a["nap_ngay"])
    su_kien_phat = bai * a["su_kien_bai"] + du_an * a["su_kien_du_an"]
    su_kien_nhan = dau * a["su_kien_nhan_ngay"]
    return {
        "dau": dau, "labeler": lab, "chia_se": chia, "bai": bai, "du_an": du_an, "click": click, "request": request,
        "chuyen_tien": chuyen, "su_kien_phat": su_kien_phat, "su_kien_nhan": su_kien_nhan,
    }


def dong_theo_han(moi_ngay, so_ngay, han):
    """So dong ton tai sau so_ngay: tich luy, nhung khong qua han giu."""
    ngay_giu = so_ngay if han is None else min(so_ngay, han)
    return moi_ngay * ngay_giu


def tinh_postgres(n, so_ngay, a, kt):
    """Tra ve {service: [(bang, dong, byte_moi_dong, nguon, byte)]}."""
    t = tan_suat_ngay(n, a)
    nguoi = n
    chia_nguoi = n * a["ty_le_chia_se"]
    thue = n * a["ty_le_thue"]
    du_an_tong = t["du_an"] * so_ngay
    mau_tong = du_an_tong * a["mau_du_an"]
    bai_tong = t["bai"] * so_ngay
    out = {}

    def them(dv, bang, dong, ghi_chu=""):
        bpd, nguon = kt.pg_byte(dv, bang)
        out.setdefault(dv, []).append({"bang": bang, "dong": dong, "byte_dong": bpd, "nguon": nguon,
                                       "byte": dong * bpd, "ghi_chu": ghi_chu})

    # Su kien: outbox (7 ngay) cua moi service, processed_events (14 ngay)
    sk_phat = t["su_kien_phat"]
    sk_nhan = t["su_kien_nhan"]
    chia_phat = {"identity": 0.15, "project": 0.50, "ledger": 0.25, "payment": 0.04, "quality": 0.03,
                 "admin": 0.01, "link": 0.01, "notification": 0.01}
    chia_nhan = {"project": 0.15, "ledger": 0.15, "payment": 0.02, "quality": 0.10, "notification": 0.38,
                 "reco": 0.15, "gate": 0.02, "link": 0.01, "admin": 0.02}
    # sk_phat theo bai/du an; identity phat them moi nguoi dung moi (dang ky...) -> gop vao phan chia (don gian)
    for dv, tl in chia_phat.items():
        them(dv, "outbox", dong_theo_han(sk_phat * tl, so_ngay, HAN["outbox"]), "event đã gửi giữ %d ngày" % HAN["outbox"])
    for dv, tl in chia_nhan.items():
        them(dv, "processed_events", dong_theo_han(sk_nhan * tl, so_ngay, HAN["processed"]),
             "dấu chống trùng giữ %d ngày" % HAN["processed"])

    # identity
    them("identity", "users", nguoi)
    them("identity", "login_sessions", nguoi * a["phien_moi_nguoi"])
    them("identity", "account_tokens", nguoi * a["token_moi_nguoi"])
    them("identity", "identity_verifications", nguoi * a["so_xac_minh"])
    # project
    them("project", "projects", du_an_tong)
    them("project", "project_members", du_an_tong * a["thanh_vien_du_an"])
    them("project", "samples", mau_tong)
    them("project", "sample_results", mau_tong)
    them("project", "attempts", bai_tong)
    them("project", "annotations", bai_tong * a["nhan_moi_bai"], "HASH(project_id) × 64 phân vùng")
    # ledger
    them("ledger", "transfers", t["chuyen_tien"] * so_ngay, "không chia phân vùng được (ràng buộc UNIQUE chống ghi trùng tiền)")
    them("ledger", "accounts", nguoi * a["tai_khoan_nguoi"] + du_an_tong)
    them("ledger", "earnings", bai_tong)
    them("ledger", "withdrawals", n * a["dau"] * a["rut_ngay"] * so_ngay)
    them("ledger", "project_escrows", du_an_tong)
    # payment
    them("payment", "payment_intents", n * a["dau"] * a["nap_ngay"] * so_ngay)
    them("payment", "payouts", n * a["dau"] * a["rut_ngay"] * so_ngay)
    # quality
    them("quality", "project_gradings", du_an_tong)
    them("quality", "fraud_cases", bai_tong * 0.001, "1 ca / 1000 bài")
    them("quality", "freetext_vectors", bai_tong * a["ty_le_tu_do"], "vector 384 chiều, chưa có việc dọn")
    # ml
    them("ml", "embedding_cache", bai_tong * a["ty_le_tu_do"] * 0.5, "một nửa câu là mới, chưa có việc dọn")
    # notification
    them("notification", "notifications", dong_theo_han(t["dau"] * a["thong_bao_ngay"], so_ngay, HAN["thong_bao"]),
         "giữ %d ngày" % HAN["thong_bao"])
    them("notification", "transactional_emails", dong_theo_han(t["dau"] * a["email_ngay"], so_ngay, HAN["thong_bao"]),
         "giữ %d ngày" % HAN["thong_bao"])
    # link
    them("link", "links", chia_nguoi * a["link_moi_nguoi"])
    them("link", "referrals", n * 0.3)
    # reco
    them("reco", "labeler_profile", n * a["ty_le_labeler"])
    # admin: setting + setting_history gan nhu hang so
    them("admin", "settings", 211, "hằng số")
    return out


def tinh_clickhouse(n, so_ngay, a, kt):
    t = tan_suat_ngay(n, a)
    out = []

    def them(bang, dong, ghi_chu, he_so=1.0):
        bpd, nguon = kt.ch_byte(bang)
        out.append({"bang": bang, "dong": dong, "byte_dong": bpd * he_so, "nguon": nguon, "byte": dong * bpd * he_so,
                    "ghi_chu": ghi_chu})

    them("admin.request_log", dong_theo_han(t["request"] * (1 + a["request_ra"]), so_ngay, HAN["request_log"]),
         "TTL 30 ngày", a["dung_luong_goc_request"])
    them("ledger.transfers", t["chuyen_tien"] * so_ngay, "bản sao lịch sử, không TTL")
    them("ledger.so_du_ngay", t["dau"] * 1.5 * so_ngay, "số dư cuối ngày của tài khoản có biến động, không TTL")
    them("gate_db.click_events", dong_theo_han(t["click"], so_ngay, HAN["click_events"]), "TTL 13 tháng")
    them("reco.reco_events", dong_theo_han(t["dau"] * a["hanh_vi_ngay"], so_ngay, HAN["reco"]), "TTL 90 ngày")
    them("reco.feed_served", dong_theo_han(t["dau"] * a["feed_ngay"], so_ngay, HAN["reco"]), "TTL 90 ngày")
    them("admin.thong_ke_ngay", so_ngay, "một dòng mỗi ngày, không TTL")
    return out


def tinh_redis(n, so_ngay, a):
    t = tan_suat_ngay(n, a)
    du_an_mo = t["du_an"] * a["du_an_dang_mo_ngay"]
    nguoi_dem = t["dau"] * 2   # nguoi con trong bo dem 1-2 ngay
    reco = [
        ("aff:{u} + ex/skip/evd (hồ sơ + bộ đệm mỗi người đang hoạt động)", nguoi_dem * 2200.0),
        ("feed:{u} + served:{u} (ảnh feed ~60 thẻ)", nguoi_dem * 6000.0),
        ("seen:{dự án} (không hạn, mỗi người xem 56 byte)", du_an_mo * a["nguoi_xem_du_an"] * 56.0),
        ("stream reco:events (chờ ghi xuống ClickHouse, ~vài chục giây)", t["dau"] * a["hanh_vi_ngay"] / 86400.0 * 60 * 400.0),
    ]
    gate = [
        ("phiên cổng link đang mở (10 phút × 2 KB)", t["click"] / 86400.0 * TRAN_LAM_NHIEU * 600 * 2048.0),
        ("gate:issued + trạng thái dự án bật cổng link", du_an_mo * 0.2 * 1024.0),
        ("stream gate:events khi relay chậm (trần 1.000.000 mục × 700 byte)", 1000000 * 700.0),
    ]
    gateway = [("khoá thu hồi phiên / giới hạn tần suất (hiện đo 0 khoá)", 0.0)]
    return {"redis-reco": reco, "redis-gate": gate, "redis-gateway": gateway}


def tinh_minio(n, so_ngay, a, kt):
    t = tan_suat_ngay(n, a)
    du_an_tong = t["du_an"] * so_ngay
    b_mau = kt.minio.get("datasets")
    byte_mau = (b_mau["byte"] / b_mau["object"]) if b_mau and b_mau["object"] >= 20 else 85000.0
    b_cc = kt.minio.get("identity-docs")
    byte_cc = (b_cc["byte"] / b_cc["object"]) if b_cc and b_cc["object"] >= 20 else 6700.0
    b_av = kt.minio.get("avatars")
    byte_av = (b_av["byte"] / b_av["object"]) if b_av and b_av["object"] >= 1 else 12800.0
    mau_anh = du_an_tong * (1 - a["du_an_video"]) * a["mau_du_an"]
    ct = [
        ("datasets", "mẫu của dự án (ảnh / văn bản) × byte / file đo được", mau_anh * byte_mau),
        ("media", "video gốc", du_an_tong * a["du_an_video"] * a["video_mau"] * a["video_byte"]),
        ("identity-docs", "ảnh CCCD (2 ảnh / hồ sơ)", n * a["so_xac_minh"] * 2 * byte_cc),
        ("avatars", "ảnh đại diện", n * a["anh_dai_dien"] * byte_av),
        ("exports", "file xuất kết quả", du_an_tong * a["xuat_du_an"]),
    ]
    return ct


def tinh_kafka(n, so_ngay, a, kt):
    t = tan_suat_ngay(n, a)
    ngay = min(so_ngay, HAN["kafka_chinh"])
    req_msg = t["request"] * (1 + a["request_ra"])
    b_req = kt.ch_chua_nen("admin.request_log") * a["dung_luong_goc_request"]
    nen = a["kafka_nen"]
    ct = [
        ("request-log", req_msg, b_req * nen, ngay, "mỗi request một message, giữ 7 ngày"),
        ("gate.click-validated", t["click"], a["kafka_phong_bao_cong"] * nen, ngay, "mỗi lượt vượt link hợp lệ một message"),
        ("gate.solved", t["click"], a["kafka_phong_bao_cong"] * nen, ngay, "mỗi lượt vượt link hợp lệ một message"),
    ]
    out = []
    for ten, msg_ngay, byte_msg, ngay_giu, gc in ct:
        out.append({"topic": ten, "msg_ngay": msg_ngay, "byte_msg": byte_msg, "ngay_giu": ngay_giu,
                    "byte": msg_ngay * ngay_giu * byte_msg, "msg_giay_tb": msg_ngay / 86400.0, "ghi_chu": gc})
    return out


def tinh_es(n, so_ngay, a):
    t = tan_suat_ngay(n, a)
    log_ngay = t["request"] * a["log_dong_request"]
    byte_log = log_ngay * min(so_ngay, HAN["es_log"]) * a["log_byte_dong"] * a["es_nhan_log"]
    du_an_mo = t["du_an"] * a["du_an_dang_mo_ngay"]
    byte_tim = du_an_mo * 4096.0   # moi tai lieu ~4 KB (ten, mo ta, cau hoi, lop + chi muc)
    return {"log_doc_ngay": log_ngay, "log_byte": byte_log, "log_doc_giay_tb": log_ngay / 86400.0,
            "tim_kiem_doc": du_an_mo, "tim_kiem_byte": byte_tim}


def tinh_tat_ca(n, so_ngay, a, kt):
    pg = tinh_postgres(n, so_ngay, a, kt)
    ch = tinh_clickhouse(n, so_ngay, a, kt)
    rd = tinh_redis(n, so_ngay, a)
    mn = tinh_minio(n, so_ngay, a, kt)
    kf = tinh_kafka(n, so_ngay, a, kt)
    es = tinh_es(n, so_ngay, a)
    t = tan_suat_ngay(n, a)

    # Dong ghi / giay (trung binh) cua tung CSDL Postgres: cac bang phat sinh theo thoi gian (khong tinh bang ton tai theo nguoi)
    dong_ghi_ngay = {
        "project": t["bai"] * (1 + a["nhan_moi_bai"] + a["su_kien_bai"] * 0.5) + t["du_an"] * (1 + a["mau_du_an"] * 2),
        "ledger": t["chuyen_tien"] * 2 + t["bai"] * 2 + t["su_kien_phat"] * 0.25 + t["click"] * 0.5,
        "notification": t["dau"] * (a["thong_bao_ngay"] + a["email_ngay"]) + t["su_kien_nhan"] * 0.38,
        "identity": t["dau"] * 3 + t["su_kien_phat"] * 0.15,
        "reco": t["su_kien_nhan"] * 0.15 + t["dau"] * 2,
    }
    ghi_giay = dict((k, v / 86400.0) for k, v in dong_ghi_ngay.items())

    # Luong Rabbit (event phat ra + nhan ve)
    rabbit = (t["su_kien_phat"] + t["su_kien_nhan"]) / 86400.0

    return {"pg": pg, "ch": ch, "redis": rd, "minio": mn, "kafka": kf, "es": es, "tan_suat": t,
            "pg_ghi_giay_tb": ghi_giay, "rabbit_msg_giay_tb": rabbit}


def tong_pg(pg):
    return dict((dv, sum(b["byte"] for b in bs)) for dv, bs in pg.items())


def tong_redis(rd):
    return dict((k, sum(v for _m, v in ct)) for k, ct in rd.items())


def don_vi_kho(kq):
    """Phang ket qua thanh danh sach {kho, byte, tran, ty_le, tan_suat} de so voi gioi han."""
    ds = []
    for dv, b in sorted(tong_pg(kq["pg"]).items(), key=lambda x: -x[1]):
        ds.append(("PostgreSQL · " + dv, b, GIOI_HAN["pg_dung_luong"][0]))
    ds.append(("ClickHouse (mọi bảng)", sum(b["byte"] for b in kq["ch"]), GIOI_HAN["ch_dung_luong"][0]))
    ds.append(("Elasticsearch · log", kq["es"]["log_byte"], GIOI_HAN["es_log_dung_luong"][0]))
    ds.append(("Elasticsearch · tìm kiếm", kq["es"]["tim_kiem_byte"], GIOI_HAN["es_tim_kiem"][0]))
    for k, b in sorted(tong_redis(kq["redis"]).items()):
        ds.append(("Redis · " + k.replace("redis-", ""), b, GIOI_HAN["redis_ram"][0]))
    ds.append(("MinIO (mọi bucket)", sum(v for _b, _g, v in kq["minio"]), GIOI_HAN["minio"][0]))
    ds.append(("Kafka (giữ 7 ngày)", sum(b["byte"] for b in kq["kafka"]), GIOI_HAN["kafka"][0]))
    return ds


def han_toc_do(kq):
    """Cac chi so toc do (khong phai dung luong) so voi tran."""
    ds = []
    for dv, v in sorted(kq["pg_ghi_giay_tb"].items(), key=lambda x: -x[1]):
        ds.append(("PostgreSQL · " + dv + " (dòng ghi / giây, đỉnh)", v * TRAN_LAM_NHIEU, GIOI_HAN["pg_ghi_giay"][0]))
    ds.append(("Elasticsearch · log (tài liệu / giây, đỉnh)", kq["es"]["log_doc_giay_tb"] * TRAN_LAM_NHIEU,
               GIOI_HAN["es_log_doc_giay"][0]))
    kafka_giay = sum(b["msg_giay_tb"] for b in kq["kafka"])
    ds.append(("Kafka · request-log (bản ghi / giây, đỉnh)",
               [b for b in kq["kafka"] if b["topic"] == "request-log"][0]["msg_giay_tb"] * TRAN_LAM_NHIEU,
               GIOI_HAN["kafka_ghi_giay"][0]))
    ds.append(("RabbitMQ (tin / giây, đỉnh)", kq["rabbit_msg_giay_tb"] * TRAN_LAM_NHIEU, GIOI_HAN["rabbit_msg_giay"][0]))
    return ds


# ---------------------------------------------------------------------------------------------------------------
# 5. DINH DANG
# ---------------------------------------------------------------------------------------------------------------
def fmt_byte(b):
    if b >= TIB:
        return "%.2f TiB" % (b / TIB)
    if b >= GIB:
        return "%.1f GiB" % (b / GIB)
    if b >= 1024.0 ** 2:
        return "%.1f MiB" % (b / 1024.0 ** 2)
    if b >= 1024.0:
        return "%.1f KiB" % (b / 1024.0)
    return "%.0f B" % b


def fmt_so(x):
    if x >= 1e9:
        return "%.2f tỉ" % (x / 1e9)
    if x >= 1e6:
        return "%.1f triệu" % (x / 1e6)
    if x >= 1e3:
        return "%.1f nghìn" % (x / 1e3)
    return "%.0f" % x


def fmt_pct(x):
    if x >= 1:
        return "%.0f %%" % (x * 100)
    if x >= 0.01:
        return "%.1f %%" % (x * 100)
    return "%.2f %%" % (x * 100)


def ten_n(n):
    return {10000: "10 nghìn", 100000: "100 nghìn", 1000000: "1 triệu"}[n]


def so_sanh_bien(a_goc, do):
    """Chay lai mo hinh voi tung bien thay doi de bao cao do nhay (1 trieu nguoi, 1 nam)."""
    ket = []
    cac = [
        ("Cơ sở (bảng giả định gốc)", {}),
        ("DAU 30 % thay vì 10 %", {"dau": 0.30}),
        ("Dòng lịch sử request gấp 4 lần (thân request lớn)", {"dung_luong_goc_request": 4.0}),
        ("Mỗi labeler nộp 6 bài / ngày thay vì 2", {"bai_nop_ngay": 6}),
        ("Mỗi người tạo link có 100 lượt click / ngày thay vì 30", {"click_ngay": 100}),
    ]
    for ten, thay in cac:
        a = dict(a_goc)
        a.update(thay)
        kt = KichThuoc(do)
        kq = tinh_tat_ca(1000000, 365, a, kt)
        kho = don_vi_kho(kq)
        toc = han_toc_do(kq)
        ds = [(k, b / g) for (k, b, g) in kho] + [(k, b / g) for (k, b, g) in toc]
        ds.sort(key=lambda x: -x[1])
        ket.append({"kich_ban": ten, "cao_nhat": [{"kho": k, "ty_le": r} for k, r in ds[:3]]})
    return ket


def do_kho_mo_rong(ten):
    """Muc kho khi can mo rong them: PostgreSQL phai doi cach truy van (kho); Redis chia cum theo khoa (vua); con lai them nut."""
    if ten.startswith("PostgreSQL"):
        return "khó (chia khoá, đổi truy vấn)"
    if ten.startswith("Redis"):
        return "vừa (chia cụm theo khoá)"
    return "dễ (thêm nút)"


def tran_nguoi_dung(a, do):
    """Moi kho / chi so tuyen tinh theo n -> so nguoi dung toi da truoc khi cham tran (1 nam)."""
    kt = KichThuoc(do)
    k0 = tinh_tat_ca(1, 365, a, kt)
    k1 = tinh_tat_ca(1000000, 365, a, kt)
    d0 = dict((k, b) for (k, b, _g) in don_vi_kho(k0))
    d1 = dict((k, (b, g)) for (k, b, g) in don_vi_kho(k1))
    t0 = dict((k, b) for (k, b, _g) in han_toc_do(k0))
    t1 = dict((k, (b, g)) for (k, b, g) in han_toc_do(k1))
    ket = []
    for k, (b1, g) in d1.items():
        co_dinh = d0[k]
        moi_nguoi = (b1 - co_dinh) / 1000000.0
        if moi_nguoi <= 0:
            continue
        ket.append({"kho": k, "kieu": "dung lượng", "nmax": (g - co_dinh) / moi_nguoi, "ty_le_1m": b1 / g,
                    "mo_rong": do_kho_mo_rong(k)})
    for k, (b1, g) in t1.items():
        co_dinh = t0[k]
        moi_nguoi = (b1 - co_dinh) / 1000000.0
        if moi_nguoi <= 0:
            continue
        ket.append({"kho": k, "kieu": "tốc độ", "nmax": (g - co_dinh) / moi_nguoi, "ty_le_1m": b1 / g,
                    "mo_rong": do_kho_mo_rong(k)})
    ket.sort(key=lambda x: x["nmax"])
    return ket


PHUONG_AN = [
    ("Chỉ mục / kiểu cột / nén", "Bỏ chỉ mục thừa, thu hẹp kiểu cột, nén cột chữ (ZSTD ở ClickHouse), bỏ cột không ai đọc", "Không đổi kiến trúc; giảm 20–40 % dung lượng; làm trước tiên"),
    ("Hạn giữ (TTL) và dọn nền", "Rút hạn giữ (thông báo 180 → 90 ngày, outbox 7 → 3 ngày, ClickHouse 30 → 14 ngày), thêm việc dọn cho bảng chưa có (bộ đệm ml, vector quality, phiên đăng nhập hết hạn)", "Không tốn hạ tầng; mất khả năng tra lại dữ liệu cũ"),
    ("Chia phân vùng (partition)", "Chia bảng tăng đều theo thời gian (outbox, processed_events, notifications) để xoá bằng DROP PARTITION; bảng có UNIQUE chống trùng (ledger.transfers) phải gom khoá phân vùng vào ràng buộc hoặc chuyển ràng buộc sang bảng tra riêng", "Cần migration; giảm chi phí VACUUM / xoá lô"),
    ("Chuyển sang kho lạnh", "Dữ liệu cũ ít đọc (transfers > 13 tháng, annotations của dự án đã đóng > 90 ngày) sang ClickHouse / MinIO dạng Parquet; Postgres chỉ giữ cửa sổ nóng", "Thêm một đường đọc cho báo cáo / xuất kết quả"),
    ("Tách đọc khỏi ghi", "Thêm bản đọc (replica) cho Postgres của project / ledger phục vụ báo cáo, xuất kết quả, đối soát; đường nóng vẫn ghi vào chính", "Thêm máy; có độ trễ sao chép nên chỉ cho đọc chấp nhận trễ"),
    ("Mở rộng theo chiều ngang", "Kafka thêm phân vùng + consumer; ClickHouse thêm shard / replica; Elasticsearch thêm nút; Redis chia cụm (Redis Cluster) theo khoá; MinIO thêm máy", "Tốn hạ tầng + vận hành; làm khi các bước trên hết hiệu quả"),
    ("Chia khoá (shard) Postgres", "Chia ledger / project theo khoá người dùng / dự án sang nhiều cụm Postgres", "Đắt nhất: đổi cả cách truy vấn chéo, giao dịch phân tán; chỉ khi một cụm không còn gánh nổi"),
]


def viet_md(do, a, kq_all, tran, nhay, goc_do):
    L = []
    w = L.append
    w("# Mô hình tăng trưởng dữ liệu (G5) — ƯỚC TÍNH")
    w("")
    w("Tất cả con số dưới đây là **ước tính thuần số học**: không sinh người dùng ảo, không chạm vào kho nào. Công thức mỗi bảng:")
    w("")
    w("> số dòng = tần suất hành vi (bảng giả định) × số ngày (tối đa bằng hạn giữ của bảng) ; dung lượng = số dòng × byte / dòng")
    w("")
    w("Byte / dòng lấy từ `ket-qua/do-byte.json` (đo thật trên stack demo sau khi seed: `%s`). Bảng nào trong seed chưa đủ %d dòng để đo (kích thước bị nhiễu bởi trang 8 KB của Postgres) thì dùng giá trị dự phòng theo kiểu cột + chỉ mục, đánh dấu **ước tính**. Chạy lại sau khi seed lại và đo lại: `py -3.12 experiments/du-lieu/mo_hinh_tang_truong.py` (không cần sửa tay)." % (goc_do, MIN_DONG_DO))
    w("")
    w("## 1. Bảng giả định hành vi")
    w("")
    w("| Giả định | Giá trị | Đơn vị | Căn cứ |")
    w("|---|---|---|---|")
    for (k, v, d, c) in GIA_DINH:
        if isinstance(v, float) and v < 1000:
            vs = ("%g" % v).replace(".", ",")
        elif isinstance(v, int) and v >= 1024 * 1024:
            vs = "%s MiB" % ("%g" % (v / 1024.0 / 1024.0)).replace(".", ",")
        else:
            vs = "%s" % v
        w("| %s | %s | %s | %s |" % (k, vs, d, c))
    w("")
    w("Hạn giữ theo thiết kế (`kien-truc-backend.md` mục 3.14, 3.56–3.57, 3.75 và cấu hình ILM): outbox đã gửi %d ngày; processed_events %d ngày; lịch sử request (ClickHouse) %d ngày; click_events %d tháng; reco_events / feed_served %d ngày; thông báo + email giao dịch %d ngày (`notification.retention_days`); topic Kafka %d ngày; log Elasticsearch %d ngày. Các bảng còn lại giữ mãi: users, accounts, transfers, annotations, attempts, samples, vector câu trả lời tự do, bộ đệm embedding." % (HAN["outbox"], HAN["processed"], HAN["request_log"], HAN["click_events"] // 30, HAN["reco"], HAN["thong_bao"], HAN["kafka_chinh"], HAN["es_log"]))
    w("")
    t1m = tan_suat_ngay(1000000, a)
    w("Kiểm tra độ nhất quán ở 1 triệu người: %s bài nộp / ngày → %s dự án mới / ngày (%.1f dự án / người thuê / tháng), %s lượt chuyển tiền / ngày, %s request / ngày." % (fmt_so(t1m["bai"]), fmt_so(t1m["du_an"]), t1m["du_an"] * 30 / (1000000 * a["ty_le_thue"]), fmt_so(t1m["chuyen_tien"]), fmt_so(t1m["request"])))
    w("")
    w("Giả định đỉnh: lượng ghi trong giờ cao điểm gấp **%g lần** mức trung bình ngày." % TRAN_LAM_NHIEU)
    w("")
    w("## 2. Trần giả định của từng kho")
    w("")
    w("| Kho | Trần | Lý do |")
    w("|---|---|---|")
    ten_tran = [("pg_dung_luong", "PostgreSQL — dung lượng mỗi CSDL"), ("pg_ghi_giay", "PostgreSQL — ghi / giây mỗi CSDL"),
                ("ch_dung_luong", "ClickHouse — dung lượng nén"), ("es_log_dung_luong", "Elasticsearch log — dung lượng"),
                ("es_log_doc_giay", "Elasticsearch log — tài liệu / giây"), ("es_tim_kiem", "Elasticsearch tìm kiếm — dung lượng"),
                ("redis_ram", "Redis — RAM mỗi instance"), ("minio", "MinIO — dung lượng"), ("kafka", "Kafka — đĩa mỗi broker"),
                ("kafka_ghi_giay", "Kafka — bản ghi / giây"), ("rabbit_msg_giay", "RabbitMQ — tin / giây")]
    for khoa, ten in ten_tran:
        g, ly_do = GIOI_HAN[khoa]
        if khoa in ("pg_ghi_giay", "es_log_doc_giay", "kafka_ghi_giay", "rabbit_msg_giay"):
            gs = "%s / giây" % fmt_so(g)
        else:
            gs = fmt_byte(g)
        w("| %s | %s | %s |" % (ten, gs, ly_do))
    w("")
    w("Đây là trần của **một nút phổ thông** (8–16 nhân, 32–64 GB RAM, NVMe) — con số thực của từng cụm phụ thuộc phần cứng; cách đọc kết quả là so **tỉ lệ**, không phải con số tuyệt đối.")
    w("")

    # kich thuoc dong
    w("## 3. Byte / dòng dùng trong mô hình")
    w("")
    w("| Bảng | Byte / dòng | Nguồn |")
    w("|---|---|---|")
    kt0 = kq_all["1000000"]["365"]["kt"]
    for k in sorted(kt0.nguon):
        pass
    kq1m = kq_all["1000000"]["365"]
    ban = []
    for dv, bs in kq1m["pg"].items():
        for b in bs:
            ban.append((dv + "." + b["bang"], b["byte_dong"], b["nguon"]))
    for b in kq1m["ch"]:
        ban.append(("ClickHouse " + b["bang"], b["byte_dong"], b["nguon"]))
    ban.sort(key=lambda x: x[0])
    for ten, bpd, ng in ban:
        w("| %s | %.0f | %s |" % (ten, bpd, ng))
    w("")

    w("## 4. Dung lượng theo quy mô")
    w("")
    for ten_t, so_ngay in THOI_GIAN:
        w("### 4.%d. Sau %s" % (1 if so_ngay == 30 else 2, ten_t))
        w("")
        w("| Kho | 10 nghìn người | 100 nghìn người | 1 triệu người | Trần |")
        w("|---|---|---|---|---|")
        cac = []
        for n in NGUOI_DUNG:
            cac.append(don_vi_kho(kq_all[str(n)][str(so_ngay)]))
        for i in range(len(cac[0])):
            ten = cac[0][i][0]
            tran_b = cac[0][i][2]
            w("| %s | %s | %s | %s | %s |" % (ten, fmt_byte(cac[0][i][1]), fmt_byte(cac[1][i][1]), fmt_byte(cac[2][i][1]), fmt_byte(tran_b)))
        w("")
    w("Tốc độ ghi đỉnh (dòng hoặc tin / giây) ở %s, so với trần:" % ten_n(1000000))
    w("")
    w("| Chỉ số | 10 nghìn | 100 nghìn | 1 triệu | Trần |")
    w("|---|---|---|---|---|")
    toc = [han_toc_do(kq_all[str(n)]["365"]) for n in NGUOI_DUNG]
    for i in range(len(toc[0])):
        w("| %s | %s | %s | %s | %s |" % (toc[0][i][0], "%.1f" % toc[0][i][1], "%.1f" % toc[1][i][1], "%.1f" % toc[2][i][1], fmt_so(toc[0][i][2])))
    w("")

    w("## 5. Bảng lớn nhất trong từng kho (1 triệu người, 1 năm)")
    w("")
    w("| Kho | Bảng | Số dòng | Dung lượng | Ghi chú |")
    w("|---|---|---|---|---|")
    bang = []
    for dv, bs in kq1m["pg"].items():
        for b in bs:
            bang.append(("PostgreSQL " + dv, b["bang"], b["dong"], b["byte"], b["nguon"] + (" · " + b["ghi_chu"] if b["ghi_chu"] else "")))
    for b in kq1m["ch"]:
        bang.append(("ClickHouse", b["bang"], b["dong"], b["byte"], b["nguon"] + " · " + b["ghi_chu"]))
    bang.sort(key=lambda x: -x[3])
    for kho, ten, dong, byte, gc in bang[:14]:
        w("| %s | %s | %s | %s | %s |" % (kho, ten, fmt_so(dong), fmt_byte(byte), gc))
    w("")
    w("MinIO (1 triệu người, 1 năm):")
    w("")
    w("| Bucket | Dung lượng | Ghi chú |")
    w("|---|---|---|")
    for b, gc, v in kq1m["minio"]:
        w("| %s | %s | %s |" % (b, fmt_byte(v), gc))
    w("")
    w("Redis (1 triệu người):")
    w("")
    w("| Instance | Khoản | Dung lượng |")
    w("|---|---|---|")
    for k, ct in kq1m["redis"].items():
        for m, v in ct:
            w("| %s | %s | %s |" % (k, m, fmt_byte(v)))
    w("")
    w("Kafka (1 triệu người, giữ 7 ngày):")
    w("")
    w("| Topic | Tin / ngày | Byte / tin (nén) | Dung lượng giữ |")
    w("|---|---|---|---|")
    for b in kq1m["kafka"]:
        w("| %s | %s | %.0f | %s |" % (b["topic"], fmt_so(b["msg_ngay"]), b["byte_msg"], fmt_byte(b["byte"])))
    w("")

    w("## 6. Kho nào chạm trần trước")
    w("")
    w("Mọi con số trên đều tuyến tính theo số người dùng (cùng bảng giả định), nên từ kết quả 1 triệu người suy ra được **số người dùng tối đa trước khi chạm trần** của từng kho (sau 1 năm, bảng giả định gốc):")
    w("")
    w("| Thứ tự | Kho / chỉ số | Kiểu | Chạm trần ở khoảng | Mức dùng ở 1 triệu người | Mở rộng thêm |")
    w("|---|---|---|---|---|---|")
    for i, r in enumerate(tran[:10]):
        w("| %d | %s | %s | %s người | %s | %s |" % (i + 1, r["kho"], r["kieu"], fmt_so(r["nmax"]), fmt_pct(r["ty_le_1m"]), r["mo_rong"]))
    w("")
    if tran:
        r0 = tran[0]
        w("**Chạm trần trước: %s** (%s), khoảng %s người dùng đăng ký sau 1 năm với bảng giả định gốc." % (r0["kho"], r0["kieu"], fmt_so(r0["nmax"])))
        kho_khan = [r for r in tran if r["mo_rong"].startswith("khó")]
        if kho_khan:
            r1 = kho_khan[0]
            w("")
            w("**Kho khó mở rộng nhất chạm trần trước: %s** (%s), khoảng %s người dùng. Kho \"dễ\" (MinIO, Kafka, ClickHouse, Elasticsearch) chỉ cần thêm nút khi chạm trần; Postgres thì phải đổi cách lưu / truy vấn nên cần làm sớm hơn." % (r1["kho"], r1["kieu"], fmt_so(r1["nmax"])))
    w("")
    w("### Độ nhạy (1 triệu người, 1 năm): ba kho gần trần nhất")
    w("")
    w("| Kịch bản thay đổi | Kho 1 | Kho 2 | Kho 3 |")
    w("|---|---|---|---|")
    for r in nhay:
        c = r["cao_nhat"]
        w("| %s | %s | %s | %s |" % (r["kich_ban"], "%s (%s)" % (c[0]["kho"], fmt_pct(c[0]["ty_le"])), "%s (%s)" % (c[1]["kho"], fmt_pct(c[1]["ty_le"])), "%s (%s)" % (c[2]["kho"], fmt_pct(c[2]["ty_le"]))))
    w("")

    w("## 7. Phương án theo thứ tự chi phí")
    w("")
    w("| Bước | Việc | Chi phí / đánh đổi |")
    w("|---|---|---|")
    for i, (ten, viec, cp) in enumerate(PHUONG_AN):
        w("| %d. %s | %s | %s |" % (i + 1, ten, viec, cp))
    w("")
    w("## 8. Phạm vi và độ tin cậy")
    w("")
    w("- Đây là ước tính từ bảng giả định, không phải đo; sai số lớn nhất nằm ở **kích thước thật của dòng lịch sử request** (thân request / response) và **tần suất hành vi**: đổi một giả định là chạy lại script.")
    w("- Chưa tính: sao chép (replica), bản sao lưu, bloat của Postgres giữa hai lần VACUUM, WAL, chỉ mục ClickHouse phụ, thuế (để hướng phát triển).")
    w("- Số đo byte / dòng lấy từ seed (dữ liệu công khai thật); bảng ít dòng dùng giá trị dự phòng (cột *Nguồn* ở mục 3).")
    return "\n".join(L) + "\n"


def main():
    duong = os.path.join(KQ, "do-byte.json")
    with open(duong, "r", encoding="utf-8") as f:
        do = json.load(f)
    mtime = os.path.getmtime(duong)
    import datetime
    goc_do = datetime.datetime.fromtimestamp(mtime).strftime("%d/%m/%Y %H:%M")

    kq_all = {}
    for n in NGUOI_DUNG:
        kq_all[str(n)] = {}
        for _ten, so_ngay in THOI_GIAN:
            kt = KichThuoc(do)
            kq = tinh_tat_ca(n, so_ngay, A, kt)
            kq["kt"] = kt
            kq_all[str(n)][str(so_ngay)] = kq

    tran = tran_nguoi_dung(A, do)
    nhay = so_sanh_bien(A, do)
    md = viet_md(do, A, kq_all, tran, nhay, goc_do)

    # JSON: bo doi tuong kt (khong serialize duoc) va bang chi tiet
    js = {"gia_dinh": dict((k, {"gia_tri": v, "don_vi": d, "can_cu": c}) for (k, v, d, c) in GIA_DINH),
          "han_giu_ngay": HAN, "tran": dict((k, {"gia_tri": v[0], "ly_do": v[1]}) for k, v in GIOI_HAN.items()),
          "do_byte_luc": goc_do, "ket_qua": {}, "tran_nguoi_dung": tran, "do_nhay": nhay}
    for n in NGUOI_DUNG:
        js["ket_qua"][str(n)] = {}
        for _ten, so_ngay in THOI_GIAN:
            kq = kq_all[str(n)][str(so_ngay)]
            js["ket_qua"][str(n)][str(so_ngay)] = {
                "kho": [{"kho": k, "byte": b, "tran": g, "ty_le": b / g} for (k, b, g) in don_vi_kho(kq)],
                "toc_do": [{"chi_so": k, "gia_tri": v, "tran": g} for (k, v, g) in han_toc_do(kq)],
                "postgres": dict((dv, [dict((kk, vv) for kk, vv in b.items()) for b in bs]) for dv, bs in kq["pg"].items()),
                "clickhouse": kq["ch"],
                "minio": [{"bucket": b, "mo_ta": g, "byte": v} for (b, g, v) in kq["minio"]],
                "kafka": kq["kafka"],
                "redis": dict((k, [{"khoan": m, "byte": v} for (m, v) in ct]) for k, ct in kq["redis"].items()),
                "elasticsearch": kq["es"],
                "tan_suat_ngay": kq["tan_suat"],
            }

    os.makedirs(KQ, exist_ok=True)
    with open(os.path.join(KQ, "tang-truong.md"), "w", encoding="utf-8", newline="\n") as f:
        f.write(md)
    with open(os.path.join(KQ, "tang-truong.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(js, f, ensure_ascii=False, indent=1)
    print("Da ghi ket-qua/tang-truong.md + .json")
    if tran:
        print("Cham tran truoc:", tran[0]["kho"], "~", int(tran[0]["nmax"]), "nguoi")


if __name__ == "__main__":
    sys.exit(main())
