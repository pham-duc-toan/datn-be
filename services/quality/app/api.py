"""API doc chi so chat luong. Moi duong dan duoi /quality (gateway route /quality/{everything}).

Quyen: chi so du an → chu du an hoac admin (khong phai chu → 404, khong lo du an
ton tai — giong cac service C#). Labeler chi xem diem cua chinh minh, KHONG xem
so cau vang dung/sai: dem thay doi sau tung lan nop la doan ra task nao la cau
vang (VD-Q-03).
"""

import json
import uuid
from datetime import datetime, timedelta, timezone

from fastapi import APIRouter, Depends
from pydantic import BaseModel
from sqlalchemy import text

from app import archive, processors, project_client, reports, reputation, xem_lai
from app.contracts import FraudCaseConfirmed, ReputationPenalized
from app.messaging import outbox
from app.auth import NguoiGoi, can_vai_tro, nguoi_goi
from app.db import session_factory
from app.errors import LoiApi
from app.reports import phan_tram

router = APIRouter(prefix="/quality")


async def _kiem_chu_du_an(project_id: uuid.UUID, ng: NguoiGoi) -> None:
    """Chu du an hoi thang project-svc (gRPC, 3.22) — quality khong giu ban sao du an."""
    try:
        du_an = await project_client.du_an(project_id)
    except project_client.KhongTimThay:
        du_an = None
    if du_an is None or (not ng.la_admin and du_an.owner_id != ng.user_id):
        raise LoiApi(404, "khong_tim_thay", "Không tìm thấy dự án.")


@router.get("/projects/{project_id}/summary")
async def tong_quan(project_id: uuid.UUID, ng: NguoiGoi = Depends(nguoi_goi)) -> dict:
    """Giong da so + cau vang.
    Du an da luu tru (archivedAt co gia tri): so lieu la ban chup, khong con doi."""
    await _kiem_chu_du_an(project_id, ng)
    async with session_factory()() as s:
        return await reports.tong_quan(s, project_id)


@router.get("/projects/{project_id}/labelers")
async def labeler_trong_du_an(project_id: uuid.UUID, ng: NguoiGoi = Depends(nguoi_goi)) -> list[dict]:
    """Tung labeler trong du an: so nhan, ti le khop dong thuan, cau vang, uy tin."""
    await _kiem_chu_du_an(project_id, ng)
    async with session_factory()() as s:
        return await reports.labelers(s, project_id)


@router.post("/admin/projects/{project_id}/archive")
async def luu_tru_du_an(project_id: uuid.UUID, ng: NguoiGoi = Depends(can_vai_tro("admin"))) -> dict:
    """Admin luu tru NGAY du lieu chat luong cua mot du an DA DONG (chup bao cao, xoa ket qua trung gian), khong doi
    het project.closed_data_retention. 409 neu du an chua dong."""
    return await archive.luu_tru(project_id)


@router.get("/me")
async def cua_toi(ng: NguoiGoi = Depends(can_vai_tro("labeler"))) -> dict:
    """Diem uy tin cua chinh labeler. Khong tra so cau vang (chong doan cau vang)."""
    async with session_factory()() as s:
        r = (await s.execute(text(
            "SELECT reputation, agree_total, agree_count, updated_at FROM reputations WHERE labeler_id = :l"),
            {"l": ng.user_id})).first()

    if r is None:
        return {"reputation": None, "agreementPercent": None, "updatedAt": None}
    return {
        "reputation": r.reputation,
        "agreementPercent": phan_tram(r.agree_count, r.agree_total),
        "updatedAt": r.updated_at.isoformat(),
    }


@router.get("/projects/{project_id}/attempts/{attempt_id}/review")
async def xem_lai_bai(project_id: uuid.UUID, attempt_id: uuid.UUID,
                      ng: NguoiGoi = Depends(can_vai_tro("labeler", "admin"))) -> dict:
    """Xem lai bai theo tung cau sau khi cham (kien truc 3.45): cau nao giong / khac da so / bo trong / khong tinh,
    kem dap an da so. Labeler chi xem bai cua minh; admin xem moi bai. state = pending → dang tinh (viec nen),
    hoi lai sau vai giay."""
    kq = await xem_lai.xem(project_id, attempt_id, ng.user_id, ng.la_admin)
    if kq is None:
        raise LoiApi(404, "khong_tim_thay", "Không tìm thấy bài làm.")
    return kq


