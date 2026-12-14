# E2E GIAM SAT (docs/giam-sat-va-k8s.md muc 2; deploy/giam-sat; docs/runbook-canh-bao.md):
#   [1] /health/live + /health/ready cua ca 13 service tra 200 (goi trong mang compose tu container Prometheus)
#   [2] gateway khong chuyen tiep /metrics, /health/* cua service con ra ngoai
#   [3] DB cua link dung: link /health/ready → 503 (live van 200, service khac van san sang); bat lai → ready 200
#   [4] so lieu nghiep vu tang dung sau thao tac that (Prometheus API, doi chieu so doc thang tu /metrics cua service):
#       nap tien → crowd_deposits_total, labeler nop bai → crowd_attempts_submitted_total{ok}, tin duoc nhan →
#       crowd_event_consumed_total{ok}, luot vuot link → crowd_gate_solves_total, hop thu di ve 0 → crowd_outbox_pending
#   [5] truy vet: request nop bai gui kem traceparent tu sinh → trace trong Tempo co gateway + project-svc + service nhan tin
#       sau do (qua outbox); log JSON trong Elasticsearch co app.trace_id = trace id do
#   [6] canh bao: dung container link → DichVuNgung bat → email vao Mailpit; bat lai → email "da het". Don email thu.
# Bo nay dung db-link va link trong it phut (tra lai trong finally) — dat TRUOC cac bo pha hoai, chay mot minh.
# Stack giam sat (docker-compose.giam-sat.yml) phai dang chay; khong co thi bo qua ca bo.
# Chay: E2E_PROFILE=demo python e2e_giam_sat.py
import os, re, subprocess, sys, time, uuid
import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from e2e_kafka_helpers import *  # noqa: E402,F401,F403
from moi_truong import URL_ES  # noqa: E402

PROM = os.environ.get("E2E_PROM", "http://127.0.0.1:19090")
GRAFANA = os.environ.get("E2E_GRAFANA", "http://127.0.0.1:13000")
ALERTM = os.environ.get("E2E_ALERTMANAGER", "http://127.0.0.1:19093")
CONT_KHACH = "datn-gs-grafana"   # container Grafana (co curl) — dung lam "may khach" ben trong mang compose

# service → cong HTTP trong mang compose (hostname = <tien to>-<service>)
DICH_VU = {"identity": 8101, "project": 8102, "ledger": 8105, "payment": 8106, "link": 8107, "gate": 8108, "media": 8109,
           "notification": 8110, "admin": 8111, "reco": 8112, "quality": 8201, "ml": 8202, "gateway": 9464}   # gateway: cong quan tri 9464 (Ops:Port), 8080 khong tra /health, /metrics


# ---------------------------------------------------------------- goi trong mang compose
def http_trong_mang(svc, duong, giay=10):
    """GET http://<container svc>:<cong><duong> tu container Grafana (co curl, cung mang compose, doc duoc ca body 503). Tra (ma_http | None, body)."""
    url = f"http://{TIEN_TO_CONTAINER}{svc}:{DICH_VU[svc]}{duong}"
    p = subprocess.run(["docker", "exec", CONT_KHACH, "curl", "-s", "-m", str(giay), "-w", "\n%{http_code}", url],
                       capture_output=True, text=True, encoding="utf-8", errors="replace")
    body, _, ma = p.stdout.rpartition("\n")
    return (int(ma) if ma.isdigit() and int(ma) > 0 else None), body


def so_lieu_truc_tiep(ten, **nhan):
    """Tong gia tri chuoi `ten` (khop cac nhan da cho) cua MOI service, doc thang tu /metrics (khong qua Prometheus)."""
    tong = 0.0
    for svc in DICH_VU:
        ma, body = http_trong_mang(svc, "/metrics")
        if ma != 200:
            continue
        for dong in body.splitlines():
            m = re.match(r"^" + re.escape(ten) + r"(?:\{([^}]*)\})?\s+([0-9.eE+-]+)\s*$", dong)
            if not m:
                continue
            nh = dict(re.findall(r'(\w+)="([^"]*)"', m.group(1) or ""))
            if all(nh.get(k) == v for k, v in nhan.items()):
                tong += float(m.group(2))
    return tong


