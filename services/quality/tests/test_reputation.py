"""Uy tin trung binh truot (kien truc 3.43): diem moi = (1 - alpha) x diem cu + alpha x diem bai,
alpha theo so cau duoc tinh cua bai."""

import pytest

from app.reputation import ThamSo, cap_nhat, cong_bo, diem_bai, he_so

# Gia tri mac dinh cua setting quality.reputation_*.
TS = ThamSo(trong_so_gold=0.6, diem_khoi_dau=0.7, alpha_nho=0.1, alpha_vua=0.2, alpha_lon=0.3, vua_tu=10, lon_tu=50)


def test_bai_khong_co_cau_nao_duoc_tinh_thi_giu_nguyen():
    assert diem_bai(0, 0, 0, 0, TS) is None
    assert cap_nhat(83.0, 0, 0, 0, 0, TS) is None


def test_diem_bai_tron_vang_va_dong_thuan():
    # vang 4/5 = 0.8, dong thuan 15/20 = 0.75 → 100 x (0.6 x 0.8 + 0.4 x 0.75) = 78
    assert diem_bai(4, 5, 15, 20, TS) == pytest.approx(78)
    assert diem_bai(4, 5, 0, 0, TS) == pytest.approx(80)       # chi co cau vang
    assert diem_bai(0, 0, 15, 20, TS) == pytest.approx(75)     # chi co dong thuan


def test_he_so_theo_so_cau_duoc_tinh():
    assert he_so(9, TS) == 0.1
    assert he_so(10, TS) == 0.2
    assert he_so(49, TS) == 0.2
    assert he_so(50, TS) == 0.3
    # Admin dat nguoc hai moc: muc lon xet truoc, van ra mot gia tri.
    nguoc = ThamSo(0.6, 0.7, 0.1, 0.2, 0.3, vua_tu=50, lon_tu=10)
    assert he_so(20, nguoc) == 0.3


def test_nguoi_moi_bat_dau_tu_diem_khoi_dau():
    # Bai 5 cau, dung het → alpha 0.1: 0.9 x 70 + 0.1 x 100 = 73
    assert cap_nhat(None, 5, 5, 0, 0, TS) == pytest.approx(73)


def test_bai_cang_nhieu_cau_cang_keo_manh():
    # Diem cu 80, bai lam toan sai (0 diem):
    assert cap_nhat(80.0, 0, 0, 0, 5, TS) == pytest.approx(72)    # 5 cau  → alpha 0.1
    assert cap_nhat(80.0, 0, 0, 0, 20, TS) == pytest.approx(64)   # 20 cau → alpha 0.2
    assert cap_nhat(80.0, 0, 0, 0, 60, TS) == pytest.approx(56)   # 60 cau → alpha 0.3


def test_cau_bo_trong_tinh_la_sai():
    # Bai 10 cau co da so, lam dung 6, bo trong 4 → luc cham da ghi 6/10 (khong phai 6/6).
    assert diem_bai(0, 0, 6, 10, TS) == pytest.approx(60)


def test_giu_so_thuc_de_alpha_nho_khong_lam_diem_ket():
    # Bai 5 cau dong thuan 74% lien tiep, alpha 0.1. Lam tron moi lan: 70 → 70.4 → 70, ket mai.
    # Giu so thuc: 74 - 4 x 0.9^10 = 72.6 → cong bo 73.
    d = 70.0
    for _ in range(10):
        d = cap_nhat(d, 0, 0, 37, 50, ThamSo(0.6, 0.7, 0.1, 0.2, 0.3, vua_tu=1000, lon_tu=2000))
    assert d == pytest.approx(74 - 4 * 0.9 ** 10)
    assert cong_bo(d) == 73
