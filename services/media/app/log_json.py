"""Cau hinh log: LOG_FORMAT=json → MOT dong JSON moi ban ghi (cung ten truong voi .NET JSON console:
Timestamp, LogLevel, Category, Message, Exception, + trace_id / span_id cua span dang chay de nhay giua Kibana va Tempo)
de Filebeat gom vao Elasticsearch; mac dinh giu dang chu de doc khi chay tay."""
import json
import logging
import os
import sys
from datetime import datetime, timezone

from opentelemetry import trace


# Ten muc log giong .NET (Information thay vi Info) de loc chung mot truong tren Kibana.
_MUC = {"INFO": "Information", "WARNING": "Warning", "ERROR": "Error", "CRITICAL": "Critical", "DEBUG": "Debug"}


class _JsonFormatter(logging.Formatter):
    def format(self, record: logging.LogRecord) -> str:
        d = {
            "Timestamp": datetime.fromtimestamp(record.created, tz=timezone.utc).strftime("%Y-%m-%dT%H:%M:%S.") + f"{int(record.msecs):03d}Z",
            "LogLevel": _MUC.get(record.levelname, record.levelname),
            "Category": record.name,
            "Message": record.getMessage(),
        }
        if record.exc_info:
            d["Exception"] = self.formatException(record.exc_info)
        # trace_id / span_id (giam sat 1a): chi co khi dong log nam trong mot span hop le.
        ctx = trace.get_current_span().get_span_context()
        if ctx.is_valid:
            d["trace_id"] = format(ctx.trace_id, "032x")
            d["span_id"] = format(ctx.span_id, "016x")
        return json.dumps(d, ensure_ascii=False)


def cau_hinh_log() -> None:
    if os.getenv("LOG_FORMAT", "").lower() == "json":
        h = logging.StreamHandler(sys.stdout)
        h.setFormatter(_JsonFormatter())
        logging.basicConfig(level=logging.INFO, handlers=[h], force=True)
    else:
        logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s %(name)s: %(message)s")
