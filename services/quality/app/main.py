"""Diem vao quality-svc: FastAPI + consumer RabbitMQ + outbox + worker viec cho (gRPC project-svc: gian lan, cham
lai, uy tin) + gRPC LabelAggregation (project-svc nho gop nhan, 3.24).

Chay dev:  .venv/Scripts/python -m app.main     (cong 8201 REST, 9201 gRPC)
"""

import asyncio
import logging
from app.log_json import cau_hinh_log
from contextlib import asynccontextmanager

import aio_pika
import uvicorn
from fastapi import FastAPI

from app import (
    cleanup, db, grpc_server, phan_tich_mo, processors, project_client, seeding, settings_store, settings_sync,
    telemetry, viec_cho,
)
from app.api import router
from app.config import settings
from app.contracts import (
    AttemptSubmitted, ProjectCancelled, ProjectCollectionFinished, ProjectCompleted,
)
from app.errors import LoiApi, xu_ly_khong_goi_duoc, xu_ly_loi_api
from app.messaging.consumer import Consumer
from app.messaging.outbox import Dispatcher
from sqlalchemy import text

cau_hinh_log()
# Quan sat (giam sat 1a): dung TRUOC khi tao ket noi CSDL / HTTP de instrumentation bat duoc.
telemetry.khoi_tao("quality-svc")
log = logging.getLogger("quality-svc")

# Gauge doc CSDL (nap theo chu ky, scrape khong cham CSDL). Tran 100000 dong: backlog lon hon thi so bao hoa (da la su co).
_TRAN = 100000


async def _doc_so_dong_outbox() -> list[tuple[str | None, int]]:
    async with db.session_factory()() as s:
        so = (await s.execute(text(
            f"SELECT count(*)::bigint FROM (SELECT 1 FROM outbox WHERE published_at IS NULL LIMIT {_TRAN}) t"))).scalar_one()
    return [(None, int(so))]


async def _doc_tuoi_outbox() -> list[tuple[str | None, int]]:
    async with db.session_factory()() as s:
        giay = (await s.execute(text(
            "SELECT COALESCE(EXTRACT(EPOCH FROM (now() - min(occurred_at))), 0)::float8 FROM "
            f"(SELECT occurred_at FROM outbox WHERE published_at IS NULL ORDER BY next_attempt_at LIMIT {_TRAN}) t"))).scalar_one()
    return [(None, max(0, int(giay)))]


async def _doc_cho_cham() -> list[tuple[str | None, int]]:
    # Du an da dong thu bai, cho cham (ix_project_gradings_cho: chi co dong graded_at IS NULL).
    async with db.session_factory()() as s:
        so = (await s.execute(text(
            f"SELECT count(*)::bigint FROM (SELECT 1 FROM project_gradings WHERE graded_at IS NULL LIMIT {_TRAN}) t"))).scalar_one()
    return [(None, int(so))]


async def _kiem_db() -> str | None:
    async with db.engine().connect() as conn:
        await conn.execute(text("SELECT 1"))
    return None


async def _kiem_rabbit() -> str | None:
    cfg = settings()
    return None if await telemetry.noi_duoc_tcp(cfg.rabbit_host, cfg.rabbit_port) else "khong_ket_noi_duoc_rabbitmq"

# Ten queue theo quy uoc "<service>.<event>" giong cac service C#. Khong nghe project.published nua: de bai
# doc qua gRPC tu project-svc luc can (3.22) — queue cu quality-svc.project-published phai xoa tren broker.
CONSUMERS = [
    # Moc dong du an — sau project.closed_data_retention thi chup bao cao roi xoa ket qua trung gian (archive.py).
    Consumer("quality-svc.project-completed", ProjectCompleted, processors.project_dong),
    Consumer("quality-svc.project-cancelled", ProjectCancelled, processors.project_dong),
    # Du an lam trung tam (docs 3.18): bai nop → hang cho (xet gian lan FM-07, cau mo), dong thu bai → cham.
    Consumer("quality-svc.attempt-submitted", AttemptSubmitted, processors.attempt_submitted),
    Consumer("quality-svc.collection-finished", ProjectCollectionFinished, processors.collection_finished),
]


