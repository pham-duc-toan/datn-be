"""Helper dung chung cua cac bo E2E (dang ky, tao du an, lam bai, dat setting...).

Du an lam trung tam (kien truc 3.18): moi labeler lam MOT bai gom moi cau cua du an, nop ca bai; du an dong
thu bai (du suat / het han / ket thuc som) thi quality-svc cham mot lan, ledger tra thuong bai dat.
"""
import atexit, base64, hashlib, json, os, subprocess, sys, time, uuid
import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from moi_truong import dat_cau_hoi_cong_cu  # noqa: E402
from moi_truong import G, GOC_REPO, RABBIT_MGMT, TIEN_TO_CONTAINER, URL_GATE, URL_LINK, cho_moi_noi_doc_lai_setting, rabbit_container, sql_container  # noqa: E402,F401
sys.path.insert(0, os.path.join(GOC_REPO, "services", "quality"))
from tai_khoan_e2e import mo_rong_gioi_han, xac_thuc_email  # noqa: E402


PW = "Matkhau@123"
KQ = {"pass": 0, "fail": 0, "loi": []}
GOC = {}
TAG = uuid.uuid4().hex[:6]


def kiem(ten, dk, ct=""):
    KQ["pass" if dk else "fail"] += 1
    if not dk:
        KQ["loi"].append(ten)
    print(("  PASS " if dk else "  FAIL ") + ten + ("" if dk else " | " + str(ct)[:600]), flush=True)


def cho(f, giay=30, buoc=0.5):
    het = time.time() + giay
    while time.time() < het:
        v = f()
        if v:
            return v
        time.sleep(buoc)
    return None


def trang_thai_nap(pid, h):
    """GET samples/status: dem mau theo tien trinh nap (queued / processing / ready / failed). Khong con preparingVideo (3.73)."""
    return requests.get(G + f"/projects/{pid}/samples/status", headers=h).json()


def cho_nap_xong(pid, h, giay=90):
    """Cho het mau queued / processing; tra ve trang thai cuoi (hoac None neu het gio)."""
    def xong():
        t = trang_thai_nap(pid, h)
        return t if t["queued"] + t["processing"] == 0 else None
    return cho(xong, giay)


def nap_mau(pid, h, rows, giay=90, ma=202):
    """POST /projects/{pid}/samples roi cho nap xong. Tra ve tom tat tuong thich kieu cu: sampleCount (ready),
    skippedCount (dong bi bo qua luc gui + file nap loi), errorSummary, status, kem response goc va cac mau loi."""
    r = requests.post(G + f"/projects/{pid}/samples", headers=h, json={"rows": rows})
    assert r.status_code == ma, r.text
    body = r.json()
    assert cho_nap_xong(pid, h, giay) is not None, "mau chua nap xong"
    ds = requests.get(G + f"/projects/{pid}/samples?pageSize=100", headers=h).json()["items"]
    san = [m for m in ds if m["ingestState"] == "ready"]
    loi = [m for m in ds if m["ingestState"] == "failed"]
    ly_do = list(body["errors"]) + [m["ingestError"] for m in loi]
    return {"sampleCount": len(san), "skippedCount": body["skipped"] + len(loi), "errorSummary": "\n".join(ly_do) or None,
            "status": "ready" if san else "failed", "response": body, "failed": loi}


def _phan_hoi_gia(ma, body):
    """requests.Response dung tay — de helper chay nen tra ve CUNG kieu voi goi dong bo cu (status_code / content / json)."""
    r = requests.models.Response()
    r.status_code = ma
    r._content = json.dumps(body, ensure_ascii=False).encode("utf-8")
    r.headers["Content-Type"] = "application/json"
    return r


def xuat_file(h, pid, dinh_dang="json", giay=120):
    """Tao file ket qua CHAY NEN (kien truc 3.41): POST .../exports → cho job ready → tai file.

    Tra ve requests.Response nhu goi dong bo cu: 200 + noi dung file khi xong; POST bi tu choi (400 dinh dang khong hop
    du an / la) thi tra nguyen response do; job failed → 422 kem job; het gio → 504 kem job cuoi."""
    r = requests.post(G + f"/annotations/projects/{pid}/exports", headers=h, json={"format": dinh_dang})
    if r.status_code != 202:
        return r
    job = r.json()

    def xong():
        j = requests.get(G + f"/annotations/projects/{pid}/exports/{job['id']}", headers=h).json()
        return j if j["status"] in ("ready", "failed") else None

    cuoi = cho(xong, giay, 0.5)
    if cuoi is None:
        return _phan_hoi_gia(504, requests.get(G + f"/annotations/projects/{pid}/exports/{job['id']}", headers=h).json())
    if cuoi["status"] == "failed":
        return _phan_hoi_gia(422, cuoi)
    return requests.get(G + cuoi["downloadPath"], headers=h)


