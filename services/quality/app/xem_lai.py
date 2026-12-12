"""Xem lai bai theo TUNG CAU sau khi cham (kien truc 3.45).

Luc cham (processors.thu_cham) chi luu ket qua ca bai (so cau so duoc / giong) va dap an da so tung cau
(sample_majorities) — KHONG luu cau nao cua bai nao giong / khac da so. Muon biet thi phai gop lai ca du an (da so
la cua moi bai), nen tinh theo YEU CAU bang viec nen:

  1. API GET /quality/projects/{p}/attempts/{a}/review: ket qua con han → tra ngay; chua co / het han → xep viec
     nen (bang jobs dung chung, kind = review, kien truc 3.46) va tra "pending" (frontend hien "dang tinh..." roi
     hoi lai).
  2. Bo chay viec nen (viec_nen.py, goi tu viec_cho) nhan viec, doc bai + nhan qua gRPC, chay LAI cham.cham_du_an
     voi THAM SO LUC CHAM (project_gradings.params) → ket qua tung cau cua moi bai vao review_results, viec done
     voi expires_at = bay gio + quality.review_cache_ttl (nguoi mo sau xem ngay, khong tinh lai). Loi ky thuat
     (project-svc tam khong tra loi...) thu lai theo luat chung; het luot → failed.
  3. don_het_han xoa ket qua qua han.

API giu nguyen trang thai cu cho frontend: queued / processing → "pending", done → "ready", failed → "failed".

Cau vang khong o day: project-svc tra dung / sai tung cau vang (khong lo dap an vang) trong GET /tasks/attempts/{id}.
"""

import json
import logging
import uuid
from datetime import datetime, timedelta, timezone

from sqlalchemy import text
from sqlalchemy.ext.asyncio import AsyncSession

from app import cau_mo, cham, consensus, processors, project_client, settings_store, viec_nen
from app.db import session_factory

log = logging.getLogger(__name__)

LOAI = "review"
LO = 5   # so viec toi da moi vong worker (du an lon tinh lau)

# Trang thai API (frontend) — khong doi khi chuyen sang bang jobs.
DANG_TINH = "pending"
XONG = "ready"
LOI = "failed"


# =====================================================================
# API
# =====================================================================


async def xem(project_id: uuid.UUID, attempt_id: uuid.UUID, user_id: uuid.UUID, la_admin: bool) -> dict | None:
    """Ket qua xem lai mot bai. None = khong co bai nay trong du an / khong phai bai cua nguoi goi (→ 404).

    state: notGraded (du an chua cham) | archived (du an da luu tru, ket qua trung gian da xoa) | pending (dang tinh,
    hoi lai sau) | failed (tinh loi — goi lai de thu lai) | ready."""
    bay_gio = datetime.now(timezone.utc)
    async with session_factory()() as s, s.begin():
        if (await s.execute(text("SELECT 1 FROM project_archives WHERE project_id = :p AND archived_at IS NOT NULL"),
                            {"p": project_id})).first() is not None:
            return {"state": "archived"}
        g = (await s.execute(text("SELECT graded_at, majority_used FROM project_gradings WHERE project_id = :p"),
                             {"p": project_id})).first()
        if g is None or g.graded_at is None:
            return {"state": "notGraded"}

        viec = (await s.execute(text(
            "SELECT state, finished_at, expires_at FROM jobs WHERE kind = :k AND project_id = :p "
            "ORDER BY created_at DESC LIMIT 1"), {"k": LOAI, "p": project_id})).first()
        if viec is not None and viec.state == viec_nen.XONG and viec.expires_at is not None and viec.expires_at > bay_gio:
            return await _ket_qua(s, project_id, attempt_id, user_id, la_admin, g.majority_used, viec.finished_at)
        if viec is not None and viec.state in (viec_nen.CHO_XU_LY, viec_nen.DANG_XU_LY):
            return {"state": DANG_TINH}
        if viec is not None and viec.state == viec_nen.LOI and viec.finished_at is not None \
                and bay_gio - viec.finished_at < timedelta(seconds=30):
            # Vua loi: bao loi mot luc (frontend cho nut thu lai), khong xep lai lien tuc.
            return {"state": LOI}

        # Chua co / het han / loi da lau → xep viec (nhieu nguoi mo cung luc chi mot viec: UNIQUE ux_jobs_dang_chay).
        await viec_nen.xep_viec(s, LOAI, project_id, str(project_id), {}, user_id)
    return {"state": DANG_TINH}


