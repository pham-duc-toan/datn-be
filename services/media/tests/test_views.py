"""Phat file goc qua /media/v/{token} (C23: MOT kieu duy nhat): doc header Range, token ma hoa + het han, loi."""

import base64
import json
import os
import time
import uuid

import httpx
import pytest
from cryptography.hazmat.primitives.ciphers.aead import AESGCM
from fastapi import FastAPI

from app import views
from app.api import router
from app.config import settings
from app.errors import LoiApi, xu_ly_loi_api
from app.grant import AAD, doc_khoa
from app.storage import KhongCoFile, ThongTin
from app.views import _doc_range

NOI_DUNG = bytes(range(200))


def test_doc_range():
    assert _doc_range(None, 100) is None
    assert _doc_range("bytes=0-9", 100) == (0, 9)
    assert _doc_range("bytes=90-", 100) == (90, 99)
    assert _doc_range("bytes=-10", 100) == (90, 99)
    assert _doc_range("bytes=50-500", 100) == (50, 99)
    assert _doc_range("bytes=200-300", 100) is None
    assert _doc_range("bytes=0-1,5-6", 100) is None
    assert _doc_range("items=0-1", 100) is None


def _token(**them) -> str:
    bay_gio = int(time.time())
    nd = {"v": 1, "g": str(uuid.uuid4()), "s": str(uuid.uuid4()), "p": str(uuid.uuid4()), "k": "p/a.mp4", "mo": "video",
          "u": str(uuid.uuid4()), "gs": None, "r": "labeler", "iat": bay_gio, "exp": bay_gio + 300, "a": 0.0, "b": 30.0}
    nd.update(them)
    nonce = os.urandom(12)
    du = nonce + AESGCM(doc_khoa(settings().grant_key)).encrypt(nonce, json.dumps(nd).encode(), AAD)
    return base64.urlsafe_b64encode(du).decode().rstrip("=")


class KhoGia:
    """Kho MinIO gia: chi co file p/a.mp4 (NOI_DUNG)."""

    def thong_tin(self, key: str) -> ThongTin:
        if key != "p/a.mp4":
            raise KhongCoFile(key)
        return ThongTin(size=len(NOI_DUNG), content_type="video/mp4")

    def luong(self, key: str, bat_dau: int, do_dai: int):
        yield NOI_DUNG[bat_dau:bat_dau + do_dai]


@pytest.fixture
def khach(monkeypatch) -> httpx.AsyncClient:
    monkeypatch.setattr(views, "kho", lambda: KhoGia())
    app = FastAPI()
    app.add_exception_handler(LoiApi, xu_ly_loi_api)
    app.include_router(router)
    return httpx.AsyncClient(transport=httpx.ASGITransport(app=app), base_url="http://media.test")


async def test_phat_ca_file_goc_khong_luu_dia(khach):
    r = await khach.get(f"/media/v/{_token()}")
    assert r.status_code == 200
    assert r.content == NOI_DUNG
    assert r.headers["content-type"] == "video/mp4"
    assert r.headers["accept-ranges"] == "bytes"
    assert r.headers["cache-control"] == "private, no-store, max-age=0"
    assert r.headers["content-disposition"] == "inline"


async def test_phat_dung_khoang_range_de_tua_video(khach):
    r = await khach.get(f"/media/v/{_token()}", headers={"Range": "bytes=10-19"})
    assert r.status_code == 206
    assert r.content == NOI_DUNG[10:20]
    assert r.headers["content-range"] == "bytes 10-19/200"
    assert r.headers["content-length"] == "10"

    r = await khach.get(f"/media/v/{_token()}", headers={"Range": "bytes=-5"})
    assert r.status_code == 206 and r.content == NOI_DUNG[-5:]

    r = await khach.get(f"/media/v/{_token()}", headers={"Range": "bytes=190-"})
    assert r.status_code == 206 and r.content == NOI_DUNG[190:] and r.headers["content-range"] == "bytes 190-199/200"


async def test_range_sai_thi_phat_ca_file(khach):
    r = await khach.get(f"/media/v/{_token()}", headers={"Range": "bytes=500-600"})
    assert r.status_code == 200 and r.content == NOI_DUNG


async def test_moi_vai_tro_deu_nhan_file_goc_nhu_nhau(khach):
    # Khong con nhanh "watermarked": labeler, reviewer, khach cong link, chu du an cung nhan nguyen file.
    for vai_tro, u, gs in (("labeler", str(uuid.uuid4()), None), ("reviewer", str(uuid.uuid4()), None),
                           ("guest", None, str(uuid.uuid4())), ("owner", str(uuid.uuid4()), None)):
        r = await khach.get(f"/media/v/{_token(r=vai_tro, u=u, gs=gs)}")
        assert r.status_code == 200 and r.content == NOI_DUNG, vai_tro


async def test_token_cu_con_truong_watermark_van_phat_file_goc(khach):
    # Token tao truoc C23 con song vai phut (co "m", "wt", "ws") — phat file goc, khong in chu.
    cu = _token(m="watermarked", wt="nguồn: x - gannhan.vn", ws="nguồn: gannhan.vn")
    r = await khach.get(f"/media/v/{cu}")
    assert r.status_code == 200 and r.content == NOI_DUNG


