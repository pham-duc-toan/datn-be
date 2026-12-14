"""API noi bo cua ml-svc. KHONG qua gateway: chi service trong mang noi bo goi, kem X-Internal-Key.

POST /internal/embeddings {"texts": [...]} → {"model", "dim", "vectors": [[...]], "cached": n}
    Vector chuan hoa L2 (tich vo huong = cosine), cung thu tu voi texts. Cau da nhung (cung mo hinh,
    cung noi dung sau khi bo khoang trang thua) lay tu bo dem ml_db, khong nhung lai.
GET /internal/model → mo hinh dang dung, da nap xong chua.

Sai / thieu khoa → 404 (giong endpoint noi bo cua cac service C#: khong lo la endpoint ton tai).
"""

import asyncio
import hmac

from fastapi import APIRouter, Header, Request
from fastapi.responses import JSONResponse
from pydantic import BaseModel

from app.config import settings
from app.embedder import chuan_hoa


class YeuCauNhung(BaseModel):
    texts: list[str]


router = APIRouter()


def _loi(ma: int, code: str, chi_tiet: str) -> JSONResponse:
    return JSONResponse(status_code=ma, content={"title": code, "status": ma, "detail": chi_tiet, "code": code})


def _dung_khoa(khoa: str | None) -> bool:
    mong = settings().internal_api_key
    return bool(mong) and khoa is not None and hmac.compare_digest(khoa.encode(), mong.encode())


@router.get("/internal/model")
async def mo_hinh(request: Request, x_internal_key: str | None = Header(default=None)):
    if not _dung_khoa(x_internal_key):
        return _loi(404, "khong_tim_thay", "Không tìm thấy.")
    mh = request.app.state.mo_hinh
    return {"model": mh.ten, "ready": mh.san_sang()}


@router.post("/internal/reco/train")
async def hoc_goi_y(x_internal_key: str | None = Header(default=None)):
    """Chay NGAY mot lan hoc mo hinh goi y (doi ky thuat, E2E) — binh thuong worker chay moi dem."""
    if not _dung_khoa(x_internal_key):
        return _loi(404, "khong_tim_thay", "Không tìm thấy.")
    from app import db, reco_job
    # Moi luc chi MOT ban hoc (kiem-nhieu-ban 5.10): ban khac dang hoc → 409, goi lai sau.
    async with db.thu_khoa(db.KHOA_HOC_GOI_Y) as duoc:
        if not duoc:
            return _loi(409, "dang_hoc", "Đang có lần học khác chạy — thử lại sau.")
        return await asyncio.to_thread(reco_job.chay_mot_lan, settings())


@router.post("/internal/embeddings")
async def nhung(body: YeuCauNhung, request: Request, x_internal_key: str | None = Header(default=None)):
    if not _dung_khoa(x_internal_key):
        return _loi(404, "khong_tim_thay", "Không tìm thấy.")
    cfg = settings()
    if not body.texts:
        return _loi(400, "thieu_van_ban", "Cần ít nhất một câu.")
    if len(body.texts) > cfg.max_texts:
        return _loi(400, "qua_nhieu_van_ban", f"Tối đa {cfg.max_texts} câu một lần.")
    for i, t in enumerate(body.texts):
        if not t.strip():
            return _loi(400, "van_ban_rong", f"Câu thứ {i} rỗng.")
        if len(t) > cfg.max_chars:
            return _loi(400, "van_ban_qua_dai", f"Câu thứ {i} dài hơn {cfg.max_chars} ký tự.")

    mh = request.app.state.mo_hinh
    kho = request.app.state.kho
    # Khoa bo dem = nguyen van cau da chuan hoa (3.58) — khong bam, hai cau khac nhau khong bao gio chung vector.
    khoa = [chuan_hoa(t) for t in body.texts]
    co_san = await kho.lay(mh.ten, list(dict.fromkeys(khoa)))

    # Moi noi dung chua co nhung MOT lan (nhieu nguoi chep y het, hoac gui lai).
    can: dict[bytes, str] = {}
    for k, t in zip(khoa, body.texts):
        if k not in co_san and k not in can:
            can[k] = t
    if can:
        moi = await asyncio.to_thread(mh.nhung, list(can.values()))
        ban_ghi = dict(zip(can.keys(), moi))
        await kho.luu(mh.ten, ban_ghi)
        co_san.update(ban_ghi)

    vectors = [co_san[k] for k in khoa]
    return {"model": mh.ten, "dim": len(vectors[0]), "vectors": vectors, "cached": len(body.texts) - len(can)}
