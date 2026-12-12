"""gRPC quality PHUC VU (kien truc 3.24, contracts/grpc/quality/v1/label_aggregation.proto).

LabelAggregation: project-svc gui nhan DA CHOT cua cac mau can tinh (ket qua giao nguoi thue: bai dat + khach cong
link) → gop bang app/gop.py — noi DUY NHAT cai thuat toan gop (truoc day project-svc chay ban C# rieng). Khong doc /
ghi DB: dau vao la cua project-svc, tinh xong tra ve; project-svc giu bang dem sample_results.

StatsSource (kien truc 3.56, contracts/grpc/stats/v1/stats_source.proto): admin hoi so ho so gian lan da xac nhan
theo ngay cho trang tong quan — dem thang tren fraud_cases.

Khoa noi bo trong metadata x-internal-key (cung khoa InternalApi:Key cua cac service C#). Gop (numpy, mat na
lon) chay trong thread rieng — khong chan vong su kien cua consumer / worker.
"""

import asyncio
import hmac
import json
import logging
from datetime import date, datetime, time, timedelta, timezone
from typing import Any

import grpc
from sqlalchemy import text

from app import gop
from app.config import settings
from app.db import session_factory
from app.grpc_gen.quality.v1 import label_aggregation_pb2 as pb
from app.grpc_gen.quality.v1 import label_aggregation_pb2_grpc as pb_grpc
from app.grpc_gen.stats.v1 import stats_source_pb2 as stats_pb
from app.grpc_gen.stats.v1 import stats_source_pb2_grpc as stats_grpc

log = logging.getLogger(__name__)

# Lo cua project-svc toi da ~2 MB JSON (Helpers/GopNhanClient.CoLo); de du cho protobuf + ket qua.
CO_MESSAGE = 32 * 1024 * 1024


class KiemKhoaNoiBo(grpc.aio.ServerInterceptor):
    """Sai / thieu x-internal-key → UNAUTHENTICATED. So thoi gian co dinh nhu [InternalApi] cua C#."""

    def __init__(self, khoa: str):
        self._khoa = khoa.encode("utf-8")

        async def tu_choi(_request, context):
            await context.abort(grpc.StatusCode.UNAUTHENTICATED, "Sai khoa noi bo.")

        self._tu_choi = grpc.unary_unary_rpc_method_handler(tu_choi)

    async def intercept_service(self, continuation, handler_call_details):
        gui_len = dict(handler_call_details.invocation_metadata or ()).get("x-internal-key", "")
        if not self._khoa or not hmac.compare_digest(self._khoa, str(gui_len).encode("utf-8")):
            return self._tu_choi
        return await continuation(handler_call_details)


def gop_lo(request: pb.AggregateRequest) -> pb.AggregateResponse:
    """Ham thuan (khong I/O) — test goi thang. Tap nhan / nhan sai dinh dang → ValueError."""
    try:
        tap_nhan: dict[str, Any] = json.loads(request.label_schema_json)
    except json.JSONDecodeError as ex:
        raise ValueError("label_schema_json khong phai JSON: " + str(ex)) from ex
    if not isinstance(tap_nhan, dict) or not isinstance(tap_nhan.get("tools"), list):
        raise ValueError("label_schema_json phai co mang tools.")

    nguong = dict(request.thresholds)
    f1 = request.min_f1 if request.min_f1 > 0 else gop.F1_TOI_THIEU_MAC_DINH
    ra = pb.AggregateResponse()
    for s in request.samples:
        mau = json.loads(s.metadata_json) if s.metadata_json else None
        nhan = [json.loads(x) for x in s.label_data_json]
        ket_qua = gop.gop_mau(tap_nhan, nhan, mau, nguong, f1, request.number_tolerance_percent)
        ra.samples.append(pb.SampleAggregate(
            sample_id=s.sample_id, tools_json=json.dumps(ket_qua, ensure_ascii=False, separators=(",", ":"))))
    return ra


class LabelAggregation(pb_grpc.LabelAggregationServicer):
    async def AggregateSamples(self, request, context):
        try:
            return await asyncio.to_thread(gop_lo, request)
        except (ValueError, KeyError, TypeError) as ex:
            await context.abort(grpc.StatusCode.INVALID_ARGUMENT, "Khong gop duoc: " + str(ex))


# ---------------------------------------------------------------- so lieu tong quan admin (kien truc 3.56)

GIO_VN = timezone(timedelta(hours=7))
SO_NGAY_TOI_DA = 366
GIAN_LAN_XAC_NHAN = "fraud_cases_confirmed"


