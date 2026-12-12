# E2E BA LOAI KET QUA XU LY EVENT (kien truc 3.29, doi nghia o 3.74):
#   1. Ca binh thuong (doi tuong da xoa / da doi trang thai) → bo qua: khong thu lai, khong vao DLQ, khong lam phien ai.
#   2. Ca ky thuat (tien khong chi duoc, du lieu hong...) → KHONG con trang "Viec can xu ly tay" / API manual-actions cua admin:
#      log Error + DUNG MOT email toi doi ky thuat (ops.alert_email), khong thu lai, khong vao DLQ.
#   3. Loi ky thuat → thu lai co gian cach, lan cuoi log Error, vao DLQ → email canh bao hang loi toi doi ky thuat
#      (khong con the "Tinh trang he thong" cua admin). Tin cua cong link (click.validated / gate.solved) di bang Kafka (3.75).
# Moi ca gui THANG mot envelope hop le vao DUNG mot queue (amq.default) / topic Kafka — khong lam phien consumer khac.
# Chay: python e2e_ba_loai_loi.py   (stack demo: E2E_PROFILE=demo; chay MOT MINH — xem chay_hoi_quy.py)
import json, os, re, sys, time, uuid
from datetime import datetime, timezone
import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from tro_giup import *  # noqa: E402,F401,F403
from moi_truong import MAILPIT, RABBIT_MGMT, RABBIT_PASSWORD, RABBIT_USER, URL_ES  # noqa: E402

MGMT = (RABBIT_USER, RABBIT_PASSWORD)
TU_DEV = re.compile(r"outbox|rabbitmq|worker|grpc|consumer|dlq|svc\b|event|exception|null", re.I)


def gui(queue, event_type, version, payload):
    """Envelope hop le → amq.default, routing key = ten queue (chi queue do nhan). Tra eventId."""
    eid = str(uuid.uuid4())
    env = {"eventId": eid, "eventType": event_type, "version": version, "producer": "e2e",
           "occurredAt": datetime.now(timezone.utc).isoformat(), "correlationId": str(uuid.uuid4()),
           "causationId": None, "actor": None, "payload": payload}
    requests.post(f"{RABBIT_MGMT}/api/exchanges/%2F/amq.default/publish", auth=MGMT, json={
        "properties": {"message_id": eid, "type": event_type, "content_type": "application/json", "delivery_mode": 2},
        "routing_key": queue, "payload": json.dumps(env), "payload_encoding": "string"}).raise_for_status()
    return eid, env


def gui_lai(queue, env):
    requests.post(f"{RABBIT_MGMT}/api/exchanges/%2F/amq.default/publish", auth=MGMT, json={
        "properties": {"message_id": env["eventId"], "type": env["eventType"], "content_type": "application/json", "delivery_mode": 2},
        "routing_key": queue, "payload": json.dumps(env), "payload_encoding": "string"}).raise_for_status()


def dlq(queue):
    r = requests.get(f"{RABBIT_MGMT}/api/queues/%2F/{queue}.dlq", auth=MGMT)
    return r.json().get("messages", 0) if r.status_code == 200 else -1


def es_dem(eid, muc=None):
    must = [{"match_phrase": {"app.Message": eid}}]
    if muc:
        must.append({"term": {"app.LogLevel": muc}})
    r = requests.post(URL_ES + "/crowd-logs/_count", json={"query": {"bool": {"must": must}}}, timeout=20)
    return r.json().get("count", 0) if r.status_code == 200 else 0


def es_lan(eid, muc):
    r = requests.post(URL_ES + "/crowd-logs/_search", json={"size": 20, "sort": [{"@timestamp": "asc"}], "query": {"bool": {"must": [
        {"match_phrase": {"app.Message": eid}}, {"term": {"app.LogLevel": muc}}]}}}, timeout=20)
    return [h["_source"]["@timestamp"] for h in r.json().get("hits", {}).get("hits", [])] if r.status_code == 200 else []


def thu_ky_thuat(ops, chu_de, chua, giay=60):
    """Email ky thuat toi `ops` (tieu de co `chu_de`, noi dung co `chua`) — danh sach khop hoac None."""
    return thu_toi(ops, chu_de, chua, giay)


