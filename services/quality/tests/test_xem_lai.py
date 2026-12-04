"""Xem lai bai theo tung cau (kien truc 3.45): tinh lai bang DUNG tham so luc cham (project_gradings.params)."""

import asyncio
import json
import uuid

from app import cau_mo, cham, consensus, processors, xem_lai

SCHEMA_MO = {"tools": [{"name": "y_kien", "kind": "freeText"}]}


def _doc_lai(ts: consensus.ThamSoGop, mo: cham.ThamSoMoDuAn | None, schema: dict):
    luu = json.loads(json.dumps(processors.tham_so_luu(ts, mo)))   # nhu jsonb trong DB
    return asyncio.run(xem_lai._tham_so_luc_cham(None, uuid.uuid4(), schema, luu, None))


def test_tham_so_gop_luc_cham_doc_lai_y_nguyen():
    ts = consensus.ThamSoGop(nguong={"bbox": 0.55, "span": 0.8}, f1_toi_thieu=0.65)
    doc, mo = _doc_lai(ts, None, {"tools": []})
    assert doc.nguong == {"bbox": 0.55, "span": 0.8}
    assert doc.f1_toi_thieu == 0.65
    assert mo is None


def test_cau_mo_so_chu_giu_phuong_phap_va_nguong():
    ts = consensus.ThamSoGop(nguong={}, f1_toi_thieu=0.5)
    _, mo = _doc_lai(ts, cham.ThamSoMoDuAn(cau_mo.THEO_CHU, 0.42), SCHEMA_MO)
    assert mo is not None
    assert (mo.phuong_phap, mo.nguong, mo.vector) == (cau_mo.THEO_CHU, 0.42, {})
