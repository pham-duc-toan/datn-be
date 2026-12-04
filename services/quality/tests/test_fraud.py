"""Luat chong gian lan (FM-07) — ham thuan, khong can DB.

Luat "chon cung mot dap an nhieu cau lien tiep" da bo (kien truc 3.45) — xem test_khong_con_luat_mot_nhan."""

from app import fraud
from app.fraud import ip_de_xet, nguong_qua_nhanh


def test_nguong_lay_max_toi_thieu_va_ti_le_trung_vi():
    assert nguong_qua_nhanh(None, 2.0, 0.25) == 2.0
    assert nguong_qua_nhanh(40.0, 2.0, 0.25) == 10.0
    assert nguong_qua_nhanh(4.0, 2.0, 0.25) == 2.0


def test_ip_noi_bo_bi_bo_qua_khi_bat_tuy_chon():
    assert ip_de_xet("127.0.0.1", True) is None
    assert ip_de_xet("10.88.0.1", True) is None
    assert ip_de_xet("127.0.0.1", False) == "127.0.0.1"
    assert ip_de_xet("203.113.5.9", True) == "203.113.5.9"
    assert ip_de_xet("khong-phai-ip", False) is None


def test_khong_con_luat_mot_nhan():
    for ten in ("chuoi_mot_nhan", "chuoi_dai_nhat", "dap_an_phan_loai", "_xet_mot_nhan", "la_qua_nhanh"):
        assert not hasattr(fraud, ten)