def nap_zip(pid, h, noi_dung, ten="anh.zip", giay=120):
    """ZIP anh CHAY NEN (3.41): xin link (POST /uploads, file .zip) → PUT len kho → POST samples/zip {key} (202) → cho phieu
    giai nen xong. Tra ve (ma_http_dang_ky, phieu_cuoi | body_loi). Xin link bi tu choi → (ma do, body)."""
    r = requests.post(G + f"/projects/{pid}/uploads", headers=h, json={"files": [{"name": ten, "sizeBytes": len(noi_dung)}]})
    if r.status_code != 200:
        return r.status_code, r.json() if r.content else {}
    slot = r.json()[0]
    put = requests.put(slot["uploadUrl"], data=noi_dung)
    assert put.status_code in (200, 204), put.text
    r = requests.post(G + f"/projects/{pid}/samples/zip", headers=h, json={"key": slot["key"], "name": ten})
    if r.status_code != 202:
        return r.status_code, r.json() if r.content else {}
    zid = r.json()["id"]

    def xong():
        for z in trang_thai_nap(pid, h).get("zipImports", []):
            if z["id"] == zid and z["status"] in ("done", "failed"):
                return z
        return None

    cuoi = cho(xong, giay, 0.5)
    assert cuoi is not None, "ZIP chua giai nen xong"
    return 202, cuoi


def sql(db, q):
    return subprocess.run(["docker", "exec", sql_container(db), "psql", "-U", f"{db}_user", "-d", f"{db}_db", "-tAc", q],
                          capture_output=True, text=True, encoding="utf-8").stdout.strip()


def ho_so(user_id):
    """Ho so so thich MOT dong (reco labeler_profile, G9): giai ma bytes [uint16 chi so][float32 a][float32 b] theo
    tag_dictionary; the da gop cong vao the dich. Tra ve {"loai:ma": (a, b)} — gia tri tai moc updated_at (chua quen dan)."""
    import struct
    hexa = sql("reco", f"select encode(counters,'hex') from labeler_profile where user_id='{user_id}'")
    if not hexa:
        return {}
    tu_dien = {}
    for d in sql("reco", "select idx||'|'||kind||'|'||code||'|'||coalesce(merged_into,0) from tag_dictionary").splitlines():
        i, k, c, g = d.split("|")
        tu_dien[int(i)] = (k, c, int(g))

    def dich(i):
        for _ in range(32):
            if i not in tu_dien or tu_dien[i][2] == 0:
                return i
            i = tu_dien[i][2]
        return i

    raw = bytes.fromhex(hexa)
    kq = {}
    for o in range(0, len(raw) - len(raw) % 10, 10):
        i, a, b = struct.unpack_from("<Hff", raw, o)
        j = dich(i)
        if j not in tu_dien:
            continue
        khoa = tu_dien[j][0] + ":" + tu_dien[j][1]
        a0, b0 = kq.get(khoa, (0.0, 0.0))
        kq[khoa] = (a0 + a, b0 + b)
    return kq


def ho_so_a(user_id, khoa):
    """Bo dem a cua mot the trong ho so (0 neu chua co)."""
    return ho_so(user_id).get(khoa, (0.0, 0.0))[0]


def login_raw(email, pw=PW):
    return requests.post(G + "/auth/login", json={"email": email, "password": pw})


def hdr(tok):
    return {"Authorization": "Bearer " + tok}


