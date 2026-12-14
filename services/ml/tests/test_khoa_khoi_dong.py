"""Khoi dong NHIEU BAN (kiem-nhieu-ban 5.5): migration + role doc cheo duoi khoa tu van Postgres.

Can Postgres THAT: dat DATN_TEST_PG = dia chi may chu (vd postgresql://postgres:test@127.0.0.1:55432/postgres) cho phep tao
database; khong dat thi bo qua. Moi test tao mot database tam roi xoa — khong dung database cua stack demo.
"""

import asyncio
import os
import uuid

import asyncpg
import pytest
from sqlalchemy import text
from sqlalchemy.ext.asyncio import create_async_engine

from app import db

PG = os.environ.get("DATN_TEST_PG", "")
pytestmark = pytest.mark.skipif(not PG, reason="Bo qua: dat DATN_TEST_PG de chay test can Postgres that")


@pytest.fixture
async def db_tam():
    ten = "t_" + uuid.uuid4().hex
    ket_noi = await asyncpg.connect(PG)
    try:
        await ket_noi.execute(f"CREATE DATABASE {ten}")
    finally:
        await ket_noi.close()
    url = PG.rsplit("/", 1)[0] + "/" + ten
    cu = db._engine
    db._engine = create_async_engine(url.replace("postgresql://", "postgresql+asyncpg://"), pool_size=10, max_overflow=10)
    try:
        yield url
    finally:
        await db._engine.dispose()
        db._engine = cu
        ket_noi = await asyncpg.connect(PG)
        try:
            await ket_noi.execute(f"DROP DATABASE IF EXISTS {ten} WITH (FORCE)")
        finally:
            await ket_noi.close()


async def test_bon_ban_len_cung_luc_chay_migration_khong_loi_va_moi_file_chay_dung_mot_lan(db_tam):
    async def mot_ban():
        async with db.khoa_khoi_dong():
            await db.chay_migration()

    await asyncio.gather(*(mot_ban() for _ in range(4)))

    so_file = len(list(db.THU_MUC_MIGRATION.glob("*.sql")))
    async with db.engine().connect() as c:
        dong = (await c.execute(text("SELECT version FROM schema_migrations"))).all()
    assert len(dong) == so_file
    assert len({d[0] for d in dong}) == so_file


async def test_khoa_khoi_dong_chay_noi_tiep_khong_chong_nhau(db_tam):
    dang_chay = 0
    lon_nhat = 0
    xong = 0

    async def mot_ban():
        nonlocal dang_chay, lon_nhat, xong
        async with db.khoa_khoi_dong():
            dang_chay += 1
            lon_nhat = max(lon_nhat, dang_chay)
            await asyncio.sleep(0.15)
            dang_chay -= 1
            xong += 1

    await asyncio.gather(*(mot_ban() for _ in range(5)))
    assert lon_nhat == 1
    assert xong == 5


async def test_khoa_duoc_nha_ke_ca_khi_buoc_khoi_dong_loi(db_tam):
    with pytest.raises(RuntimeError):
        async with db.khoa_khoi_dong():
            raise RuntimeError("loi giua chung")

    # Ban sau lay duoc ngay (khong cho het han): khoa khong nam lai tren ket noi da tra ve pool.
    async with db.khoa_khoi_dong(cho_toi_da=1.0, nhip=0.1):
        pass


async def test_cho_khoa_qua_han_thi_bao_loi_khong_ket_vo_han(db_tam):
    async with db.khoa_khoi_dong():
        with pytest.raises(TimeoutError):
            async with db.khoa_khoi_dong(cho_toi_da=0.4, nhip=0.1):
                pass


async def test_hai_ban_cung_thuc_day_hoc_dem_chi_mot_ban_hoc(db_tam):
    """Hoc mo hinh goi y moi dem (kiem-nhieu-ban 5.10): ban lay duoc khoa hoc, ban con lai bo qua dem do."""
    da_hoc = 0
    bo_qua = 0

    async def mot_ban():
        nonlocal da_hoc, bo_qua
        async with db.thu_khoa(db.KHOA_HOC_GOI_Y) as duoc:
            if not duoc:
                bo_qua += 1
                return
            da_hoc += 1
            await asyncio.sleep(0.3)

    await asyncio.gather(*(mot_ban() for _ in range(4)))
    assert da_hoc == 1
    assert bo_qua == 3

    # Hoc xong nha khoa → dem sau (hoac nut "hoc ngay") hoc duoc.
    async with db.thu_khoa(db.KHOA_HOC_GOI_Y) as duoc:
        assert duoc is True