# =====================================================================
# CHONG GIAN LAN (FM-07) — ho so nghi van cho admin
# =====================================================================

TRANG_THAI_HO_SO = ("open", "dismissed", "confirmed")


def _ho_so(r) -> dict:
    return {
        "id": str(r.id),
        "type": r.type,
        "projectId": None if r.project_id is None else str(r.project_id),
        "userIds": [str(u) for u in r.user_ids],
        "evidence": r.evidence if isinstance(r.evidence, dict) else json.loads(r.evidence),
        "status": r.status,
        "createdAt": r.created_at.isoformat(),
        "updatedAt": r.updated_at.isoformat(),
        "resolvedAt": None if r.resolved_at is None else r.resolved_at.isoformat(),
        "note": r.note,
        "blocked": r.blocked,
        # Tru uy tin luc xac nhan (3.44): [{userId, points, before, after}]; [] = khong tru.
        "penalties": (r.penalties if isinstance(r.penalties, list) else json.loads(r.penalties)) if r.penalties else [],
    }


@router.get("/admin/fraud-cases")
async def ho_so_gian_lan(status: str = "open", type: str | None = None, page: int = 1, pageSize: int = 20,
                         ng: NguoiGoi = Depends(can_vai_tro("admin"))) -> dict:
    """Hang doi ho so nghi van — dang mo truoc het, moi cap nhat truoc."""
    if status not in TRANG_THAI_HO_SO:
        raise LoiApi(400, "trang_thai_khong_hop_le", "status: open | dismissed | confirmed.")
    trang = max(page, 1)
    co = pageSize if 1 <= pageSize <= 100 else 20
    dk = "status = :st" + ("" if type is None else " AND type = :ty")
    tham_so = {"st": status, "ty": type, "n": co, "o": (trang - 1) * co}
    async with session_factory()() as s:
        tong = (await s.execute(text(f"SELECT COUNT(*) FROM fraud_cases WHERE {dk}"), tham_so)).scalar_one()
        dong = (await s.execute(text(
            f"SELECT * FROM fraud_cases WHERE {dk} ORDER BY updated_at DESC LIMIT :n OFFSET :o"), tham_so)).all()
    return {"items": [_ho_so(r) for r in dong], "page": trang, "pageSize": co, "total": tong}


@router.get("/admin/fraud-cases/{case_id}")
async def chi_tiet_ho_so(case_id: uuid.UUID, ng: NguoiGoi = Depends(can_vai_tro("admin"))) -> dict:
    """Ho so + bang chung de admin phan xu (kien truc 3.45): tung nguoi (uy tin, ti le cau vang / giong da so tich luy,
    so bai nop, trung vi giay moi cau); ho so chung IP / thiet bi kem cac bai nop tu do va ti le trung dap an giua cac
    tai khoan. Ten, cap do, trang thai tai khoan: frontend hoi identity (GET /users/admin/profiles)."""
    async with session_factory()() as s:
        r = (await s.execute(text("SELECT * FROM fraud_cases WHERE id = :id"), {"id": case_id})).first()
        if r is None:
            raise LoiApi(404, "khong_tim_thay", "Không tìm thấy hồ sơ.")
        uy_tin = {d.labeler_id: d for d in (await s.execute(text(
            "SELECT labeler_id, reputation, gold_total, gold_correct, agree_total, agree_count, updated_at "
            "FROM reputations WHERE labeler_id = ANY(:u)"), {"u": list(r.user_ids)})).all()}
    # Lich su bai nop cua tung nguoi trong ho so (giup admin quyet dinh) — hoi project-svc qua gRPC.
    luot = await project_client.thong_ke_labeler(list(r.user_ids))
    kq = _ho_so(r)
    kq["users"] = []
    for u in r.user_ids:
        so, trung_vi = luot.get(u, (0, 0.0))
        d = uy_tin.get(u)
        kq["users"].append({
            "userId": str(u), "submissions": so, "medianWorkSeconds": round(trung_vi, 3),
            "reputation": None if d is None else d.reputation,
            "goldPercent": None if d is None else phan_tram(d.gold_correct, d.gold_total),
            "goldTotal": 0 if d is None else d.gold_total,
            "agreementPercent": None if d is None else phan_tram(d.agree_count, d.agree_total),
            "agreementTotal": 0 if d is None else d.agree_total,
            "reputationUpdatedAt": None if d is None else d.updated_at.isoformat(),
        })
    if r.type in ("chung_ip", "chung_thiet_bi"):
        kq.update(await _bai_chung(r, kq["evidence"]))
    return kq


