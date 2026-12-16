"""Hinh kien truc CHI TIET (kieu draw.io): nguoi dung -> API Gateway -> 12 service (cong HTTP / gRPC) -> kho du lieu rieng
-> truc su kien RabbitMQ / Kafka; mui ten ghi giao thuc; dai duoi: giam sat, ELK, trien khai.

    py -3.12 hinh/sinh_kien_truc_chi_tiet.py      (chay trong bao-cao/nguon-sinh; can playwright + chromium)

Ra: bao-cao/hinh/png/h3_7b_kien_truc_chi_tiet.png (va .svg canh ben de sua tay neu can).
Nguon so lieu: docker-compose.demo.yml (cong, chuoi ket noi, gRPC), Program.cs (Kafka, lich su request), kien-truc-backend.md.
"""
import os
import sys
from xml.sax.saxutils import escape

GOC = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
RA = os.path.join(GOC, "..", "hinh", "png", "h3_7b_kien_truc_chi_tiet.png")

W, H = 1730, 1320
FONT = "Arial, Helvetica, sans-serif"

# mau
C_VIEN = "#333333"
C_REST = "#555555"
C_GRPC = "#7B2CBF"
C_HTTP = "#1565C0"
C_AMQP = "#E8590C"
C_KAFKA = "#222222"
C_DB = "#666666"

# ---------------------------------------------------------------- du lieu he thong
# (ten, cong, ngon ngu, vai tro, qua gateway?)
DV = [
    ("identity-svc", "HTTP :8101 · gRPC :9101", "C#", "tài khoản, phiên, xác minh"),
    ("project-svc", "HTTP :8102 · gRPC :9102", "C#", "dự án, bài làm, nhãn"),
    ("quality-svc", "HTTP :8201 · gRPC :9201", "Python", "chấm, gộp nhãn, uy tín"),
    ("ml-svc", "HTTP :8202 (chỉ nội bộ)", "Python", "vector nhúng, mô hình gợi ý"),
    ("ledger-svc", "HTTP :8105 · gRPC :9105", "C#", "sổ cái ghi kép, ký quỹ"),
    ("admin-svc", "HTTP :8111", "C#", "setting, duyệt, lịch sử request"),
    ("payment-svc", "HTTP :8106", "C#", "nạp tiền, chi rút"),
    ("link-svc", "HTTP :8107", "C#", "link rút gọn, chiến dịch"),
    ("gate-svc", "HTTP :8108", "C#", "cổng vượt link (tải cao)"),
    ("reco-svc", "HTTP :8112", "C#", "feed gợi ý, tìm kiếm"),
    ("media-svc", "HTTP :8109", "Python", "phát file mẫu theo token"),
    ("notification-svc", "HTTP :8110 · WebSocket", "C#", "thông báo, email"),
    ("assistant-svc", "HTTP :8113", "C#", "trợ lý trò chuyện, chỉ đọc"),
]
CHI_NOI_BO = {"ml-svc"}

# kho du lieu tung service: (loai, ten, mau nen)
PG, RD, CH, MN, ES, NG = "PostgreSQL", "Redis", "ClickHouse", "MinIO", "Elasticsearch", "ngoai"
MAU_KHO = {PG: "#DCEBFA", RD: "#FDE2E1", CH: "#FFF4C2", MN: "#E3F4E1", ES: "#E6F4F1", NG: "#FFFFFF"}
KHO = {
    "identity-svc": [(PG, "identity_db"), (MN, "ảnh căn cước")],
    "project-svc": [(PG, "project_db"), (MN, "dữ liệu mẫu"), (ES, "es-search (ghi)")],
    "quality-svc": [(PG, "quality_db")],
    "ml-svc": [(PG, "ml_db (pgvector)"), (CH, "đọc dữ liệu học"), (MN, "mô hình")],
    "ledger-svc": [(PG, "ledger_db"), (CH, "thống kê tiền")],
    "admin-svc": [(PG, "admin_db (setting)"), (CH, "request_log")],
    "payment-svc": [(PG, "payment_db"), (NG, "VNPay · MoMo · ZaloPay")],
    "link-svc": [(PG, "link_db")],
    "gate-svc": [(RD, "redis-gate"), (CH, "click_events"), (PG, "gate_db (outbox)"), (MN, "ảnh câu hỏi")],
    "reco-svc": [(PG, "reco_db"), (RD, "redis-reco"), (ES, "es-search (đọc)"), (CH, "feed_served")],
    "media-svc": [(MN, "file mẫu")],
    "notification-svc": [(PG, "notification_db"), (NG, "Mailpit (SMTP)")],
    "assistant-svc": [(PG, "assistant_db"), (NG, "Ollama (mô hình)")],
}
GHI_CHU_NGOAI = {"payment-svc": "HTTPS + webhook IPN", "notification-svc": "SMTP :1025",
                 "assistant-svc": "API chuẩn OpenAI :11434"}