async def test_token_het_han_thi_410_va_khong_cho_gia_han(khach):
    het = _token(exp=int(time.time()) - 1)
    r = await khach.get(f"/media/v/{het}")
    assert r.status_code == 410
    assert r.json()["code"] == "link_het_han"
    # Het han la het han: khong co thoi gian gia han nhu HLS truoc day — doi link moi tu API.
    r = await khach.get(f"/media/v/{_token(exp=int(time.time()) - 3600)}", headers={"Range": "bytes=0-9"})
    assert r.status_code == 410


async def test_token_sai_hoac_bi_sua_thi_403(khach):
    token = _token()
    sua = token[:40] + ("B" if token[40] == "A" else "A") + token[41:]
    for sai in (sua, "khong-phai-token"):
        r = await khach.get(f"/media/v/{sai}")
        assert r.status_code == 403 and r.json()["code"] == "link_khong_hop_le"


async def test_token_xem_truoc_dung_chung_khong_dung_duoc_o_link_xem_mau(khach):
    # Ban xem truoc dung chung khong gan nguoi xem — khong cho lay file goc bang token nay.
    r = await khach.get(f"/media/v/{_token(xt=1, u=None, r='preview')}")
    assert r.status_code == 403


async def test_file_khong_con_thi_404(khach):
    r = await khach.get(f"/media/v/{_token(k='p/da-xoa.mp4')}")
    assert r.status_code == 404 and r.json()["code"] == "khong_co_file"


async def test_khong_con_duong_hls_va_giai_ma_watermark(khach):
    token = _token()
    assert (await khach.get(f"/media/v/{token}/index.m3u8")).status_code == 404
    assert (await khach.get(f"/media/v/{token}/c/1.ts")).status_code == 404
    assert (await khach.get(f"/media/v/{token}/p/dau.ts")).status_code == 404
    assert (await khach.post("/media/admin/watermark/decode", files={"file": ("x.flac", b"x")})).status_code == 404


class KhoKieuChung:
    """Kho gia: file PUT len link ky san khong kem Content-Type nen MinIO luu kieu chung (hoac rong)."""

    KIEU = {
        "p/a.mp4": "application/octet-stream",
        "p/b.webm": "binary/octet-stream",
        "p/c.mp3": "",
        "p/d.WAV": "Application/Octet-Stream; charset=binary",
        "p/e.m4a": None,
        "p/f.flac": "application/octet-stream",
        "p/g.mov": "application/octet-stream",
        "p/h.ogg": "application/octet-stream",
        "p/i.jpg": "application/octet-stream",
        "p/j.png": "binary/octet-stream",
        "p/k.webp": "application/octet-stream",
        "p/khong-duoi": "application/octet-stream",
        "p/la.xyz": "application/octet-stream",
        "p/giu.mp4": "video/webm",
    }

    def thong_tin(self, key: str) -> ThongTin:
        if key not in self.KIEU:
            raise KhongCoFile(key)
        return ThongTin(size=len(NOI_DUNG), content_type=self.KIEU[key])

    def luong(self, key: str, bat_dau: int, do_dai: int):
        yield NOI_DUNG[bat_dau:bat_dau + do_dai]


@pytest.fixture
def khach_kieu_chung(monkeypatch) -> httpx.AsyncClient:
    monkeypatch.setattr(views, "kho", lambda: KhoKieuChung())
    app = FastAPI()
    app.add_exception_handler(LoiApi, xu_ly_loi_api)
    app.include_router(router)
    return httpx.AsyncClient(transport=httpx.ASGITransport(app=app), base_url="http://media.test")


@pytest.mark.parametrize(
    "khoa, mo, mong_doi",
    [
        ("p/a.mp4", "video", "video/mp4"),
        ("p/b.webm", "video", "video/webm"),
        ("p/c.mp3", "audio", "audio/mpeg"),
        ("p/d.WAV", "audio", "audio/wav"),
        ("p/e.m4a", "audio", "audio/mp4"),
        ("p/f.flac", "audio", "audio/flac"),
        ("p/g.mov", "video", "video/quicktime"),
        ("p/h.ogg", "audio", "audio/ogg"),
        ("p/i.jpg", "image", "image/jpeg"),
        ("p/j.png", "image", "image/png"),
        ("p/k.webp", "image", "image/webp"),
        # Khong co duoi nhan ra: theo loai mau cua du an.
        ("p/khong-duoi", "video", "video/mp4"),
        ("p/la.xyz", "audio", "audio/mpeg"),
        # Kieu cu the MinIO da luu thi giu nguyen, khong suy lai theo duoi.
        ("p/giu.mp4", "video", "video/webm"),
    ],
)
async def test_kieu_chung_duoc_suy_lai_tu_duoi_file_hoac_loai_mau(khach_kieu_chung, khoa, mo, mong_doi):
    r = await khach_kieu_chung.get(f"/media/v/{_token(k=khoa, mo=mo)}")
    assert r.status_code == 200
    assert r.headers["content-type"] == mong_doi
    assert r.headers["x-content-type-options"] == "nosniff"


async def test_kieu_chung_van_ho_tro_range_206(khach_kieu_chung):
    r = await khach_kieu_chung.get(f"/media/v/{_token(k='p/a.mp4')}", headers={"Range": "bytes=10-19"})
    assert r.status_code == 206
    assert r.headers["content-type"] == "video/mp4"
    assert r.headers["content-range"] == f"bytes 10-19/{len(NOI_DUNG)}"
    assert r.content == NOI_DUNG[10:20]
