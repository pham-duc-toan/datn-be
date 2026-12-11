"""Q11 (tong-hop-dlq 1.3): moi video deu nhan, ke ca rat dai. Pha in chu chim dung chung co han; qua han thi giu
phan da in, phan con lai cat nhanh khong chu chim dung chung, noi tiep dung moc thoi gian → video luon dung duoc,
khong ket "dang xu ly", khong vao DLQ."""

import shutil
import subprocess
from pathlib import Path

import pytest

from app import ban_chuan, hls
from app.watermark_av import LoiMedia, ThongTinFile

co_ffmpeg = pytest.mark.skipif(shutil.which("ffmpeg") is None, reason="can ffmpeg trong PATH")


def test_han_chu_chim_10_phut_den_1_gio():
    assert hls.han_chu_chim(10.0) == hls.HAN_TOI_THIEU
    assert hls.han_chu_chim(600.0) == 1800.0
    assert hls.han_chu_chim(4 * 3600.0) == hls.HAN_CHU_CHIM_TOI_DA
    assert hls.han_phan_con_lai(4 * 3600.0) == 4 * 3600.0 * hls.HE_SO_HAN


def test_qua_han_chu_chim_thi_cat_tiep_phan_con_lai_khong_chu(monkeypatch, tmp_path: Path):
    """Gia lap: pha 1 dong xong 2 mang (0-2, 2-8) roi bi dung giua mang thu 3 → pha 2 cat [8, het] khong lop chu,
    noi so thu tu + lech thoi gian."""
    monkeypatch.setattr(hls, "tham_do", lambda _p: ThongTinFile(True, 640, 360, "25/1", False, 0, 0))
    monkeypatch.setattr(hls.chu_noi, "png_toan_khung", lambda *_a: b"png")
    lenh_da_chay: list[list[str]] = []

    def chay(lenh, capture_output, timeout):
        lenh_da_chay.append(lenh)
        if len(lenh_da_chay) == 1:
            (tmp_path / "c00000.ts").write_bytes(b"a")
            (tmp_path / "c00001.ts").write_bytes(b"b")
            (tmp_path / "c00002.ts").write_bytes(b"do dang")
            (tmp_path / "ds.csv").write_text("c00000.ts,0.000000,2.000000\nc00001.ts,2.000000,8.000000\n")
            raise subprocess.TimeoutExpired(lenh, timeout)
        (tmp_path / "ds2.csv").write_text("c00002.ts,0.000000,12.000000\nc00003.ts,12.000000,14.000000\n")
        return subprocess.CompletedProcess(lenh, 0, b"", b"")

    monkeypatch.setattr(hls.subprocess, "run", chay)
    cm = hls._cat_mot_doan(tmp_path / "goc.mp4", 100.0, 114.0, "nguon: e2e", tmp_path)

    assert [(m.ten, round(m.dai, 3)) for m in cm.mang] == [("c00000.ts", 2.0), ("c00001.ts", 6.0), ("c00002.ts", 4.0), ("c00003.ts", 2.0)]
    pha2 = lenh_da_chay[1]
    assert pha2[pha2.index("-ss") + 1] == "108.000" and pha2[pha2.index("-t") + 1] == "6.000"
    assert "-filter_complex" not in pha2 and pha2[pha2.index("-preset") + 1] == "ultrafast"
    assert pha2[pha2.index("-segment_start_number") + 1] == "2"
    assert pha2[pha2.index("-output_ts_offset") + 1] == "8.000"
    assert pha2[pha2.index("-segment_times") + 1] == "4.000"       # moc 12 cua doan → 4 giay tinh tu 8
    assert pha2[pha2.index("-force_key_frames") + 1] == "0,4.000"
    assert not (tmp_path / "c00002.ts").exists() or (tmp_path / "c00002.ts").read_bytes() != b"do dang"


def test_ca_phan_cat_nhanh_cung_qua_han_thi_bao_loi_de_hieu(monkeypatch, tmp_path: Path):
    monkeypatch.setattr(hls, "tham_do", lambda _p: ThongTinFile(True, 640, 360, "25/1", False, 0, 0))
    monkeypatch.setattr(hls.chu_noi, "png_toan_khung", lambda *_a: b"png")

    def chay(lenh, capture_output, timeout):
        raise subprocess.TimeoutExpired(lenh, timeout)

    monkeypatch.setattr(hls.subprocess, "run", chay)
    with pytest.raises(hls.LoiQuaLau) as loi:
        hls._cat_mot_doan(tmp_path / "goc.mp4", 0.0, 3600.0, "nguon: e2e", tmp_path)
    assert "quá lâu" in ban_chuan.cau_cho_nguoi_thue(loi.value)


@co_ffmpeg
def test_that_qua_han_van_ra_du_video_dung_thoi_luong(monkeypatch, tmp_path: Path):
    """ffmpeg that: video 40 giay 1280x720, han in chu chim 1 giay → phan lon cat nhanh; tong thoi luong van ~40 giay."""
    goc = tmp_path / "goc.mp4"
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-f", "lavfi", "-i", "testsrc2=size=1280x720:rate=25:duration=40",
                    "-c:v", "libx264", "-preset", "ultrafast", "-pix_fmt", "yuv420p", str(goc)], check=True)
    monkeypatch.setattr(hls, "han_chu_chim", lambda _d: 1.0)
    ra = tmp_path / "ra"
    ra.mkdir()
    cm = hls._cat_mot_doan(goc, 0.0, 40.0, "nguon: e2e", ra)
    assert abs(sum(m.dai for m in cm.mang) - 40.0) < 0.2
    assert [m.ten for m in cm.mang] == [f"c{i:05d}.ts" for i in range(len(cm.mang))]
    assert all((ra / m.ten).stat().st_size > 0 for m in cm.mang)
    # Moc chia mang van dung luoi (mang dau 2 giay, cuoi 2 giay — de in chu rieng nguoi xem luc phat).
    assert abs(cm.mang[0].dai - 2.0) < 0.05 and abs(cm.mang[-1].dai - 2.0) < 0.05


def test_cau_cho_nguoi_thue_khong_lo_chi_tiet_ky_thuat():
    assert ban_chuan.cau_cho_nguoi_thue(LoiMedia("file khong co hinh")) == "File không có hình ảnh (không phải video)."
    hong = ban_chuan.cau_cho_nguoi_thue(LoiMedia("khong cat duoc video: [h264 @ 0x55] Invalid NAL unit size"))
    assert "hỏng" in hong and "NAL" not in hong