# doc cheo qua VIEW chi doc cua chu du lieu (khong bang ban sao)
DOC_CHEO = {
    "identity-svc": "VIEW được notification, payment đọc",
    "quality-svc": "VIEW được identity đọc",
    "ledger-svc": "VIEW được gate, payment đọc",
    "admin-svc": "setting: mọi service đọc (1 kết nối / pod)",
    "link-svc": "VIEW được gate, ledger đọc",
    "gate-svc": "dự án, ngân sách, link nạp vào RAM từ VIEW",
    "project-svc": "VIEW được gate, reco đọc; ghi index tìm kiếm qua hàng đợi",
    "assistant-svc": "gọi API GET của 7 service bằng token người dùng",
}
AMQP = {"identity-svc", "project-svc", "quality-svc", "ledger-svc", "admin-svc", "payment-svc", "link-svc", "gate-svc",
        "reco-svc", "media-svc", "notification-svc"}
# Kafka: (phat, nhan, nhan chu)
KAFKA = {
    "project-svc": (True, True, "nhận nhãn từ cổng link · gửi lịch sử request"),
    "ledger-svc": (False, True, "nhận lượt vượt link hợp lệ (trả tiền)"),
    "admin-svc": (False, True, "nhận lịch sử request → ClickHouse"),
    "payment-svc": (True, False, "gửi lịch sử request"),
    "link-svc": (True, False, "gửi lịch sử request"),
    "gate-svc": (True, False, "gửi lượt vượt link (nhãn, tiền)"),
    "notification-svc": (True, False, "gửi lịch sử request"),
}
# goi dong bo noi bo: (ben goi, ben nhan, giao thuc, hai chieu)
GOI = [
    ("project-svc", "identity-svc", "gRPC", True),
    ("project-svc", "quality-svc", "gRPC", True),
    ("quality-svc", "ml-svc", "HTTP", False),
    ("ledger-svc", "project-svc", "gRPC", False),
    ("admin-svc", "ledger-svc", "gRPC", False),
    ("admin-svc", "quality-svc", "gRPC", False),
    ("admin-svc", "project-svc", "gRPC", False),
    ("ledger-svc", "identity-svc", "HTTP", False),
    ("admin-svc", "identity-svc", "gRPC", False),
    ("link-svc", "identity-svc", "HTTP", False),
]

# ---------------------------------------------------------------- bo cuc
Y0, HANG = 62, 80
X_DV, W_DV = 545, 172
X_KHO, W_KHO, H_KHO, GAP_KHO = 742, 96, 40, 9
X_RB, W_RB = 1172, 46
X_KF, W_KF = 1446, 46
X_GW, W_GW = 222, 70
Y_DAY = Y0 + HANG * len(DV) + 18      # dai duoi

o = []


def t(x, y, s, sz=12, w="normal", anchor="start", fill="#111", it=False, xoay=None):
    tr = ' transform="rotate(%d %.1f %.1f)"' % (xoay, x, y) if xoay is not None else ""
    o.append('<text x="%.1f" y="%.1f" font-family="%s" font-size="%s" font-weight="%s" text-anchor="%s" fill="%s"%s%s>%s</text>'
             % (x, y, FONT, sz, w, anchor, fill, ' font-style="italic"' if it else "", tr, escape(s)))


def hop(x, y, w, h, fill="#fff", stroke=C_VIEN, dash=None, rx=8, sw=1.3):
    o.append('<rect x="%.1f" y="%.1f" width="%.1f" height="%.1f" rx="%d" fill="%s" stroke="%s" stroke-width="%s"%s/>'
             % (x, y, w, h, rx, fill, stroke, sw, ' stroke-dasharray="%s"' % dash if dash else ""))