def dang_ky(vai, ten, xac_minh=True, xac_thuc=True, so_thich=None):
    """Tao tai khoan moi. Mac dinh bam link xac thuc email (chua xac thuc thi chua rut tien / publish
    duoc); nguoi thue (vai business): tu gui anh CCCD + admin duyet (dieu kien publish, kien truc 3.50).
    xac_minh / xac_thuc = False de test chinh cac luong do.
    so_thich: {domains, languages, modalities} chon MOT LAN luc dang ky (labeler, kien truc 3.38)."""
    email = f"e2e-{TAG}-{ten}@crowd.local"
    body = {"email": email, "username": "u" + hashlib.sha1((email).encode()).hexdigest()[:20], "password": PW, "displayName": ten, "roles": vai}
    if so_thich is not None:
        body["skills"] = so_thich
    r = requests.post(G + "/auth/register", json=body)
    assert r.status_code in (200, 201), r.text
    if xac_thuc:
        xac_thuc_email(email)
    t = login_raw(email).json()
    h = hdr(t["accessToken"])
    uid = requests.get(G + "/me", headers=h).json()["userId"]
    u = {"h": h, "id": uid, "email": email, "username": "u" + hashlib.sha1(email.encode()).hexdigest()[:20], "refresh": t["refreshToken"]}
    if "business" in vai and xac_minh:
        xac_minh_danh_tinh(u)
    return u


ANH_CCCD = base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==")


def so_cccd(u):
    """So CCCD 12 so rieng cho tung tai khoan (admin tu choi duyet giay to da dung cho tai khoan khac)."""
    return "1" + str(int(hashlib.sha1(u["email"].encode()).hexdigest(), 16) % 10 ** 11).zfill(11)


def tai_anh_cccd(u, mat):
    r = requests.post(G + "/me/identity-verification/upload-url", headers=u["h"],
                      json={"side": mat, "fileName": f"{mat}.png", "sizeBytes": len(ANH_CCCD)})
    r.raise_for_status()
    requests.put(r.json()["uploadUrl"], data=ANH_CCCD).raise_for_status()


def nop_xac_minh(u, ho_ten="Nguyen Van E2E"):
    """Khai ho ten / ngay sinh / so CCCD + tai hai mat anh (PUT thang len kho) + nop. Tra response nop."""
    requests.put(G + "/me/identity-verification", headers=u["h"],
                 json={"fullName": ho_ten, "dateOfBirth": "1995-03-20", "idNumber": so_cccd(u)}).raise_for_status()
    tai_anh_cccd(u, "front")
    tai_anh_cccd(u, "back")
    return requests.post(G + "/me/identity-verification/submit", headers=u["h"])


def lam_moi_token(u):
    """POST /auth/refresh: lay access token moi (mang claim email_verified / identity_verified moi nhat) va
    cap nhat u tai cho. Frontend lam y het sau khi xac thuc email / duoc duyet xac minh danh tinh."""
    r = requests.post(G + "/auth/refresh", json={"refreshToken": u["refresh"]})
    assert r.status_code == 200, r.text
    u["h"].update(hdr(r.json()["accessToken"]))
    u["refresh"] = r.json()["refreshToken"]
    return u


def xac_minh_danh_tinh(u):
    """Xac minh danh tinh tron goi: nop CCCD → admin duyet → lam moi token (claim identity_verified —
    project-svc doc claim khi nguoi thue publish)."""
    nop_xac_minh(u).raise_for_status()
    requests.post(G + f"/users/admin/identity-verifications/{u['id']}/approve", headers=admin).raise_for_status()
    lam_moi_token(u)


admin = hdr(login_raw("admin@crowd.local").json()["accessToken"])
GOC.update(mo_rong_gioi_han(admin))  # cac bo goi tra GOC luc ket thuc → han muc ve nhu cu
ADMIN_ID = requests.get(G + "/me", headers=admin).json()["userId"]


def lich_su(**loc):
    """Lich su request (kien truc 3.56): GET /admin/requests, moi nhat truoc. Chua tra loi duoc (vd ClickHouse dung) → []."""
    r = requests.get(G + "/admin/requests", headers=admin, params={k: v for k, v in loc.items() if v is not None})
    return r.json()["items"] if r.status_code == 200 else []


def nap_chuyen_khoan(biz, so, khoa=None):
    """Nap tien bang chuyen khoan ngan hang (luong that, khong can cong thanh toan): nguoi thue tao lenh → bao
    "da chuyen" → admin doi chieu sao ke va duyet (duoi nguong tu duyet thi he thong duyet luon). Tra ma lenh nap.
    Khong cho vi — ben goi tu cho vi(biz) neu can."""
    k = khoa or "e2e-" + uuid.uuid4().hex
    r = requests.post(G + "/payments/deposits/manual", headers=dict(biz["h"], **{"Idempotency-Key": k}), json={"amountVnd": so})
    r.raise_for_status()
    i = r.json()["intentId"]
    r = requests.post(G + f"/payments/deposits/{i}/transferred", headers=biz["h"])
    r.raise_for_status()
    if r.json()["status"] == "awaitingApproval":
        requests.post(G + f"/payments/admin/deposits/{i}/approve", headers=admin,
                      json={"bankTxnRef": "E2E-" + uuid.uuid4().hex[:20]}).raise_for_status()
    return i


