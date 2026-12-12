"""Xem lai bai theo tung cau (kien truc 3.45): tinh lai bang DUNG tham so luc cham (project_gradings.params)."""

import asyncio
import json
import uuid
from types import SimpleNamespace

from app import cau_mo, cham, consensus, processors, xem_lai

SCHEMA_MO = {"tools": [{"name": "y_kien", "kind": "freeText"}]}


def _du_an(schema: dict, nguong: dict | None = None, sai_lech: float = 0.0, f1: float | None = None):
    """Du an (project_client.DuAn) toi thieu: tap nhan + thong so cham da chot."""
    return SimpleNamespace(label_schema=schema, match_thresholds=nguong or {}, number_tolerance_percent=sai_lech,
                           consensus_min_f1=f1)


def _doc_lai(ts: consensus.ThamSoGop, mo: cham.ThamSoMoDuAn | None, schema: dict):
    luu = json.loads(json.dumps(processors.tham_so_luu(ts, mo)))   # nhu jsonb trong DB
    return asyncio.run(xem_lai._tham_so_luc_cham(None, uuid.uuid4(), _du_an(schema), luu, None))


def test_tham_so_gop_luc_cham_doc_lai_y_nguyen():
    ts = consensus.ThamSoGop(nguong={"bbox": 0.55, "span": 0.8}, f1_toi_thieu=0.65)
    doc, mo = _doc_lai(ts, None, {"tools": []})
    assert doc.nguong == {"bbox": 0.55, "span": 0.8}
    assert doc.f1_toi_thieu == 0.65
    assert mo is None


def test_lech_cong_cu_so_luu_luc_cham_duoc_doc_lai():
    ts = consensus.ThamSoGop(nguong={}, f1_toi_thieu=0.65, sai_lech_so_phan_tram=7.5)
    doc, _ = _doc_lai(ts, None, {"tools": []})
    assert doc.sai_lech_so_phan_tram == 7.5


def test_thieu_params_thi_lay_thong_so_da_chot_trong_du_an_khong_lay_setting():
    du_an = _du_an({"tools": []}, nguong={"bbox": 0.7}, sai_lech=4.0, f1=0.65)
    doc, mo = asyncio.run(xem_lai._tham_so_luc_cham(None, uuid.uuid4(), du_an, None, None))
    assert doc.nguong == {"bbox": 0.7}
    assert doc.sai_lech_so_phan_tram == 4.0
    assert doc.f1_toi_thieu == 0.65   # F1 gop cung la ban da chot cua du an (3.74)
    assert mo is None


def test_f1_gop_lay_ban_da_chot_cua_du_an_thieu_thi_lay_setting(monkeypatch):
    monkeypatch.setattr(processors.settings_store, "so_thuc", lambda khoa: 0.9)
    assert processors.f1_gop(_du_an({"tools": []}, f1=0.65)) == 0.65
    assert processors.f1_gop(_du_an({"tools": []}, f1=0.0)) == 0.0   # 0 la gia tri hop le, khong phai "thieu"
    assert processors.f1_gop(_du_an({"tools": []}, f1=None)) == 0.9   # project-svc ban cu khong gui


def test_cau_mo_so_chu_giu_phuong_phap_va_nguong():
    ts = consensus.ThamSoGop(nguong={}, f1_toi_thieu=0.5)
    _, mo = _doc_lai(ts, cham.ThamSoMoDuAn(cau_mo.THEO_CHU, 0.42), SCHEMA_MO)
    assert mo is not None
    assert (mo.phuong_phap, mo.nguong, mo.vector) == (cau_mo.THEO_CHU, 0.42, {})