try:
    TIEN_KY_QUY = 100000 + int(uuid.uuid4().int % 800000)
    TIEN_LINK = 1000 + int(uuid.uuid4().int % 8000)
    ops = f"ops-{TAG}@crowd.local"
    dat_va_cho("ops.alert_email", ops, ["notification"])
    CHU_DE_KY_QUY = "Ledger giữ ký quỹ cho dự án không còn tồn tại"

    # =================================================================================
    print("\n[1] Loai 1 — ca binh thuong: bo qua, khong thu lai, khong vao DLQ, khong email ky thuat")
    pid_xoa = str(uuid.uuid4())
    # 3.73: event video.prepared da bo (khong con cat video) → ca "bo qua" dung escrow.rejected cua du an khong con.
    e2, _ = gui("project-svc.escrow-rejected", "escrow.rejected", 3,
                {"projectId": pid_xoa, "submissionRound": 1, "ownerId": str(uuid.uuid4()), "reason": "e2e"})
    kiem("ky quy bi tu choi cho du an da xoa: log 'bo qua' muc Information", cho(lambda: es_dem(e2, "Information") > 0, 60))
    time.sleep(3)
    kiem("khong thu lai (khong co log canh bao / loi nao)", es_dem(e2, "Warning") + es_dem(e2, "Error") == 0)
    kiem("khong vao DLQ", dlq("project-svc.escrow-rejected") == 0, dlq("project-svc.escrow-rejected"))
    kiem("khong gui email ky thuat (ca binh thuong khong phai viec cua ai)", thu_ky_thuat(ops, "Ca kỹ thuật", pid_xoa, 8) is None)

    # =================================================================================
    print("\n[2] Loai 2 — ca ky thuat: log Error + MOT email doi ky thuat; admin khong con trang viec tay / the tinh trang (3.74)")
    pid_huy = str(uuid.uuid4())
    e3, env3 = gui("project-svc.escrow-reserved", "escrow.reserved", 2, {"projectId": pid_huy, "submissionRound": 1, "amountVnd": TIEN_KY_QUY})
    th = thu_ky_thuat(ops, CHU_DE_KY_QUY, pid_huy, 60)
    kiem("ky quy cho du an khong con → doi ky thuat nhan email ky thuat", bool(th) and len(th) == 1, th and [m["Subject"] for m in th])
    nd = requests.get(f"{MAILPIT}/api/v1/message/{th[0]['ID']}").json().get("Text", "") if th else ""
    kiem("email nhac du an, so tien, ma ca (queue + ma event)", pid_huy in nd and f"{TIEN_KY_QUY:,}".replace(",", ".") + " đ" in nd and e3 in nd, nd[:400])
    kiem("log Error ghi ma event de doi ky thuat tra (Kibana)", cho(lambda: es_dem(e3, "Error") > 0, 40))
    kiem("khong vao DLQ, khong thu lai", dlq("project-svc.escrow-reserved") == 0 and es_dem(e3, "Warning") == 0)

    gui_lai("project-svc.escrow-reserved", env3)
    time.sleep(8)
    th2 = thu_ky_thuat(ops, CHU_DE_KY_QUY, pid_huy, 5)
    kiem("giao lai cung event: van DUNG MOT email (ma ca tat dinh)", bool(th2) and len(th2) == 1, th2 and len(th2))

    kiem("trang 'Viec can xu ly tay' cua admin da bo: GET /admin/manual-actions → 404",
         requests.get(G + "/admin/manual-actions", headers=admin).status_code in (404, 405))
    kiem("danh dau 'da xu ly' da bo: POST /admin/manual-actions/{id}/resolve → 404",
         requests.post(G + f"/admin/manual-actions/{uuid.uuid4()}/resolve", headers=admin, json={"note": "x"}).status_code in (404, 405))
    kiem("the 'Tinh trang he thong' da bo: GET /admin/system-health → 404", requests.get(G + "/admin/system-health", headers=admin).status_code in (404, 405))
    kiem("bang manual_actions da xoa khoi CSDL admin", sql("admin", "select to_regclass('public.manual_actions') is null") == "t",
         sql("admin", "select to_regclass('public.manual_actions')"))

    # Ledger: tien luot vuot link cho du an khong co ky quy — click.validated di bang KAFKA (3.75), khong con queue RabbitMQ.
    che_do = requests.get(G + "/admin/settings/ledger.gate_payout_mode", headers=admin).json()["value"]
    if che_do == "perClick":
        click = str(uuid.uuid4())
        pid_click = str(uuid.uuid4())
        sharer = str(uuid.uuid4())
        e4 = kafka_gui_event("gate.click-validated", sharer, "click.validated", 1, {
            "clickId": click, "labelCount": 2, "linkId": str(uuid.uuid4()), "platformAmountVnd": 100,
            "projectId": pid_click, "sharerAmountVnd": TIEN_LINK, "sharerId": sharer,
            "validatedAt": datetime.now(timezone.utc).isoformat()})
        dl = thu_ky_thuat(ops, "Không trả được tiền lượt vượt link", click, 90)
        kiem("tien luot vuot link khong chi duoc → doi ky thuat nhan DUNG MOT email ky thuat (ledger, qua Kafka)", bool(dl) and len(dl) == 1, dl and len(dl))
        kiem("ledger: topic gate.click-validated.dlt khong co ban ghi nay (ca ky thuat khong phai loi mai)", e4 not in kafka_doc("gate.click-validated.dlt", 4000))
    else:
        print("  (bo qua ledger) ledger.gate_payout_mode =", che_do)

    # =================================================================================
    print("\n[3] Loai 3 — loi ky thuat: thu lai co gian cach, lan cuoi log Error, DLQ → email canh bao hang loi toi doi ky thuat")
    dat_va_cho("consumers.retry_max_delay", 5, ["project"])
    dat_va_cho("ops.dlq_check_interval", 10, [])
    dat_va_cho("ops.alert_repeat", 60, [])
    pid_la = str(uuid.uuid4())
    t0 = time.time()
    e5, _ = gui("project-svc.project-graded", "project.graded", 2, {
        "attempts": [], "gradedAt": datetime.now(timezone.utc).isoformat(), "majorityUsed": True,
        "ownerId": str(uuid.uuid4()), "passThresholdPercent": 60, "projectId": pid_la})
    vao = cho(lambda: dlq("project-svc.project-graded") >= 1, 120, 2)
    kiem("du an chua tung chay ma 'cham xong' (sai bat bien) → vao DLQ sau cac lan thu", vao, dlq("project-svc.project-graded"))
    cho(lambda: es_dem(e5, "Error") > 0, 60)
    canh_bao, loi = es_lan(e5, "Warning"), es_lan(e5, "Error")
    kiem("thu lai 5 lan (log Warning) roi lan cuoi log Error 'chuyen vao DLQ'", len(canh_bao) == 5 and len(loi) == 1, (len(canh_bao), len(loi)))
    if canh_bao and loi:
        gian = (datetime.fromisoformat(loi[0].replace("Z", "+00:00")) - datetime.fromisoformat(canh_bao[0].replace("Z", "+00:00"))).total_seconds()
        kiem("cac lan thu cach nhau (1 + 3 + 5 + 5 + 5 giay)", gian >= 15, gian)
    print(f"  (vao DLQ sau {time.time() - t0:.0f}s)")
    thu = cho(lambda: (lambda m: m if m else None)(
        requests.get(f"{MAILPIT}/api/v1/search", params={"query": f'to:"{ops}" subject:"DLQ project-svc.project-graded"', "limit": 5}).json().get("messages")), 90)
    kiem("email canh bao hang loi toi doi ky thuat (thay the the 'Tinh trang he thong')", bool(thu) and "Lỗi hệ thống" in thu[0]["Subject"], thu and thu[0]["Subject"])
    kiem("loi ky thuat khong thanh 'ca ky thuat' (khong co email ky thuat cho tin nay)", thu_ky_thuat(ops, "Ca kỹ thuật", pid_la, 5) is None)
    requests.delete(f"{RABBIT_MGMT}/api/queues/%2F/project-svc.project-graded.dlq/contents", auth=MGMT)
    kiem("don DLQ → hang loi rong", cho(lambda: dlq("project-svc.project-graded") == 0, 30, 2))
finally:
    for k, gt in list(GOC.items()):
        try:
            dat(k, gt)
        except Exception:  # noqa: BLE001
            pass
    print(f"\n== KET QUA: {KQ['pass']} PASS, {KQ['fail']} FAIL")
    for l in KQ["loi"]:
        print("   FAIL:", l)