def prom(q):
    r = requests.get(PROM + "/api/v1/query", params={"query": q}, timeout=15)
    r.raise_for_status()
    return r.json()["data"]["result"]


def prom_tong(q):
    return sum(float(x["value"][1]) for x in prom(q))


def cho_prom(q, dk, giay=90):
    """Doi gia tri tong cua truy van q thoa dk(gia_tri). Tra gia tri cuoi cung (None neu chua co chuoi nao)."""
    het = time.time() + giay
    v = None
    while time.time() < het:
        try:
            kq = prom(q)
            v = sum(float(x["value"][1]) for x in kq) if kq else None
        except Exception:  # noqa: BLE001
            v = None
        if v is not None and dk(v):
            return v
        time.sleep(3)
    return v


# ---------------------------------------------------------------- Tempo (doc qua proxy cua Grafana), Elasticsearch
def duyet_ten_dich_vu(nut, ra):
    if isinstance(nut, dict):
        if nut.get("key") == "service.name":
            v = nut.get("value") or {}
            if v.get("stringValue"):
                ra.add(v["stringValue"])
        for v in nut.values():
            duyet_ten_dich_vu(v, ra)
    elif isinstance(nut, list):
        for v in nut:
            duyet_ten_dich_vu(v, ra)


def dich_vu_trong_trace(tid):
    """Tap service.name cac span cua trace `tid` trong Tempo; None neu Tempo chua co trace."""
    r = requests.get(GRAFANA + f"/api/datasources/proxy/uid/tempo/api/traces/{tid}", timeout=20)
    if r.status_code != 200:
        return None
    ra = set()
    duyet_ten_dich_vu(r.json(), ra)
    return ra


def log_theo_trace(tid):
    """(so dong log, tap service) trong data stream crowd-logs co app.trace_id = tid."""
    r = requests.post(URL_ES + "/crowd-logs/_search", timeout=20, json={
        "size": 200, "_source": ["container.labels.com_docker_compose_service", "service.name"],
        "query": {"match_phrase": {"app.trace_id": tid}}})
    if r.status_code != 200:
        return 0, set()
    hits = r.json()["hits"]["hits"]
    dv = set()
    for h in hits:
        s = h["_source"]
        t = (s.get("container", {}).get("labels", {}) or {}).get("com_docker_compose_service")
        if t:
            dv.add(t)
    return len(hits), dv


# ---------------------------------------------------------------- Mailpit
def thu_canh_bao(chu_de_chua):
    r = requests.get(f"{MAILPIT}/api/v1/search", params={"query": "to:quan-tri@crowd.local", "limit": 200}, timeout=15).json()
    return [m for m in r.get("messages", []) if chu_de_chua in m.get("Subject", "")]


def don_thu(chu_de_chua):
    ds = thu_canh_bao(chu_de_chua)
    if ds:
        requests.delete(f"{MAILPIT}/api/v1/messages", json={"IDs": [m["ID"] for m in ds]}, timeout=15)
    return len(ds)


def chay_docker(*lenh):
    return subprocess.run(["docker"] + list(lenh), capture_output=True, text=True, encoding="utf-8", errors="replace")


