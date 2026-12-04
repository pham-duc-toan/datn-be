"""Bo chay viec nen dung chung (kien truc 3.46): luat thu lai giong JobWorker ben C#."""

from datetime import timedelta

from app import viec_nen, xem_lai


def test_gian_cach_thu_lai_tang_gap_doi_toi_da_muoi_phut():
    assert viec_nen.gian_cach_thu_lai(0) == timedelta(seconds=30)
    assert viec_nen.gian_cach_thu_lai(1) == timedelta(seconds=30)
    assert viec_nen.gian_cach_thu_lai(2) == timedelta(minutes=1)
    assert viec_nen.gian_cach_thu_lai(3) == timedelta(minutes=2)
    assert viec_nen.gian_cach_thu_lai(5) == timedelta(minutes=8)
    assert viec_nen.gian_cach_thu_lai(6) == timedelta(minutes=10)
    assert viec_nen.gian_cach_thu_lai(50) == timedelta(minutes=10)


def test_cat_loi_theo_do_dai_va_mac_dinh_khi_trong():
    assert len(viec_nen.cat_loi("x" * 5000, "mac dinh")) == viec_nen.DO_DAI_LOI_TOI_DA
    assert viec_nen.cat_loi("   ", "mac dinh") == "mac dinh"
    assert viec_nen.cat_loi(None, "mac dinh") == "mac dinh"
    assert viec_nen.cat_loi("  loi  ", "mac dinh") == "loi"


def test_xem_lai_dang_ky_handler_loai_review():
    assert xem_lai.LOAI == "review"
    assert xem_lai.LOAI in viec_nen._dang_ky.handlers


def test_trang_thai_giong_ben_csharp():
    # TrangThaiViec ben C# (shared/persistence/Jobs/BackgroundJob.cs) — CHECK ck_jobs_state o ca hai database.
    assert (viec_nen.CHO_XU_LY, viec_nen.DANG_XU_LY, viec_nen.XONG, viec_nen.LOI) == \
        ("queued", "processing", "done", "failed")
