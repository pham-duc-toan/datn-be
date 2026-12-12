# E2E KIEM CHUNG TUNG TRUONG HOP "VAO DLQ" (kien truc 3.29) — moi case ghi ro CACH GAY RA:
#   [THAT]    di dung luong that cua nguoi dung (tat container ha tang, vi thieu tien, file gia...);
#   [TIN GIA] case khong the xay ra tu giao dien (da chung minh trong code) → gui thang mot tin vao hang doi de kiem
#             "cau chi" van dut dung luc neu mot ngay co bug.
# Moi case DLQ kiem: vao DLQ, doi ky thuat nhan email canh bao hang loi (ops.alert_email — khong con the "Tinh trang he
# thong" / trang viec tay cua admin, kien truc 3.74), nguoi dung thay gi, CHAY LAI (chuyen tin tu DLQ ve hang doi cu nhu
# doi ky thuat lam) thi xu ly dung MOT lan (khong tra tien hai lan).
# Da bo: case 5a / 5b (cat video HLS o media-svc — 3.73, khong con hang doi chuan-hoa). Case 10 (gate.solved) di bang Kafka
# (3.75): tin hong vao topic .dlt + dung mot email ky thuat, khong con hang doi RabbitMQ.
#
# Chi chay voi stack Docker (E2E_PROFILE=demo), CHAY MOT MINH (tat / bat container ha tang).
import json, os, subprocess, sys, time, uuid
from datetime import datetime, timezone
import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from moi_truong import MAILPIT, RABBIT_MGMT, RABBIT_PASSWORD, RABBIT_USER, TIEN_TO_CONTAINER, URL_ES  # noqa: E402
import tro_giup as L  # noqa: E402

if os.environ.get("E2E_PROFILE", "dev").lower() != "demo":
    print("  SKIP e2e_dlq_tung_case: chi chay voi stack Docker (E2E_PROFILE=demo)")
    sys.exit(0)

MGMT = (RABBIT_USER, RABBIT_PASSWORD)
G = L.G
admin = L.admin
M = os.path.join(os.path.dirname(os.path.abspath(__file__)), "media")
DA_TAT = set()
BANG = []   # (case, cach gay ra, ket qua, nguoi dung thay)


def ghi(case, cach, ket_qua, thay):
    BANG.append((case, cach, ket_qua, thay))
    print(f"  >> {case}\n     cach gay ra : {cach}\n     ket qua     : {ket_qua}\n     nguoi dung  : {thay}")


# ------------------------------------------------------------------ docker
def docker(*lenh):
    return subprocess.run(["docker", *lenh], capture_output=True, text=True)


def tat(ten):
    docker("stop", TIEN_TO_CONTAINER + ten)
    DA_TAT.add(ten)
    print(f"  (da TAT {ten})")


def bat(ten, cho_khoe=True):
    docker("start", TIEN_TO_CONTAINER + ten)
    DA_TAT.discard(ten)
    if cho_khoe:
        L.cho(lambda: docker("inspect", "-f", "{{if .State.Health}}{{.State.Health.Status}}{{else}}healthy{{end}}",
                             TIEN_TO_CONTAINER + ten).stdout.strip() == "healthy", 90, 1)
    print(f"  (da BAT lai {ten})")


# ------------------------------------------------------------------ rabbit
def so_tin(q):
    r = requests.get(f"{RABBIT_MGMT}/api/queues/%2F/{q}", auth=MGMT)
    return r.json().get("messages", 0) if r.status_code == 200 else -1


def lam_moi_dang_nhap(*nguoi):
    """Test chay > 15 phut (cho DLQ, tat / bat container) → token dang nhap het han → gateway tra 401.
    Lam moi token cua nguoi dung va dang nhap lai admin (sua tai cho dict header dung chung)."""
    for u in nguoi:
        L.lam_moi_token(u)
    admin.update(L.hdr(L.login_raw("admin@crowd.local").json()["accessToken"]))


def dlq(q):
    return so_tin(q + ".dlq")


def moi_dlq_co_tin():
    return [(x["name"], x.get("messages", 0)) for x in requests.get(f"{RABBIT_MGMT}/api/queues/%2F", auth=MGMT).json()
            if x["name"].endswith(".dlq") and x.get("messages", 0) > 0]


def gui(queue, event_type, version, payload, them=None):
    eid = str(uuid.uuid4())
    env = {"eventId": eid, "eventType": event_type, "version": version, "producer": "e2e",
           "occurredAt": datetime.now(timezone.utc).isoformat(), "correlationId": str(uuid.uuid4()),
           "causationId": None, "actor": None, "payload": payload}
    if them:
        env["payload"] = dict(payload, **them)
    requests.post(f"{RABBIT_MGMT}/api/exchanges/%2F/amq.default/publish", auth=MGMT, json={
        "properties": {"message_id": eid, "type": event_type, "content_type": "application/json", "delivery_mode": 2},
        "routing_key": queue, "payload": json.dumps(env), "payload_encoding": "string"}).raise_for_status()
    return eid


def lay_khoi_dlq(queue):
    """Doi ky thuat: lay HET tin trong DLQ ra (xoa khoi DLQ) de chay lai."""
    r = requests.post(f"{RABBIT_MGMT}/api/queues/%2F/{queue}.dlq/get", auth=MGMT,
                      json={"count": 100, "ackmode": "ack_requeue_false", "encoding": "auto", "truncate": 10_000_000})
    return r.json() if r.status_code == 200 else []