SO_BAI_SO_DAP_AN_MOI_DU_AN = 50


async def _bai_chung(r, bang_chung: dict) -> dict:
    """Bai nop tu cung IP / thiet bi trong khoang xet (cua nguoi trong ho so) + ti le trung dap an tung cap bai cua
    HAI TAI KHOAN KHAC NHAU trong cung du an: tren cac cau ca hai cung tra loi, bao nhieu cau giong het nhau."""
    cua_so = int(bang_chung.get("windowSeconds") or 0)
    tu = r.updated_at - timedelta(seconds=cua_so)
    if r.type == "chung_ip":
        bai = await project_client.bai_nop_chung(client_ip=bang_chung.get("client_ip"), tu=tu)
    else:
        bai = await project_client.bai_nop_chung(device_id=bang_chung.get("device_id"), tu=tu)
    nguoi = set(r.user_ids)
    bai = [b for b in bai if b.labeler_id in nguoi]

    theo_du_an: dict[uuid.UUID, list] = {}
    for b in bai:
        theo_du_an.setdefault(b.project_id, []).append(b)
    trung = []
    for project_id, ds in theo_du_an.items():
        if len({b.labeler_id for b in ds}) < 2:
            continue
        ds = ds[:SO_BAI_SO_DAP_AN_MOI_DU_AN]
        dap_an: dict[uuid.UUID, dict[uuid.UUID, str]] = {}
        try:
            for n in await project_client.nhan(project_id, [b.attempt_id for b in ds]):
                dap_an.setdefault(n.attempt_id, {})[n.sample_id] = json.dumps(n.data, sort_keys=True)
        except project_client.KhongTimThay:
            continue
        for i, a in enumerate(ds):
            for b in ds[i + 1:]:
                if a.labeler_id == b.labeler_id:
                    continue
                x, y = dap_an.get(a.attempt_id, {}), dap_an.get(b.attempt_id, {})
                chung = x.keys() & y.keys()
                giong = sum(1 for sm in chung if x[sm] == y[sm])
                trung.append({
                    "projectId": str(project_id),
                    "attemptA": str(a.attempt_id), "userA": str(a.labeler_id),
                    "attemptB": str(b.attempt_id), "userB": str(b.labeler_id),
                    "commonAnswered": len(chung), "identical": giong,
                    "identicalPercent": phan_tram(giong, len(chung)),
                })
    trung.sort(key=lambda t: (-(t["identicalPercent"] or 0), -t["commonAnswered"]))
    return {
        "sharedAttempts": [{"attemptId": str(b.attempt_id), "userId": str(b.labeler_id), "projectId": str(b.project_id),
                            "submittedAt": b.submitted_at.isoformat(), "answeredCount": b.answered_total} for b in bai],
        "answerOverlap": trung,
    }


class XuLyHoSo(BaseModel):
    action: str
    note: str | None = None
    blockAccounts: bool = False
    # 3.44: chi khi confirm. So diem tru (1-100); None = khong tru.
    reputationPenalty: int | None = None
    # Nguoi bi tru — tap con cua userIds cua ho so; None = moi nguoi trong ho so.
    penalizedUserIds: list[uuid.UUID] | None = None