def tru(x, y, w, h, fill, nhan1, nhan2, nho=10.5):
    """Hinh tru (kho du lieu) kieu draw.io."""
    e = 7
    o.append('<path d="M%.1f %.1f v%.1f a%.1f %.1f 0 0 0 %.1f 0 v%.1f" fill="%s" stroke="%s" stroke-width="1.2"/>'
             % (x, y + e, h - 2 * e, w / 2, e, w, -(h - 2 * e), fill, C_VIEN))
    o.append('<ellipse cx="%.1f" cy="%.1f" rx="%.1f" ry="%d" fill="%s" stroke="%s" stroke-width="1.2"/>'
             % (x + w / 2, y + e, w / 2, e, fill, C_VIEN))
    t(x + w / 2, y + e + 15, nhan1, nho, "bold", "middle")
    t(x + w / 2, y + e + 27, nhan2, nho - 0.5, "normal", "middle")


def may(x, y, w, h, nhan1, nhan2):
    """Dich vu ben ngoai: dam may net dut."""
    hop(x, y + 2, w, h - 4, "#fff", "#888", "4 3", 16)
    t(x + w / 2, y + 16, nhan1, 10, "bold", "middle")
    t(x + w / 2, y + 28, nhan2, 9.5, "normal", "middle", "#444")


def mui(x1, y1, x2, y2, mau, net=None, dau="den", rong=1.3):
    m1 = ' marker-start="url(#tu-%s)"' % mau[1:] if dau in ("hai",) else ""
    m2 = ' marker-end="url(#den-%s)"' % mau[1:] if dau in ("den", "hai") else ""
    o.append('<line x1="%.1f" y1="%.1f" x2="%.1f" y2="%.1f" stroke="%s" stroke-width="%s"%s%s%s/>'
             % (x1, y1, x2, y2, mau, rong, ' stroke-dasharray="%s"' % net if net else "", m1, m2))


def cong(x1, y1, x2, y2, phinh, mau, net=None, hai=False, rong=1.5):
    m1 = ' marker-start="url(#tu-%s)"' % mau[1:] if hai else ""
    o.append('<path d="M%.1f %.1f C%.1f %.1f %.1f %.1f %.1f %.1f" fill="none" stroke="%s" stroke-width="%s"%s%s marker-end="url(#den-%s)"/>'
             % (x1, y1, x1 - phinh, y1, x2 - phinh, y2, x2, y2, mau, rong, ' stroke-dasharray="%s"' % net if net else "", m1, mau[1:]))


def nhan_nen(x, y, s, mau, sz=9.5):
    rong = len(s) * sz * 0.56 + 6
    o.append('<rect x="%.1f" y="%.1f" width="%.1f" height="%.1f" rx="3" fill="#fff" stroke="%s" stroke-width="0.8"/>'
             % (x - rong / 2, y - sz, rong, sz + 4, mau))
    t(x, y, s, sz, "bold", "middle", mau)


def dinh_nghia():
    mau = [C_REST, C_GRPC, C_HTTP, C_AMQP, C_KAFKA, C_DB, "#888888"]
    d = ["<defs>"]
    for m in mau:
        d.append('<marker id="den-%s" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto">'
                 '<path d="M0 0 L10 5 L0 10 z" fill="%s"/></marker>' % (m[1:], m))
        d.append('<marker id="tu-%s" viewBox="0 0 10 10" refX="1" refY="5" markerWidth="7" markerHeight="7" orient="auto">'
                 '<path d="M10 0 L0 5 L10 10 z" fill="%s"/></marker>' % (m[1:], m))
    d.append("</defs>")
    return "".join(d)


def y_hang(ten):
    return Y0 + HANG * [d[0] for d in DV].index(ten)


# ---------------------------------------------------------------- khung
hop(6, 6, W - 12, H - 12, "#fff", "#999", "6 4", 0, 1)
o.append('<line x1="200" y1="6" x2="200" y2="%d" stroke="#999" stroke-dasharray="6 4"/>' % (H - 6))
o.append('<line x1="200" y1="%d" x2="%d" y2="%d" stroke="#999" stroke-dasharray="6 4"/>' % (Y_DAY, W - 6, Y_DAY))