async def _ket_qua(s: AsyncSession, project_id: uuid.UUID, attempt_id: uuid.UUID, user_id: uuid.UUID, la_admin: bool,
                   dung_da_so: bool, luc: datetime) -> dict | None:
    r = (await s.execute(text(
        "SELECT labeler_id, questions FROM review_results WHERE project_id = :p AND attempt_id = :a"),
        {"p": project_id, "a": attempt_id})).first()
    if r is None or (not la_admin and r.labeler_id != user_id):
        return None
    cau: dict[str, str] = r.questions if isinstance(r.questions, dict) else json.loads(r.questions)
    da_so = {str(d.sample_id): d for d in (await s.execute(text(
        "SELECT sample_id, status, final FROM sample_majorities WHERE project_id = :p AND sample_id = ANY(:ids)"),
        {"p": project_id, "ids": [uuid.UUID(x) for x in cau]})).all()}

    ds = []
    for sample_id, trang_thai in cau.items():
        d = da_so.get(sample_id)
        final = None if d is None or d.final is None else (d.final if isinstance(d.final, dict) else json.loads(d.final))
        ds.append({"sampleId": sample_id, "result": trang_thai, "majority": final})
    return {
        "state": XONG,
        "computedAt": luc.isoformat(),
        "majorityUsed": dung_da_so,
        "counts": {k: sum(1 for v in cau.values() if v == k)
                   for k in (cham.GIONG, cham.KHAC, cham.BO_TRONG, cham.KHONG_TINH)},
        "questions": ds,
    }


# =====================================================================
# WORKER
# =====================================================================


async def _xu_ly(s: AsyncSession, viec: viec_nen.Viec) -> viec_nen.KetQua:
    """Handler kind = review (goi boi viec_nen trong MOT transaction; chot done cung transaction)."""
    so_bai = await _tinh_du_an(s, viec.project_id)
    # Chi giu viec moi nhat cua du an (ket qua tung bai nam o review_results, thay toan bo moi lan tinh).
    await s.execute(text(
        "DELETE FROM jobs WHERE kind = :k AND project_id = :p AND id <> :id AND state IN ('done','failed')"),
        {"k": LOAI, "p": viec.project_id, "id": viec.id})
    log.info("Xem lai bai: du an %s — %s bai", viec.project_id, so_bai)
    het_han = datetime.now(timezone.utc) + timedelta(seconds=settings_store.giay(settings_store.REVIEW_CACHE_TTL))
    return viec_nen.KetQua(result={"attemptCount": so_bai}, het_han=het_han)


viec_nen.dang_ky(LOAI, viec_nen.Handler(_xu_ly))


async def _tinh_du_an(s: AsyncSession, project_id: uuid.UUID) -> int:
    g = (await s.execute(text("SELECT graded_at, params, freetext_method FROM project_gradings WHERE project_id = :p"),
                         {"p": project_id})).first()
    if g is None or g.graded_at is None:
        raise viec_nen.ViecLoi("Dự án chưa chấm.")
    try:
        du_an = await project_client.du_an(project_id)
        bai, nhan, metadata = await processors.doc_bai_va_nhan(project_id)
    except project_client.KhongTimThay as ex:
        raise viec_nen.ViecLoi("Dự án không còn.") from ex

    tham_so, mo = await _tham_so_luc_cham(s, project_id, du_an, g.params, g.freetext_method)
    kq = processors.cham_bai(du_an, bai, nhan, metadata, tham_so, mo)

    await s.execute(text("DELETE FROM review_results WHERE project_id = :p"), {"p": project_id})
    if bai:
        await s.execute(
            text("INSERT INTO review_results (project_id, attempt_id, labeler_id, questions) "
                 "VALUES (:p, :a, :l, CAST(:q AS jsonb))"),
            [{"p": project_id, "a": b.attempt_id, "l": b.labeler_id, "q": json.dumps(kq.chi_tiet.get(str(b.attempt_id), {}))}
             for b in bai])
    return len(bai)