@router.post("/admin/fraud-cases/{case_id}/resolve")
async def xu_ly_ho_so(case_id: uuid.UUID, body: XuLyHoSo, ng: NguoiGoi = Depends(can_vai_tro("admin"))) -> dict:
    """dismiss (khong gian lan) | confirm (gian lan; blockAccounts=true → identity khoa cac tai khoan;
    reputationPenalty → tru uy tin nhung nguoi trong penalizedUserIds, kien truc 3.44)."""
    if body.action not in ("dismiss", "confirm"):
        raise LoiApi(400, "hanh_dong_khong_hop_le", "action: dismiss | confirm.")
    ghi_chu = (body.note or "").strip()
    if not ghi_chu or len(ghi_chu) > 1000:
        raise LoiApi(400, "thieu_ghi_chu", "Phải ghi lý do (tối đa 1000 ký tự).")
    khoa = body.action == "confirm" and body.blockAccounts
    tru = body.reputationPenalty
    if tru is not None:
        if body.action != "confirm":
            raise LoiApi(400, "chi_tru_khi_xac_nhan", "Chỉ trừ uy tín khi xác nhận có gian lận.")
        if not 1 <= tru <= 100:
            raise LoiApi(400, "diem_tru_khong_hop_le", "Số điểm trừ phải từ 1 đến 100.")
    elif body.penalizedUserIds is not None:
        raise LoiApi(400, "thieu_diem_tru", "Chọn người bị trừ thì phải nhập số điểm trừ.")

    async with session_factory()() as s, s.begin():
        r = (await s.execute(text("SELECT * FROM fraud_cases WHERE id = :id FOR UPDATE"), {"id": case_id})).first()
        if r is None:
            raise LoiApi(404, "khong_tim_thay", "Không tìm thấy hồ sơ.")
        if r.status != "open":
            raise LoiApi(409, "ho_so_da_xu_ly", "Hồ sơ đã được xử lý.")
        bi_tru: list[uuid.UUID] = []
        if tru is not None:
            bi_tru = list(r.user_ids) if body.penalizedUserIds is None else list(dict.fromkeys(body.penalizedUserIds))
            if not bi_tru:
                raise LoiApi(400, "chua_chon_nguoi_bi_tru", "Chọn ít nhất một người để trừ uy tín.")
            if any(u not in r.user_ids for u in bi_tru):
                raise LoiApi(400, "nguoi_khong_thuoc_ho_so", "Chỉ trừ uy tín người có trong hồ sơ.")
        await s.execute(text(
            "UPDATE fraud_cases SET status = :st, resolved_at = :at, resolved_by = :by, note = :n, blocked = :b WHERE id = :id"),
            {"st": "confirmed" if body.action == "confirm" else "dismissed", "at": datetime.now(timezone.utc),
             "by": ng.user_id, "n": ghi_chu, "b": khoa, "id": case_id})
        if body.action == "confirm":
            ma = uuid.uuid4()
            await outbox.ghi(s, FraudCaseConfirmed(case_id=case_id, user_ids=list(r.user_ids), reason=ghi_chu,
                                                   block_accounts=khoa), ma, None)
            # Thu tu co dinh: khoa dong reputations cung thu tu voi worker ap dung cham (khong khoa cheo).
            phat = []
            ts = reputation.tham_so_hien_tai()
            for u in sorted(bi_tru, key=str):
                truoc, sau = await processors.tru_uy_tin(s, u, tru, ts, ma)
                phat.append({"userId": str(u), "points": tru, "before": truoc, "after": sau})
                await outbox.ghi(s, ReputationPenalized(case_id=case_id, user_id=u, points=tru, reputation_before=truoc,
                                                        reputation_after=sau, reason=ghi_chu), ma, None)
            if phat:
                await s.execute(text("UPDATE fraud_cases SET penalties = CAST(:p AS jsonb) WHERE id = :id"),
                                {"p": json.dumps(phat), "id": case_id})
        moi = (await s.execute(text("SELECT * FROM fraud_cases WHERE id = :id"), {"id": case_id})).first()
    return _ho_so(moi)
