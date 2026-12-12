"""gRPC LabelAggregation (3.24): project-svc gui nhan da chot, quality gop bang app/gop.py."""

import json

import grpc
import pytest

from app import grpc_server
from app.grpc_gen.quality.v1 import label_aggregation_pb2 as pb
from app.grpc_gen.quality.v1 import label_aggregation_pb2_grpc as pb_grpc

TAP_NHAN = {"modality": "image", "tools": [
    {"name": "loai", "kind": "classification", "classes": ["cho", "meo"]},
    {"name": "vat", "kind": "bbox", "classes": ["mat"], "required": False},
]}


def yeu_cau(*mau, nguong=None):
    r = pb.AggregateRequest(label_schema_json=json.dumps(TAP_NHAN), min_f1=0.8)
    for k, v in (nguong or {}).items():
        r.thresholds[k] = v
    for sid, nhan in mau:
        r.samples.append(pb.SampleLabels(sample_id=sid, metadata_json='{"width":100,"height":100}',
                                         label_data_json=[json.dumps(n) for n in nhan]))
    return r


def test_gop_lo_tra_ket_qua_tung_mau():
    ra = grpc_server.gop_lo(yeu_cau(
        ("m1", [{"loai": {"labelIds": ["cho"]}}, {"loai": {"labelIds": ["cho"]}}, {"loai": {"labelIds": ["meo"]}}]),
        ("m2", [{"loai": {"labelIds": ["cho"]}}, {"loai": {"labelIds": ["meo"]}}])))

    kq = {s.sample_id: json.loads(s.tools_json) for s in ra.samples}
    assert kq["m1"]["loai"]["final"] == {"labelIds": ["cho"]}
    assert kq["m1"]["loai"]["votes"] == {"cho": 2, "meo": 1}
    assert kq["m1"]["vat"] == {"method": "none", "kind": "bbox"}
    assert kq["m2"]["loai"]["disputed"] is True


def test_lech_cong_cu_so_la_phan_tram_khoang_min_max_gui_qua_request():
    tap_nhan = {"modality": "pair", "tools": [{"name": "diem", "kind": "number", "min": 0, "max": 100}]}
    nhan = [json.dumps({"diem": {"value": v}}) for v in (50, 52, 56)]

    def gop(phan_tram):
        r = pb.AggregateRequest(label_schema_json=json.dumps(tap_nhan), min_f1=0.8, number_tolerance_percent=phan_tram)
        r.samples.append(pb.SampleLabels(sample_id="m", label_data_json=nhan))
        return json.loads(grpc_server.gop_lo(r).samples[0].tools_json)["diem"]

    assert gop(0)["disputed"] is True                  # khong cho lech: chi 1 / 3 nguoi trung vi
    assert gop(5)["agrees"] == [True, True, True]      # 5% cua 100 = 5
    assert gop(3)["agrees"] == [True, True, False]     # 56 lech 4 > 3


def test_tap_nhan_sai_thi_value_error():
    with pytest.raises(ValueError):
        grpc_server.gop_lo(pb.AggregateRequest(label_schema_json="khong phai json"))


async def test_server_kiem_khoa_noi_bo():
    server = grpc.aio.server(interceptors=[grpc_server.KiemKhoaNoiBo("khoa_test")])
    pb_grpc.add_LabelAggregationServicer_to_server(grpc_server.LabelAggregation(), server)
    cong = server.add_insecure_port("127.0.0.1:0")
    await server.start()
    try:
        async with grpc.aio.insecure_channel(f"127.0.0.1:{cong}") as kenh:
            stub = pb_grpc.LabelAggregationStub(kenh)
            ra = await stub.AggregateSamples(yeu_cau(("m1", [{"loai": {"labelIds": ["cho"]}}])),
                                             metadata=(("x-internal-key", "khoa_test"),))
            assert json.loads(ra.samples[0].tools_json)["loai"]["final"] == {"labelIds": ["cho"]}

            with pytest.raises(grpc.aio.AioRpcError) as sai:
                await stub.AggregateSamples(yeu_cau(), metadata=(("x-internal-key", "sai"),))
            assert sai.value.code() == grpc.StatusCode.UNAUTHENTICATED

            with pytest.raises(grpc.aio.AioRpcError) as hong:
                await stub.AggregateSamples(pb.AggregateRequest(label_schema_json="{}"),
                                            metadata=(("x-internal-key", "khoa_test"),))
            assert hong.value.code() == grpc.StatusCode.INVALID_ARGUMENT
    finally:
        await server.stop(0)


# ---------------------------------------------------------------- StatsSource (kien truc 3.56)

def test_doc_khoang_theo_gio_viet_nam():
    from datetime import date, datetime, timezone
    a, b, tu, den = grpc_server.doc_khoang("2026-12-01", "2026-12-07")
    assert (a, b) == (date(2026, 12, 1), date(2026, 12, 7))
    # 00:00 ngay 01/12 gio VN = 17:00 ngay 30/11 UTC; moc sau = 00:00 ngay 08/12 gio VN.
    assert tu == datetime(2026, 11, 30, 17, 0, tzinfo=timezone.utc)
    assert den == datetime(2026, 12, 7, 17, 0, tzinfo=timezone.utc)


@pytest.mark.parametrize("tu,den", [("2026-12-07", "2026-12-01"), ("2025-01-01", "2026-12-31"), ("01/12/2026", "2026-12-07")])
def test_doc_khoang_sai_thi_value_error(tu, den):
    with pytest.raises(ValueError):
        grpc_server.doc_khoang(tu, den)


def test_hom_qua_theo_gio_viet_nam():
    """Job tong hop cua admin (3.57) chi hoi ngay da qua: 17:30 UTC 08/12 = 00:30 gio VN 09/12 → hom qua 08/12."""
    from datetime import date, datetime, timezone
    assert grpc_server.hom_qua(datetime(2026, 12, 8, 17, 30, tzinfo=timezone.utc)) == date(2026, 12, 8)
    assert grpc_server.hom_qua(datetime(2026, 12, 8, 16, 59, tzinfo=timezone.utc)) == date(2026, 12, 7)


def test_ket_qua_thong_ke_bo_dong_bang_0():
    from datetime import date
    ra = grpc_server.ket_qua_thong_ke("fraud_cases_confirmed", [(date(2026, 12, 1), 3), (date(2026, 12, 2), 0)])
    assert [(m.metric, m.date, m.value) for m in ra.metrics] == [("fraud_cases_confirmed", "2026-12-01", 3)]
