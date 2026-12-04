"""Diem uy tin labeler, thang 0-100 — logic thuan, de test va giai thich duoc (kien truc 3.43).

Uy tin cap nhat DAN theo tung bai da cham (trung binh truot co he so), khong doc lai lich su:

    diem_bai  = 100 x (w x vang + (1 - w) x dong_thuan)          tinh tren RIENG bai vua cham
    diem_moi  = (1 - alpha) x diem_cu + alpha x diem_bai

  vang       — ti le dung cau vang kiem tra trong bai (gold_correct / gold_total);
  dong_thuan — ti le cau giong da so tren cac cau so duoc cua bai (matched / comparable). Cau bo trong
               da tinh la "so duoc nhung khong giong" luc cham (cham.py), nen bo qua cau khong duoc loi.
  Thieu mot nguon thi lay nguon con lai; bai khong co cau nao duoc tinh → khong doi diem.

alpha chon theo SO CAU DUOC TINH cua bai (cau vang + cau so duoc): bai it cau → ket qua it dang tin → alpha
nho; bai nhieu cau → alpha lon. Nguoi moi bat dau tu diem khoi dau (quality.reputation_prior x 100).

diem_cu / diem_moi giu so thuc (reputations.score): lam tron moi lan thi alpha nho lam diem ket — VD alpha 0.1,
diem bai hon diem cu 4 → moi lan chi nhich 0.4, lam tron mat het.

Cac tham so la setting dong quality.reputation_* (admin-svc) — xem tham_so_hien_tai().
"""

from dataclasses import dataclass

from app import settings_store


@dataclass(frozen=True)
class ThamSo:
    trong_so_gold: float
    diem_khoi_dau: float      # 0-1
    alpha_nho: float
    alpha_vua: float
    alpha_lon: float
    vua_tu: int               # so cau duoc tinh tu muc nay → alpha_vua
    lon_tu: int               # so cau duoc tinh tu muc nay → alpha_lon


def tham_so_hien_tai() -> ThamSo:
    return ThamSo(
        trong_so_gold=settings_store.so_thuc(settings_store.REPUTATION_GOLD_WEIGHT),
        diem_khoi_dau=settings_store.so_thuc(settings_store.REPUTATION_PRIOR),
        alpha_nho=settings_store.so_thuc(settings_store.REPUTATION_ALPHA_SMALL),
        alpha_vua=settings_store.so_thuc(settings_store.REPUTATION_ALPHA_MEDIUM),
        alpha_lon=settings_store.so_thuc(settings_store.REPUTATION_ALPHA_LARGE),
        vua_tu=settings_store.so_nguyen(settings_store.REPUTATION_MEDIUM_FROM),
        lon_tu=settings_store.so_nguyen(settings_store.REPUTATION_LARGE_FROM),
    )


def diem_bai(gold_dung: int, gold_tong: int, khop: int, khop_tong: int, ts: ThamSo) -> float | None:
    """Diem 0-100 cua RIENG mot bai; None = bai khong co cau nao duoc tinh."""
    gold = gold_dung / gold_tong if gold_tong > 0 else None
    dong_thuan = khop / khop_tong if khop_tong > 0 else None
    if gold is not None and dong_thuan is not None:
        return 100 * (ts.trong_so_gold * gold + (1 - ts.trong_so_gold) * dong_thuan)
    if gold is not None:
        return 100 * gold
    if dong_thuan is not None:
        return 100 * dong_thuan
    return None


def he_so(so_cau: int, ts: ThamSo) -> float:
    """alpha theo so cau duoc tinh cua bai (xet muc lon truoc — admin dat nguoc hai moc van ra mot gia tri)."""
    if so_cau >= ts.lon_tu:
        return ts.alpha_lon
    if so_cau >= ts.vua_tu:
        return ts.alpha_vua
    return ts.alpha_nho


def cap_nhat(diem_cu: float | None, gold_dung: int, gold_tong: int, khop: int, khop_tong: int,
             ts: ThamSo) -> float | None:
    """Diem moi (so thuc 0-100) sau mot bai; None = bai khong co cau nao duoc tinh (giu nguyen).
    diem_cu None = nguoi moi → bat dau tu diem khoi dau."""
    d = diem_bai(gold_dung, gold_tong, khop, khop_tong, ts)
    if d is None:
        return None
    cu = 100 * ts.diem_khoi_dau if diem_cu is None else diem_cu
    a = he_so(gold_tong + khop_tong, ts)
    return max(0.0, min(100.0, (1 - a) * cu + a * d))


def cong_bo(diem: float) -> int:
    """Diem nguyen 0-100 phat ra ngoai (reputation.changed, view v_reputations)."""
    return max(0, min(100, round(diem)))
