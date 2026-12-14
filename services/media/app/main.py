"""Diem vao media-svc: phat file mau qua token (file goc, co Range) + tao ban xem truoc dung chung. KHONG co database.

Chay dev:  .venv/Scripts/python -m app.main     (cong 8109)
"""

import asyncio
import logging
from app.log_json import cau_hinh_log
from contextlib import asynccontextmanager

import aio_pika
import uvicorn
from fastapi import FastAPI

from app import settings_store, settings_sync, telemetry
from app.xem_truoc import XemTruocSan
from app.api import router
from app.config import settings
from app.errors import LoiApi, xu_ly_loi_api
from app.grant import doc_khoa

cau_hinh_log()
# Quan sat (giam sat 1a): dung TRUOC khi tao ket noi / HTTP de instrumentation bat duoc.
telemetry.khoi_tao("media-svc")
log = logging.getLogger("media-svc")


async def _kiem_rabbit() -> str | None:
    cfg = settings()
    return None if await telemetry.noi_duoc_tcp(cfg.rabbit_host, cfg.rabbit_port) else "khong_ket_noi_duoc_rabbitmq"


async def noi_rabbitmq(cfg) -> aio_pika.abc.AbstractRobustConnection:
    while True:
        try:
            return await aio_pika.connect_robust(
                host=cfg.rabbit_host, port=cfg.rabbit_port, login=cfg.rabbit_user, password=cfg.rabbit_password,
                virtualhost=cfg.rabbit_vhost, client_properties={"connection_name": cfg.service_name})
        except (aio_pika.exceptions.AMQPConnectionError, OSError) as ex:
            cho = settings_store.giay(settings_store.CONSUMERS_RECONNECT_DELAY)
            log.warning("Chua noi duoc RabbitMQ (%s), thu lai sau %ss", ex, cho)
            await asyncio.sleep(cho)


@asynccontextmanager
async def lifespan(app: FastAPI):
    cfg = settings()
    # Khoa sai thi dung ngay luc khoi dong, khong doi toi request dau tien.
    doc_khoa(cfg.grant_key)

    # Setting dong — kien truc 3.32: WARM-UP doc view v_settings cua admin_db truoc khi
    # nhan viec; chua doc duoc thi cho. Sau do doc lai dinh ky.
    await settings_sync.warm_up()
    dung = asyncio.Event()
    nap_lai = asyncio.create_task(settings_sync.vong_lap_nap_lai(dung), name="settings-reload")
    ket_noi = await noi_rabbitmq(cfg)
    # Du an bat dau chay: tao san ban xem truoc dung chung cho the cho du an (xem_truoc.py, kien truc 3.40).
    await XemTruocSan().bat_dau(ket_noi)
    log.info("media-svc san sang tren cong %s", cfg.port)
    try:
        yield
    finally:
        dung.set()
        await asyncio.gather(nap_lai, return_exceptions=True)
        await ket_noi.close()
        await settings_sync.dong()


app = FastAPI(title="media-svc", lifespan=lifespan)
app.add_exception_handler(LoiApi, xu_ly_loi_api)
app.include_router(router)
# /metrics, /health/live, /health/ready + span cho moi request. media-svc KHONG co database rieng: san sang = da qua warm-up
# setting (lifespan xong moi nhan request) + RabbitMQ (chi "degraded" khi sap, tru khi HEALTH_BROKER_REQUIRED=true).
telemetry.gan_vao(app, "media-svc", [telemetry.PhepKiem("rabbitmq", _kiem_rabbit, bat_buoc=False)])


@app.get("/health")
async def health() -> dict:
    return {"status": "ok"}


if __name__ == "__main__":
    uvicorn.run(app, host="0.0.0.0", port=settings().port, log_config=None)