def chi_tien_rut(wid, ma=None):
    """Admin chuyen khoan tay cho lenh rut roi xac nhan "da chuyen" (payment-svc). Lenh chi xuat hien sau khi ledger
    phat payout.requested — cho toi khi co."""
    ok = cho(lambda: requests.post(G + f"/payments/admin/payouts/{wid}/paid", headers=admin,
                                   json={"bankTxnRef": ma or "E2E-P-" + uuid.uuid4().hex[:20]}).status_code == 200, 30)
    assert ok, f"lenh chi {wid} chua toi payment-svc"


def dat(key, value):
    if key not in GOC:
        GOC[key] = requests.get(G + f"/admin/settings/{key}", headers=admin).json()["value"]
    return requests.put(G + f"/admin/settings/{key}", headers=admin, json={"value": value, "reason": "e2e tong the"})


def dat_va_cho(key, value, dbs):
    r = dat(key, value)
    assert r.status_code == 200, (key, r.text)
    ver = r.json()["version"]
    # 3.32: moi service doc view v_settings cua admin_db (khong con settings_replica) — cho mot chu ky doc lai.
    assert sql("admin", f"select version from v_settings where key='{key}'") == str(ver), f"v_settings chua co {key} v{ver}"
    cho_moi_noi_doc_lai_setting(G, admin)


# ---- Mo phong "du suat thi dong thu bai" CHO CAC BO E2E CU (kien truc 3.38) ----
# He thong da bo tran nguoi lam: thu bai chi dong khi het han chot hoac chu du an ket thuc som. Cac bo E2E viet truoc
# 3.38 deu theo kich ban "so bai nop = so suat thi dong thu bai roi cham". De khong viet lai tung bo, lop nay boc
# requests.post: nho token chu du an luc publish; nop bai xong ma so bai da nop >= so suat thi CHU DU AN bam "ket thuc
# som" (dung API that, khong co duong tat nao o server). Bo nao kiem hanh vi moi (khong gioi han nguoi lam) goi
# khong_tu_dong(pid) truoc khi nop.
import re as _re  # noqa: E402

_post_goc = requests.post
CHU_DU_AN = {}          # pid -> headers cua chu du an (ghi luc publish)
_TAT_TU_DONG = set()    # pid khong mo phong (bo test hanh vi moi)
_RE_PUBLISH = _re.compile(r"/projects/([0-9a-f-]{36})/publish$")
_RE_NOP = _re.compile(r"/tasks/attempts/([0-9a-f-]{36})/submit$")


def khong_tu_dong(pid):
    """Tat mo phong cho du an nay: nop bao nhieu bai thi thu bai van mo toi han chot / ket thuc som."""
    _TAT_TU_DONG.add(pid)


def _dong_neu_du_suat(aid, headers):
    b = requests.get(G + f"/tasks/attempts/{aid}", headers=headers)
    if b.status_code != 200:
        return
    pid = b.json()["projectId"]
    chu = CHU_DU_AN.get(pid)
    if chu is None or pid in _TAT_TU_DONG:
        return
    td = requests.get(G + f"/tasks/projects/{pid}/progress", headers=chu)
    if td.status_code == 200 and td.json()["phase"] == "open" and td.json()["submitted"] >= td.json()["slots"]:
        _post_goc(G + f"/projects/{pid}/finish", headers=chu)


# ---- Nguong dat (kien truc 3.70): KHONG con truong passThresholdPercent trong pricing ----
# Nguong dat la setting chung `project.pass_threshold_percent` (mac dinh 80), chot vao du an luc DANG du an. Cac bo cu van
# khai "nguong" theo tung du an → helper nho nguong cua du an (dat_gia / chon_nguong) va dat setting dung truoc khi bam
# Dang. Setting duoc ghi vao GOC (dat) nen bo nao goi cung phai tra lai trong finally nhu moi setting khac.
NGUONG_DU_AN = {}       # pid -> nguong (%) can chot luc dang


