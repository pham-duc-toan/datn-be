"""Quan sat (giam sat 1a): /health/live + /health/ready, /metrics co ten so lieu trong hop dong, traceparent noi tiep qua tin,
log JSON co trace_id. Khong can CSDL / broker that."""

import asyncio
import json
import logging
from pathlib import Path

import httpx
from fastapi import FastAPI
from opentelemetry import trace

from app import telemetry
from app.log_json import _JsonFormatter


def _app(kiem_tra: list[telemetry.PhepKiem]) -> FastAPI:
    app = FastAPI()
    telemetry.gan_vao(app, "thu-svc", kiem_tra)
    return app


def _client(app: FastAPI) -> httpx.AsyncClient:
    return httpx.AsyncClient(transport=httpx.ASGITransport(app=app), base_url="http://test")


async def _on() -> str | None:
    return None


async def _hong() -> str | None:
    return "khong_ket_noi_duoc_db"


async def _nem_loi() -> str | None:
    raise RuntimeError("Host=db;Password=mat_khau_bi_mat")


async def test_live_luon_200_ke_ca_khi_phep_kiem_hong():
    async with _client(_app([telemetry.PhepKiem("db", _hong, giu_giay=0)])) as c:
        r = await c.get("/health/live")
    assert r.status_code == 200
    assert r.json()["status"] == "live"


async def test_ready_503_kem_ly_do_khi_phep_kiem_bat_buoc_hong():
    async with _client(_app([telemetry.PhepKiem("db", _hong, giu_giay=0)])) as c:
        r = await c.get("/health/ready")
    assert r.status_code == 503
    j = r.json()
    assert j["status"] == "not_ready"
    assert j["problems"] == [{"check": "db", "status": "unhealthy", "reason": "khong_ket_noi_duoc_db"}]


async def test_ready_200_khi_moi_phep_kiem_dat():
    async with _client(_app([telemetry.PhepKiem("db", _on)])) as c:
        r = await c.get("/health/ready")
    assert r.status_code == 200
    assert r.json() == {"status": "ready", "problems": []}


async def test_ready_van_200_nhung_degraded_khi_chi_broker_hong(monkeypatch):
    monkeypatch.delenv("HEALTH_BROKER_REQUIRED", raising=False)
    kiem = [telemetry.PhepKiem("db", _on), telemetry.PhepKiem("rabbitmq", _hong, bat_buoc=False, giu_giay=0)]
    async with _client(_app(kiem)) as c:
        r = await c.get("/health/ready")
    assert r.status_code == 200
    assert r.json()["status"] == "degraded"
    assert r.json()["problems"][0]["check"] == "rabbitmq"


async def test_broker_bat_buoc_khi_dat_bien_moi_truong(monkeypatch):
    monkeypatch.setenv("HEALTH_BROKER_REQUIRED", "true")
    kiem = [telemetry.PhepKiem("rabbitmq", _hong, bat_buoc=False, giu_giay=0)]
    async with _client(_app(kiem)) as c:
        r = await c.get("/health/ready")
    assert r.status_code == 503


async def test_ready_khong_lo_noi_dung_exception():
    async with _client(_app([telemetry.PhepKiem("db", _nem_loi, giu_giay=0)])) as c:
        r = await c.get("/health/ready")
    assert r.status_code == 503
    assert "mat_khau_bi_mat" not in r.text
    assert "loi_khi_kiem_tra" in r.text


async def test_ready_503_khi_phep_kiem_treo_qua_han(monkeypatch):
    monkeypatch.setattr(telemetry, "HAN_MOT_PHEP_KIEM_GIAY", 0.2)

    async def treo() -> str | None:
        await asyncio.sleep(30)
        return None

    async with _client(_app([telemetry.PhepKiem("db", treo, giu_giay=0)])) as c:
        r = await c.get("/health/ready")
    assert r.status_code == 503
    assert "qua_han_kiem_tra" in r.text


async def test_ket_qua_phep_kiem_duoc_giu_vai_giay():
    so_lan = 0

    async def dem() -> str | None:
        nonlocal so_lan
        so_lan += 1
        return None

    async with _client(_app([telemetry.PhepKiem("db", dem)])) as c:
        for _ in range(5):
            assert (await c.get("/health/ready")).status_code == 200
    assert so_lan == 1


async def test_db_thuc_cua_quality_sap_thi_ready_503_con_live_200(monkeypatch):
    """Dung dung ham kiem DB cua quality-svc, tro engine toi cong khong co ai nghe."""
    from sqlalchemy.ext.asyncio import create_async_engine

    from app import main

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


async def test_metrics_co_http_server_duration_va_crowd_event_consumed_total():
    app = _app([])

    @app.get("/ping")
    async def ping() -> dict:
        return {"ok": True}

    async with _client(app) as c:
        # /health va /metrics cua kubelet / Prometheus khong tinh vao so lieu; dung mot duong nghiep vu gia.
        await c.get("/ping")
        telemetry.ghi_event_da_nhan("project.graded", telemetry.KET_QUA_OK)
        telemetry.ghi_event_da_nhan("project.graded", telemetry.KET_QUA_RETRY)
        telemetry.ghi_event_da_nhan("user.blocked", telemetry.KET_QUA_DEAD)
        r = await c.get("/metrics")
    assert r.status_code == 200
    text = r.text
    assert "http_server_request_duration_seconds_bucket" in text
    assert 'http_route="/ping"' in text
    assert 'http_route="/health/live"' not in text
    assert 'crowd_event_consumed_total{' in text
    assert 'event="project.graded"' in text and 'result="ok"' in text and 'result="retry"' in text
    assert 'event="user.blocked"' in text and 'result="dead"' in text
    # Chuan ky thuat cua tien trinh (prometheus_client; process_* chi co tren Linux — container).
    assert "python_gc_objects_collected_total" in text


