"""ml-svc: /health/live, /health/ready (DB), /metrics (giam sat 1a). Phan chi tiet cua telemetry.py duoc kiem o quality-svc
(ban chep giong het, co test doi chieu); o day kiem phan rieng cua ml-svc: phep kiem DB that bai thi 503 con live 200."""

import httpx
from fastapi import FastAPI
from sqlalchemy.ext.asyncio import create_async_engine

from app import main, telemetry


def _app(kiem_tra: list[telemetry.PhepKiem]) -> FastAPI:
    app = FastAPI()
    telemetry.gan_vao(app, "ml-svc", kiem_tra)
    return app


def _client(app: FastAPI) -> httpx.AsyncClient:
    return httpx.AsyncClient(transport=httpx.ASGITransport(app=app), base_url="http://test")


async def test_db_sap_thi_ready_503_con_live_200(monkeypatch):
    sap = create_async_engine("postgresql+asyncpg://u:p@127.0.0.1:1/x", connect_args={"timeout": 1})
    monkeypatch.setattr(main.db, "engine", lambda: sap)
    app = _app([telemetry.PhepKiem("db", main._kiem_db, giu_giay=0)])
    async with _client(app) as c:
        live = await c.get("/health/live")
        ready = await c.get("/health/ready")
    await sap.dispose()
    assert live.status_code == 200
    assert ready.status_code == 503
    assert ready.json()["problems"][0]["check"] == "db"


async def test_app_that_co_ba_duong_van_hanh_va_giu_health_cu():
    async with _client(main.app) as c:
        assert (await c.get("/health")).json() == {"status": "ok"}
        assert (await c.get("/health/live")).status_code == 200
        metrics = await c.get("/metrics")
    assert metrics.status_code == 200
    assert "python_gc_objects_collected_total" in metrics.text


async def test_metrics_co_crowd_event_consumed_total():
    async with _client(_app([])) as c:
        telemetry.ghi_event_da_nhan("project.graded", telemetry.KET_QUA_OK)
        r = await c.get("/metrics")
    assert 'crowd_event_consumed_total{' in r.text and 'event="project.graded"' in r.text