async def noi_rabbitmq(cfg) -> aio_pika.abc.AbstractRobustConnection:
    """Lan noi DAU TIEN: connect_robust chi tu noi lai SAU khi da noi duoc, nen broker chua
    san sang luc khoi dong (vua tao lai container) thi phai tu thu lai — giong EventConsumer C#."""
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
    # Nhieu ban len cung luc (K8s >= 2 ban, cuon chieu): migration + role doc cheo chay NOI TIEP duoi khoa tu van
    # (kiem-nhieu-ban 5.5) — khong "relation already exists" / "tuple concurrently updated" lam pod chet.
    async with db.khoa_khoi_dong():
        await db.chay_migration()
        # Role chi doc view cho service khac (identity_reader doc v_reputations — kien truc 3.32).
        await db.dam_bao_role_doc()

    # Setting (kien truc 3.32): WARM-UP — doc view v_settings cua admin_db TRUOC moi viec khac (prefetch, chu ky
    # viec cho... doc tu day). admin_db chua tra loi thi cho, chua nhan viec nao.
    await settings_sync.warm_up()

    # Seed cung duoi khoa (idempotent: ON CONFLICT DO NOTHING) — ban den sau khong thay du lieu do dang.
    async with db.khoa_khoi_dong():
        await seeding.chay()

    ket_noi = await noi_rabbitmq(cfg)
    for c in CONSUMERS:
        await c.bat_dau(ket_noi)

    dung = asyncio.Event()
    gauges = [
        telemetry.GaugeNapTheoChuKy("crowd.outbox.pending", "So dong outbox chua gui (bao hoa o 100000).", "{message}", _doc_so_dong_outbox),
        telemetry.GaugeNapTheoChuKy("crowd.outbox.oldest_age", "Tuoi (giay) cua dong outbox chua gui cu nhat; 0 khi rong.", "s", _doc_tuoi_outbox),
        telemetry.GaugeNapTheoChuKy("crowd.grading.pending", "So du an da dong thu bai dang cho cham (bao hoa o 100000).", "{project}", _doc_cho_cham),
    ]
    viec_nen = [
        *[asyncio.create_task(g.vong_lap(dung), name=g.ten) for g in gauges],
        asyncio.create_task(Dispatcher().chay(dung), name="outbox"),
        asyncio.create_task(settings_sync.vong_lap_nap_lai(dung), name="settings-reload"),
        asyncio.create_task(cleanup.vong_lap(dung), name="don-du-lieu-qua-han"),
        # Cau tra loi mo (3.19): nhung cau qua ml-svc.
        asyncio.create_task(phan_tich_mo.vong_lap(dung), name="phan-tich-cau-mo"),
        # Viec can doc project-svc qua gRPC (3.22): xet gian lan, cham lai du an chua cham xong, uy tin.
        asyncio.create_task(viec_cho.vong_lap(dung), name="viec-cho"),
    ]
    may_grpc = await grpc_server.bat_dau()
    log.info("quality-svc san sang tren cong %s", cfg.port)
    try:
        yield
    finally:
        if may_grpc is not None:
            await may_grpc.stop(grace=5)
        dung.set()
        await asyncio.gather(*viec_nen, return_exceptions=True)
        await ket_noi.close()
        await project_client.dong()
        await settings_sync.dong()
        await db.dong()


app = FastAPI(title="quality-svc", lifespan=lifespan)
app.add_exception_handler(LoiApi, xu_ly_loi_api)
app.add_exception_handler(project_client.KhongGoiDuoc, xu_ly_khong_goi_duoc)
app.include_router(router)
# /metrics, /health/live, /health/ready + span cho moi request. Broker sap chi "degraded" (outbox giu tin) tru khi HEALTH_BROKER_REQUIRED=true.
telemetry.gan_vao(app, "quality-svc", [
    telemetry.PhepKiem("db", _kiem_db),
    telemetry.PhepKiem("rabbitmq", _kiem_rabbit, bat_buoc=False),
])


@app.get("/health")
async def health() -> dict:
    return {"status": "ok"}


if __name__ == "__main__":
    uvicorn.run(app, host="0.0.0.0", port=settings().port, log_config=None)
