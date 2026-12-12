"""API cua media-svc.

  GET  /media/v/{token}    — phat file mau (khong can dang nhap: token la quyen xem, song 5 phut). MOT kieu duy nhat:
                             file goc qua proxy, co Range (C23: khong con watermark / HLS / giai ma dau chim).
  GET  /media/xt/{token}   — ban xem truoc DUNG CHUNG tren the cho du an (3.40): anh nho / clip 15 giay, cache cong khai
"""

from fastapi import APIRouter, Request
from fastapi.responses import Response

from app.views import phuc_vu, phuc_vu_xem_truoc

router = APIRouter(prefix="/media")


@router.get("/v/{token}")
async def xem(token: str, request: Request) -> Response:
    return await phuc_vu(token, request)


@router.get("/xt/{token}")
async def xem_truoc(token: str, request: Request) -> Response:
    return await phuc_vu_xem_truoc(token, request)