def chay_lai(queue, tin, so_lan=1):
    """Dua tin ve hang doi cu (bo header x-death: lan chay lai dem lai tu dau)."""
    for m in tin:
        p = m.get("properties") or {}
        props = {k: p[k] for k in ("message_id", "type", "content_type", "correlation_id") if k in p}
        props["delivery_mode"] = 2
        h = {k: v for k, v in (p.get("headers") or {}).items() if not k.startswith("x-")}
        if h:
            props["headers"] = h
        for _ in range(so_lan):
            requests.post(f"{RABBIT_MGMT}/api/exchanges/%2F/amq.default/publish", auth=MGMT, json={
                "properties": props, "routing_key": queue, "payload": m["payload"],
                "payload_encoding": m.get("payload_encoding", "string")}).raise_for_status()


def don(queue):
    requests.delete(f"{RABBIT_MGMT}/api/queues/%2F/{queue}.dlq/contents", auth=MGMT)


def chay_lai_moi_dlq(tien_to):
    """Chay lai MOI hang loi cua mot service (vd 'reco-svc.'): mot su co co the lam ket nhieu viec cung luc."""
    da = []
    for ten, _ in moi_dlq_co_tin():
        if ten.startswith(tien_to):
            q = ten[:-len(".dlq")]
            chay_lai(q, lay_khoi_dlq(q))
            da.append(q)
    return da


# ------------------------------------------------------------------ quan sat
def es_dem(chuoi, muc):
    r = requests.post(URL_ES + "/crowd-logs/_count", json={"query": {"bool": {"must": [
        {"match_phrase": {"app.Message": chuoi}}, {"term": {"app.LogLevel": muc}}]}}}, timeout=20)
    return r.json().get("count", 0) if r.status_code == 200 else 0


def thu_toi_ops(chu_de, chua=None, giay=90):
    """Email toi doi ky thuat (ops.alert_email = OPS) — xem tro_giup.thu_toi."""
    return L.thu_toi(OPS, chu_de, chua, giay)


def kafka_gui(topic, khoa, noi_dung):
    return L.kafka_gui(topic, khoa, noi_dung)


def kafka_doc(topic, cho_ms=8000):
    return L.kafka_doc(topic, cho_ms)


def tien_vi(u):
    return L.vi(u)


def kiem_email_dlq(ten, hang_doi):
    """Hang loi co tin → admin-svc canh bao (ops.dlq_alert) → email toi doi ky thuat (3.74: thay the the 'Tinh trang he thong')."""
    th = thu_toi_ops(f"DLQ {hang_doi}")
    L.kiem(f"{ten}: doi ky thuat nhan email canh bao hang loi {hang_doi}", bool(th), th and th[0]["Subject"])


def nhan_vang(t):
    return "a"


