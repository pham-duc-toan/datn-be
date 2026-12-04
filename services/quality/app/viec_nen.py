"""BO CHAY VIEC NEN dung chung (kien truc 3.46) — cung luat voi JobWorker ben C# (shared/persistence/Jobs).

Bang jobs (migration 008): moi dong mot viec, phan chung la cot (state, attempts, next_attempt_at, progress, error,
moc thoi gian), phan rieng tung loai nam trong payload / result (jsonb). Moi vong (goi tu viec_cho.mot_vong):

  1. Viec processing qua jobs.lease ma da het jobs.max_attempts (worker chet lien tiep) → failed.
  2. Nhan MOT viec (FOR UPDATE SKIP LOCKED, commit ngay): queued da toi han thu, HOAC processing qua jobs.lease
     (worker truoc chet giua chung) con luot. Dat processing, attempts + 1.
  3. Goi handler theo kind TRONG MOT transaction; handler tra KetQua → chot done cung transaction do (ket qua
     nghiep vu va trang thai viec cung commit hoac cung mat).
  4. ViecLoi → failed ngay (loi nghiep vu, thu lai cung vo ich). Loi khac → con luot thi ve queued, thu lai sau
     30 giay × 2^(lan - 1) (toi da 10 phut); het luot → failed.
  5. Service tat giua chung (CancelledError) → viec ve queued, khong tinh lan thu do.

Khac outbox: outbox la TIN can gui (gui xong la het), day la TRANG THAI viec ma API hoi lai nhieu lan.
"""

import asyncio
import json
import logging
import uuid
from dataclasses import dataclass, field
from datetime import datetime, timedelta
from typing import Any, Awaitable, Callable

from sqlalchemy import text
from sqlalchemy.ext.asyncio import AsyncSession

from app import settings_store
from app.db import session_factory

log = logging.getLogger(__name__)

CHO_XU_LY = "queued"
DANG_XU_LY = "processing"
XONG = "done"
LOI = "failed"

DO_DAI_LOI_TOI_DA = 1000
LUI_DAU = timedelta(seconds=30)
LUI_TOI_DA = timedelta(minutes=10)


class ViecLoi(Exception):
    """Loi nghiep vu: viec failed ngay voi ly do nay (ngon ngu nguoi dung), khong thu lai."""


@dataclass
class Viec:
    id: uuid.UUID
    kind: str
    project_id: uuid.UUID
    dedupe_key: str
    payload: dict
    attempts: int


@dataclass
class KetQua:
    result: dict | None = None
    het_han: datetime | None = None


@dataclass
class Handler:
    xu_ly: Callable[[AsyncSession, Viec], Awaitable[KetQua]]
    don_dep: Callable[[Viec], Awaitable[None]] | None = None


@dataclass
class _DangKy:
    handlers: dict[str, Handler] = field(default_factory=dict)


_dang_ky = _DangKy()


def dang_ky(kind: str, handler: Handler) -> None:
    _dang_ky.handlers[kind] = handler


def gian_cach_thu_lai(lan: int) -> timedelta:
    """30 giay, 1 phut, 2 phut... toi da 10 phut — giong GianCachThuLai.Tinh ben C#."""
    mu = min(max(lan - 1, 0), 10)
    return min(LUI_DAU * (2 ** mu), LUI_TOI_DA)


def cat_loi(ly_do: str | None, mac_dinh: str) -> str:
    ly = (ly_do or "").strip() or mac_dinh
    return ly[:DO_DAI_LOI_TOI_DA]


async def xep_viec(s: AsyncSession, kind: str, project_id: uuid.UUID, dedupe_key: str,
                   payload: dict | None = None, nguoi_yeu_cau: uuid.UUID | None = None) -> bool:
    """Xep viec moi (trong transaction cua nguoi goi). Da co viec cung khoa dang cho / dang chay → khong xep, False."""
    r = await s.execute(text(
        "INSERT INTO jobs (id, kind, project_id, dedupe_key, state, payload, requested_by, created_at) "
        "VALUES (:id, :k, :p, :d, 'queued', CAST(:pl AS jsonb), :by, now()) "
        "ON CONFLICT (kind, project_id, dedupe_key) WHERE state IN ('queued','processing') DO NOTHING"),
        {"id": uuid.uuid4(), "k": kind, "p": project_id, "d": dedupe_key, "pl": json.dumps(payload or {}),
         "by": nguoi_yeu_cau})
    return r.rowcount > 0


async def chay(lo: int) -> int:
    """Lam toi da `lo` viec. Tra so viec da lam (ca xong lan loi)."""
    if not _dang_ky.handlers:
        return 0
    await _danh_dau_qua_han()
    da_lam = 0
    for _ in range(lo):
        viec = await _nhan_viec(list(_dang_ky.handlers))
        if viec is None:
            break
        await _lam(viec)
        da_lam += 1
    return da_lam


