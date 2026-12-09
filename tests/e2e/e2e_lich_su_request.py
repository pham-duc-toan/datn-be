# E2E LICH SU REQUEST + THONG KE NGAY (kien truc 3.56, thiet ke lai 3.57):
#   [1] Request vao (client → gateway): MOT dong bang admin.request_log — cot loc (id, time, direction, user_id,
#       correlation_id, status) + hai cot JSON request / response giu NGUYEN header (dang cap [ten, gia tri], giu thu tu,
#       giu header lap lai, ca Authorization) va noi dung gui len / tra ve.
#   [2] Noi dung: file → chi SHA-256 + kich thuoc; khai JSON nhung byte khong phai UTF-8 → file; chu > 16 MiB van giu
#       nguyen van (khong con tran 16 MiB).
#   [3] Request ra (he thong → ben thu ba): email gui qua SMTP la mot ban ghi chieu "ra", giu nguyen noi dung;
#       transactional_emails.body cung giu nguyen sau khi gui.
#   [4] Ben vung: ClickHouse dung → request van chay, ban ghi nam o Kafka, admin ghi lai khi ClickHouse len; Kafka dung →
#       gateway van tra loi ngay, bat lai thi ban ghi toi; message hong → admin ghi log Error kem message goc, bo qua.
#   [5] Chi them, khong sua / xoa: user admin_ch chi SELECT + INSERT tren hai bang; TTL 30 ngay nam trong bang;
#       setting giu ngay cu da bo.
#   [6] Thong ke ngay: chi ngay DA QUA, moi ngay mot dong (tu ngay som nhat co du lieu, khong ho), so lieu khop nguon;
#       hom nay khong tinh; "Tong hop ngay" khi da du → khong them gi; dang co lan khac giu khoa → 409.
#   [7] Chi admin xem / bam duoc; bo loc sai → 400; ma khong co → 404; phan trang con tro.
# Chay RIENG (dung / bat ClickHouse, Kafka): python e2e_lich_su_request.py   (E2E_PROFILE=demo)
import hashlib, http.client, json, os, subprocess, sys, threading, time, uuid
from datetime import date, datetime, timedelta, timezone
from urllib.parse import urlparse
import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from tro_giup import *  # noqa: E402,F401,F403
from moi_truong import TIEN_TO_CONTAINER  # noqa: E402

CH = TIEN_TO_CONTAINER + "ch-gate"
KAFKA = TIEN_TO_CONTAINER + "kafka"
ADMIN_SVC = TIEN_TO_CONTAINER + "admin"
VN = timezone(timedelta(hours=7))


def docker(*lenh, vao=None):
    return subprocess.run(["docker", *lenh], capture_output=True, text=True, encoding="utf-8", input=vao)


def doc_env(khoa):
    duong = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", ".env")
    with open(duong, encoding="utf-8") as f:
        for dong in f:
            if dong.startswith(khoa + "="):
                return dong.split("=", 1)[1].strip()
    return ""


def ch(q):
    return docker("exec", CH, "clickhouse-client", "-q", q).stdout.strip()


def ch_admin(q):
    """Chay bang CHINH user cua admin-svc (admin_ch) — tra (ma loi ClickHouse hoac 0, ket qua)."""
    r = docker("exec", CH, "clickhouse-client", "--user", "admin_ch", "--password", doc_env("CH_REQUEST_LOG_PASSWORD"), "-q", q)
    if r.returncode == 0:
        return 0, r.stdout.strip()
    ma = r.stderr.split("Code: ", 1)[1].split(".", 1)[0] if "Code: " in r.stderr else "?"
    return int(ma) if ma.isdigit() else -1, r.stderr[:200]


def cho_healthy(ten, giay=120):
    return cho(lambda: docker("inspect", "-f", "{{.State.Health.Status}}", ten).stdout.strip() == "healthy", giay, 2)


def chi_tiet(id_):
    r = requests.get(G + f"/admin/requests/{id_}", headers=admin)
    return r.json() if r.status_code == 200 else {}