async def test_gauge_nap_theo_chu_ky_hien_ten_dung_va_chua_doc_thi_khong_co_diem_do():
    async def doc_so_dong() -> list[tuple[str | None, int]]:
        return [(None, 12)]

    async def doc_tuoi() -> list[tuple[str | None, int]]:
        return [(None, 340)]

    async def doc_cham() -> list[tuple[str | None, int]]:
        return [(None, 4)]

    async def doc_lech() -> list[tuple[str | None, int]]:
        return [("ledger", 1), ("payment", 0)]

    chua_doc = telemetry.GaugeNapTheoChuKy("crowd.test.chua_doc", "mo ta", "{x}", doc_so_dong)
    g1 = telemetry.GaugeNapTheoChuKy("crowd.outbox.pending", "mo ta", "{message}", doc_so_dong)
    g2 = telemetry.GaugeNapTheoChuKy("crowd.outbox.oldest_age", "mo ta", "s", doc_tuoi)
    g3 = telemetry.GaugeNapTheoChuKy("crowd.grading.pending", "mo ta", "{project}", doc_cham)
    g4 = telemetry.GaugeNapTheoChuKy("crowd.reconciliation.mismatch_days", "mo ta", "{day}", doc_lech, ten_nhan="kind")
    async with _client(_app([])) as c:
        truoc = (await c.get("/metrics")).text
        for g in (g1, g2, g3, g4):
            await g.nap_mot_lan()
        sau = (await c.get("/metrics")).text

    assert not [d for d in truoc.splitlines() if d.startswith("crowd_outbox_pending")]
    assert not [d for d in sau.splitlines() if d.startswith("crowd_test_chua_doc")]
    dong = sau.splitlines()
    assert any(d.startswith("crowd_outbox_pending") and d.endswith(" 12.0") for d in dong), sau
    assert any(d.startswith("crowd_outbox_oldest_age_seconds") and d.endswith(" 340.0") for d in dong), sau
    assert any(d.startswith("crowd_grading_pending") and d.endswith(" 4.0") for d in dong), sau
    assert any(d.startswith("crowd_reconciliation_mismatch_days") and 'kind="ledger"' in d for d in dong), sau
    assert any(d.startswith("crowd_reconciliation_mismatch_days") and 'kind="payment"' in d for d in dong), sau
    del chua_doc


async def test_gauge_loi_doc_giu_gia_tri_cu():
    lan = 0

    async def doc() -> list[tuple[str | None, int]]:
        nonlocal lan
        lan += 1
        if lan > 1:
            raise RuntimeError("db sap")
        return [(None, 9)]

    g = telemetry.GaugeNapTheoChuKy("crowd.test.giu_gia_tri_cu", "mo ta", "{x}", doc, chu_ky=0.05)
    dung = asyncio.Event()
    viec = asyncio.create_task(g.vong_lap(dung))
    await asyncio.sleep(0.4)
    dung.set()
    await viec
    assert lan >= 2
    assert [o.value for o in g._callback(None)] == [9]


def test_traceparent_noi_tiep_giua_request_va_viec_gui_bat_dong_bo():
    tracer = trace.get_tracer("test")
    with tracer.start_as_current_span("POST /attempts/submit") as request:
        luu = telemetry.traceparent_hien_tai()
        trace_id = request.get_span_context().trace_id
    assert luu is not None and len(luu) == 55 and luu.startswith("00-" + format(trace_id, "032x"))

    # Tien trinh nen: khong con span nao dang chay; gan ngu canh da luu → span gui nam cung trace.
    assert telemetry.traceparent_hien_tai() is None
    token = telemetry.gan_traceparent(luu)
    try:
        with tracer.start_as_current_span("datn.events publish") as gui:
            assert gui.get_span_context().trace_id == trace_id
            assert gui.parent.span_id == int(luu.split("-")[2], 16)
            tin = telemetry.traceparent_hien_tai()
    finally:
        telemetry.go_traceparent(token)
    assert tin is not None and tin.split("-")[1] == luu.split("-")[1]
    assert telemetry.gan_traceparent(None) is None


def test_log_json_co_trace_id_va_span_id_khi_trong_span_va_khong_co_khi_ngoai_span():
    f = _JsonFormatter()
    ban_ghi = logging.LogRecord("x", logging.INFO, __file__, 1, "xin chao", None, None)

    ngoai = json.loads(f.format(ban_ghi))
    assert "trace_id" not in ngoai and "span_id" not in ngoai
    assert {"Timestamp", "LogLevel", "Category", "Message"} <= set(ngoai)

    with trace.get_tracer("test").start_as_current_span("viec") as span:
        trong = json.loads(f.format(ban_ghi))
        ctx = span.get_span_context()
    assert trong["trace_id"] == format(ctx.trace_id, "032x")
    assert trong["span_id"] == format(ctx.span_id, "016x")


def test_telemetry_py_giong_het_o_ca_ba_service_python():
    goc = (Path(__file__).resolve().parents[1] / "app" / "telemetry.py").read_bytes()
    for sv in ("ml", "media"):
        ban = Path(__file__).resolve().parents[2] / sv / "app" / "telemetry.py"
        assert ban.read_bytes() == goc, f"{sv}/app/telemetry.py khac quality/app/telemetry.py — sua thi chep sang ca ba"