bat_db_link = False
bat_link = False
try:
    if not DEMO:
        print("SKIP: bo nay can stack demo (docker exec) — dat E2E_PROFILE=demo")
        sys.exit(0)
    try:
        ok_gs = requests.get(PROM + "/-/ready", timeout=5).status_code == 200 and requests.get(GRAFANA + "/api/health", timeout=5).status_code == 200
    except requests.RequestException:
        ok_gs = False
    if not ok_gs:
        print("SKIP: bo giam sat (docker-compose.giam-sat.yml) chua chay — chay bash deploy/giam-sat/bat.sh")
        sys.exit(0)

    # =================================================================================
    print("\n[1] Kiem tra song / san sang cua 13 service")
    for svc in DICH_VU:
        ma, body = http_trong_mang(svc, "/health/live")
        kiem(f"{svc}: /health/live → 200", ma == 200, (ma, body[:200]))
        ma, body = http_trong_mang(svc, "/health/ready")
        kiem(f"{svc}: /health/ready → 200", ma == 200, (ma, body[:200]))

    # =================================================================================
    print("\n[2] Gateway khong chuyen tiep /metrics, /health/* cua service con ra ngoai")
    ngoai = []
    # Moi tuyen cua gateway thu mo /metrics va /health/* o duoi: khong duoc ra so lieu / trang thai cua service phia sau.
    TIEN_TO_TUYEN = ["auth", "me", "projects", "tasks", "links", "gate", "admin", "templates", "users", "notifications",
                     "quality", "annotations", "ledger", "payments", "reco", "media/v", "g", "go"]
    for t in TIEN_TO_TUYEN:
        for duoi in ("/metrics", "/health/live", "/health/ready", "/health"):
            r = requests.get(G + f"/{t}{duoi}", headers=admin, timeout=15)
            if r.status_code == 200 and ("# TYPE" in r.text or '"problems"' in r.text or '"status":"ready"' in r.text or '"status":"live"' in r.text):
                ngoai.append((f"/{t}{duoi}", r.text[:80]))
    kiem(f"{len(TIEN_TO_TUYEN) * 4} duong /<tuyen>/metrics va /<tuyen>/health/* qua gateway: khong lo so lieu / trang thai service con", not ngoai, ngoai)
    # Duong van hanh cua CHINH gateway chi o cong quan tri 9464 (khong mo ra may); cong nguoi dung tra 404.
    for duoi in ("/metrics", "/health/live", "/health/ready"):
        r = requests.get(G + duoi, timeout=15)
        kiem(f"cong nguoi dung {G}{duoi} → 404 (khong lo so lieu / phu thuoc cua gateway)", r.status_code == 404, (r.status_code, r.text[:80]))
    ma, body = http_trong_mang("gateway", "/metrics")
    kiem("cong quan tri gateway:9464/metrics (trong mang noi bo) → 200, so lieu cua gateway", ma == 200 and "http_server_request_duration_seconds" in body, (ma, body[:80]))
    ma, body = http_trong_mang("gateway", "/projects/feed")
    kiem("cong quan tri 9464 khong phuc vu API nguoi dung → 404", ma == 404, (ma, body[:80]))

    # =================================================================================
    print("\n[3] Dung DB cua link: ready 503, live van 200; bat lai ready 200")
    kiem("truoc khi dung: link ready 200", http_trong_mang("link", "/health/ready")[0] == 200)
    bat_db_link = True
    p = chay_docker("stop", sql_container("link"))
    kiem("docker stop db-link thanh cong", p.returncode == 0, p.stderr)
    ma = cho(lambda: (lambda m: m if m == 503 else None)(http_trong_mang("link", "/health/ready")[0]), 40, 1)
    kiem("db-link dung → link /health/ready = 503", ma == 503, http_trong_mang("link", "/health/ready"))
    ma, body = http_trong_mang("link", "/health/ready")
    kiem("503 kem JSON ngan co ly do (problems)", ma == 503 and '"problems"' in body and "[]" not in body.split('"problems"')[1][:4], body[:200])
    ma, body = http_trong_mang("link", "/health/live")
    kiem("db-link dung → link /health/live van 200 (khong bi giet vi DB)", ma == 200, (ma, body[:200]))
    kiem("db-link dung → identity van san sang (chi link bi anh huong)", http_trong_mang("identity", "/health/ready")[0] == 200)
    p = chay_docker("start", sql_container("link"))
    kiem("docker start db-link thanh cong", p.returncode == 0, p.stderr)
    bat_db_link = False
    t0 = time.time()
    ma = cho(lambda: (lambda m: m if m == 200 else None)(http_trong_mang("link", "/health/ready")[0]), 120, 2)
    kiem("bat lai db-link → link /health/ready = 200 trong 2 phut", ma == 200, http_trong_mang("link", "/health/ready"))
    print(f"  (ghi nhan) link san sang lai sau {time.time() - t0:.0f}s", flush=True)

    # =================================================================================
    print("\n[4] So lieu nghiep vu tang dung sau thao tac that")
    biz = dang_ky(["business"], "gs-biz")
    lab1 = dang_ky(["labeler"], "gs-lab1")
    lab2 = dang_ky(["labeler"], "gs-lab2")

    # --- nap tien (chuyen khoan thu cong qua luong that: nguoi thue bao "da chuyen" → admin duyet; cong thu nghiem da bo)
    nap_truoc = so_lieu_truc_tiep("crowd_deposits_total", result="succeeded")
    nap_vi(biz, 2_000_000)
    kiem("nap tien (chuyen khoan thu cong) vao vi thanh cong", vi(biz)["businessAvailableVnd"] >= 2_000_000, vi(biz))
    kiem("/metrics payment: crowd_deposits_total{succeeded} tang it nhat 1",
         cho(lambda: so_lieu_truc_tiep("crowd_deposits_total", result="succeeded") >= nap_truoc + 1, 30, 2),
         (nap_truoc, so_lieu_truc_tiep("crowd_deposits_total", result="succeeded")))
    v = cho_prom('sum(crowd_deposits_total{result="succeeded"})', lambda x: x >= nap_truoc + 1)
    kiem("Prometheus: sum(crowd_deposits_total{succeeded}) tang theo", v is not None and v >= nap_truoc + 1, (nap_truoc, v))
    nhan_pv = {x["metric"].get("provider") for x in prom("crowd_deposits_total")}
    kiem("nhan provider cua crowd_deposits_total la tap huu han (ten kenh nap, khong lo id lenh / nguoi dung)",
         0 < len(nhan_pv) <= 6 and all(re.match(r"^[a-z_]+$", x or "") for x in nhan_pv), nhan_pv)

    # --- gui 80 request tham do mang traceparent rieng: tim ra trace id duoc Collector GIU (lay mau 10 % theo hash trace id)
    probes = []
    for _ in range(80):
        tid = uuid.uuid4().hex
        probes.append(tid)
        requests.get(G + "/me", headers=dict(admin, traceparent=f"00-{tid}-{uuid.uuid4().hex[:16]}-01"), timeout=15)
    t_probe = time.time()

    # --- du an + labeler lam bai
    pid, ids = tao_du_an(biz, "giam sat", {f"c{i}": f"cau {i} {TAG}" for i in range(1, 5)})
    publish_va_duyet(biz, pid)
    for u in (lab1, lab2):
        requests.post(G + f"/projects/{pid}/join", headers=u["h"])

    nop_truoc = so_lieu_truc_tiep("crowd_attempts_submitted_total", result="ok")
    nhan_truoc = so_lieu_truc_tiep("crowd_event_consumed_total", result="ok")
    b, r = lam_bai(lab1, pid, lambda t: "a")
    kiem("labeler 1 nop bai thanh cong (200)", r is not None and r.status_code == 200, r.text if r is not None else None)
    kiem("/metrics project: crowd_attempts_submitted_total{ok} tang 1",
         cho(lambda: so_lieu_truc_tiep("crowd_attempts_submitted_total", result="ok") == nop_truoc + 1, 30, 2),
         (nop_truoc, so_lieu_truc_tiep("crowd_attempts_submitted_total", result="ok")))
    v = cho_prom('sum(crowd_attempts_submitted_total{result="ok"})', lambda x: x >= nop_truoc + 1)
    kiem("Prometheus: sum(crowd_attempts_submitted_total{ok}) >= truoc + 1", v is not None and v >= nop_truoc + 1, (nop_truoc, v))
    kiem("tin duoc nhan: crowd_event_consumed_total{ok} (tong cac service) tang sau thao tac",
         cho(lambda: so_lieu_truc_tiep("crowd_event_consumed_total", result="ok") > nhan_truoc, 40, 2),
         (nhan_truoc, so_lieu_truc_tiep("crowd_event_consumed_total", result="ok")))
    v = cho_prom('sum(crowd_event_consumed_total{result="ok"})', lambda x: x > nhan_truoc)
    kiem("Prometheus: sum(crowd_event_consumed_total{ok}) tang theo", v is not None and v > nhan_truoc, (nhan_truoc, v))
    nhan_event = {x["metric"].get("event") for x in prom('crowd_event_consumed_total{result="ok"}')}
    kiem("nhan `event` la ten loai su kien huu han (co dang 'xxx.yyy', khong co GUID)",
         bool(nhan_event) and all(re.match(r"^[A-Za-z0-9_.\-]+$", e or "") and not re.search(r"[0-9a-f]{8}-[0-9a-f]{4}", e or "") for e in nhan_event), nhan_event)
    v = cho_prom("sum(crowd_outbox_pending)", lambda x: x == 0, 90)
    kiem("hop thu di da gui het: sum(crowd_outbox_pending) = 0", v == 0, v)
    v = cho_prom("max(crowd_outbox_oldest_age_seconds)", lambda x: x == 0, 60)
    kiem("khong con su kien ket: max(crowd_outbox_oldest_age_seconds) = 0", v == 0, v)
    kiem("so chuoi crowd_* khong nhan userId / projectId (khong co nhan co GUID)",
         not any(re.search(r"[0-9a-f]{8}-[0-9a-f]{4}-", str(x["metric"])) for x in prom('{__name__=~"crowd_.*"}')), "co chuoi mang GUID")

    # --- luot vuot link that → crowd_gate_solves_total
    dat("gate.countdown", 0)
    dat("gate.cache_refresh_interval", 2)
    cho_moi_noi_doc_lai_setting(G, admin)
    don_cong_link_khac()
    pg, _ = tao_du_an_cong_link(biz, "giam sat cong link", so_that=4, ngan_sach=20000)
    sh, lk = tao_nguoi_chia_se("gs-sh", f"https://example.com/giam-sat-{TAG}")
    dat_truoc = so_lieu_truc_tiep("crowd_gate_solves_total", result="passed")
    truot_truoc = so_lieu_truc_tiep("crowd_gate_solves_total", result="failed")
    vuot_hop_le(lk["code"])
    kiem("/metrics gate: crowd_gate_solves_total{passed} tang 1 sau mot luot vuot link dat",
         cho(lambda: so_lieu_truc_tiep("crowd_gate_solves_total", result="passed") == dat_truoc + 1, 30, 2),
         (dat_truoc, so_lieu_truc_tiep("crowd_gate_solves_total", result="passed")))
    v = cho_prom('sum(crowd_gate_solves_total{result="passed"})', lambda x: x >= dat_truoc + 1)
    kiem("Prometheus: sum(crowd_gate_solves_total{passed}) >= truoc + 1", v is not None and v >= dat_truoc + 1, (dat_truoc, v))
    ip = ip_moi()
    s = phien(lk["code"], ip).json()
    cho_dem_nguoc(s)
    n = requests.post(GATE + f"/g/sessions/{s['sessionId']}/submit", headers=khach(ip), json={"answers": tra_loi(s["questions"], sai_vang=True)})
    kiem("tra loi sai cau vang → khong dat", n.status_code == 200 and not n.json()["passed"], n.text[:200])
    kiem("/metrics gate: crowd_gate_solves_total{failed} tang 1 sau luot tra loi sai",
         cho(lambda: so_lieu_truc_tiep("crowd_gate_solves_total", result="failed") == truot_truoc + 1, 30, 2),
         (truot_truoc, so_lieu_truc_tiep("crowd_gate_solves_total", result="failed")))
    requests.post(G + f"/projects/{pg}/pause", headers=biz["h"])
    cho(lambda: requests.post(G + f"/projects/{pg}/cancel", headers=biz["h"], json={"reason": "e2e don dep"}).status_code == 200, 30, 1)

    # =================================================================================
    print("\n[5] Truy vet: trace khong dut qua outbox; log co app.trace_id")
    # Tim trace id tham do ma Collector giu lai (quyet dinh lay mau chi phu thuoc trace id → request that dung id nay cung duoc giu).
    cho(lambda: time.time() - t_probe > 40, 60, 2)
    giu = []
    for tid in probes:
        if dich_vu_trong_trace(tid):
            giu.append(tid)
    kiem("Collector giu lai it nhat 1 trong 80 trace tham do (lay mau 10 % theo trace id)", len(giu) >= 1, f"giu {len(giu)}/80")
    tid = giu[0] if giu else uuid.uuid4().hex
    dv_probe = dich_vu_trong_trace(tid) or set()
    kiem("trace tham do co span cua gateway (traceparent cua khach duoc nhan lam goc)", "gateway" in dv_probe, dv_probe)
    bb = bat_dau(lab2, pid)
    assert isinstance(bb, dict), bb.text
    for q in bb["questions"]:
        luu(lab2, bb["attemptId"], q["sampleId"], {"nhan": {"labelIds": ["a"]}})
    # Nop bai co traceparent mang dung trace id da biet duoc giu.
    r = nop_bai(lab2, bb["attemptId"], headers=dict(lab2["h"], traceparent=f"00-{tid}-{uuid.uuid4().hex[:16]}-01"))
    kiem("labeler 2 nop bai qua gateway kem traceparent → 200", r.status_code == 200, r.text)
    co = cho(lambda: (lambda d: d if d and {"gateway", "project-svc"} <= d else None)(dich_vu_trong_trace(tid)), 120, 5)
    kiem("Tempo: trace co span cua gateway va project-svc", co is not None, dich_vu_trong_trace(tid))
    khac = cho(lambda: (lambda d: d if d and (d - {"gateway", "project-svc"}) else None)(dich_vu_trong_trace(tid)), 150, 5)
    kiem("Tempo: trace co them span cua service NHAN TIN sau khi nop (trace khong dut qua outbox / RabbitMQ / Kafka)",
         khac is not None, dich_vu_trong_trace(tid))
    print(f"  (ghi nhan) trace {tid} gom cac service: {sorted(dich_vu_trong_trace(tid) or [])}", flush=True)
    n_log, dv_log = 0, set()

    def co_log():
        global n_log, dv_log
        n_log, dv_log = log_theo_trace(tid)
        return n_log >= 1
    kiem("Elasticsearch (crowd-logs): co dong log JSON voi app.trace_id = trace id cua request", cho(co_log, 90, 5) is not None, (n_log, dv_log))
    print(f"  (ghi nhan) {n_log} dong log, tu cac service: {sorted(dv_log)}", flush=True)
    # Nop bai khong ghi log o project-svc → them mot thao tac co log o nhieu service: dang du an (ledger ky quy → project nhan tin).
    pid2, _ = tao_du_an(biz, "giam sat log", {f"d{i}": f"cau d{i} {TAG}" for i in range(1, 4)})
    tid2 = uuid.uuid4().hex
    requests.post(G + f"/projects/{pid2}/publish", headers=dict(biz["h"], traceparent=f"00-{tid2}-{uuid.uuid4().hex[:16]}-01")).raise_for_status()
    cho(lambda: requests.get(G + f"/projects/{pid2}", headers=biz["h"]).json()["status"] == "pendingApproval", 40)

    def du_dv():
        global n_log, dv_log
        n_log, dv_log = log_theo_trace(tid2)
        return {"gateway", "project"} <= dv_log
    kiem("dang du an kem traceparent: log JSON cua gateway va project-svc (nhan tin ky quy tu ledger) cung mang app.trace_id = trace id do",
         cho(du_dv, 90, 5) is not None, (n_log, dv_log))
    print(f"  (ghi nhan) trace dang du an {tid2}: {n_log} dong log, tu cac service: {sorted(dv_log)}", flush=True)
    requests.post(G + f"/projects/{pid2}/approve", headers=admin)
    requests.post(G + f"/projects/{pid2}/pause", headers=biz["h"])
    cho(lambda: requests.post(G + f"/projects/{pid2}/cancel", headers=biz["h"], json={"reason": "e2e don dep"}).status_code == 200, 30, 1)

    # =================================================================================
    print("\n[6] Canh bao: dung link → DichVuNgung → email; bat lai → email 'da het'")
    don_thu("Dịch vụ link ")
    bat_link = True
    p = chay_docker("stop", f"{TIEN_TO_CONTAINER}link")
    kiem("docker stop link thanh cong", p.returncode == 0, p.stderr)

    def dang_ban():
        for a in requests.get(PROM + "/api/v1/alerts", timeout=10).json()["data"]["alerts"]:
            if a["labels"].get("alertname") == "DichVuNgung" and a["labels"].get("service") == "link" and a["state"] == "firing":
                return a
        return None
    a = cho(dang_ban, 240, 5)
    kiem("Prometheus: DichVuNgung{service=link} chuyen sang firing (<= 4 phut)", a is not None, a)

    def thu_ngung():
        return [m for m in thu_canh_bao("Dịch vụ link không phản hồi") if "CẢNH BÁO" in m["Subject"]] or None
    ds = cho(thu_ngung, 240, 5)
    kiem("Mailpit: co email '[CANH BAO ...] Dich vu link khong phan hoi' gui quan-tri@crowd.local", ds is not None,
         [m["Subject"] for m in thu_canh_bao("link")])
    if ds:
        nd = requests.get(f"{MAILPIT}/api/v1/message/{ds[0]['ID']}", timeout=15).json()
        kiem("noi dung email nhac ten dich vu va duong dan huong dan xu ly",
             "link" in nd.get("Text", "") and "runbook-canh-bao" in (nd.get("Text", "") + nd.get("HTML", "")), nd.get("Text", "")[:300])
    p = chay_docker("start", f"{TIEN_TO_CONTAINER}link")
    kiem("docker start link thanh cong", p.returncode == 0, p.stderr)
    bat_link = False
    kiem("link san sang lai (health/ready 200)", cho(lambda: http_trong_mang("link", "/health/ready")[0] == 200, 120, 3) is not None)

    def thu_het():
        return [m for m in thu_canh_bao("Dịch vụ link không phản hồi") if "ĐÃ HẾT" in m["Subject"]] or None
    kiem("Mailpit: co email '[DA HET ...]' sau khi bat lai link (<= 5 phut)", cho(thu_het, 300, 5) is not None,
         [m["Subject"] for m in thu_canh_bao("link")])
    xoa = don_thu("Dịch vụ link ")
    kiem("don email thu trong Mailpit (khong con thu nao ve dich vu link)", not thu_canh_bao("Dịch vụ link "), xoa)
    kiem("Prometheus: het canh bao DichVuNgung dang bat", cho(lambda: dang_ban() is None, 90, 5) is not None)
finally:
    if bat_db_link:
        chay_docker("start", sql_container("link"))
    if bat_link:
        chay_docker("start", f"{TIEN_TO_CONTAINER}link")
    for key, v in GOC.items():
        requests.put(G + f"/admin/settings/{key}", headers=admin, json={"value": v, "reason": "e2e giam sat: tra lai"})
    print(f"\nKET QUA: {KQ['pass']} pass, {KQ['fail']} fail")
    for x in KQ["loi"]:
        print("   - FAIL:", x)
sys.exit(1 if KQ["fail"] else 0)