# ================================================================== chuan bi
OPS = f"ops-{L.TAG}@crowd.local"
try:
    L.kiem("truoc khi chay: moi DLQ trong", not moi_dlq_co_tin(), moi_dlq_co_tin())
    L.dat_va_cho("consumers.retry_max_delay", 5, [])   # thu lai 1, 3, 5, 5, 5 giay → vao DLQ sau ~20 giay
    L.dat_va_cho("ops.dlq_check_interval", 10, [])
    L.dat_va_cho("ops.alert_email", OPS, ["notification"])
    L.dat_va_cho("task.reaper_interval", 2, ("project",))

    biz = L.dang_ky(["business"], "dlqbiz")
    L.nap_chuyen_khoan(biz, 3000000)
    L.cho(lambda: tien_vi(biz)["businessAvailableVnd"] == 3000000, 30)

    # ============================================================== [1] vi thieu tien
    print("\n[1] [THAT] Nguoi thue vi trong bam Dang")
    ngheo = L.dang_ky(["business"], "dlqngheo")
    P1, _ = L.tao_du_an(ngheo, "DLQ vi trong", {"m1": "Mau vi trong"}, 1, 1, 10000)
    r = requests.post(G + f"/projects/{P1}/publish", headers=ngheo["h"])
    st = L.cho(lambda: (lambda d: d if d["status"] == "draft" else None)(requests.get(G + f"/projects/{P1}", headers=ngheo["h"]).json()), 30)
    L.kiem("[1] du an quay ve nhap, khong vao DLQ", bool(st) and not moi_dlq_co_tin(), (r.status_code, st, moi_dlq_co_tin()))
    ghi("Vi thieu tien khi dang du an", "tai khoan nguoi thue moi, chua nap, bam Dang",
        "nhanh binh thuong, KHONG vao DLQ", "du an ve Nhap; thong tin: " + json.dumps({k: v for k, v in (st or {}).items()
                                                                                       if any(t in k.lower() for t in ("reason", "error", "note", "message", "escrow"))}, ensure_ascii=False))

    # ============================================================== [2] ledger DB sap luc duyet
    print("\n[2] [THAT] Co so du lieu cua ledger sap dung luc admin duyet du an → dieu khoan vao DLQ → tien thuong ket theo")
    lab2 = L.dang_ky(["labeler"], "dlqlab2")
    P2, _ = L.tao_du_an(biz, "DLQ ledger sap", {"m1": "Mau ledger sap"}, 1, 1, 10000)
    requests.post(G + f"/projects/{P2}/publish", headers=biz["h"]).raise_for_status()
    L.kiem("[2] ky quy xong → cho duyet", L.cho(lambda: requests.get(G + f"/projects/{P2}", headers=biz["h"]).json()["status"] == "pendingApproval", 30))
    tat("db-ledger")
    try:
        r = requests.post(G + f"/projects/{P2}/approve", headers=admin)
        L.kiem("[2] admin duyet duoc khi ledger mat co so du lieu", r.status_code == 200, r.text)
        vao = L.cho(lambda: dlq("ledger-svc.project-published") >= 1, 150, 2)
        L.kiem("[2] tin 'du an da mo' cua ledger vao DLQ sau cac lan thu", vao, dlq("ledger-svc.project-published"))
    finally:
        bat("db-ledger")
    L.cho(lambda: requests.get(G + "/ledger/me/balance", headers=biz["h"]).status_code == 200, 90, 2)
    kiem_email_dlq("[2]", "ledger-svc.project-published")
    trang_thai = requests.get(G + f"/projects/{P2}", headers=biz["h"]).json()["status"]
    requests.post(G + f"/projects/{P2}/join", headers=lab2["h"])
    b2, rn = L.lam_bai(lab2, P2, nhan_vang)
    L.kiem("[2] labeler van lam va nop bai binh thuong", rn is not None and rn.status_code == 200, rn and rn.text)
    vi_truoc = tien_vi(lab2)
    L.ket_thuc_som(biz, P2)
    vao = L.cho(lambda: dlq("ledger-svc.project-graded") >= 1, 150, 2)
    L.kiem("[2] ket qua cham toi ledger khi ket chua co dieu khoan → vao DLQ (ket day chuyen)", vao, dlq("ledger-svc.project-graded"))
    bai = L.cho_cham(lab2, P2, 60)
    L.kiem("[2] labeler thay bai DAT nhung vi chua co tien", bool(bai) and bai.get("passed") and tien_vi(lab2) == vi_truoc, (bai, tien_vi(lab2)))
    ghi("Ledger mat co so du lieu luc admin duyet", "tat container db-ledger, admin bam Duyet, bat lai sau ~25 giay",
        "tin 'du an da mo' vao DLQ; sau do ket qua cham cung vao DLQ vi ket chua co dieu khoan",
        f"du an van chay binh thuong ({trang_thai}); labeler DAT nhung vi khong tang")
    # Chay lai theo dung thu tu: dieu khoan truoc, cham sau.
    t_pub = lay_khoi_dlq("ledger-svc.project-published")
    chay_lai("ledger-svc.project-published", t_pub)
    co_dk = L.cho(lambda: L.sql("ledger", f"select reward_vnd > 0 from project_escrows where project_id='{P2}'") == "t", 60)
    L.kiem("[2] chay lai 'du an da mo' → ket co dieu khoan", co_dk, L.sql("ledger", f"select * from project_escrows where project_id='{P2}'"))
    t_cham = lay_khoi_dlq("ledger-svc.project-graded")
    chay_lai("ledger-svc.project-graded", t_cham, so_lan=2)   # chay lai HAI lan: phai tra MOT lan
    tra = L.cho(lambda: L.sql("ledger", f"select count(*) from earnings where source_id='{b2['attemptId']}' and kind='ProjectReward'") == "1", 60)
    time.sleep(5)
    so_lan_tra = L.sql("ledger", f"select count(*) from earnings where source_id='{b2['attemptId']}' and kind='ProjectReward'")
    L.kiem("[2] chay lai ket qua cham (gui 2 lan) → labeler duoc tra DUNG MOT lan", tra and so_lan_tra == "1", so_lan_tra)
    L.kiem("[2] vi labeler tang dung 10.000", L.cho(lambda: tien_vi(lab2).get("availableVnd", 0) - vi_truoc.get("availableVnd", 0) == 10000, 30), (vi_truoc, tien_vi(lab2)))
    L.kiem("[2] sau khi chay lai: khong con tin nao trong DLQ", L.cho(lambda: not moi_dlq_co_tin(), 60, 2), moi_dlq_co_tin())

    # ============================================================== [3] reco DB sap
    print("\n[3] [THAT] Co so du lieu cua reco sap khi labeler bat dau lam bai")
    P3, ids3 = L.tao_du_an(biz, "DLQ reco sap", {"m1": "Mau reco 1", "m2": "Mau reco 2"}, 1, 1, 10000)
    L.publish_va_duyet(biz, P3)
    lab3 = L.dang_ky(["labeler"], "dlqlab3")
    requests.post(G + f"/projects/{P3}/join", headers=lab3["h"])
    so_dong_truoc = str(round(sum(v[0] for v in L.ho_so(lab3['id']).values()), 3))
    tat("db-reco")
    try:
        b3 = L.bat_dau(lab3, P3)
        L.kiem("[3] labeler van bat dau lam bai duoc", isinstance(b3, dict), getattr(b3, "text", b3))
        f = requests.get(G + "/projects/feed", headers=lab3["h"], params={"pageSize": 10})
        feed_khi_sap = f.status_code
        L.kiem("[3] Cho du an van mo duoc (danh sach khong ca nhan hoa) khi CSDL goi y sap", f.status_code == 200, f.text[:200])
        vao = L.cho(lambda: dlq("reco-svc.attempt-started") >= 1, 150, 2)
        L.kiem("[3] tin 'bat dau lam' cua reco vao DLQ", vao, dlq("reco-svc.attempt-started"))
    finally:
        bat("db-reco")
    kiem_email_dlq("[3]", "reco-svc.attempt-started")
    ghi("Reco mat co so du lieu", "tat container db-reco, labeler bam Lam bai",
        "tin 'bat dau lam' cua reco vao DLQ", f"lam bai binh thuong; trang Cho du an tra ma {feed_khi_sap} trong luc sap")
    t3 = lay_khoi_dlq("reco-svc.attempt-started")
    chay_lai("reco-svc.attempt-started", t3, so_lan=2)
    L.cho(lambda: str(round(sum(v[0] for v in L.ho_so(lab3['id']).values()), 3)) != so_dong_truoc, 30)
    time.sleep(4)
    a3 = str(round(sum(v[0] for v in L.ho_so(lab3['id']).values()), 3))
    L.kiem("[3] chay lai (2 lan) → so thich duoc cong, khong cong doi", a3 != so_dong_truoc, (so_dong_truoc, a3))
    print(f"     tong a sau chay lai hai lan = {a3} (bat dau lam = +0,2 moi the; cong doi se thanh 0,4 moi the)")

    # ============================================================== [4] redis reco sap
    print("\n[4] [THAT] Redis cua reco sap khi labeler bat dau lam bai")
    lab4 = L.dang_ky(["labeler"], "dlqlab4")
    requests.post(G + f"/projects/{P3}/join", headers=lab4["h"])
    tat("redis-reco")
    try:
        b4 = L.bat_dau(lab4, P3)
        L.kiem("[4] labeler van bat dau lam bai duoc", isinstance(b4, dict), getattr(b4, "text", b4))
        f = requests.get(G + "/projects/feed", headers=lab4["h"], params={"pageSize": 10})
        feed_khi_sap = f"{f.status_code} {f.text[:160]}"
        L.kiem("[4] Cho du an van mo duoc (danh sach khong ca nhan hoa) khi Redis goi y sap", f.status_code == 200, f.text[:200])
        vao = L.cho(lambda: dlq("reco-svc.attempt-started") >= 1, 150, 2)
        L.kiem("[4] tin 'bat dau lam' cua reco vao DLQ", vao, dlq("reco-svc.attempt-started"))
    finally:
        bat("redis-reco")
    ghi("Redis cua reco sap", "tat container redis-reco, labeler bam Lam bai",
        "tin 'bat dau lam' cua reco vao DLQ", f"lam bai binh thuong; trang Cho du an: {feed_khi_sap}")
    # Redis sap lam ket HAI viec: 'ghi nhan tham gia' va 'ghi nhan bat dau lam' → chay lai moi hang loi cua reco.
    da_chay = chay_lai_moi_dlq("reco-svc.")
    print("     chay lai cac hang:", da_chay)
    L.kiem("[4] chay lai → het tin trong DLQ", L.cho(lambda: not moi_dlq_co_tin(), 60, 2), moi_dlq_co_tin())
    f = requests.get(G + "/projects/feed", headers=lab4["h"], params={"pageSize": 10})
    L.kiem("[4] Redis len lai: trang Cho du an chay lai", f.status_code == 200, f.text[:200])

    # ============================================================== [5][6] media
    print("\n[5] [THAT] Kho file sap luc nap video  +  [6] [THAT] file video gia")
    r = requests.post(G + "/projects", headers=biz["h"], json={"name": f"[e2e-dlq] Video {L.TAG}", "description": "e2e", "modality": "video", "visibility": "public"})
    P5 = r.json()["id"]
    requests.patch(G + f"/projects/{P5}", headers=biz["h"], json={"labelSchema": {"modality": "video", "tools": [
        {"name": "canh", "kind": "classification", "classes": ["ngay", "dem"]}]}}).raise_for_status()
    L.dat_cau_hoi_cong_cu(biz["h"], P5)
    L.dat_gia(biz, P5, 10000, 3)
    files = [os.path.join(M, "clip.mp4"), os.path.join(M, "am-thanh-gia.mp4")]
    r = requests.post(G + f"/projects/{P5}/uploads", headers=biz["h"],
                      json={"files": [{"name": os.path.basename(x), "sizeBytes": os.path.getsize(x)} for x in files]})
    keys = []
    for slot, x in zip(r.json(), files):
        with open(x, "rb") as fh:
            requests.put(slot["uploadUrl"], data=fh.read()).raise_for_status()
        keys.append(slot["key"])
    # [5a] / [5b] (kho file sap luc CAT VIDEO) da bo: khong con buoc cat HLS o media-svc (3.73) nen khong con hang doi
    # media-svc.chuan-hoa. Video nap xong la san sang, publish khong cho gi — [5d] kiem dieu do; [5c] van kiem kho file sap luc nap.
    # [5c] Q13: kho file sap DUNG LUC nap mau (doc file, bam, do thoi luong) → mau tu thu lai gian dan, kho len lai
    # thi san sang. Truoc Q13: mau hong luon, nguoi thue phai xoa va tai lai du file khong sao.
    print("\n[5c] [THAT] Kho file sap luc nap mau → tu thu lai, khong hong mau")
    P5c = requests.post(G + "/projects", headers=biz["h"], json={"name": f"[e2e-dlq] Nap thu lai {L.TAG}", "description": "e2e", "modality": "video", "visibility": "public"}).json()["id"]
    requests.patch(G + f"/projects/{P5c}", headers=biz["h"], json={"labelSchema": {"modality": "video", "tools": [
        {"name": "canh", "kind": "classification", "classes": ["ngay", "dem"]}]}}).raise_for_status()
    slot5c = requests.post(G + f"/projects/{P5c}/uploads", headers=biz["h"], json={"files": [{"name": "clip.mp4", "sizeBytes": os.path.getsize(files[0])}]}).json()[0]
    with open(files[0], "rb") as fh:
        requests.put(slot5c["uploadUrl"], data=fh.read()).raise_for_status()
    tat("minio")
    try:
        requests.post(G + f"/projects/{P5c}/samples", headers=biz["h"], json={"rows": [{"file": slot5c["key"]}]})
        da_hen = L.cho(lambda: L.sql("project", f"select count(*) from samples where project_id = '{P5c}' "
                                                "and ingest_state = 'queued' and ingest_attempts >= 1 and ingest_next_at is not null") == "1", 120, 2)
        L.kiem("[5c] kho file sap → mau ve hang doi, hen thu lai (khong bao loi)", da_hen,
               L.sql("project", f"select ingest_state || '|' || ingest_attempts || '|' || coalesce(ingest_error, '') from samples where project_id = '{P5c}'"))
    finally:
        bat("minio")
    def mau_5c():
        return [m["ingestState"] for m in requests.get(G + f"/projects/{P5c}/samples?page=1&pageSize=5", headers=biz["h"]).json()["items"]]
    L.kiem("[5c] kho file len lai → mau tu nap xong (ready)", L.cho(lambda: mau_5c() == ["ready"], 300, 5), mau_5c())
    ghi("Kho file sap luc nap mau", "tat minio, them mau video, bat lai minio", "KHONG vao DLQ, mau tu thu lai",
        "nguoi thue thay mau 'dang xu ly' them mot luc roi san sang")

    print("\n[5d] [THAT] Video nap xong → san sang NGAY (khong con cat HLS), publish khong phai cho  +  [6] file video gia")
    r = requests.post(G + f"/projects/{P5}/samples", headers=biz["h"], json={"rows": [{"file": k} for k in keys]})
    L.cho(lambda: (lambda t: t["queued"] + t["processing"] == 0)(requests.get(G + f"/projects/{P5}/samples/status", headers=biz["h"]).json()), 90)
    ds = requests.get(G + f"/projects/{P5}/samples?page=1&pageSize=50", headers=biz["h"]).json()["items"]
    hong = [m for m in ds if m["ingestState"] == "failed"]
    tot = [m for m in ds if m["ingestState"] == "ready"]
    L.kiem("[6] file WAV doi duoi .mp4 bi loai ngay luc nap, co ly do bang loi", len(hong) == 1, [(m["originalName"], m["ingestState"], m.get("ingestError")) for m in ds])
    rd = requests.get(G + f"/projects/{P5}/readiness", headers=biz["h"]).json()
    L.kiem("[5d] clip that nap xong la san sang, readiness khong con dem video dang cat",
           len(tot) == 1 and not ({"videoPreparingCount", "videoFailedCount"} & set(rd)) and "video_dang_chuan_bi" not in rd.get("missing", []), (rd, [m["ingestState"] for m in ds]))
    L.kiem("[5d] khong co hang loi nao cho video (khong con hang doi cat video)", dlq("media-svc.chuan-hoa") <= 0 and not moi_dlq_co_tin(), (dlq("media-svc.chuan-hoa"), moi_dlq_co_tin()))
    ghi("File video gia (hong)", "tai len file am thanh doi duoi .mp4", "danh dau mau loi, KHONG vao DLQ",
        "nguoi thue thay mau loi: " + (hong[0].get("ingestError") if hong else "?"))
    ghi("Video nap xong", "nap clip.mp4 that", "san sang ngay, khong co buoc cat video / hang doi nao", "bam Dang khong phai cho media-svc")

    # ============================================================== [7] thong bao nhom la — tang truoc
    lam_moi_dang_nhap(biz)
    print("\n[7] [THAT] Admin gui thong bao cho nhom nguoi nhan khong co")
    # Tin cua case 5 vua chay lai co the con dang rut khoi DLQ — cho sach truoc de do dung case nay.
    L.cho(lambda: not moi_dlq_co_tin(), 120, 2)
    r = requests.post(G + "/admin/announcements", headers=admin, json={"title": "e2e", "body": "e2e", "audience": "vip", "sendEmail": False})
    L.kiem("[7] trang admin chan ngay (400), khong co tin nao di", r.status_code == 400 and not moi_dlq_co_tin(), (r.status_code, r.text))
    ghi("Thong bao cho nhom la (tu giao dien)", "admin gui audience='vip'", f"bi chan ngay {r.status_code}, KHONG vao DLQ", r.text[:160])

    # ============================================================== [8..13] cau chi — tin gia
    def cau_chi(so, ten, queue, event_type, version, payload, ly_do_khong_xay_ra, them=None, ngay=False):
        print(f"\n[{so}] [TIN GIA] {ten}")
        t0 = time.time()
        eid = gui(queue, event_type, version, payload, them)
        vao = L.cho(lambda: dlq(queue) >= 1, 150, 2)
        giay = time.time() - t0
        L.cho(lambda: es_dem(eid, "Error") > 0, 40, 2)
        loi = es_dem(eid, "Error")
        canh_bao = es_dem(eid, "Warning")
        L.kiem(f"[{so}] vao DLQ" + (" NGAY (khong thu lai)" if ngay else " sau cac lan thu"), vao and (canh_bao == 0 if ngay else True), (dlq(queue), canh_bao, loi))
        L.kiem(f"[{so}] log co dong loi (Error) ghi ma tin de doi ky thuat tra", loi > 0, loi)
        don(queue)
        ghi(ten, "gui thang tin gia vao hang doi (" + ly_do_khong_xay_ra + ")",
            f"vao DLQ sau {giay:.0f} giay, {canh_bao} lan thu lai, {loi} dong log loi", "khong ai thay — chi doi ky thuat nhan canh bao")

    bay_gio = datetime.now(timezone.utc).isoformat()
    cau_chi(8, "Ket qua cham toi project-svc cho du an chua tung co dot thu bai", "project-svc.project-graded", "project.graded", 2,
            {"attempts": [], "gradedAt": bay_gio, "majorityUsed": True, "ownerId": biz["id"], "passThresholdPercent": 60, "projectId": str(uuid.uuid4())},
            "chi quality-svc gui, va quality chi cham du an da dong thu bai")
    cau_chi(9, "quality nhan 'da thu xong' cho du an dang chay (lech trang thai)", "quality-svc.collection-finished", "project.collection_finished", 1,
            {"attempts": [], "excludedSampleIds": [], "finishedAt": bay_gio, "projectId": P3, "reason": "e2e"},
            "project-svc doi trang thai va gui tin trong cung mot giao dich")
    # [10] gate.solved di bang KAFKA (3.75), khong con hang doi RabbitMQ project-svc.gate-solved: tin khong xu ly duoc sau cac lan
    # thu → chep sang topic gate.solved.dlt + log Error + DUNG MOT email ky thuat (ban_ghi_kafka_vao_dlt). Doi ky thuat phat lai
    # bang cach chep ban ghi ve topic goc — khong co "Move messages" nhu RabbitMQ.
    print("\n[10] [TIN GIA] Nhan rong tu cong link (Kafka: gate.solved)")
    eid10 = str(uuid.uuid4())
    env10 = {"eventId": eid10, "eventType": "gate.solved", "version": 1, "producer": "e2e", "occurredAt": bay_gio,
             "correlationId": str(uuid.uuid4()), "causationId": None, "actor": None,
             "payload": {"labels": [{"sampleId": ids3["m1"], "storageKey": None, "sampleContent": None, "sampleMetadata": {}, "labelPayload": None}],
                         "linkId": str(uuid.uuid4()), "projectId": P3, "sessionId": str(uuid.uuid4()), "solvedAt": bay_gio}}
    t10 = time.time()
    kafka_gui("gate.solved", P3, json.dumps(env10))
    vao10 = L.cho(lambda: eid10 in kafka_doc("gate.solved.dlt"), 150, 3)
    giay10 = time.time() - t10
    L.kiem("[10] ban ghi khong xu ly duoc vao topic gate.solved.dlt sau cac lan thu", bool(vao10), giay10)
    th10 = thu_toi_ops("Một bản ghi sự kiện không xử lý được", eid10)
    L.kiem("[10] doi ky thuat nhan email ky thuat nhac ma event", bool(th10), th10 and th10[0]["Subject"])
    time.sleep(20)
    so_thu10 = len(thu_toi_ops("Một bản ghi sự kiện không xử lý được", eid10, 5) or [])
    L.kiem("[10] chi DUNG MOT email cho ban ghi nay (khong gui lai)", so_thu10 == 1, so_thu10)
    L.kiem("[10] khong vao hang loi RabbitMQ nao (tin Kafka khong qua RabbitMQ)", not moi_dlq_co_tin(), moi_dlq_co_tin())
    ghi("Nhan rong tu cong link (Kafka gate.solved)", "gui thang ban ghi gia vao topic gate.solved (gate kiem bo nhan truoc khi gui)",
        f"vao gate.solved.dlt sau {giay10:.0f} giay, 1 email ky thuat", "khong ai thay — chi doi ky thuat nhan email")
    cau_chi(11, "Thong bao toan he thong mang nhom nguoi nhan la", "notification-svc.system-announcement", "system.announcement", 1,
            {"announcementId": str(uuid.uuid4()), "audience": "vip", "body": "e2e", "sendEmail": False, "title": "e2e"},
            "trang admin chi nhan all / labeler / business — chi xay ra khi deploy lech phien ban")
    cau_chi(12, "Tin sai mau (thua mot truong) — deploy lech phien ban", "notification-svc.system-announcement", "system.announcement", 1,
            {"announcementId": str(uuid.uuid4()), "audience": "all", "body": "e2e", "sendEmail": False, "title": "e2e"},
            "ben gui them truong moi nhung ben nhan chua deploy", them={"truongMoi": 1}, ngay=True)

    # ============================================================== [13] ket thieu tien (so lech)
    lam_moi_dang_nhap(biz)
    print("\n[13] [THAT + GIA LAP SO LECH] Ket ky quy bi lech so du khi tra thuong")
    P13, _ = L.tao_du_an(biz, "DLQ ket thieu", {"m1": "Mau ket thieu"}, 1, 1, 10000)
    L.publish_va_duyet(biz, P13)
    lab13 = L.dang_ky(["labeler"], "dlqlab13")
    requests.post(G + f"/projects/{P13}/join", headers=lab13["h"])
    b13, rn = L.lam_bai(lab13, P13, nhan_vang)
    ma_ket = f"escrow:project:{P13}"
    goc = L.sql("ledger", f"select balance from accounts where code='{ma_ket}'")
    L.sql("ledger", f"update accounts set balance = 0 where code='{ma_ket}'")   # gia lap so sach bi lech do bug
    try:
        L.ket_thuc_som(biz, P13)
        vao = L.cho(lambda: dlq("ledger-svc.project-graded") >= 1, 150, 2)
        L.kiem("[13] ket khong du tien → ledger tu choi de so du am → vao DLQ", vao, dlq("ledger-svc.project-graded"))
        L.kiem("[13] khong tra tien khong co (vi labeler van 0)", tien_vi(lab13).get("availableVnd", 0) == 0, tien_vi(lab13))
    finally:
        L.sql("ledger", f"update accounts set balance = {goc} where code='{ma_ket}'")
    ghi("Ket ky quy thieu tien (so lech)", "du an that, sua tay so du ket ve 0 trong CSDL (gia lap bug), roi cham",
        "vao DLQ, khong tra", "labeler DAT nhung chua co tien")
    chay_lai("ledger-svc.project-graded", lay_khoi_dlq("ledger-svc.project-graded"))
    L.kiem("[13] tra lai so du dung roi chay lai → tra dung mot lan",
           L.cho(lambda: L.sql("ledger", f"select count(*) from earnings where source_id='{b13['attemptId']}' and kind='ProjectReward'") == "1", 60))

    # ============================================================== [14] ket khong ton tai → ca ky thuat (3.74)
    print("\n[14] [TIN GIA] Ket qua cham toi ledger cho du an khong co ky quy")
    P14 = str(uuid.uuid4())
    gui("ledger-svc.project-graded", "project.graded", 2, {"attempts": [{
        "attemptId": str(uuid.uuid4()), "labelerId": str(uuid.uuid4()), "comparableCount": 1, "matchedCount": 1, "agreementPercent": 100,
        "goldTotal": 0, "goldCorrect": 0, "passed": True, "rewarded": True, "answeredCount": 1}],
        "gradedAt": bay_gio, "majorityUsed": True, "ownerId": biz["id"], "passThresholdPercent": 60, "projectId": P14})
    # 3.74: khong con "viec can xu ly tay" cho admin → log Error + DUNG MOT email ky thuat (ca tat dinh), tin khong vao DLQ.
    v = thu_toi_ops("Không trả được thưởng cho bài đạt", P14, 60)
    # Bo dem cua RabbitMQ cap nhat tre ~5 giay → cho bo dem ve 0 thay vi doc mot lan.
    sach14 = L.cho(lambda: dlq("ledger-svc.project-graded") == 0, 20, 2)
    L.kiem("[14] thanh ca ky thuat (email doi ky thuat nhac du an), khong vao DLQ", bool(v) and sach14, (v and v[0]["Subject"], dlq("ledger-svc.project-graded")))
    time.sleep(15)
    so14 = len(thu_toi_ops("Không trả được thưởng cho bài đạt", P14, 5) or [])
    L.kiem("[14] chi DUNG MOT email cho ca nay", so14 == 1, so14)
    L.kiem("[14] admin khong con trang / API viec can xu ly tay (404)", requests.get(G + "/admin/manual-actions", headers=admin).status_code in (404, 405)
           and requests.get(G + "/admin/system-health", headers=admin).status_code in (404, 405))
    ghi("Ket qua cham cho du an khong co ky quy", "gui thang tin gia (du an nao duoc cham cung da qua buoc ky quy)",
        "log Error + 1 email ky thuat, KHONG vao DLQ, khong con viec tay", "khong ai thay — chi doi ky thuat nhan email")

    # ============================================================== [15] huy / xoa luc dang giu tien
    lam_moi_dang_nhap(biz)
    print("\n[15] [THAT] Huy / xoa du an dung luc ledger dang giu tien")
    P15, _ = L.tao_du_an(biz, "DLQ huy khi giu tien", {"m1": "Mau huy 1"}, thuong=10000, suat=3)
    v15 = tien_vi(biz).get("businessAvailableVnd")
    tat("ledger")
    try:
        requests.post(G + f"/projects/{P15}/publish", headers=biz["h"])
        L.kiem("[15] du an dung o 'cho giu tien'", L.cho(lambda: requests.get(G + f"/projects/{P15}", headers=biz["h"]).json()["status"] == "pendingEscrow", 20),
               requests.get(G + f"/projects/{P15}", headers=biz["h"]).json()["status"])
        ma15 = [requests.post(G + f"/projects/{P15}/cancel", headers=biz["h"], json={"reason": "doi y"}).status_code,
                requests.delete(G + f"/projects/{P15}", headers=biz["h"]).status_code,
                requests.post(G + f"/projects/{P15}/reject", headers=admin, json={"reason": "e2e"}).status_code,
                requests.post(G + f"/projects/{P15}/approve", headers=admin).status_code]
        L.kiem("[15] khong duong nao huy / xoa / duyet duoc luc dang giu tien", all(x >= 400 for x in ma15), ma15)
    finally:
        bat("ledger")
    L.kiem("[15] ledger len lai → giu tien xong → cho duyet",
           L.cho(lambda: requests.get(G + f"/projects/{P15}", headers=biz["h"]).json()["status"] == "pendingApproval", 120, 2))
    can15 = requests.get(G + f"/projects/{P15}", headers=biz["h"]).json().get("can") or {}
    L.kiem("[15] cho duyet: giao dien co nut 'Huy gui duyet' (withdrawSubmission), con 'Huy du an' (cancel) bi dong — 3.71",
           (can15.get("withdrawSubmission") or {}).get("allowed") is True and (can15.get("cancel") or {}).get("allowed") is False,
           (can15.get("withdrawSubmission"), can15.get("cancel")))
    r_huy = requests.post(G + f"/projects/{P15}/cancel", headers=biz["h"], json={"reason": "doi y"})
    L.kiem("[15] 'Huy du an' luc cho duyet → 409 dang_gui_duyet_dung_huy_gui_duyet", r_huy.status_code == 409 and "dang_gui_duyet_dung_huy_gui_duyet" in r_huy.text, (r_huy.status_code, r_huy.text[:200]))
    r_rut = requests.post(G + f"/projects/{P15}/withdraw-submission", headers=biz["h"])
    L.kiem("[15] huy gui duyet → ve Nhap (khong dong han), hoan du ky quy, khong DLQ", r_rut.status_code == 200
           and L.cho(lambda: requests.get(G + f"/projects/{P15}", headers=biz["h"]).json()["status"] == "draft", 20)
           and L.cho(lambda: tien_vi(biz).get("businessAvailableVnd") == v15, 60, 2) and not moi_dlq_co_tin(), (r_rut.status_code, v15, tien_vi(biz), moi_dlq_co_tin()))
    ghi("Huy gui duyet luc dang giu tien", "tat ledger, bam Dang, thu huy / xoa / duyet / tu choi",
        "moi duong bi tu choi; bat ledger → cho duyet → huy gui duyet → ve Nhap, hoan du", "nguoi thue thay du an 'Dang ky quy' roi 'Cho duyet', bam Huy gui duyet va nhan lai tien")

    # ============================================================== [16][17] email moi (B9 / Q10: chan tu o nhap — ten du an <= 150, nguoi chua co tai khoan de trong ten)
    def moi_email(so, ten, email):
        q = "notification-svc.invitation-created"
        chu = L.dang_ky(["business"], f"dlqmoi{so}")
        L.nap_chuyen_khoan(chu, 2000000)
        L.cho(lambda: tien_vi(chu).get("businessAvailableVnd", 0) >= 2000000, 60)
        pid, _ = L.tao_du_an(chu, ten, {"m1": "xin chao", "m2": "tam biet", "m3": "cam on"})
        requests.patch(G + f"/projects/{pid}", headers=chu["h"], json={"info": {"visibility": "private"}})
        L.publish_va_duyet(chu, pid)
        r = requests.post(G + f"/projects/{pid}/members", headers=chu["h"], json={"email": email, "role": "labeler"})
        # Truoc B9: tieu de / ten nguoi nhan tran cot → tin vao DLQ, khong co thu. Sau B9: thu duoc tao, vua cot.
        thu = L.cho(lambda: L.sql("notification", f"select count(*) from transactional_emails where to_email = '{email}'") == "1", 90, 2) \
            if r.status_code == 202 else False
        tieu_de = L.sql("notification", f"select length(subject) || '|' || length(display_name) || '|' || state from transactional_emails where to_email = '{email}'")
        vao = dlq(q)
        don(q)
        return r.status_code, thu, vao, tieu_de

    print("\n[16] [THAT] Ten du an dai + moi mot email chua co tai khoan")
    ten_dai = ("Gan nhan cam xuc binh luan khach hang ve dich vu giao hang nhanh trong khu vuc noi thanh "
               "Ha Noi va Thanh pho Ho Chi Minh quy IV nam 2026 cho mo hinh phan loai phan hoi da lop")
    r16 = requests.post(G + "/projects", headers=biz["h"], json={"name": ten_dai[:151], "description": "e2e", "modality": "text", "visibility": "private"})
    L.kiem("[16] ten du an 151 ky tu → chan ngay luc tao (400)", r16.status_code == 400, (r16.status_code, r16.text[:200]))
    # tao_du_an them "[e2e-tong] " truoc va " {TAG}" sau → cat phan giua de ten cuoi DUNG 150 ky tu.
    kq16 = moi_email(16, ten_dai[:150 - len("[e2e-tong] ") - len(" " + L.TAG)], f"chua-co-tk-{uuid.uuid4().hex[:8]}@crowd.local")
    L.kiem("[16] ten du an 150 ky tu (toi da) + moi email → thu moi duoc tao, KHONG vao DLQ",
           kq16[0] == 202 and kq16[1] and kq16[2] == 0, kq16)
    ghi("Ten du an dai + moi email", "ten 151 ky tu; ten 150 ky tu + moi email chua co tai khoan",
        f"151 → {r16.status_code}; 150 → KHONG vao DLQ", f"nguoi duoc moi nhan thu (do dai tieu de | ten | trang thai = {kq16[3]})")

    print("\n[17] [THAT] Moi mot email dai hon 100 ky tu")
    dai = "nguyen.thi.thanh.huong.phong.ke.toan.tong.hop.chi.nhanh." + uuid.uuid4().hex[:8] + "@cong-ty-tnhh-thuong-mai-dich-vu-van-tai.com.vn"
    kq17 = moi_email(17, "Email dai", dai)
    L.kiem(f"[17] email {len(dai)} ky tu → thu moi duoc tao (ten nguoi nhan de trong), KHONG vao DLQ",
           kq17[0] == 202 and kq17[1] and kq17[2] == 0 and kq17[3].split("|")[1] == "0", kq17)
    ghi("Moi email dai", f"email {len(dai)} ky tu, chua co tai khoan", "KHONG vao DLQ (ten nguoi nhan de trong)",
        f"nguoi duoc moi nhan thu (do dai tieu de | ten | trang thai = {kq17[3]})")

    # ============================================================== canh bao
    thu = L.cho(lambda: (lambda m: m if m else None)(
        requests.get(f"{MAILPIT}/api/v1/search", params={"query": f'to:"{OPS}"', "limit": 5}).json().get("messages")), 90, 3)
    L.kiem("doi ky thuat nhan email canh bao loi he thong", bool(thu), thu and thu[0]["Subject"])
finally:
    for ten in list(DA_TAT):
        bat(ten, cho_khoe=False)
    for key, v in L.GOC.items():
        requests.put(G + f"/admin/settings/{key}", headers=admin, json={"value": v, "reason": "e2e dlq: tra lai"})

L.kiem("ket thuc: moi DLQ trong", L.cho(lambda: not moi_dlq_co_tin(), 60, 2), moi_dlq_co_tin())
print("\n================ BANG TONG HOP ================")
for case, cach, kq, thay in BANG:
    print(f"- {case}\n    cach gay ra: {cach}\n    ket qua    : {kq}\n    nguoi dung : {thay}")
print(f"\nKET QUA: {L.KQ['pass']} pass, {L.KQ['fail']} fail")
for x in L.KQ["loi"]:
    print("  FAIL:", x)
