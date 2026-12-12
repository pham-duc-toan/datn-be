# Doc ket qua mo hinh tang truong (G5) de dien so vao the dich vu (3.3.7) va muc 3.5.
# Nguon: experiments/du-lieu/ket-qua/tang-truong.json (sinh boi experiments/du-lieu/mo_hinh_tang_truong.py).
# Sau khi seed lai + chay do_byte.py + mo_hinh_tang_truong.py, chay lai tao_bao_cao.py la so trong bao cao tu cap nhat.
import json
import os

GOC = os.path.dirname(os.path.abspath(__file__))
DUONG = os.path.normpath(os.path.join(GOC, "..", "..", "experiments", "du-lieu", "ket-qua", "tang-truong.json"))
GIB = 1024.0 ** 3
TIB = 1024.0 ** 4

DU_LIEU = None
if os.path.exists(DUONG):
    with open(DUONG, "r", encoding="utf-8") as _f:
        DU_LIEU = json.load(_f)

CO = DU_LIEU is not None
CHUA = "(chưa chạy mô hình)"


def _ket_qua(n, ngay):
    return DU_LIEU["ket_qua"][str(n)][str(ngay)]


def so(x):
    """Dinh dang so lon kieu tieng Viet: 12,2 triệu / 380 triệu / 1,6 nghìn."""
    if x >= 1e9:
        return ("%.1f tỉ" % (x / 1e9)).replace(".", ",")
    if x >= 1e6:
        return ("%.0f triệu" % (x / 1e6)) if x >= 1e8 else ("%.1f triệu" % (x / 1e6)).replace(".", ",")
    if x >= 1e3:
        return ("%.0f nghìn" % (x / 1e3)) if x >= 1e5 else ("%.1f nghìn" % (x / 1e3)).replace(".", ",")
    return "%.0f" % x


def byte(b):
    if b >= TIB:
        return ("%.1f TiB" % (b / TIB)).replace(".", ",")
    if b >= GIB:
        return (("%.0f GiB" if b >= 10 * GIB else "%.1f GiB") % (b / GIB)).replace(".", ",")
    if b >= 1024.0 ** 2:
        return (("%.0f MiB" if b >= 10 * 1024.0 ** 2 else "%.1f MiB") % (b / 1024.0 ** 2)).replace(".", ",")
    return ("%.0f KiB" % (b / 1024.0))


def kho_byte(ten, n=1000000, ngay=365):
    """Dung luong cua mot dong trong bang 'kho' (vd 'PostgreSQL · project')."""
    if not CO:
        return None
    for k in _ket_qua(n, ngay)["kho"]:
        if k["kho"] == ten:
            return k["byte"]
    return None


def kho_chuoi(ten, n=1000000, ngay=365):
    b = kho_byte(ten, n, ngay)
    return CHUA if b is None else byte(b)


def pg(dv, n=1000000, ngay=365):
    return kho_chuoi("PostgreSQL · " + dv, n, ngay)


def pg_bang(dv, bang, n=1000000, ngay=365):
    """(so dong, byte) cua mot bang Postgres."""
    if not CO:
        return None
    for b in _ket_qua(n, ngay)["postgres"].get(dv, []):
        if b["bang"] == bang:
            return b["dong"], b["byte"]
    return None


def pg_bang_chuoi(dv, bang, n=1000000, ngay=365):
    r = pg_bang(dv, bang, n, ngay)
    if r is None:
        return CHUA
    return "%s (%s dòng)" % (byte(r[1]), so(r[0]))


def ch_bang(bang, n=1000000, ngay=365):
    if not CO:
        return None
    for b in _ket_qua(n, ngay)["clickhouse"]:
        if b["bang"] == bang:
            return b["dong"], b["byte"]
    return None


def ch_bang_chuoi(bang, n=1000000, ngay=365):
    r = ch_bang(bang, n, ngay)
    if r is None:
        return CHUA
    return "%s (%s dòng)" % (byte(r[1]), so(r[0]))


def redis(ten, n=1000000, ngay=365):
    if not CO:
        return CHUA
    tong = 0.0
    for k in _ket_qua(n, ngay)["kho"]:
        if k["kho"] == "Redis · " + ten:
            tong = k["byte"]
    return byte(tong)


def toc_do(chi_so, n=1000000, ngay=365):
    if not CO:
        return None
    for k in _ket_qua(n, ngay)["toc_do"]:
        if k["chi_so"].startswith(chi_so):
            return k["gia_tri"]
    return None


def tan_suat(khoa, n=1000000, ngay=365):
    if not CO:
        return None
    return _ket_qua(n, ngay)["tan_suat_ngay"][khoa]


def gia_dinh(khoa):
    if not CO:
        return None
    return DU_LIEU["gia_dinh"][khoa]["gia_tri"]


def tran_nguoi_dung():
    """Danh sach {kho, nmax, ...} sap theo nmax tang dan."""
    if not CO:
        return []
    return DU_LIEU["tran_nguoi_dung"]


def bang_kho(ngay=365):
    """Cac dong cho bang 'Dung luong theo quy mo' (nhom Postgres nho thanh mot dong)."""
    if not CO:
        return []
    ns = [10000, 100000, 1000000]
    ket = []
    tran = {}
    for k in _ket_qua(1000000, ngay)["kho"]:
        tran[k["kho"]] = k["tran"]
    pg_lon = ["PostgreSQL · project", "PostgreSQL · ledger", "PostgreSQL · notification"]
    ten_khac = [k["kho"] for k in _ket_qua(1000000, ngay)["kho"]
                if k["kho"].startswith("PostgreSQL") and k["kho"] not in pg_lon]

    def gia(ten, n, d):
        for k in _ket_qua(n, d)["kho"]:
            if k["kho"] == ten:
                return k["byte"]
        return 0.0

    def hang(ten_hien, ds_ten, tran_b):
        vals = []
        for n in ns:
            vals.append(sum(gia(t, n, ngay) for t in ds_ten))
        thang = sum(gia(t, 1000000, 30) for t in ds_ten)
        return [ten_hien, byte(vals[0]), byte(vals[1]), byte(vals[2]), byte(thang), byte(tran_b)]

    for t in pg_lon:
        ket.append(hang(t.replace("PostgreSQL · ", "PostgreSQL – "), [t], tran[t]))
    ket.append(hang("PostgreSQL – %d CSDL còn lại" % len(ten_khac), ten_khac, tran["PostgreSQL · project"]))
    for t, hien in [("ClickHouse (mọi bảng)", "ClickHouse (mọi bảng)"), ("Elasticsearch · log", "Elasticsearch – log (7 ngày)"),
                    ("Redis · reco", "Redis – reco"), ("Redis · gate", "Redis – gate"), ("MinIO (mọi bucket)", "MinIO (mọi bucket)"),
                    ("Kafka (giữ 7 ngày)", "Kafka (giữ 7 ngày)")]:
        ket.append(hang(hien, [t], tran[t]))
    return ket


def minio(bucket, n=1000000, ngay=365):
    if not CO:
        return CHUA
    for b in _ket_qua(n, ngay)["minio"]:
        if b["bucket"] == bucket:
            return byte(b["byte"])
    return CHUA


def minio_tong(n=1000000, ngay=365):
    return kho_chuoi("MinIO (mọi bucket)", n, ngay)


def kafka(topic, n=1000000, ngay=365):
    """(tin / ngay, byte giu) cua mot topic."""
    if not CO:
        return None
    for b in _ket_qua(n, ngay)["kafka"]:
        if b["topic"] == topic:
            return b["msg_ngay"], b["byte"]
    return None