# ---------------------------------------------------------------- nguoi dung
t(103, 36, "Người dùng", 13, "bold", "middle")
hop(22, 300, 160, 92)
t(102, 324, "Web app (Next.js)", 13, "bold", "middle")
t(102, 342, ":5173", 11.5, "normal", "middle")
t(102, 360, "người thuê · labeler", 10.5, "normal", "middle", "#444")
t(102, 374, "quản trị viên", 10.5, "normal", "middle", "#444")
hop(22, 520, 160, 70, "#fff", C_VIEN, "5 3")
t(102, 545, "Trang vượt link", 13, "bold", "middle")
t(102, 563, "/g/{mã} — khách", 11, "normal", "middle", "#444")
mui(182, 330, X_GW, 330, C_REST)
t(185, 323, "HTTPS", 9, "bold", "start", C_REST)
mui(182, 370, X_GW, 370, C_REST, "5 3", "hai")
t(185, 363, "WS", 9, "bold", "start", C_REST)
hop(22, 420, 160, 72)
t(102, 444, "Ứng dụng Android", 13, "bold", "middle")
t(102, 462, "Kotlin · ba vai trò", 10.5, "normal", "middle", "#444")
mui(182, 440, X_GW, 440, C_REST)
t(185, 433, "HTTPS", 9, "bold", "start", C_REST)
mui(182, 478, X_GW, 478, C_REST, "5 3", "hai")
t(185, 471, "WS", 9, "bold", "start", C_REST)
mui(182, 555, X_GW, 555, C_REST)
t(185, 548, "HTTPS", 9, "bold", "start", C_REST)
# cong nghe
for i, (a, b) in enumerate([(".NET 10", "C# · ASP.NET Core"), ("Python 3.12", "FastAPI"), ("Next.js", "React · TypeScript"), ("Android", "Kotlin · MVVM")]):
    hop(30, 760 + i * 56, 144, 44, "#F5F5F5", "#BBB", None, 10, 1)
    t(102, 778 + i * 56, a, 11.5, "bold", "middle")
    t(102, 795 + i * 56, b, 10, "normal", "middle", "#555")

# ---------------------------------------------------------------- API gateway
t(X_GW + W_GW / 2, 34, "API Gateway", 13, "bold", "middle")
t(X_GW + W_GW / 2, 50, ":8080 (ngoài 18080)", 10.5, "normal", "middle")
hop(X_GW, Y0, W_GW, HANG * len(DV) - 6, "#fff", C_VIEN, "6 4", 12)
hop(X_GW + 13, Y0 + 40, W_GW - 26, HANG * len(DV) - 86, "#62F0F5", "#3BC9CF", None, 10)
xc, yc = X_GW + W_GW / 2, Y0 + HANG * len(DV) / 2
t(xc - 6, yc, "Ocelot · xác thực JWT · giới hạn tần suất (Redis) · thu hồi phiên", 12, "bold", "middle", "#0B3C40", xoay=-90)
t(xc + 10, yc, "gắn correlationId · ghi lịch sử request → Kafka · số liệu ở cổng vận hành :9464", 11, "normal", "middle", "#0B3C40", xoay=-90)
# redis cua gateway
tru(X_GW - 6, Y_DAY + 26, 82, 46, MAU_KHO[RD], "Redis", "redis-gateway")
mui(xc, Y0 + HANG * len(DV) - 6, xc, Y_DAY + 26, C_DB)

# ---------------------------------------------------------------- gateway -> service (REST)
for ten, cong_, nn, vt in DV:
    y = y_hang(ten)
    if ten in CHI_NOI_BO:
        continue
    mui(X_GW + W_GW, y + 40, X_DV, y + 40, C_REST, None, "den", 1.1)
nhan_nen(400, Y0 + 32, "REST / HTTP", C_REST, 9)