async def _nhan_viec(loai: list[str]) -> Viec | None:
    async with session_factory()() as s, s.begin():
        r = (await s.execute(text(
            "UPDATE jobs SET state = 'processing', started_at = now(), attempts = attempts + 1, progress = 0 "
            "WHERE id = (SELECT id FROM jobs WHERE kind = ANY(:kinds) AND ("
            "(state = 'queued' AND (next_attempt_at IS NULL OR next_attempt_at <= now())) "
            "OR (state = 'processing' AND started_at < now() - make_interval(secs => :lease) AND attempts < :max)) "
            "ORDER BY created_at, id LIMIT 1 FOR UPDATE SKIP LOCKED) "
            "RETURNING id, kind, project_id, dedupe_key, payload, attempts"),
            {"kinds": loai, "lease": settings_store.giay(settings_store.JOBS_LEASE),
             "max": settings_store.so_nguyen(settings_store.JOBS_MAX_ATTEMPTS)})).first()
    if r is None:
        return None
    payload = r.payload if isinstance(r.payload, dict) else json.loads(r.payload or "{}")
    return Viec(r.id, r.kind, r.project_id, r.dedupe_key, payload, r.attempts)


async def _lam(viec: Viec) -> None:
    handler = _dang_ky.handlers[viec.kind]
    try:
        async with session_factory()() as s, s.begin():
            kq = await handler.xu_ly(s, viec)
            await s.execute(text(
                "UPDATE jobs SET state = 'done', result = CAST(:r AS jsonb), error = NULL, next_attempt_at = NULL, "
                "finished_at = now(), expires_at = :h WHERE id = :id AND state = 'processing'"),
                {"id": viec.id, "r": None if kq.result is None else json.dumps(kq.result), "h": kq.het_han})
    except asyncio.CancelledError:
        await _ghi(viec.id, "UPDATE jobs SET state = 'queued', attempts = greatest(attempts - 1, 0), progress = 0 "
                            "WHERE id = :id AND state = 'processing'", {})
        raise
    except ViecLoi as ex:
        log.warning("Viec nen %s (%s) failed: %s", viec.id, viec.kind, ex)
        await _that_bai(viec.id, cat_loi(str(ex), "Không làm được việc này."))
    except Exception as ex:  # noqa: BLE001 — loi ky thuat: thu lai, khong lam chet worker
        toi_da = settings_store.so_nguyen(settings_store.JOBS_MAX_ATTEMPTS)
        if viec.attempts >= toi_da:
            log.exception("Viec nen %s (%s) loi lan %s — het luot", viec.id, viec.kind, viec.attempts)
            await _that_bai(viec.id, f"Lỗi hệ thống, đã thử {viec.attempts} lần không được. Bấm làm lại sau.")
            await _don_dep(viec)
        else:
            log.warning("Viec nen %s (%s) loi lan %s, thu lai sau: %s", viec.id, viec.kind, viec.attempts, ex)
            await _ghi(viec.id,
                       "UPDATE jobs SET state = 'queued', progress = 0, error = :e, next_attempt_at = now() + make_interval(secs => :lui) "
                       "WHERE id = :id AND state = 'processing'",
                       {"e": cat_loi("Lỗi tạm thời, đang thử lại: " + str(ex), "Lỗi tạm thời."),
                        "lui": gian_cach_thu_lai(viec.attempts).total_seconds()})


async def _that_bai(id_viec: uuid.UUID, ly_do: str) -> None:
    await _ghi(id_viec,
               "UPDATE jobs SET state = 'failed', error = :e, next_attempt_at = NULL, finished_at = now(), "
               "started_at = coalesce(started_at, now()) WHERE id = :id AND state = 'processing'",
               {"e": ly_do})


async def _ghi(id_viec: uuid.UUID, sql: str, tham_so: dict[str, Any]) -> None:
    try:
        async with session_factory()() as s, s.begin():
            await s.execute(text(sql), {"id": id_viec, **tham_so})
    except Exception:  # noqa: BLE001 — khong ghi duoc: viec o lai processing, qua lease thi lay lai
        log.exception("Khong ghi duoc ket cuc viec nen %s", id_viec)


async def _danh_dau_qua_han() -> None:
    """Viec processing qua lease ma da het luot thu (worker chet lien tiep) → failed + don thu."""
    async with session_factory()() as s, s.begin():
        ds = (await s.execute(text(
            "UPDATE jobs SET state = 'failed', finished_at = now(), next_attempt_at = NULL, "
            "error = 'Việc chạy quá lâu không xong sau ' || attempts || ' lần. Bấm làm lại.' "
            "WHERE kind = ANY(:kinds) AND state = 'processing' "
            "AND started_at < now() - make_interval(secs => :lease) AND attempts >= :max "
            "RETURNING id, kind, project_id, dedupe_key, payload, attempts"),
            {"kinds": list(_dang_ky.handlers), "lease": settings_store.giay(settings_store.JOBS_LEASE),
             "max": settings_store.so_nguyen(settings_store.JOBS_MAX_ATTEMPTS)})).all()
    for r in ds:
        log.warning("Viec nen %s (%s) qua lease %s lan — danh dau failed", r.id, r.kind, r.attempts)
        payload = r.payload if isinstance(r.payload, dict) else json.loads(r.payload or "{}")
        await _don_dep(Viec(r.id, r.kind, r.project_id, r.dedupe_key, payload, r.attempts))


async def _don_dep(viec: Viec) -> None:
    h = _dang_ky.handlers.get(viec.kind)
    if h is None or h.don_dep is None:
        return
    try:
        await h.don_dep(viec)
    except Exception:  # noqa: BLE001
        log.exception("Don dep viec nen %s that bai", viec.id)

