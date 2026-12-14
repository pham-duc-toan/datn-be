"""Quan sat (giam sat 1a, docs/giam-sat-va-k8s.md): trace OpenTelemetry, /metrics cho Prometheus, /health/live + /health/ready.

Ban Python cua Crowd.BuildingBlocks.Observability ben C# — CUNG ten so lieu, CUNG duong kiem tra, CUNG bien moi truong:
  - OTEL_SERVICE_NAME            ten service (mac dinh la ten truyen vao);
  - OTEL_EXPORTER_OTLP_ENDPOINT  co thi gui trace theo lo o luong nen (khong co thi van tao span, khong gui di dau);
  - OTEL_TRACES_SAMPLER (+ _ARG) do SDK doc;
  - HEALTH_BROKER_REQUIRED=true  broker sap cung keo /health/ready ve 503 (mac dinh chi bao "degraded", van 200).

Cac service Python tach rieng nhau (khong co goi dung chung) nen file nay duoc CHEP nguyen ban sang ml-svc va media-svc;
sua o day thi sua ca ba (co test doi chieu trong tests/test_telemetry.py).
"""

import asyncio
import logging
import os
import time
from collections.abc import Awaitable, Callable, Sequence
from dataclasses import dataclass

from fastapi import FastAPI, Response
from fastapi.responses import JSONResponse
from opentelemetry import context as otel_context
from opentelemetry import metrics, trace
from opentelemetry.propagate import extract, inject

log = logging.getLogger(__name__)

# Ten so lieu dung chung — PHAI khop docs/giam-sat-va-k8s.md muc 2.2 (Prometheus tu them _total cho counter).
SO_LIEU_EVENT_DA_NHAN = "crowd.event.consumed"
KET_QUA_OK = "ok"
KET_QUA_RETRY = "retry"
KET_QUA_DEAD = "dead"

# Chu ky nap gauge doc CSDL (giay): scrape khong bao gio cham CSDL.
CHU_KY_GAUGE_GIAY = 15.0
# Giu ket qua phep kiem san sang (giay) de nhieu probe lien tiep khong don xuong CSDL.
GIU_KET_QUA_GIAY = 2.0
HAN_MOT_PHEP_KIEM_GIAY = 2.0

_da_khoi_tao = False
_dem_event = None


@dataclass(frozen=True)
class PhepKiem:
    """Mot phep kiem san sang. ham tra None = on, tra chuoi = ma ly do ngan (KHONG dua noi dung exception / chuoi ket noi)."""

    ten: str
    ham: Callable[[], Awaitable[str | None]]
    bat_buoc: bool = True
    giu_giay: float = GIU_KET_QUA_GIAY


def broker_bat_buoc() -> bool:
    return os.getenv("HEALTH_BROKER_REQUIRED", "").strip().lower() == "true"


def khoi_tao(ten_mac_dinh: str) -> None:
    """Dung TracerProvider + MeterProvider (Prometheus) va gan instrumentation dung chung. Goi MOT lan, o muc module cua main.py
    (truoc khi tao ket noi CSDL / HTTP de instrumentation bat duoc)."""
    global _da_khoi_tao, _dem_event
    if _da_khoi_tao:
        return
    _da_khoi_tao = True

    # Bo ngu nghia ten moi cua OpenTelemetry: http.server.request.duration (giay) → http_server_request_duration_seconds.
    os.environ.setdefault("OTEL_SEMCONV_STABILITY_OPT_IN", "http")

    from opentelemetry.exporter.prometheus import PrometheusMetricReader
    from opentelemetry.sdk.metrics import MeterProvider
    from opentelemetry.sdk.resources import Resource
    from opentelemetry.sdk.trace import TracerProvider

    ten = os.getenv("OTEL_SERVICE_NAME", "").strip() or ten_mac_dinh
    tai_nguyen = Resource.create({"service.name": ten})

    nha_cung_cap_trace = TracerProvider(resource=tai_nguyen)
    if os.getenv("OTEL_EXPORTER_OTLP_ENDPOINT", "").strip() or os.getenv("OTEL_EXPORTER_OTLP_TRACES_ENDPOINT", "").strip():
        # Gui theo lo o luong nen: Collector chua chay chi lam lo bi bo, khong chan / lam cham request.
        from opentelemetry.exporter.otlp.proto.grpc.trace_exporter import OTLPSpanExporter
        from opentelemetry.sdk.trace.export import BatchSpanProcessor

        nha_cung_cap_trace.add_span_processor(BatchSpanProcessor(OTLPSpanExporter()))
    trace.set_tracer_provider(nha_cung_cap_trace)

    metrics.set_meter_provider(MeterProvider(resource=tai_nguyen, metric_readers=[PrometheusMetricReader()]))
    _dem_event = metrics.get_meter("crowd").create_counter(
        SO_LIEU_EVENT_DA_NHAN, unit="{event}",
        description="So tin su kien da nhan, theo loai su kien va ket cuc (ok | retry | dead).")

    _gan_instrumentation()


