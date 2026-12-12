"""Phat file mau qua link co token (FP-03) — MOT kieu duy nhat (C23: bo watermark, bo HLS).

  GET /media/v/{token}   file goc, phat nguyen qua proxy (ho tro Range de tua am thanh / video).

Token ma hoa (AES-GCM) + het han ngan (storage.view_link_ttl, mac dinh 5 phut) — client khong biet khoa MinIO, khong
tu tao duoc link. Moi vai tro (chu du an, admin, labeler, reviewer, khach cong link) deu nhan file goc; truy nguoc
nguoi lam lo du lieu dua vao chu noi do FRONTEND ve (ma nguoi xem, C24), khong con dau trong file.
Video cat doan: moi cau la doan [a, b] cua file goc — frontend phat dung doan do (metadata segmentStart / segmentEnd);
server khong cat.
"""

import asyncio
import logging
import mimetypes
from datetime import datetime, timezone

from fastapi import Request
from fastapi.responses import Response, StreamingResponse

from app import xem_truoc
from app.config import settings
from app.errors import LoiApi
from app.grant import QuyenXem, TokenKhongHopLe, doc_khoa, giai_ma
from app.storage import KhongCoFile, kho

log = logging.getLogger(__name__)

# Trinh duyet khong luu dia, khong doan kieu, hien tai cho (khong hop "Luu file").
HEADER_CHONG_LUU = {
    "Cache-Control": "private, no-store, max-age=0",
    "Pragma": "no-cache",
    "X-Content-Type-Options": "nosniff",
    "Content-Disposition": "inline",
    "Referrer-Policy": "no-referrer",
}


def khoa_grant() -> bytes:
    return doc_khoa(settings().grant_key)


def _giai(token: str) -> QuyenXem:
    try:
        return giai_ma(khoa_grant(), token)
    except TokenKhongHopLe as ex:
        raise LoiApi(403, "link_khong_hop_le", "Link xem không hợp lệ.") from ex


def doc_quyen(token: str) -> QuyenXem:
    """Token xem mau (/media/v). Token ban xem truoc dung chung KHONG dung duoc o day — no khong gan nguoi xem."""
    q = _giai(token)
    if q.xem_truoc:
        raise LoiApi(403, "link_khong_hop_le", "Link xem không hợp lệ.")
    return q


def _loai_noi_dung(khoa: str) -> str:
    return mimetypes.guess_type(khoa)[0] or "application/octet-stream"


async def phuc_vu(token: str, request: Request) -> Response:
    q = doc_quyen(token)
    if q.het_han(datetime.now(timezone.utc)):
        raise LoiApi(410, "link_het_han", "Link xem đã hết hạn — tải lại trang để lấy link mới.")
    return await _phat_goc(q.storage_key, request)


# =====================================================================
# Phat file
# =====================================================================


async def _phat_goc(khoa: str, request: Request, header_goc: dict[str, str] | None = None) -> Response:
    """Phat nguyen file, ho tro 'Range: bytes=a-b' (trinh duyet tua am thanh / video). header_goc mac dinh: chong luu."""
    try:
        tt = await asyncio.to_thread(kho().thong_tin, khoa)
    except KhongCoFile as ex:
        raise LoiApi(404, "khong_co_file", "File mẫu không còn.") from ex

    loai = tt.content_type or _loai_noi_dung(khoa)
    if loai == "application/octet-stream":
        loai = _loai_noi_dung(khoa)
    headers = dict(HEADER_CHONG_LUU if header_goc is None else header_goc)
    headers["Accept-Ranges"] = "bytes"

    if tt.size == 0:
        return Response(b"", media_type=loai, headers=headers)

    pham_vi = _doc_range(request.headers.get("Range"), tt.size)
    if pham_vi is None:
        headers["Content-Length"] = str(tt.size)
        return StreamingResponse(kho().luong(khoa, 0, tt.size), media_type=loai, headers=headers)

    dau, cuoi = pham_vi
    headers["Content-Range"] = f"bytes {dau}-{cuoi}/{tt.size}"
    headers["Content-Length"] = str(cuoi - dau + 1)
    return StreamingResponse(kho().luong(khoa, dau, cuoi - dau + 1), status_code=206, media_type=loai, headers=headers)


def _doc_range(gia_tri: str | None, kich_thuoc: int) -> tuple[int, int] | None:
    """'bytes=a-b' | 'bytes=a-' | 'bytes=-n' → (dau, cuoi) bao gom; sai / nhieu doan thi phat ca file."""
    if not gia_tri or not gia_tri.startswith("bytes=") or "," in gia_tri or kich_thuoc == 0:
        return None
    a, _, b = gia_tri[len("bytes="):].strip().partition("-")
    try:
        if a == "":
            n = int(b)
            if n <= 0:
                return None
            return max(kich_thuoc - n, 0), kich_thuoc - 1
        dau = int(a)
        cuoi = int(b) if b else kich_thuoc - 1
    except ValueError:
        return None
    if dau > cuoi or dau >= kich_thuoc:
        return None
    return dau, min(cuoi, kich_thuoc - 1)


# =====================================================================
# Ban xem truoc DUNG CHUNG tren the cho du an (kien truc 3.40)
# =====================================================================

# Link doi moi ngay (token song tron ngay UTC) → cho trinh duyet / CDN giu 1 ngay; noi dung khong gan nguoi xem.
HEADER_XEM_TRUOC = {"Cache-Control": "public, max-age=86400, immutable"}


async def phuc_vu_xem_truoc(token: str, request: Request) -> Response:
    """Phat ban xem truoc da tao san (MinIO); chua co (du an chay tu truoc, event chua toi) thi tao tai cho mot lan."""
    q = _giai(token)
    if not q.xem_truoc or q.modality not in xem_truoc.TEN_FILE:
        raise LoiApi(403, "link_khong_hop_le", "Link xem không hợp lệ.")
    if q.het_han(datetime.now(timezone.utc)):
        raise LoiApi(410, "link_het_han", "Link xem đã hết hạn — tải lại trang để lấy link mới.")
    try:
        key = await xem_truoc.dam_bao(q.project_id, q.sample_id, q.modality, q.storage_key, q.bat_dau, q.ket_thuc)
    except KhongCoFile as ex:
        raise LoiApi(404, "khong_co_file", "File mẫu không còn.") from ex
    except xem_truoc.LoiMedia as ex:
        log.warning("Khong tao duoc ban xem truoc %s: %s", q.sample_id, ex)
        raise LoiApi(409, "media_hong", "File hỏng, không phát được.") from ex
    return await _phat_goc(key, request, HEADER_XEM_TRUOC)