def theo_ma(r, giay=60):
    """Ban ghi chieu vao cua MOT request (tra theo correlation id gateway tra ve)."""
    ma = r.headers.get("X-Correlation-Id")
    return cho(lambda: [y for y in lich_su(direction="in", correlationId=ma)] or None, giay)


def header(phia, ten):
    return [v for k, v in (phia or {}).get("headers", []) if k.lower() == ten.lower()]


def than(phia):
    return (phia or {}).get("body") or {}


def tong_quan(**loc):
    return requests.get(G + "/admin/stats/overview", headers=admin, params=loc)


def ngay(s):
    return date.fromisoformat(s)


try:
    # =================================================================================
    print("\n[1] Request vao: mot dong — cot loc + hai cot JSON request / response nguyen van")
    u = dang_ky(["labeler"], "lsrq")
    ma = "e2e" + uuid.uuid4().hex[:10]
    r = requests.post(G + f"/auth/login?vet={ma}", json={"email": u["email"], "password": "SaiMatKhau@" + ma},
                      headers={"X-E2E-Ma": ma})
    kiem("dang nhap sai → 401 (van ghi lich su)", r.status_code == 401, r.text)
    j = theo_ma(r)
    x = j[0] if j else {}
    kiem("co ban ghi chieu vao, tu gateway", x.get("direction") == "in" and x.get("service") == "gateway" and x.get("protocol") == "http", x)
    kiem("dung phuong thuc / dia chi / ket qua / correlationId", x.get("method") == "POST" and f"vet={ma}" in x.get("url", "")
         and x.get("status") == 401 and x.get("correlationId") == r.headers.get("X-Correlation-Id"), x)
    kiem("ben goi = client:<IP dang IPv4>, ben nhan = identity", x.get("from", "").startswith("client:")
         and "::ffff:" not in x.get("from", "") and x.get("to", "").startswith("identity"), (x.get("from"), x.get("to")))
    ct = chi_tiet(x.get("id", "x"))
    rq, rs = ct.get("request") or {}, ct.get("response") or {}
    kiem("noi dung gui len giu NGUYEN (ca mat khau — chap nhan de lam bang chung)",
         ("SaiMatKhau@" + ma) in (than(rq).get("text") or "") and u["email"] in (than(rq).get("text") or ""), than(rq))
    kiem("header gui len giu nguyen (header tu dat)", header(rq, "X-E2E-Ma") == [ma], rq.get("headers"))
    kiem("noi dung tra ve giu nguyen (ma loi), status nam trong response", r.text.strip() == (than(rs).get("text") or "").strip()
         and rs.get("status") == 401, rs)
    hang = ch(f"SELECT direction, user_id, correlation_id, status, isValidJSON(request), isValidJSON(response) "
              f"FROM admin.request_log WHERE id = '{x.get('id')}' FORMAT TSV")
    kiem("bang ClickHouse: mot dong, cot loc + hai cot JSON hop le",
         hang == f"in\t\t{r.headers.get('X-Correlation-Id')}\t401\t1\t1", hang)
    kiem("chi mot bang lich su (khong con bang Kafka engine / materialized view)",
         ch("SELECT groupArray(name) FROM system.tables WHERE database = 'admin' AND name LIKE '%request%'") == "['request_log']")

    ma2 = "e2e" + uuid.uuid4().hex[:10]
    r = requests.get(G + f"/me?vet={ma2}", headers=u["h"])
    j = theo_ma(r)
    x = j[0] if j else {}
    kiem("request da dang nhap → ghi dung nguoi goi", r.status_code == 200 and x.get("userId") == u["id"], x)
    ct = chi_tiet(x.get("id", "x"))
    kiem("Authorization giu nguyen (khong che)", header(ct.get("request"), "Authorization") == [u["h"]["Authorization"]])
    kiem("tra cuu theo nguoi dung", any(y["id"] == x.get("id") for y in lich_su(userId=u["id"])))

    # Header lap lai + thu tu: requests (dict) khong gui duoc hai dong cung ten → dung http.client.
    g = urlparse(G)
    ma3 = "e2e" + uuid.uuid4().hex[:10]
    c = http.client.HTTPConnection(g.hostname, g.port, timeout=10)
    c.putrequest("GET", f"/me?vet={ma3}")
    c.putheader("Authorization", u["h"]["Authorization"])
    c.putheader("X-Lap", "mot")
    c.putheader("X-Zeta", "z")
    c.putheader("X-Lap", "hai, ba")
    c.endheaders()
    tl = c.getresponse()
    tl.read()
    ma_tl = tl.getheader("X-Correlation-Id")
    c.close()
    j = cho(lambda: lich_su(direction="in", correlationId=ma_tl) or None, 60)
    ct = chi_tiet(j[0]["id"]) if j else {}
    lap = header(ct.get("request"), "X-Lap")
    kiem("header lap lai giu TUNG gia tri, dung thu tu, gia tri co dau phay khong bi tach", lap == ["mot", "hai, ba"], lap)
    kiem("header dang danh sach cap [ten, gia tri]", all(isinstance(h, list) and len(h) == 2 for h in (ct.get("request") or {}).get("headers", [])))

    # =================================================================================
    print("\n[2] Noi dung: file chi SHA-256 + kich thuoc; chu giu nguyen van")
    tep = os.urandom(200_000)
    r = requests.post(G + "/auth/login", data=tep, headers={"Content-Type": "application/octet-stream"})
    j = theo_ma(r)
    x = j[0] if j else {}
    ct = chi_tiet(x.get("id", "x"))
    b = than(ct.get("request"))
    kiem("gui file → loai 'file', dung kich thuoc", x.get("requestBodyKind") == "file" and b.get("size") == len(tep), (x, b))
    kiem("khong luu noi dung file, ma bam khop file gui", "text" not in b and b.get("sha256") == hashlib.sha256(tep).hexdigest(), b)

    hong = b'{"email": "\xc3\x28"}'
    r = requests.post(G + "/auth/login", data=hong, headers={"Content-Type": "application/json"})
    j = theo_ma(r)
    b = than(chi_tiet(j[0]["id"]).get("request")) if j else {}
    kiem("khai JSON nhung byte khong phai UTF-8 → coi la file (hash)", b.get("kind") == "file" and b.get("sha256") == hashlib.sha256(hong).hexdigest(), b)

    lon = json.dumps({"email": "x@e2e.vn", "password": "a" * (17 * 1024 * 1024)})
    r = requests.post(G + "/auth/login", data=lon.encode(), headers={"Content-Type": "application/json"})
    j = theo_ma(r, 120)
    b = than(chi_tiet(j[0]["id"]).get("request")) if j else {}
    kiem("chu 17 MiB (qua tran cu 16 MiB) van giu NGUYEN VAN", b.get("kind") == "text" and b.get("text") == lon
         and b.get("sha256") == hashlib.sha256(lon.encode()).hexdigest(), (b.get("kind"), b.get("size"), len(lon)))

    # =================================================================================
    print("\n[3] Request ra ben thu ba: email qua SMTP")
    tu = datetime.now(timezone.utc).isoformat()
    kiem("quen mat khau → 202", requests.post(G + "/auth/forgot-password", json={"email": u["email"]}).status_code == 202)

    def thu_gui():
        for y in lich_su(direction="out", **{"from": tu}):
            if y.get("protocol") != "smtp":
                continue
            d = chi_tiet(y["id"])
            if any(u["email"] in v for v in header(d.get("request"), "To")):
                return d
        return None

    d = cho(thu_gui, 90, 2) or {}
    s = d.get("summary", {})
    kiem("co ban ghi chieu ra: notification → may chu email", s.get("direction") == "out" and s.get("protocol") == "smtp"
         and s.get("from") == "notification" and s.get("url", "").startswith("smtp://") and s.get("status") == 250, s)
    kiem("noi dung thu giu nguyen (co link dat lai mat khau)", "token=" in (than(d.get("request")).get("text") or ""))
    kiem("header thu giu thu tu From, To, Subject, Content-Type",
         [k for k, _ in (d.get("request") or {}).get("headers", [])] == ["From", "To", "Subject", "Content-Type"])
    thu = sql("notification", f"select body from transactional_emails where to_email = '{u['email']}' and state = 'Sent' order by created_at desc limit 1")
    kiem("transactional_emails.body van giu sau khi gui (bang chung, co link dat lai)", "token=" in thu, thu[:120])

    # =================================================================================
    print("\n[4] Ben vung: ClickHouse dung / Kafka dung / message hong")
    docker("stop", CH)
    try:
        r_ch = requests.get(G + "/me", headers=u["h"])
        kiem("ClickHouse dung: request nguoi dung van chay", r_ch.status_code == 200, r_ch.text)
        r = requests.get(G + "/admin/requests", headers=admin)
        kiem("ClickHouse dung: trang lich su bao tam thoi chua xem duoc (503)", r.status_code == 503, r.status_code)
        r = requests.get(G + "/admin/stats/overview", headers=admin)
        kiem("ClickHouse dung: trang tong quan bao tam thoi chua xem duoc (503)", r.status_code == 503, r.status_code)
    finally:
        docker("start", CH)
    kiem("ClickHouse len lai", cho_healthy(CH))
    kiem("ban ghi gui luc ClickHouse dung van vao du (admin doc lai tu Kafka)", theo_ma(r_ch, 120) is not None)

    docker("stop", KAFKA)
    try:
        t = time.time()
        r_kf = requests.get(G + "/me", headers=u["h"])
        tre = time.time() - t
        kiem("Kafka dung: gateway van tra loi ngay (khong cho ghi lich su)", r_kf.status_code == 200 and tre < 2, round(tre, 2))
    finally:
        docker("start", KAFKA)
    kiem("Kafka len lai", cho_healthy(KAFKA))
    kiem("ban ghi gui luc Kafka dung van toi (gateway giu trong bo nho, gui lai)", theo_ma(r_kf, 150) is not None)

    tu_log = datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
    hong = f"khong phai json {TAG}"
    docker("exec", "-i", KAFKA, "/opt/kafka/bin/kafka-console-producer.sh", "--bootstrap-server", "localhost:9092",
           "--topic", "request-log", vao=hong + "\n")
    kiem("message hong → admin ghi log Error KEM NGUYEN message goc (len Kibana), bo qua",
         cho(lambda: hong in docker("logs", "--since", tu_log, ADMIN_SVC).stdout, 60, 2))
    r = requests.get(G + "/me", headers=u["h"])
    kiem("sau message hong, ban ghi moi van vao binh thuong", theo_ma(r, 60) is not None)

    # =================================================================================
    print("\n[5] Chi them, khong sua / xoa (quyen ClickHouse thay trigger)")
    for bang in ("request_log", "thong_ke_ngay"):
        kiem(f"admin_ch doc duoc admin.{bang}", ch_admin(f"SELECT count() FROM admin.{bang}")[0] == 0)
        for lenh in (f"ALTER TABLE admin.{bang} DELETE WHERE 1", f"ALTER TABLE admin.{bang} UPDATE tong_hop_boi = 'x' WHERE 1"
                     if bang == "thong_ke_ngay" else f"ALTER TABLE admin.{bang} UPDATE status = 1 WHERE 1",
                     f"DELETE FROM admin.{bang} WHERE 1", f"TRUNCATE TABLE admin.{bang}", f"DROP TABLE admin.{bang}"):
            ma_loi = ch_admin(lenh)[0]
            kiem(f"admin_ch bi tu choi: {lenh.split(' WHERE')[0]}", ma_loi == 497, ma_loi)
    kiem("admin_ch khong tao duoc bang moi", ch_admin("CREATE TABLE admin.x (a Int8) ENGINE = Memory")[0] == 497)
    kiem("dong JSON hong bi bang tu choi (CHECK isValidJSON)", ch_admin(
        "INSERT INTO admin.request_log (id, time, direction, user_id, correlation_id, status, request, response) "
        "VALUES (generateUUIDv7(), now64(3), 'in', '', '', 0, 'khong phai json', '{}')")[0] == 469)
    dinh_nghia = ch("SELECT engine_full FROM system.tables WHERE database = 'admin' AND name = 'request_log'")
    kiem("giu 30 ngay bang TTL cua bang, xoa ca phan (ClickHouse tu lam)", "TTL toDateTime(time) + toIntervalDay(30)" in dinh_nghia
         and "ttl_only_drop_parts = 1" in dinh_nghia, dinh_nghia)
    kiem("setting giu ngay cu (admin.request_log_retention_days) da bo",
         requests.get(G + "/admin/settings/admin.request_log_retention_days", headers=admin).status_code == 404)

    # =================================================================================
    print("\n[6] Thong ke ngay: chi ngay da qua, mot dong moi ngay, khop nguon")
    hom_qua = (datetime.now(VN).date() - timedelta(days=1))
    kiem("job tu tong hop toi hom qua (00:00 / luc khoi dong; ledger khep doi soat xong)",
         cho(lambda: tong_quan().json().get("aggregatedThrough") == hom_qua.isoformat(), 180, 5), tong_quan().json().get("aggregatedThrough"))
    tq = tong_quan().json()
    kiem("mac dinh 30 ngay ket thuc o ngay tong hop moi nhat; hom nay khong co", tq["to"] == tq["aggregatedThrough"]
         and tq["latestDay"] == hom_qua.isoformat() and tq["missingDays"] == 0
         and all(d["date"] <= hom_qua.isoformat() for d in tq["daily"]), {k: v for k, v in tq.items() if k != "daily"})

    dau_nguon = [sql("identity", "select min((created_at at time zone 'Asia/Ho_Chi_Minh')::date) from users"),
                 sql("project", "select min((published_at at time zone 'Asia/Ho_Chi_Minh')::date) from projects"),
                 sql("ledger", "select min((created_at at time zone 'Asia/Ho_Chi_Minh')::date) from transfers"),
                 sql("quality", "select min((resolved_at at time zone 'Asia/Ho_Chi_Minh')::date) from fraud_cases where status = 'confirmed'")]
    dau = min(ngay(x) for x in dau_nguon if x)
    pv = ch("SELECT min(ngay), max(ngay), uniqExact(ngay) FROM admin.thong_ke_ngay FORMAT TSV").split("\t")
    kiem("lan dau tong hop tu NGAY SOM NHAT co du lieu o bat ky nguon nao", pv[0] == dau.isoformat(), (pv, dau_nguon))
    kiem("moi ngay da qua dung mot ngay, khong ho", int(pv[2]) == (ngay(pv[1]) - ngay(pv[0])).days + 1, pv)
    boi = ch("SELECT DISTINCT tong_hop_boi FROM admin.thong_ke_ngay FORMAT TSV").splitlines()
    kiem("moi dong ghi ro ai tong hop: job 00:00 hoac ma admin bam nut", "job" in boi and all(x == "job" or len(x) == 36 for x in boi), boi)

    kiem_ngay = hom_qua - timedelta(days=1)
    mot = tong_quan(**{"from": kiem_ngay.isoformat(), "to": kiem_ngay.isoformat()}).json()
    vn = "at time zone 'Asia/Ho_Chi_Minh')::date = '" + kiem_ngay.isoformat() + "'"
    db_moi = sql("identity", f"select count(*) from users where (created_at {vn}")
    db_nop = sql("project", f"select count(*) from attempts where (submitted_at {vn}")
    db_pub = sql("project", f"select count(*) from projects where (published_at {vn}")
    db_nap = sql("ledger", f"select coalesce(sum(amount), 0) from transfers where type = 'Deposit' and (created_at {vn}")
    kiem(f"ngay {kiem_ngay}: nguoi dung moi = dem trong identity", str(mot.get("newUsers")) == db_moi, (mot.get("newUsers"), db_moi))
    kiem(f"ngay {kiem_ngay}: bai nop / du an publish = dem trong project",
         (str(mot.get("attemptsSubmitted")), str(mot.get("projectsPublished"))) == (db_nop, db_pub), (mot.get("attemptsSubmitted"), db_nop, mot.get("projectsPublished"), db_pub))
    kiem(f"ngay {kiem_ngay}: tien nap = so cai", str(mot.get("depositsVnd")) == db_nap, (mot.get("depositsVnd"), db_nap))

    truoc = tong_quan().json()
    dang_ky(["labeler"], "lsrq2")
    time.sleep(2)
    sau = tong_quan().json()
    kiem("dang ky hom nay → tong quan KHONG doi (hom nay chua tong hop)", sau["newUsers"] == truoc["newUsers"], (truoc["newUsers"], sau["newUsers"]))
    r = tong_quan(**{"from": hom_qua.isoformat(), "to": datetime.now(VN).date().isoformat()}).json()
    kiem("chon toi hom nay → chi co ngay da tong hop", [d["date"] for d in r["daily"]] == [hom_qua.isoformat()], [d["date"] for d in r["daily"]])

    so_dong = ch("SELECT count() FROM admin.thong_ke_ngay")
    r = requests.post(G + "/admin/stats/aggregate", headers=admin)
    kq = r.json() if r.status_code == 200 else {}
    kiem("'Tong hop ngay' khi da du → khong them ngay nao, bao da du", r.status_code == 200 and kq.get("complete") is True
         and kq.get("daysAdded") == 0 and kq.get("aggregatedThrough") == hom_qua.isoformat() and "đủ tới hết ngày" in kq.get("message", ""), r.text)
    kiem("khong ghi them dong (khong sua, khong trung)", ch("SELECT count() FROM admin.thong_ke_ngay") == so_dong)

    # Mot lan tong hop khac dang giu khoa (vd ban admin khac / job 00:00) → nut tra 409, khong chay chong.
    giu = threading.Thread(target=lambda: sql("admin", "select pg_advisory_lock(3570001), pg_sleep(8)"))
    giu.start()
    time.sleep(2)
    r = requests.post(G + "/admin/stats/aggregate", headers=admin)
    kiem("dang co lan tong hop khac → 409, loi nhan de hieu", r.status_code == 409 and "Đang có một lượt tổng hợp" in r.text, r.text)
    giu.join()
    kiem("nha khoa → bam lai duoc", requests.post(G + "/admin/stats/aggregate", headers=admin).status_code == 200)
    kiem("from > to → 400", tong_quan(**{"from": "2026-10-10", "to": "2026-10-01"}).status_code == 400)

    # =================================================================================
    print("\n[7] Quyen va bo loc")
    kiem("labeler xem lich su request → 403", requests.get(G + "/admin/requests", headers=u["h"]).status_code == 403)
    kiem("labeler xem tong quan → 403", requests.get(G + "/admin/stats/overview", headers=u["h"]).status_code == 403)
    kiem("labeler bam tong hop → 403", requests.post(G + "/admin/stats/aggregate", headers=u["h"]).status_code == 403)
    kiem("chieu la → 400", requests.get(G + "/admin/requests", headers=admin, params={"direction": "ngang"}).status_code == 400)
    kiem("con tro hong → 400", requests.get(G + "/admin/requests", headers=admin, params={"before": "abc"}).status_code == 400)
    kiem("ma khong co → 404", requests.get(G + f"/admin/requests/{uuid.uuid4()}", headers=admin).status_code == 404)
    p1 = requests.get(G + "/admin/requests", headers=admin, params={"limit": 3}).json()
    p2 = requests.get(G + "/admin/requests", headers=admin, params={"limit": 3, "before": p1.get("nextCursor")}).json()
    kiem("trang sau (con tro) khong trung trang truoc, cu hon", p1.get("nextCursor") and p2["items"]
         and not ({y["id"] for y in p1["items"]} & {y["id"] for y in p2["items"]}) and p2["items"][0]["time"] <= p1["items"][-1]["time"])
finally:
    for k, v in GOC.items():
        requests.put(G + f"/admin/settings/{k}", headers=admin, json={"value": v, "reason": "tra lai sau e2e"})
    print(f"\n== KET QUA: {KQ['pass']} PASS, {KQ['fail']} FAIL")
    for l in KQ["loi"]:
        print("   FAIL:", l)