def chon_nguong(pid, nguong):
    """Nho nguong dat cho du an; setting that duoc dat truoc lan publish ke tiep cua du an nay."""
    if nguong is not None:
        NGUONG_DU_AN[pid] = nguong


def ap_nguong_truoc_dang(pid):
    n = NGUONG_DU_AN.get(pid)
    if n is None:
        return
    hien = requests.get(G + "/admin/settings/project.pass_threshold_percent", headers=admin).json()["value"]
    if hien != n:
        dat_va_cho("project.pass_threshold_percent", n, ["project"])


def _tra_nguong_dat():
    """Cuoi tien trinh: tra project.pass_threshold_percent ve gia tri luc dau — bo nao quen tra GOC thi setting toan cuc van khong lech
    (token admin trong bo co the da het han sau bo chay lau → dang nhap lai)."""
    if "project.pass_threshold_percent" not in GOC:
        return
    try:
        tk = hdr(login_raw("admin@crowd.local").json()["accessToken"])
        requests.put(G + "/admin/settings/project.pass_threshold_percent", headers=tk,
                     json={"value": GOC["project.pass_threshold_percent"], "reason": "e2e: tra lai nguong dat"})
    except Exception:  # noqa: BLE001 — don dep cuoi tien trinh, khong lam hong ket qua bo test
        pass


atexit.register(_tra_nguong_dat)


def _post_mo_phong(url, *args, **kwargs):
    duong = url.split("?", 1)[0]
    m = _RE_PUBLISH.search(duong)
    if m:
        ap_nguong_truoc_dang(m.group(1))
    r = _post_goc(url, *args, **kwargs)
    m = _RE_PUBLISH.search(duong)
    if m and r.status_code == 200 and kwargs.get("headers"):
        CHU_DU_AN[m.group(1)] = kwargs["headers"]
    m = _RE_NOP.search(duong)
    if m and r.status_code == 200 and kwargs.get("headers"):
        _dong_neu_du_suat(m.group(1), kwargs["headers"])
    return r


requests.post = _post_mo_phong

# Han chot mac dinh cua cac bo E2E: trong gioi han project.max_duration_days (mac dinh 30 ngay — 3.38).
HAN_CHOT = time.strftime("%Y-%m-%dT00:00:00Z", time.gmtime(time.time() + 20 * 86400))


def vi(u):
    return requests.get(G + "/ledger/me/balance", headers=u["h"]).json()


def tao_du_an(chu, ten, mau, red=None, tran=None, gia=None, gold_pct=0, dieu_kien=None, vang=None, ngan_sach=None, classes=("a", "b"),
              thuong=None, suat=None, nguong=60):
    """mau: {ten_mau: text}. vang: [(ten_mau, nhan_dung, purpose)]. Tra (pid, {ten_mau: sample_id}).

    Gia CA DU AN (3.18): thuong mac dinh = gia x so mau (toi thieu 10.000), so suat mac dinh = max(3, tran,
    red) — giu tham so cu (red, tran, gia, ngan_sach, gold_pct) de cac bo cu goi duoc; ngan_sach / gold_pct
    khong con nghia (ky quy = suat x (thuong + phi), cau vang qualityCheck chen vao moi bai)."""
    r = requests.post(G + "/projects", headers=chu["h"], json={"name": f"[e2e-tong] {ten} {TAG}", "description": "e2e", "modality": "text", "visibility": "public"})
    assert r.status_code in (200, 201), r.text
    pid = r.json()["id"]
    requests.patch(G + f"/projects/{pid}", headers=chu["h"], json={"labelSchema": {"modality": "text", "tools": [
        {"name": "nhan", "kind": "classification", "classes": list(classes)}]}}).raise_for_status()
    dat_cau_hoi_cong_cu(chu["h"], pid)
    dat_gia(chu, pid, thuong if thuong is not None else max(10000, (gia or 1000) * len(mau)),
            suat if suat is not None else max(3, tran or 0, red or 0), nguong)
    if dieu_kien:
        requests.patch(G + f"/projects/{pid}", headers=chu["h"], json={"eligibility": dieu_kien}).raise_for_status()
    nap_mau(pid, chu["h"], [{"text": v, "name": k} for k, v in mau.items()], ma=202)
    ids = {m["originalName"]: m["id"] for m in requests.get(G + f"/projects/{pid}/samples?pageSize=200", headers=chu["h"]).json()["items"]}
    if vang:
        r = requests.post(G + f"/projects/{pid}/gold-items", headers=chu["h"], json={"items": [
            {"sampleId": ids[t], "purpose": p, "expectedPayload": {"nhan": {"labelIds": [d]}}} for t, d, p in vang]})
        assert r.status_code == 200, r.text
    return pid, ids


