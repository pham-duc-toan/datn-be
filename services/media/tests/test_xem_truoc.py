"""Ban xem truoc dung chung (kien truc 3.40): ham thuan tao anh, kich thuoc video, doan clip, khoa MinIO. C23: khong in chu."""

import uuid

import cv2
import numpy as np

from app import xem_truoc


def _anh(rong: int, cao: int) -> bytes:
    anh = np.full((cao, rong, 3), 200, np.uint8)
    return cv2.imencode(".png", anh)[1].tobytes()


def test_anh_thu_nho_canh_dai_1080_va_khong_in_chu():
    ra = cv2.imdecode(np.frombuffer(xem_truoc.anh_xem_truoc(_anh(4000, 3000)), np.uint8), cv2.IMREAD_COLOR)
    assert ra.shape[1] == 1080 and ra.shape[0] == 810
    # Anh phang: khong con chu o goc nao (JPEG co nhieu nho nen cho sai so nho).
    assert np.abs(ra.astype(int) - 200).max() <= 3


def test_anh_nho_giu_nguyen_kich_thuoc():
    ra = cv2.imdecode(np.frombuffer(xem_truoc.anh_xem_truoc(_anh(640, 480)), np.uint8), cv2.IMREAD_COLOR)
    assert ra.shape[:2] == (480, 640)
    assert np.abs(ra.astype(int) - 200).max() <= 3


def test_anh_hong_thi_bao_loi_media():
    import pytest

    with pytest.raises(xem_truoc.LoiMedia):
        xem_truoc.anh_xem_truoc(b"khong phai anh")


def test_kich_thuoc_video_toi_da_720p_canh_chan():
    assert xem_truoc.kich_thuoc_video(1920, 1080) == (1280, 720)
    assert xem_truoc.kich_thuoc_video(1081, 1921) == (406, 720)
    assert xem_truoc.kich_thuoc_video(641, 359) == (642, 360)


def test_doan_clip_15_giay_dau_doan_mau():
    assert xem_truoc.doan_clip(120.0, 240.0) == (120.0, 15.0)
    assert xem_truoc.doan_clip(10.0, 18.5) == (10.0, 8.5)
    assert xem_truoc.doan_clip(None, None) == (0.0, 15.0)


def test_khoa_tat_dinh_theo_du_an_va_mau_phien_ban_v2():
    p, s = uuid.uuid4(), uuid.uuid4()
    # v2: khong bao gio phat lai ban v1 (da in chu watermark) con sot trong MinIO.
    assert xem_truoc.khoa(p, s, "image") == f"{p}/_preview/v2/{s}/anh.jpg"
    assert xem_truoc.khoa(p, s, "video").endswith("/video.mp4")
    assert xem_truoc.khoa(p, s, "audio").endswith("/am.flac")


import shutil
import subprocess
from pathlib import Path

import pytest

co_ffmpeg = pytest.mark.skipif(shutil.which("ffmpeg") is None or shutil.which("ffprobe") is None, reason="can ffmpeg / ffprobe trong PATH")


@co_ffmpeg
def test_that_clip_video_cat_dung_doan_ha_720p_khong_in_chu(tmp_path: Path):
    goc = tmp_path / "goc.mp4"
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-f", "lavfi", "-i", "testsrc2=size=1280x960:rate=25:duration=30",
                    "-c:v", "libx264", "-preset", "ultrafast", "-pix_fmt", "yuv420p", str(goc)], check=True)
    dich = tmp_path / "video.mp4"
    xem_truoc._tao_video(goc, 5.0, 25.0, dich)
    tt = xem_truoc.tham_do_hinh(dich)
    assert tt.co_hinh and tt.cao == 720 and tt.rong == 960
    dai = subprocess.run(["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", str(dich)],
                         capture_output=True, text=True, check=True).stdout.strip()
    assert abs(float(dai) - 15.0) < 0.6


@co_ffmpeg
def test_that_file_khong_co_hinh_thi_bao_loi_media(tmp_path: Path):
    am = tmp_path / "am.wav"
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-f", "lavfi", "-i", "sine=frequency=440:duration=2", str(am)], check=True)
    with pytest.raises(xem_truoc.LoiMedia):
        xem_truoc._tao_video(am, None, None, tmp_path / "x.mp4")
    clip = tmp_path / "am.flac"
    xem_truoc._tao_am(am, None, None, clip)
    assert clip.stat().st_size > 0