# ---------------------------------------------------------------- goi noi bo (gRPC / HTTP)
for k, (a, b, gt, hai) in enumerate(GOI):
    ya, yb = y_hang(a), y_hang(b)
    nhip = abs(ya - yb) // HANG
    phinh = 46 + 27 * nhip + (k % 3) * 6
    if yb < ya:
        y1, y2 = ya + 22, yb + 58
    else:
        y1, y2 = ya + 58, yb + 22
    mau = C_GRPC if gt == "gRPC" else C_HTTP
    cong(X_DV, y1, X_DV, y2, phinh, mau, None if gt == "gRPC" else "5 3", hai)
    nhan_nen(X_DV - phinh * 0.75 - 2, (y1 + y2) / 2 + 4, gt, mau, 8.5)

# ---------------------------------------------------------------- service + kho
for ten, cong_, nn, vt in DV:
    y = y_hang(ten)
    nen = "#FFFFFF" if nn == "C#" else "#F3ECFF"
    hop(X_DV, y + 6, W_DV, HANG - 12, nen, C_VIEN, "5 3" if ten in CHI_NOI_BO else None, 9)
    t(X_DV + W_DV / 2, y + 25, ten, 13, "bold", "middle")
    t(X_DV + W_DV / 2, y + 41, cong_, 10.5, "normal", "middle")
    t(X_DV + W_DV / 2, y + 56, "%s · %s" % (nn, vt), 9.5, "normal", "middle", "#555")
    # kho: duong ngang di sau cac hinh tru
    ds = KHO.get(ten, [])
    x_cuoi = X_KHO + (len(ds) - 1) * (W_KHO + GAP_KHO) + 4
    mui(X_DV + W_DV, y + 24, x_cuoi, y + 24, C_DB, None, "khong", 1)
    for i, (loai, ten_kho) in enumerate(ds):
        x = X_KHO + i * (W_KHO + GAP_KHO)
        if loai == NG:
            may(x, y + 4, 2 * W_KHO + GAP_KHO, H_KHO, ten_kho, GHI_CHU_NGOAI.get(ten, ""))
        else:
            tru(x, y + 4, W_KHO, H_KHO, MAU_KHO[loai], loai, ten_kho, 9.5)
    o.append('<line x1="%.1f" y1="%.1f" x2="%.1f" y2="%.1f" stroke="%s" stroke-width="1"/>'
             % (X_DV + W_DV, y + 24, X_KHO, y + 24, C_DB))
    if ten in DOC_CHEO:
        t(X_KHO, y + 56, DOC_CHEO[ten], 9.5, "normal", "start", "#555", True)

# ---------------------------------------------------------------- truc su kien
# Kafka ve TRUOC RabbitMQ: duong Kafka di "sau" thanh RabbitMQ
for ten, cong_, nn, vt in DV:
    y = y_hang(ten)
    if ten in KAFKA:
        phat, nhan, chu = KAFKA[ten]
        yk = y + 70
        if phat and nhan:
            mui(X_DV + W_DV, yk, X_KF, yk, C_KAFKA, None, "hai", 1.2)
        elif phat:
            mui(X_DV + W_DV, yk, X_KF, yk, C_KAFKA, None, "den", 1.2)
        else:
            mui(X_KF, yk, X_DV + W_DV, yk, C_KAFKA, None, "den", 1.2)
        t(X_RB + W_RB + 6, yk - 3, chu, 8.8, "normal", "start", "#222")
    if ten in AMQP:
        ya = y + 62
        mui(X_DV + W_DV, ya, X_RB, ya, C_AMQP, None, "hai", 1.2)