def dat_gia(chu, pid, thuong, suat, nguong=60, deadline=None):
    """Dat gia + so suat + han chot. `nguong` khong gui len API (3.70) — chi nho de dat setting chung truoc khi dang."""
    r = requests.patch(G + f"/projects/{pid}", headers=chu["h"],
                     json={"pricing": {"rewardVnd": thuong, "slots": suat, "deadline": deadline or HAN_CHOT}})
    assert r.status_code == 200, r.text
    chon_nguong(pid, nguong)
    return r


# ---- Kafka (kien truc 3.75: click.validated / gate.solved di bang Kafka, loi thi sang topic .dlt) ----
KAFKA_CONTAINER = TIEN_TO_CONTAINER + "kafka"
KAFKA_BIN = "/opt/kafka/bin/"


def kafka_gui(topic, khoa, noi_dung):
    """Gui MOT ban ghi `khoa|noi_dung` vao topic Kafka bang kafka-console-producer trong container kafka."""
    p = subprocess.run(["docker", "exec", "-i", KAFKA_CONTAINER, KAFKA_BIN + "kafka-console-producer.sh", "--bootstrap-server", "localhost:9092",
                        "--topic", topic, "--property", "parse.key=true", "--property", "key.separator=|"],
                       input=f"{khoa}|{noi_dung}\n", capture_output=True, text=True, encoding="utf-8", errors="replace")
    assert p.returncode == 0, p.stderr[-300:]


def kafka_gui_event(topic, khoa, event_type, version, payload):
    """Gui mot EventEnvelope hop le (cung dang tren RabbitMQ) vao topic Kafka. Tra eventId."""
    import datetime as _dt
    eid = str(uuid.uuid4())
    env = {"eventId": eid, "eventType": event_type, "version": version, "producer": "e2e",
           "occurredAt": _dt.datetime.now(_dt.timezone.utc).isoformat(), "correlationId": str(uuid.uuid4()),
           "causationId": None, "actor": None, "payload": payload}
    kafka_gui(topic, khoa, json.dumps(env))
    return eid


def kafka_doc(topic, cho_ms=8000):
    """Doc het topic tu dau (kafka-console-consumer; dung sau `cho_ms` khong co ban ghi moi) → text (kem header)."""
    p = subprocess.run(["docker", "exec", KAFKA_CONTAINER, KAFKA_BIN + "kafka-console-consumer.sh", "--bootstrap-server", "localhost:9092",
                        "--topic", topic, "--from-beginning", "--timeout-ms", str(cho_ms), "--property", "print.headers=true"],
                       capture_output=True, text=True, encoding="utf-8", errors="replace")
    return p.stdout


def thu_toi(email, chu_de, chua=None, giay=60):
    """Thu trong Mailpit toi `email` co `chu_de` trong tieu de (va, neu co, noi dung chua `chua`). Tra danh sach thu khop
    (rong → None). Dung cho email doi ky thuat (ops.alert_email): ca ky thuat / canh bao hang loi — kien truc 3.74."""
    from moi_truong import MAILPIT

    def tim():
        r = requests.get(f"{MAILPIT}/api/v1/search", params={"query": f'to:"{email}" subject:"{chu_de}"', "limit": 50})
        ds = [m for m in (r.json().get("messages", []) if r.status_code == 200 else []) if chu_de in m.get("Subject", "")]
        if chua is not None:
            ds = [m for m in ds if chua in requests.get(f"{MAILPIT}/api/v1/message/{m['ID']}").json().get("Text", "")]
        return ds or None
    return cho(tim, giay, 3)


