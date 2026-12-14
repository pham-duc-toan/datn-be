"""media-svc: /health/live, /health/ready, /metrics (giam sat 1a). media khong co database rieng: ready = qua warm-up (lifespan)
+ RabbitMQ (chi "degraded", van 200, tru khi HEALTH_BROKER_REQUIRED=true)."""

import httpx
from fastapi import FastAPI

from app import main, telemetry


def _client(app: FastAPI) -> httpx.AsyncClient:
    return httpx.AsyncClient(transport=httpx.ASGITransport(app=app), base_url="http://test")


async def test_rabbit_sap_chi_degraded_van_200(monkeypatch):
    monkeypatch.delenv("HEALTH_BROKER_REQUIRED", raising=False)

    async def hong() -> str | None:
        return "khong_ket_noi_duoc_rabbitmq"

    app = FastAPI()
    telemetry.gan_vao(app, "media-svc", [telemetry.PhepKiem("rabbitmq", hong, bat_buoc=False, giu_giay=0)])
    async with _client(app) as c:
        live = await c.get("/health/live")
        ready = await c.get("/health/ready")
        monkeypatch.setenv("HEALTH_BROKER_REQUIRED", "true")
        bat_buoc = await c.get("/health/ready")
    assert live.status_code == 200
    assert ready.status_code == 200 and ready.json()["status"] == "degraded"
    assert bat_buoc.status_code == 503


async def test_kiem_tra_rabbit_that_tro_cong_khong_ai_nghe(monkeypatch):
    monkeypatch.setattr(main.settings(), "rabbit_host", "127.0.0.1")
    monkeypatch.setattr(main.settings(), "rabbit_port", 1)
    assert await main._kiem_rabbit() == "khong_ket_noi_duoc_rabbitmq"


async def test_app_that_co_ba_duong_van_hanh_va_giu_health_cu():
    async with _client(main.app) as c:
        assert (await c.get("/health")).json() == {"status": "ok"}
        assert (await c.get("/health/live")).status_code == 200
        metrics = await c.get("/metrics")
    assert metrics.status_code == 200
    assert "python_gc_objects_collected_total" in metrics.text
