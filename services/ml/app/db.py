"""Ket noi Postgres (pgvector) + migration SQL thuan + bo dem vector.

Giong quality-svc: SQL ro rang, SQLAlchemy chi lo pool ket noi va transaction.
"""

import asyncio
import logging
import time
from contextlib import asynccontextmanager
from pathlib import Path
from typing import Protocol

from sqlalchemy import text
from sqlalchemy.ext.asyncio import AsyncEngine, create_async_engine

from app.config import settings

log = logging.getLogger(__name__)

THU_MUC_MIGRATION = Path(__file__).resolve().parent.parent / "migrations"

_engine: AsyncEngine | None = None


def engine() -> AsyncEngine:
    global _engine
    if _engine is None:
        _engine = create_async_engine(settings().database_url, pool_size=5, max_overflow=5, pool_pre_ping=True)
    return _engine


# Khoa tu van Postgres (pg_advisory_lock) — nhieu ban cung chay (K8s; kiem-nhieu-ban 5.5, 5.10). Ma khoa theo TUNG database;
# bang tra o docs/kien-truc-backend.md muc 3.77. KHOI_DONG trung ma voi KhoaKhoiDong.Ma cua C#.
KHOA_KHOI_DONG = 3_900_001
# Hoc mo hinh goi y moi dem + POST /internal/reco/train: moi luc chi MOT ban hoc (hai ban cung hoc se ghi de manifest A/B cua nhau).
KHOA_HOC_GOI_Y = 3_900_002
CHO_KHOA_TOI_DA_GIAY = 600.0
NHIP_THU_KHOA_GIAY = 0.5


async def _thu_khoa(conn, khoa: int) -> bool:
    return bool((await conn.execute(text("SELECT pg_try_advisory_lock(:k)"), {"k": khoa})).scalar_one())


async def _nha_khoa(conn, khoa: int) -> None:
    """Nha khoa TRUOC khi tra ket noi ve pool: khoa cap phien nam tren ket noi, tra ve pool ma chua nha thi khoa o lai."""
    try:
        await conn.execute(text("SELECT pg_advisory_unlock(:k)"), {"k": khoa})
    except Exception:  # noqa: BLE001 — ket noi hong: dong han de Postgres tu nha khoa phien
        log.warning("Khong nha duoc khoa tu van %s — dong ket noi", khoa, exc_info=True)
        await conn.invalidate()


@asynccontextmanager
async def khoa_khoi_dong(cho_toi_da: float = CHO_KHOA_TOI_DA_GIAY, nhip: float = NHIP_THU_KHOA_GIAY):
    """Bao quanh buoc khoi dong (migration) bang MOT khoa tu van: nhieu ban len cung luc thi chay NOI TIEP — ban den sau CHO
    ban truoc xong roi thay migration da chay. Qua cho_toi_da giay thi TimeoutError (pod khoi dong lai)."""
    async with engine().connect() as conn:
        han = time.monotonic() + cho_toi_da
        da_bao = False
        while not await _thu_khoa(conn, KHOA_KHOI_DONG):
            await conn.rollback()
            if time.monotonic() >= han:
                raise TimeoutError(f"Cho khoa khoi dong qua {cho_toi_da:.0f} giay")
            if not da_bao:
                da_bao = True
                log.info("Khoa khoi dong: ban khac dang chay migration — cho")
            await asyncio.sleep(nhip)
        try:
            yield
        finally:
            await _nha_khoa(conn, KHOA_KHOI_DONG)


@asynccontextmanager
async def thu_khoa(khoa: int):
    """Thu lay khoa MOT lan, khong cho: yield True neu lay duoc (giu den het khoi with), False neu ban khac dang giu
    (job dinh ky: bo vong do)."""
    async with engine().connect() as conn:
        duoc = await _thu_khoa(conn, khoa)
        try:
            yield duoc
        finally:
            if duoc:
                await _nha_khoa(conn, khoa)