def publish_va_duyet(chu, pid):
    # Video khong con buoc cat HLS (3.73): nap xong la san sang, dang khong phai cho gi tu media-svc.
    requests.post(G + f"/projects/{pid}/publish", headers=chu["h"]).raise_for_status()
    ok = cho(lambda: requests.get(G + f"/projects/{pid}", headers=chu["h"]).json()["status"] == "pendingApproval", 30)
    assert ok, requests.get(G + f"/projects/{pid}", headers=chu["h"]).text
    requests.post(G + f"/projects/{pid}/approve", headers=admin).raise_for_status()
    # project-svc mo dot thu bai ngay luc duyet du an.
    cho(lambda: requests.get(G + f"/tasks/projects/{pid}/slots", headers=chu["h"]).status_code == 200, 30)


def tham_gia(u, pid):
    r = cho(lambda: requests.post(G + f"/projects/{pid}/join", headers=u["h"]) if True else None, 1)
    return r


def bat_dau(u, pid, giay=15):
    """POST attempt → dict bai lam (tao moi hoac bai dang lam). 403 ngay sau join / duyet: thu lai trong `giay`.
    Loi nghiep vu khac (het suat, da nop...) → tra Response de noi goi kiem."""
    het = time.time() + giay
    while True:
        r = requests.post(G + f"/tasks/projects/{pid}/attempt", headers=u["h"])
        if r.status_code in (200, 201):
            return r.json()
        if r.status_code != 403 or time.time() > het:
            return r
        time.sleep(0.5)


# Nhap (cau dang lam do) KHONG luu o backend: frontend giu trong localStorage roi nop ca bai mot lan. Test mo phong
# dung nhu vay: luu() ghi vao bo nho cua test (theo bai), nop_bai() gui tat ca trong body.
_NHAP = {}


class _DaLuuCucBo:
    """Ket qua luu nhap cuc bo — giu giao dien kieu Response cho noi goi cu (.status_code, .raise_for_status())."""
    status_code = 200
    text = ""

    def raise_for_status(self):
        return None


def luu(u, aid, sid, data):
    """data = dict nhan theo ten cong cu, hoac None (bo trong). Chi ghi nhap cuc bo (nhu localStorage)."""
    bai = _NHAP.setdefault(aid, {})
    if data is None:
        bai.pop(sid, None)
    else:
        bai[sid] = data
    return _DaLuuCucBo()


def cau_tra_loi(aid):
    """Body answers cua bai: moi cau da luu nhap."""
    return [{"sampleId": s, "data": d} for s, d in _NHAP.get(aid, {}).items()]


def nop_bai(u, aid, headers=None, answers=None):
    """Nop CA BAI: gui moi cau da luu nhap (hoac `answers` tu truyen). Nop xong thi bo nhap (nhu frontend)."""
    body = {"answers": cau_tra_loi(aid) if answers is None else answers}
    r = requests.post(G + f"/tasks/attempts/{aid}/submit", headers=headers or u["h"], json=body)
    if r.status_code == 200:
        _NHAP.pop(aid, None)
    return r


def lam_bai(u, pid, tra_loi, nop=True):
    """Lam CA BAI: tra_loi(text) → lop | None (bo trong) | dict (nhan day du). Tra (bai, response nop | None)."""
    b = bat_dau(u, pid)
    assert isinstance(b, dict), f"bat dau bai {b.status_code} {b.text}"
    for q in b["questions"]:
        x = tra_loi((q.get("content") or {}).get("text"))
        if x is None:
            continue
        luu(u, b["attemptId"], q["sampleId"], x if isinstance(x, dict) else {"nhan": {"labelIds": [x]}}).raise_for_status()
    return b, (nop_bai(u, b["attemptId"]) if nop else None)


def lam_het(u, pid, tra_loi, toi_da=200):
    """Tuong thich bo cu: lam va nop ca bai. Tra so cau DA TRA LOI (ke ca cau vang)."""
    b, r = lam_bai(u, pid, tra_loi)
    r.raise_for_status()
    return r.json()["answeredCount"]


def bai_cua_toi(u, pid):
    for b in requests.get(G + "/tasks/me/attempts", headers=u["h"]).json():
        if b["projectId"] == pid:
            return b
    return None


def cho_cham(u, pid, giay=60):
    """Doi bai cua u o du an duoc cham (passed khac null). Tra AttemptSummary."""
    return cho(lambda: (bai_cua_toi(u, pid) or {}).get("passed") is not None and bai_cua_toi(u, pid), giay)