for x, w, nen, chu1, chu2, mau_chu in [
        (X_RB, W_RB, "#FFB26B", "RabbitMQ (AMQP) — sự kiện nghiệp vụ",
         "gửi qua outbox · nhận không xử lý trùng · tin lỗi để riêng", "#4A2300"),
        (X_KF, W_KF, "#3B3B3B", "Kafka — lịch sử request · lượt vượt link",
         "luồng khối lượng lớn · ghi xong mới xác nhận đã đọc", "#FFFFFF")]:
    y1, y2 = Y0, Y0 + HANG * len(DV) - 6
    o.append('<rect x="%d" y="%d" width="%d" height="%d" rx="%d" fill="%s" stroke="%s" stroke-width="1.3"/>'
             % (x, y1, w, y2 - y1, w // 2, nen, C_VIEN))
    o.append('<ellipse cx="%.1f" cy="%.1f" rx="%.1f" ry="8" fill="%s" stroke="%s" stroke-width="1.3"/>'
             % (x + w / 2, y1 + w / 2, w / 2 - 1, nen, C_VIEN))
    t(x + w / 2 - 4, (y1 + y2) / 2, chu1, 12.5, "bold", "middle", mau_chu, xoay=-90)
    t(x + w / 2 + 12, (y1 + y2) / 2, chu2, 10.5, "normal", "middle", mau_chu, xoay=-90)
t(X_RB + W_RB / 2, 50, ":5672", 10.5, "normal", "middle")
t(X_KF + W_KF / 2, 50, ":9092", 10.5, "normal", "middle")

# ---------------------------------------------------------------- chu giai (ben phai)
X_CG = 1512
hop(X_CG, Y0, 208, 400, "#FAFAFA", "#BBB", None, 8, 1)
t(X_CG + 12, Y0 + 22, "Chú giải", 13, "bold")
dong = [
    (C_REST, None, "den", "REST/HTTP qua gateway"),
    (C_GRPC, None, "den", "gRPC (HTTP/2, protobuf)"),
    (C_HTTP, "5 3", "den", "HTTP nội bộ (khoá nội bộ)"),
    (C_AMQP, None, "hai", "AMQP: phát / nhận sự kiện"),
    (C_KAFKA, None, "den", "Kafka: gửi / nhận luồng lớn"),
    (C_DB, None, "khong", "kết nối kho riêng của service"),
]
for i, (m, net, dau, chu) in enumerate(dong):
    yy = Y0 + 48 + i * 24
    mui(X_CG + 12, yy - 4, X_CG + 52, yy - 4, m, net, dau, 1.4)
    t(X_CG + 60, yy, chu, 10)
yy = Y0 + 48 + len(dong) * 24 + 6
hop(X_CG + 12, yy - 12, 40, 18, "#fff", C_VIEN, None, 4, 1)
t(X_CG + 60, yy + 1, "service C#", 10)
hop(X_CG + 12, yy + 12, 40, 18, "#F3ECFF", C_VIEN, None, 4, 1)
t(X_CG + 60, yy + 25, "service Python", 10)
hop(X_CG + 12, yy + 36, 40, 18, "#fff", C_VIEN, "5 3", 4, 1)
t(X_CG + 60, yy + 49, "không qua gateway", 10)
ghi = ["Mỗi service một kho dữ liệu riêng;",
       "đọc chéo chỉ qua VIEW chỉ đọc của",
       "chủ dữ liệu, không bảng bản sao.",
       "Đường nóng không gọi đồng bộ:",
       "gRPC / HTTP nội bộ chỉ cho việc nền,",
       "trang quản trị và chấm điểm.",
       "quality, media kiểm JWT bằng JWKS",
       "của identity-svc (HTTP)."]
for i, g in enumerate(ghi):
    t(X_CG + 12, yy + 80 + i * 15, g, 9.8, "normal", "start", "#444")

# trien khai
hop(X_CG, Y0 + 416, 208, 150, "#FAFAFA", "#BBB", None, 8, 1)
t(X_CG + 12, Y0 + 438, "Triển khai", 13, "bold")
for i, g in enumerate(["Docker Compose: toàn bộ hệ thống", "(dev, demo) hoặc chỉ kho dữ liệu.",
                       "Kubernetes (kind 3 nút) + Helm:", "13 service (trừ assistant), ≥ 2 bản,",
                       "HPA 2–4 bản cho gateway, project,", "gate, reco; probe sống / sẵn sàng."]):
    t(X_CG + 12, Y0 + 460 + i * 16, g, 9.8, "normal", "start", "#444")

# ---------------------------------------------------------------- dai duoi: giam sat + ELK
yb = Y_DAY + 18
t(320, yb + 4, "Giám sát", 13, "bold")
hop(320, yb + 14, 150, 52, "#EEF6FF", C_VIEN)
t(395, yb + 34, "OpenTelemetry Collector", 10.5, "bold", "middle")
t(395, yb + 50, "OTLP :4317 · lấy mẫu theo đuôi", 9.5, "normal", "middle", "#444")
hop(500, yb + 14, 110, 52, "#EEF6FF", C_VIEN)
t(555, yb + 34, "Tempo", 11, "bold", "middle")
t(555, yb + 50, "dấu vết", 9.5, "normal", "middle", "#444")
mui(470, yb + 40, 500, yb + 40, C_DB)
hop(320, yb + 80, 150, 52, "#EEF6FF", C_VIEN)
t(395, yb + 100, "Prometheus", 11, "bold", "middle")
t(395, yb + 116, "đọc /metrics mỗi 15 giây", 9.5, "normal", "middle", "#444")
hop(500, yb + 80, 110, 52, "#EEF6FF", C_VIEN)
t(555, yb + 100, "Grafana", 11, "bold", "middle")
t(555, yb + 116, "4 bảng theo dõi", 9.5, "normal", "middle", "#444")
mui(470, yb + 106, 500, yb + 106, C_DB)
mui(555, yb + 80, 555, yb + 66, C_DB)
hop(640, yb + 80, 130, 52, "#EEF6FF", C_VIEN)
t(705, yb + 100, "Alertmanager", 11, "bold", "middle")
t(705, yb + 116, "30 luật · email", 9.5, "normal", "middle", "#444")
# Prometheus -> Alertmanager: di vong duoi hang o (Grafana nam giua)
o.append('<path d="M395 %d v14 H705 v-12" fill="none" stroke="%s" stroke-width="1.2" marker-end="url(#den-%s)"/>'
         % (yb + 132, C_DB, C_DB[1:]))
t(640, yb + 30, "14 service gửi dấu vết (OTLP)", 9.5, "normal", "start", "#444")
t(640, yb + 44, "→ Collector; Prometheus đọc", 9.5, "normal", "start", "#444")
t(640, yb + 58, "/metrics của từng service", 9.5, "normal", "start", "#444")

X_ELK = 820
t(X_ELK, yb + 4, "Log tập trung (ELK)", 13, "bold")
for i, (a, b) in enumerate([("Filebeat", "log JSON stdout"), ("Elasticsearch", "chỉ mục log"), ("Kibana", "tra log theo mã vết")]):
    x = X_ELK + i * 140
    hop(x, yb + 14, 118, 52, "#E6F4F1", C_VIEN)
    t(x + 59, yb + 34, a, 11, "bold", "middle")
    t(x + 59, yb + 50, b, 9.5, "normal", "middle", "#444")
    if i:
        mui(x - 22, yb + 40, x, yb + 40, C_DB)
t(X_ELK, yb + 88, "Lịch sử request (nội dung hai chiều) đi qua Kafka rồi lưu ở ClickHouse; log", 9.8, "normal", "start", "#444")
t(X_ELK, yb + 103, "kỹ thuật đi ELK; mỗi dòng log mang mã vết để chuyển qua lại log ↔ dấu vết (Tempo).", 9.8, "normal", "start", "#444")

may(1290, yb + 14, 170, 52, "Mailpit (SMTP)", "email người dùng + cảnh báo")
o.append('<path d="M770 %d H1375 V%d" fill="none" stroke="#888888" stroke-width="1.2" stroke-dasharray="4 3" marker-end="url(#den-888888)"/>'
         % (yb + 120, yb + 66))
t(1000, yb + 134, "email cảnh báo", 9.5, "normal", "start", "#666", True)

svg = ('<svg xmlns="http://www.w3.org/2000/svg" width="%d" height="%d" viewBox="0 0 %d %d">%s<rect width="%d" height="%d" fill="#fff"/>%s</svg>'
       % (W, H, W, H, dinh_nghia(), W, H, "".join(o)))


def main():
    os.makedirs(os.path.dirname(RA), exist_ok=True)
    svg_ra = RA[:-4] + ".svg"
    with open(svg_ra, "w", encoding="utf-8") as f:
        f.write(svg)
    from playwright.sync_api import sync_playwright
    html = '<!DOCTYPE html><html><head><meta charset="utf-8"><style>body{margin:0}</style></head><body>%s</body></html>' % svg
    with sync_playwright() as p:
        b = p.chromium.launch()
        pg = b.new_page(viewport={"width": W, "height": H}, device_scale_factor=2.5)
        pg.set_content(html)
        pg.locator("svg").screenshot(path=RA)
        b.close()
    print("Da ghi", os.path.abspath(RA))


if __name__ == "__main__":
    sys.exit(main())