def doc_khoang(tu: str, den: str) -> tuple[date, date, datetime, datetime]:
    """"yyyy-MM-dd" hai dau → (ngay dau, ngay cuoi, moc UTC dau, moc UTC sau ngay cuoi). Sai → ValueError.
    Cung luat voi ThongKeNoiBo.DocKhoang cua C#: ngay theo gio Viet Nam, toi da 366 ngay."""
    a = date.fromisoformat(tu)
    b = date.fromisoformat(den)
    if a > b or (b - a).days + 1 > SO_NGAY_TOI_DA:
        raise ValueError(f"from_date <= to_date, toi da {SO_NGAY_TOI_DA} ngay.")
    tu_utc = datetime.combine(a, time.min, GIO_VN).astimezone(timezone.utc)
    den_utc = datetime.combine(b + timedelta(days=1), time.min, GIO_VN).astimezone(timezone.utc)
    return a, b, tu_utc, den_utc


def hom_qua(bay_gio: datetime) -> date:
    """Hom qua theo gio Viet Nam — ngay moi nhat co so chot (hom nay chua het ngay). Ham thuan."""
    return bay_gio.astimezone(GIO_VN).date() - timedelta(days=1)


class StatsSource(stats_grpc.StatsSourceServicer):
    """quality phuc vu chi so fraud_cases_confirmed: ho so gian lan duoc admin XAC NHAN, theo ngay xu ly (resolved_at,
    gio Viet Nam). Chi muc ix_fraud_cases_da_xac_nhan (migration 009) — quet khoang, khong quet bang.
    Job tong hop cua admin (kien truc 3.57) chi hoi ngay DA QUA; ngay som nhat = min(resolved_at) tren cung chi muc."""

    async def GetCoverage(self, request, context):
        async with session_factory()() as s:
            dau = (await s.execute(text(
                "SELECT min(resolved_at) FROM fraud_cases WHERE status = 'confirmed'"))).scalar()
        return stats_pb.CoverageResponse(
            first_date=dau.astimezone(GIO_VN).date().isoformat() if dau is not None else "",
            ready_through=hom_qua(datetime.now(timezone.utc)).isoformat())

    async def GetDailyStats(self, request, context):
        try:
            _, den, tu_utc, den_utc = doc_khoang(request.from_date, request.to_date)
        except ValueError as ex:
            await context.abort(grpc.StatusCode.INVALID_ARGUMENT, str(ex))
        chot = hom_qua(datetime.now(timezone.utc))
        if den > chot:
            await context.abort(grpc.StatusCode.FAILED_PRECONDITION,
                                f"So lieu chi chot toi het ngay {chot.isoformat()}; to_date = {den.isoformat()}.")
        async with session_factory()() as s:
            dong = (await s.execute(text(
                "SELECT (resolved_at AT TIME ZONE 'Asia/Ho_Chi_Minh')::date AS ngay, count(*) AS so FROM fraud_cases "
                "WHERE status = 'confirmed' AND resolved_at >= :tu AND resolved_at < :den GROUP BY 1"),
                {"tu": tu_utc, "den": den_utc})).all()
        return ket_qua_thong_ke(GIAN_LAN_XAC_NHAN, [(r.ngay, r.so) for r in dong])


def ket_qua_thong_ke(chi_so: str, dong: list[tuple[date, int]]) -> stats_pb.DailyStatsResponse:
    """Ham thuan: (ngay, so) → DailyStatsResponse, bo dong bang 0."""
    ra = stats_pb.DailyStatsResponse()
    for ngay, so in dong:
        if so:
            ra.metrics.append(stats_pb.DailyMetric(metric=chi_so, date=ngay.isoformat(), value=int(so)))
    return ra


async def bat_dau() -> grpc.aio.Server | None:
    """Mo cong gRPC (QUALITY_GRPC_PORT). Thieu khoa noi bo hoac cong 0 → khong mo (ghi canh bao)."""
    cfg = settings()
    if cfg.grpc_port <= 0:
        return None
    if not cfg.internal_api_key:
        log.warning("Thieu QUALITY_INTERNAL_API_KEY — khong mo gRPC LabelAggregation (project-svc se tra 503 ket qua)")
        return None

    server = grpc.aio.server(
        interceptors=[KiemKhoaNoiBo(cfg.internal_api_key)],
        options=[("grpc.max_receive_message_length", CO_MESSAGE), ("grpc.max_send_message_length", CO_MESSAGE)])
    pb_grpc.add_LabelAggregationServicer_to_server(LabelAggregation(), server)
    stats_grpc.add_StatsSourceServicer_to_server(StatsSource(), server)
    server.add_insecure_port(f"[::]:{cfg.grpc_port}")
    await server.start()
    log.info("gRPC LabelAggregation tren cong %s", cfg.grpc_port)
    return server