def ket_thuc_som(chu, pid):
    """Nguoi thue ket thuc som → dong thu bai, cham. Doi du an sang grading."""
    r = requests.post(G + f"/projects/{pid}/finish", headers=chu["h"])
    assert r.status_code in (200, 202), r.text
    assert cho(lambda: requests.get(G + f"/projects/{pid}", headers=chu["h"]).json()["status"] in ("grading", "completed"), 30)


# ---- Lop tuong thich cho cac bo viet theo kieu "tung task" (truoc 3.18) ----
# nhan_task tra CAU CHUA LAM ke tiep trong bai cua labeler (bat dau bai neu chua co); nop luu cau do.
# Het cau → nhan_task tu NOP CA BAI va tra None (nhu "het task"). "assignmentId" = "<attemptId>|<sampleId>".
_BAI = {}


def nhan_task(u, pid, giay=15):
    k = (u["email"], pid)
    st = _BAI.get(k)
    if st is None or st.get("nop"):
        b = bat_dau(u, pid, giay)
        if not isinstance(b, dict):
            if b.status_code == 409 or "da_nop_bai" in b.text or "dong_thu_bai" in b.text:
                return None
            raise AssertionError(f"bat dau bai {b.status_code} {b.text}")
        st = {"bai": b, "xong": {q["sampleId"] for q in b["questions"] if q.get("answer")}, "nop": False}
        _BAI[k] = st
    b = st["bai"]
    for q in b["questions"]:
        if q["sampleId"] not in st["xong"]:
            return dict(q, assignmentId=f"{b['attemptId']}|{q['sampleId']}", attemptId=b["attemptId"], projectId=pid,
                        labelSchema=b["labelSchema"], rewardVnd=b["rewardVnd"], expiresAt=b["expiresAt"],
                        sensitiveContent=b.get("sensitiveContent", False))
    nop_bai(u, b["attemptId"]).raise_for_status()
    st["nop"] = True
    return None


def nop(u, aid, lop):
    """aid tu nhan_task; lop = ten lop (cong cu "nhan") hoac dict nhan day du."""
    attempt_id, sid = aid.split("|")
    r = luu(u, attempt_id, sid, lop if isinstance(lop, dict) else {"nhan": {"labelIds": [lop]}})
    for (email, _p), st in _BAI.items():
        if email == u["email"] and st["bai"]["attemptId"] == attempt_id:
            st["xong"].add(sid)
    return r


def nop_ca_bai(u, pid):
    """Nop bai dang lam do nhan_task / nop tao (khi khong lam het cau)."""
    st = _BAI.get((u["email"], pid))
    if st and not st["nop"]:
        r = nop_bai(u, st["bai"]["attemptId"])
        st["nop"] = r.status_code == 200
        return r
    return None


def ds(j):
    return j if isinstance(j, list) else j.get("items", [])


def ds_nhan(chu, pid, status=None):
    q = f"?pageSize=200{'&status=' + status if status else ''}"
    return requests.get(G + f"/annotations/projects/{pid}{q}", headers=chu["h"]).json()["items"]




# ---- Goi y du an (reco-svc, kien truc 3.39) ----
from moi_truong import INTERNAL_KEY  # noqa: E402


def nap_lai_goi_y():
    """reco-svc nap lai bo nho NGAY (binh thuong 30 giay / khi co event mo dong du an). Khoa noi bo + token bat ky."""
    r = requests.post(G + "/reco/internal/refresh", headers=dict(admin, **{"X-Internal-Key": INTERNAL_KEY}))
    r.raise_for_status()
    return r.json()


def feed(u, page_size=30, toi_da_trang=10, cursor=None, order=None):
    """Doc feed tu dau (luot moi) toi het: (danh sach the, cac trang). order="newest" = tab Moi nhat."""
    the, trang = [], []
    for _ in range(toi_da_trang):
        q = {"pageSize": page_size}
        if order:
            q["order"] = order
        if cursor:
            q["cursor"] = cursor
        r = requests.get(G + "/projects/feed", headers=u["h"], params=q)
        assert r.status_code == 200, r.text
        j = r.json()
        trang.append(j)
        the.extend(j["items"])
        cursor = j.get("nextCursor")
        if not cursor or not j["items"]:
            break
    return the, trang


def goi_y(u):
    """Id moi du an feed goi y cho u (thay cho GET /projects/recommended da bo)."""
    return {x["id"] for x in feed(u)[0]}