async def chay_migration() -> None:
    """Chay cac file migrations/NNN_*.sql chua chay, theo thu tu ten. Moi file mot transaction."""
    async with engine().begin() as conn:
        await conn.execute(text(
            "CREATE TABLE IF NOT EXISTS schema_migrations ("
            " version varchar(200) PRIMARY KEY, applied_at timestamptz NOT NULL DEFAULT now())"))

    async with engine().connect() as conn:
        da_chay = {r[0] for r in (await conn.execute(text("SELECT version FROM schema_migrations"))).all()}

    for file in sorted(THU_MUC_MIGRATION.glob("*.sql")):
        if file.name in da_chay:
            continue
        sql = file.read_text(encoding="utf-8")
        async with engine().begin() as conn:
            raw = await conn.get_raw_connection()
            await raw.driver_connection.execute(sql)
            await conn.execute(text("INSERT INTO schema_migrations (version) VALUES (:v)"), {"v": file.name})
        log.info("Da chay migration %s", file.name)


async def dong() -> None:
    global _engine
    if _engine is not None:
        await _engine.dispose()
    _engine = None


class KhoVector(Protocol):
    """Bo dem vector theo (ten mo hinh, NGUYEN VAN cau da chuan hoa) — kien truc 3.58, khong dung ma bam.
    Test dung ban trong bo nho."""

    async def lay(self, model: str, cau: list[str]) -> dict[str, list[float]]: ...

    async def luu(self, model: str, ban_ghi: dict[str, list[float]]) -> None: ...


# Bieu thuc khoa — PHAI giong het bieu thuc cua rang buoc ux_embedding_cache_noi_dung (migration 002) thi Postgres
# moi dung chi muc hash. Cau da chuan hoa khong con "\n" nen "\n" ngan ten mo hinh voi noi dung khong nham duoc.
_KHOA_SQL = "(model || E'\\n' || content)"


def khoa_cache(model: str, cau: str) -> str:
    return model + "\n" + cau


def _chuoi_vector(v: list[float]) -> str:
    return "[" + ",".join(f"{x:.7f}" for x in v) + "]"


def _doc_vector(s: str) -> list[float]:
    return [float(x) for x in s.strip("[]").split(",")] if s and s != "[]" else []


class KhoPostgres:
    async def lay(self, model: str, cau: list[str]) -> dict[str, list[float]]:
        if not cau:
            return {}
        # Chi muc hash chi tim ung vien; Postgres luon so lai NGUYEN VAN (Recheck Cond) → khong the tra nham cau khac.
        async with engine().begin() as conn:
            dong_ = (await conn.execute(
                text("UPDATE embedding_cache SET last_used_at = now() WHERE " + _KHOA_SQL + " = ANY(:k) "
                     "RETURNING content, embedding::text AS v"),
                {"k": [khoa_cache(model, c) for c in cau]})).all()
        return {d.content: _doc_vector(d.v) for d in dong_}

    async def luu(self, model: str, ban_ghi: dict[str, list[float]]) -> None:
        if not ban_ghi:
            return
        async with engine().begin() as conn:
            for c, v in ban_ghi.items():
                # Hai yeu cau cung nhung mot cau cung luc: dong sau trung rang buoc → bo qua (vector nhu nhau).
                await conn.execute(
                    text("INSERT INTO embedding_cache (model, content, dim, embedding) "
                         "VALUES (:m, :c, :d, CAST(:v AS vector)) ON CONFLICT DO NOTHING"),
                    {"m": model, "c": c, "d": len(v), "v": _chuoi_vector(v)})


class KhoBoNho:
    """Bo dem trong bo nho (test, hoac chay ml-svc khong co DB)."""

    def __init__(self) -> None:
        self.du_lieu: dict[tuple[str, str], list[float]] = {}

    async def lay(self, model: str, cau: list[str]) -> dict[str, list[float]]:
        return {c: self.du_lieu[(model, c)] for c in cau if (model, c) in self.du_lieu}

    async def luu(self, model: str, ban_ghi: dict[str, list[float]]) -> None:
        for c, v in ban_ghi.items():
            self.du_lieu.setdefault((model, c), v)