def _gan_instrumentation() -> None:
    """HTTP ra (httpx), SQL (SQLAlchemy / asyncpg qua SQLAlchemy), tin RabbitMQ (aio-pika: tu chep / doc header traceparent),
    gRPC (neu service dung). Thieu goi nao thi bo qua goi do (ml-svc khong co aio-pika / grpc)."""
    for ten_goi, dat in (
        ("opentelemetry.instrumentation.httpx", "HTTPXClientInstrumentor"),
        ("opentelemetry.instrumentation.sqlalchemy", "SQLAlchemyInstrumentor"),
        ("opentelemetry.instrumentation.aio_pika", "AioPikaInstrumentor"),
    ):
        try:
            module = __import__(ten_goi, fromlist=[dat])
            getattr(module, dat)().instrument()
        except ImportError:
            log.debug("Khong co %s — bo qua", ten_goi)
        except Exception:  # noqa: BLE001 — quan sat khong duoc lam chet service
            log.warning("Khong bat duoc %s", ten_goi, exc_info=True)

    try:
        from opentelemetry.instrumentation.grpc import GrpcAioInstrumentorClient, GrpcAioInstrumentorServer

        GrpcAioInstrumentorServer().instrument()
        GrpcAioInstrumentorClient().instrument()
    except ImportError:
        log.debug("Khong co opentelemetry-instrumentation-grpc — bo qua")
    except Exception:  # noqa: BLE001
        log.warning("Khong bat duoc instrumentation gRPC", exc_info=True)


def ghi_event_da_nhan(event: str, ket_qua: str) -> None:
    """Ghi MOT lan nhan tin. `event` la loai su kien (tap huu han), KHONG bao gio truyen id."""
    if _dem_event is not None:
        _dem_event.add(1, {"event": event, "result": ket_qua})


def traceparent_hien_tai() -> str | None:
    """traceparent cua span dang chay (None neu khong co) — chep vao dong outbox de span gui noi tiep trace goc."""
    mang: dict[str, str] = {}
    inject(mang)
    return mang.get("traceparent")


def gan_traceparent(traceparent: str | None) -> object | None:
    """Dat span dang chay = ngu canh da luu (de span gui cua aio-pika noi tiep). Tra token de go ra bang go_traceparent."""
    if not traceparent:
        return None
    return otel_context.attach(extract({"traceparent": traceparent}))


def go_traceparent(token: object | None) -> None:
    if token is not None:
        otel_context.detach(token)


def trace_ids() -> tuple[str, str] | None:
    """(trace_id, span_id) dang hex cua span dang chay, None neu khong co — cho log JSON."""
    ctx = trace.get_current_span().get_span_context()
    if not ctx.is_valid:
        return None
    return format(ctx.trace_id, "032x"), format(ctx.span_id, "016x")


# ---------------------------------------------------------------------------------------------------------------------
# Gauge doc CSDL: nap theo chu ky, scrape chi tra gia tri da giu (khong I/O).
# ---------------------------------------------------------------------------------------------------------------------

class GaugeNapTheoChuKy:
    """Mot gauge (co the co nhan) doc CSDL moi `chu_ky` giay. Chua doc duoc lan nao thi chua co diem do (khong bao 0 gia);
    doc loi thi giu gia tri cu va ghi canh bao."""

    def __init__(
        self,
        ten: str,
        mo_ta: str,
        don_vi: str,
        doc: Callable[[], Awaitable[Sequence[tuple[str | None, int]]]],
        ten_nhan: str | None = None,
        chu_ky: float = CHU_KY_GAUGE_GIAY,
    ) -> None:
        self.ten = ten
        self._doc = doc
        self._ten_nhan = ten_nhan
        self._chu_ky = chu_ky
        self._diem_do: list[metrics.Observation] = []
        metrics.get_meter("crowd").create_observable_gauge(
            ten, callbacks=[self._callback], unit=don_vi, description=mo_ta)

    def _callback(self, options: object) -> list[metrics.Observation]:
        return list(self._diem_do)

    async def nap_mot_lan(self) -> None:
        gia_tri = await self._doc()
        moi: list[metrics.Observation] = []
        for nhan, so in gia_tri:
            if self._ten_nhan is not None and nhan is not None:
                moi.append(metrics.Observation(so, {self._ten_nhan: nhan}))
            else:
                moi.append(metrics.Observation(so))
        self._diem_do = moi

    async def vong_lap(self, dung: asyncio.Event) -> None:
        while not dung.is_set():
            try:
                await self.nap_mot_lan()
            except Exception as ex:  # noqa: BLE001 — viec nen, khong duoc chet
                log.warning("Khong doc duoc so lieu %s — giu gia tri cu, thu lai sau %ss: %s", self.ten, self._chu_ky, ex)
            try:
                await asyncio.wait_for(dung.wait(), timeout=self._chu_ky)
            except asyncio.TimeoutError:
                pass