async def _tham_so_luc_cham(s: AsyncSession, project_id: uuid.UUID, du_an: project_client.DuAn, params,
                            phuong_phap_mo: str | None) -> tuple[consensus.ThamSoGop, cham.ThamSoMoDuAn | None]:
    """Tham so dung LUC CHAM (project_gradings.params); thieu params → thong so da chot trong du an (khong doi sau publish)
    va giong nghia hien tai (F1 gop: ban da chot cua du an, thieu thi setting)."""
    schema = du_an.label_schema
    p = None if params is None else (params if isinstance(params, dict) else json.loads(params))
    if p is not None:
        tham_so = consensus.ThamSoGop(
            nguong={k: float(v) for k, v in p["thresholds"].items()}, f1_toi_thieu=float(p["minF1"]),
            sai_lech_so_phan_tram=float(p.get("numberTolerancePercent", du_an.number_tolerance_percent)))
        mo_luu = p.get("freeText")
        phuong_phap = None if mo_luu is None else mo_luu["method"]
        nguong_mo = None if mo_luu is None else float(mo_luu["threshold"])
    else:
        tham_so = consensus.ThamSoGop(nguong=dict(du_an.match_thresholds),
                                      f1_toi_thieu=processors.f1_gop(du_an),
                                      sai_lech_so_phan_tram=du_an.number_tolerance_percent)
        phuong_phap = phuong_phap_mo if processors.cong_cu_mo(schema) else None
        nguong_mo = None if phuong_phap is None else settings_store.so_thuc(
            settings_store.FREETEXT_SIMILARITY if phuong_phap == cau_mo.THEO_NGHIA else settings_store.FREETEXT_LEXICAL_SIMILARITY)

    if phuong_phap is None:
        return tham_so, None
    if phuong_phap != cau_mo.THEO_NGHIA:
        return tham_so, cham.ThamSoMoDuAn(phuong_phap, nguong_mo)
    co: dict[tuple[str, str, str], list[float]] = {}
    for d in (await s.execute(text(
            "SELECT attempt_id, sample_id, tool, vector FROM freetext_vectors "
            "WHERE project_id = :p AND vector IS NOT NULL"), {"p": project_id})).all():
        co[(str(d.attempt_id), str(d.sample_id), d.tool)] = list(d.vector)
    return tham_so, cham.ThamSoMoDuAn(phuong_phap, nguong_mo, co)


async def tinh_viec() -> int:
    """Lam toi da LO viec nen (hien chi co loai review). Tra so viec da lam."""
    return await viec_nen.chay(LO)


async def don_het_han() -> int:
    """Xoa viec xem lai qua han (va viec loi da lau) cung ket qua tung bai cua du an do. Tra so du an da xoa."""
    async with session_factory()() as s, s.begin():
        ds = (await s.execute(text(
            "DELETE FROM jobs WHERE kind = :k AND ((state = 'done' AND expires_at < now()) "
            "OR (state = 'failed' AND finished_at < now() - interval '1 day')) RETURNING project_id"),
            {"k": LOAI})).scalars().all()
        if ds:
            # Du an da co viec moi dang tinh / con han thi giu (viec moi se thay ket qua).
            await s.execute(text(
                "DELETE FROM review_results r WHERE r.project_id = ANY(:p) AND NOT EXISTS ("
                "SELECT 1 FROM jobs j WHERE j.kind = :k AND j.project_id = r.project_id "
                "AND j.state IN ('queued','processing','done'))"), {"p": list(set(ds)), "k": LOAI})
    return len(set(ds))
