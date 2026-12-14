"""Ket noi Postgres + chay migration SQL thuan luc khoi dong.

Khong dung ORM cho nghiep vu: cac cau truy van cua quality chu yeu la gom nhom /
thong ke, viet SQL ro rang hon. SQLAlchemy chi lo pool ket noi va transaction.
"""

import asyncio
import logging
import re
import time
from contextlib import asynccontextmanager
from pathlib import Path

from sqlalchemy import text
from sqlalchemy.ext.asyncio import AsyncEngine, AsyncSession, async_sessionmaker, create_async_engine

from app.config import settings

log = logging.getLogger(__name__)

THU_MUC_MIGRATION = Path(__file__).resolve().parent.parent / "migrations"

_engine: AsyncEngine | None = None
_session_factory: async_sessionmaker[AsyncSession] | None = None


def engine() -> AsyncEngine:
    global _engine
    if _engine is None:
        _engine = create_async_engine(settings().database_url, pool_size=10, max_overflow=5, pool_pre_ping=True)
    return _engine


def session_factory() -> async_sessionmaker[AsyncSession]:
    global _session_factory
    if _session_factory is None:
        _session_factory = async_sessionmaker(engine(), expire_on_commit=False)
    return _session_factory


# Khoa tu van Postgres (pg_advisory_lock) — nhieu ban cung chay (K8s >= 2 ban, cuon chieu; kiem-nhieu-ban 5.5, 5.10).
# Ma khoa theo TUNG database; bang tra o docs/kien-truc-backend.md muc 3.77. KHOI_DONG trung ma voi KhoaKhoiDong.Ma cua C#.
KHOA_KHOI_DONG = 3_900_001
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
    """Bao quanh cac buoc khoi dong (migration, role doc cheo, seed) bang MOT khoa tu van: nhieu ban len cung luc thi chay
    NOI TIEP — ban den sau CHO ban truoc xong roi thay viec da lam. Qua cho_toi_da giay thi TimeoutError (pod khoi dong lai)."""
    async with engine().connect() as conn:
        han = time.monotonic() + cho_toi_da
        da_bao = False
        while not await _thu_khoa(conn, KHOA_KHOI_DONG):
            await conn.rollback()
            if time.monotonic() >= han:
                raise TimeoutError(f"Cho khoa khoi dong qua {cho_toi_da:.0f} giay")
            if not da_bao:
                da_bao = True
                log.info("Khoa khoi dong: ban khac dang chay migration / seed — cho")
            await asyncio.sleep(nhip)
        try:
            yield
        finally:
            await _nha_khoa(conn, KHOA_KHOI_DONG)


_TEN_ROLE = re.compile(r"^[a-z_][a-z0-9_]{0,62}$")


async def dam_bao_role_doc() -> int:
    """Ban Python cua ReaderRoles.DamBaoDangNhapAsync (C#): bat LOGIN + dat mat khau cho role chi doc view
    (migration da tao role NOLOGIN + GRANT tren view). Mat khau tu cau hinh, khong nam trong migration."""
    so = 0
    async with engine().begin() as conn:
        raw = await conn.get_raw_connection()
        for role, mat_khau in settings().read_access_readers.items():
            if not mat_khau:
                continue
            if not _TEN_ROLE.match(role):
                raise ValueError(f"Ten role doc cheo khong hop le: {role!r}")
            mk = mat_khau.replace("'", "''")
            await raw.driver_connection.execute(
                f"DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{role}') THEN "
                f"CREATE ROLE {role} LOGIN PASSWORD '{mk}'; ELSE ALTER ROLE {role} LOGIN PASSWORD '{mk}'; END IF; END $$;")
            so += 1
    if so:
        log.info("Doc cheo: bat dang nhap cho %s role chi doc view", so)
    return so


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
            # asyncpg chay duoc ca kich ban nhieu cau lenh khi KHONG co tham so —
            # di qua ket noi goc vi SQLAlchemy chuan bi (prepare) tung cau mot.
            raw = await conn.get_raw_connection()
            await raw.driver_connection.execute(sql)
            await conn.execute(text("INSERT INTO schema_migrations (version) VALUES (:v)"), {"v": file.name})
        log.info("Da chay migration %s", file.name)


async def dong() -> None:
    global _engine, _session_factory
    if _engine is not None:
        await _engine.dispose()
    _engine = None
    _session_factory = None