# ---------------------------------------------------------------------------------------------------------------------
# /metrics, /health/live, /health/ready
# ---------------------------------------------------------------------------------------------------------------------

class _KetQuaGiu:
    def __init__(self) -> None:
        self.het_han = 0.0
        self.ly_do: str | None = None


async def _chay_phep_kiem(phep: PhepKiem, giu: _KetQuaGiu) -> str | None:
    bay_gio = time.monotonic()
    if phep.giu_giay > 0 and bay_gio < giu.het_han:
        return giu.ly_do
    try:
        ly_do = await asyncio.wait_for(phep.ham(), timeout=HAN_MOT_PHEP_KIEM_GIAY)
    except asyncio.TimeoutError:
        ly_do = "qua_han_kiem_tra"
    except Exception:  # noqa: BLE001 — ly do chung, chi tiet o log
        log.warning("Phep kiem san sang %s loi", phep.ten, exc_info=True)
        ly_do = "loi_khi_kiem_tra"
    if phep.giu_giay > 0:
        giu.ly_do = ly_do
        giu.het_han = time.monotonic() + phep.giu_giay
    return ly_do


def gan_vao(app: FastAPI, ten_mac_dinh: str, kiem_tra: Sequence[PhepKiem] = ()) -> None:
    """Gan /metrics, /health/live, /health/ready vao app va bat instrumentation FastAPI (span cho moi request, tru
    /metrics va /health*). Goi o muc module cua main.py, SAU khi tao `app`."""
    khoi_tao(ten_mac_dinh)

    from opentelemetry.instrumentation.fastapi import FastAPIInstrumentor
    from prometheus_client import CONTENT_TYPE_LATEST, generate_latest

    FastAPIInstrumentor.instrument_app(app, excluded_urls="/metrics,/health")

    giu = {p.ten: _KetQuaGiu() for p in kiem_tra}

    async def song() -> dict:
        # KHONG kiem phu thuoc ngoai: CSDL sap khong duoc lam pod bi giet.
        return {"status": "live", "problems": []}

    async def san_sang() -> JSONResponse:
        van_de: list[dict] = []
        co_loi_bat_buoc = False
        ket_qua = await asyncio.gather(*[_chay_phep_kiem(p, giu[p.ten]) for p in kiem_tra])
        for phep, ly_do in zip(kiem_tra, ket_qua):
            if ly_do is None:
                continue
            bat_buoc = phep.bat_buoc or (broker_bat_buoc() and phep.ten in ("rabbitmq", "kafka"))
            if bat_buoc:
                co_loi_bat_buoc = True
            van_de.append({"check": phep.ten, "status": "unhealthy" if bat_buoc else "degraded", "reason": ly_do})
        if co_loi_bat_buoc:
            return JSONResponse({"status": "not_ready", "problems": van_de}, status_code=503)
        return JSONResponse({"status": "degraded" if van_de else "ready", "problems": van_de}, status_code=200)

    async def so_lieu() -> Response:
        return Response(generate_latest(), media_type=CONTENT_TYPE_LATEST)

    app.add_api_route("/health/live", song, methods=["GET"], include_in_schema=False)
    app.add_api_route("/health/ready", san_sang, methods=["GET"], include_in_schema=False)
    app.add_api_route("/metrics", so_lieu, methods=["GET"], include_in_schema=False)


async def noi_duoc_tcp(host: str, cong: int, han: float = 1.5) -> bool:
    """Noi thu TCP toi host:cong — phep kiem broker (khong mo ket noi AMQP that moi lan probe)."""
    try:
        _, ghi = await asyncio.wait_for(asyncio.open_connection(host, cong), timeout=han)
    except (OSError, asyncio.TimeoutError):
        return False
    ghi.close()
    try:
        await ghi.wait_closed()
    except OSError:
        pass
    return True
