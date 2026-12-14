# E2E CHAY TREN CUM KUBERNETES (kind + Helm) — chi chay voi E2E_PROFILE=k8s (chay_hoi_quy.py tu dang ky bo nay khi do).
#
# Kho du lieu (Postgres, RabbitMQ, Kafka...) van la container cua docker-compose.demo.yml; 13 service app chay trong cum, moi service >= 2 ban
# (ml 1 ban). Bo nay kiem nhung gi chi co tren cum:
#   [1] readiness that: tat DB cua link → pod link NotReady (khong bi giet), Service bo pod khoi endpoints; bat lai → Ready
#   [2] xoa pod project (mem + giet cung) giua luc nhieu labeler nop bai song song → khong bai nao mat / nop trung, DB khop so luot thanh cong
#   [3] rollout restart lan luot project, gateway, identity, ledger trong luc co tai doc + ghi → 0 loi 5xx
#   [4] HPA: tai (k6 trong docker) len gateway / project → so ban tang; het tai → giam (ghi so ban, CPU, p95 truoc / trong / sau)
#   [5] "can kiem that" cua docs/kiem-nhieu-ban.md muc 6: IP that qua ingress (gioi han dang nhap tinh rieng tung khach), thu hoi phien qua
#       moi pod gateway, gRPC don mot pod dich (quan sat), so ket noi Postgres, hai ban admin: doi setting o ban A thi ban B thay.
# Chay: PYTHONIOENCODING=utf-8 E2E_PROFILE=k8s python e2e_k8s.py   (chay MOT MINH, khong song song bo khac)
import json
import os
import re
import subprocess
import sys
import threading
import time
import uuid

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from moi_truong import K8S  # noqa: E402

if not K8S:
    print("SKIP: bo nay chi chay tren cum Kubernetes — dat E2E_PROFILE=k8s")
    sys.exit(0)

import requests  # noqa: E402

import ap_k8s  # noqa: E402
from moi_truong import URL_ES  # noqa: E402
ap_k8s.URL_ES = URL_ES
import e2e_cong_cu_helpers as h  # noqa: E402
import tro_giup  # noqa: E402
from ap_k8s import DICH_VU, kubectl  # noqa: E402
from tro_giup import GOC, KQ, TAG, bat_dau, lam_moi_token, cho, dang_ky, G, hdr, kiem, login_raw, nap_chuyen_khoan, publish_va_duyet, sql, tao_du_an, vi  # noqa: E402,F401

KUBECTL = ap_k8s.kubectl_cmd
_ADMIN = {"t": 0.0, "h": None}


def A():
    """Header admin MOI (access token chi song vai phut; bo nay chay hang chuc phut)."""
    if _ADMIN["h"] is None or time.time() - _ADMIN["t"] > 120:
        _ADMIN["h"] = hdr(login_raw("admin@crowd.local").json()["accessToken"])
        _ADMIN["t"] = time.time()
        tro_giup.admin.update(_ADMIN["h"])   # helper dung chung (publish_va_duyet, ap_nguong_truoc_dang) cung doc header nay
    return _ADMIN["h"]
MIN_BAN = {s: (1 if s == "ml" else 2) for s in DICH_VU}
HPA_DV = ("gateway", "project", "reco", "gate")
DOCKER = "docker"
URL_NODE = os.environ.get("E2E_K8S_INGRESS", "http://datn-control-plane")     # ingress-nginx hostPort 80 (tu trong mang compose, cho k6)
MANG_COMPOSE = "datn-demo_default"


# --------------------------------------------------------------------------------------------- tien ich cum
def pods(svc):
    """[(ten, san_sang, so_lan_khoi_dong_lai, dang_xoa)] cua service."""
    p = kubectl("get", "pods", "-l", f"app.kubernetes.io/name={svc}", "-o", "json")
    if p.returncode != 0:
        return []
    kq = []
    for it in json.loads(p.stdout)["items"]:
        cs = it.get("status", {}).get("containerStatuses") or [{}]
        ready = any(c.get("type") == "Ready" and c.get("status") == "True" for c in it.get("status", {}).get("conditions", []))
        kq.append((it["metadata"]["name"], ready, sum(c.get("restartCount", 0) for c in cs), bool(it["metadata"].get("deletionTimestamp"))))
    return kq


def so_ban_san_sang(svc):
    return sum(1 for _, r, _, d in pods(svc) if r and not d)


def doi_san_sang(svc, toi_thieu, giay=300):
    return cho(lambda: so_ban_san_sang(svc) >= toi_thieu and not any(d for *_, d in pods(svc)), giay, 2)


def spec_ban(svc):
    p = kubectl("get", f"deploy/{svc}", "-o", "jsonpath={.spec.replicas}")
    return int(p.stdout.strip() or 0)


def top_cpu(svc):
    """Tong CPU (milicore) cac pod cua service theo metrics-server, va so pod do duoc."""
    p = kubectl("top", "pods", "-l", f"app.kubernetes.io/name={svc}", "--no-headers")
    tong, n = 0, 0
    for dong in p.stdout.splitlines():
        c = dong.split()
        if len(c) >= 2 and c[1].endswith("m"):
            tong += int(c[1][:-1])
            n += 1
    return tong, n


def hpa_trang_thai(svc):
    p = kubectl("get", "hpa", svc, "-o", "json")
    if p.returncode != 0:
        return None
    st = json.loads(p.stdout).get("status", {})
    cur = None
    for m in st.get("currentMetrics") or []:
        if m.get("type") == "Resource" and m["resource"]["name"] == "cpu":
            cur = m["resource"]["current"].get("averageUtilization")
    return {"hien_tai": st.get("currentReplicas"), "mong_muon": st.get("desiredReplicas"), "cpu_pct": cur}


class ChuyenCong:
    """kubectl port-forward toi mot pod; `.url` la http://127.0.0.1:<cong>."""

    def __init__(self, pod, cong_pod):
        self.pod, self.cong_pod, self.url = pod, cong_pod, None

    def __enter__(self):
        self.p = subprocess.Popen(KUBECTL("port-forward", f"pod/{self.pod}", f":{self.cong_pod}"), stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                                  text=True, encoding="utf-8", errors="replace")
        kq = []

        def doc():
            for dong in self.p.stdout:
                m = re.search(r"127\.0\.0\.1:(\d+)", dong)
                if m and not kq:
                    kq.append(m.group(1))
        threading.Thread(target=doc, daemon=True).start()
        if not cho(lambda: kq, 30, 0.2):
            self.p.kill()
            raise RuntimeError("port-forward khong len: " + self.pod)
        self.url = f"http://127.0.0.1:{kq[0]}"
        return self

    def __exit__(self, *a):
        self.p.terminate()
        try:
            self.p.wait(10)
        except subprocess.TimeoutExpired:
            self.p.kill()


def luu_yeu(r):
    return r is not None and (r.status_code >= 500)


def tat_pod_khong_sach(tu_iso):
    """So dong 'Unhandled exception' (pod chet vi ngoai le luc nhan SIGTERM) cua pod trong cum tu moc `tu_iso`, theo service."""
    r = requests.post(ap_k8s.URL_ES + "/crowd-logs/_search", timeout=30, json={"size": 0, "query": {"bool": {"filter": [
        {"term": {"labels.runtime": "kind"}}, {"range": {"@timestamp": {"gte": tu_iso}}}, {"match_phrase": {"message": "Unhandled exception"}}]}},
        "aggs": {"dv": {"terms": {"field": "service.name", "size": 20}}}})
    return {b["key"]: b["doc_count"] for b in r.json().get("aggregations", {}).get("dv", {}).get("buckets", [])}


# --------------------------------------------------------------------------------------------- goi co thu lai
THONG_KE = {"5xx": 0, "ket_noi": 0, "thu_lai": 0}
KHOA_TK = threading.Lock()


def goi(method, url, thu_toi_da_giay=60, **kw):
    """Goi HTTP; loi ket noi / 5xx thi thu lai (dem vao THONG_KE). Tra (Response | None, so_lan_thu_lai)."""
    kw.setdefault("timeout", 30)
    het = time.time() + thu_toi_da_giay
    n = 0
    while True:
        r = None
        try:
            r = requests.request(method, url, **kw)
            if r.status_code < 500:
                return r, n
            with KHOA_TK:
                THONG_KE["5xx"] += 1
        except requests.RequestException:
            with KHOA_TK:
                THONG_KE["ket_noi"] += 1
        n += 1
        with KHOA_TK:
            THONG_KE["thu_lai"] += 1
        if time.time() > het:
            return r, n
        time.sleep(0.4)


# --------------------------------------------------------------------------------------------- chuan bi du an
def tao_du_an_nop(biz, ten, so_suat, so_cau=3):
    A()                  # token admin / nguoi thue het han sau vai phut: lam moi truoc khi tao + duyet du an
    lam_moi_token(biz)
    mau = {f"c{i}": f"Cau {i} cua {ten} {TAG}" for i in range(so_cau)}
    pid, _ = tao_du_an(biz, ten, mau, 1, so_suat, 10000)
    publish_va_duyet(biz, pid)
    return pid, so_cau


def lam_va_nop(u, pid, ket_qua, cot_moc=None, moc_sau=None):
    """Mot labeler lam CA BAI + nop, thu lai khi gap 5xx / dut ket noi. ket_qua[email] = dict ghi lai."""
    kq = {"ok": False, "trang_thai": None, "thu_lai": 0, "ghi_chu": ""}
    ket_qua[u["email"]] = kq
    try:
        r, n = goi("POST", G + f"/projects/{pid}/join", headers=u["h"])
        kq["thu_lai"] += n
        att = None
        het = time.time() + 90
        while time.time() < het:
            r, n = goi("POST", G + f"/tasks/projects/{pid}/attempt", headers=u["h"])
            kq["thu_lai"] += n
            if r is not None and r.status_code in (200, 201):
                att = r.json()
                break
            if r is not None and r.status_code not in (403, 409):
                kq["ghi_chu"] = f"attempt {r.status_code} {r.text[:150]}"
                return
            time.sleep(0.5)
        if att is None:
            kq["ghi_chu"] = "khong bat dau duoc bai"
            return
        if cot_moc is not None:
            cot_moc.append(time.time())
            if moc_sau is not None:
                moc_sau.wait(60)
        ans = [{"sampleId": q["sampleId"], "data": {"nhan": {"labelIds": ["a"]}}} for q in att["questions"]]
        kq["so_cau"] = len(ans)
        r, n = goi("POST", G + f"/tasks/attempts/{att['attemptId']}/submit", headers=u["h"], json={"answers": ans})
        kq["thu_lai"] += n
        kq["trang_thai"] = r.status_code if r is not None else None
        if r is not None and r.status_code == 200:
            kq["ok"] = True
        elif r is not None and n > 0 and r.status_code in (400, 404, 409):
            # lan truoc da ghi xong nhung phan hoi bi mat → lan thu lai thay "da nop": kiem lai bang CSDL (khong tin phan hoi).
            da = sql("project", f"select count(*) from attempts where id = '{att['attemptId']}' and submitted_at is not null")
            kq["ok"] = da == "1"
            kq["ghi_chu"] = f"thu lai gap {r.status_code}, DB da nop={da}: {r.text[:100]}"
        else:
            kq["ghi_chu"] = f"submit {kq['trang_thai']} {r.text[:150] if r is not None else ''}"
    except Exception as e:  # noqa: BLE001
        kq["ghi_chu"] = f"ngoai le {type(e).__name__}: {e}"


# ================================================================================================
MOC_BAT_DAU = time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())
GOC_K8S = {}   # setting da doi → tra lai trong finally
SO_BAN_DAU = {}
try:
    # ---------------------------------------------------------------------------------------------
    print("\n[0] Hien trang cum: 13 deployment san sang, probe httpGet theo hop dong")
    for s in DICH_VU:
        SO_BAN_DAU[s] = spec_ban(s)
    p = kubectl("get", "deploy", "-o", "json")
    dep = {d["metadata"]["name"]: d for d in json.loads(p.stdout)["items"]}
    kiem("co du 13 deployment", all(s in dep for s in DICH_VU), sorted(dep))
    for s in DICH_VU:
        d = dep[s]
        st = d["status"]
        kiem(f"{s}: {st.get('readyReplicas', 0)}/{d['spec']['replicas']} ban san sang (>= {MIN_BAN[s]})",
             st.get("readyReplicas", 0) >= MIN_BAN[s] and st.get("readyReplicas", 0) == d["spec"]["replicas"], st)
        c = d["spec"]["template"]["spec"]["containers"][0]
        live = (c.get("livenessProbe") or {}).get("httpGet") or {}
        ready = (c.get("readinessProbe") or {}).get("httpGet") or {}
        start = (c.get("startupProbe") or {}).get("httpGet") or {}
        cong_mong = "ops" if s == "gateway" else "http"
        kiem(f"{s}: liveness /health/live, startup /health/live, readiness /health/ready (httpGet, cong {cong_mong})",
             live.get("path") == "/health/live" and start.get("path") == "/health/live" and ready.get("path") == "/health/ready"
             and live.get("port") == cong_mong and ready.get("port") == cong_mong, c.get("readinessProbe"))
    khoi_dong_lai = {s: sum(r for _, _, r, _ in pods(s)) for s in DICH_VU}
    print("  (ghi nhan) so lan khoi dong lai cua pod luc bat dau:", {k: v for k, v in khoi_dong_lai.items() if v})

    # ---------------------------------------------------------------------------------------------
    print("\n[1] Readiness that: tat db-link → pod link NotReady (khong bi giet); bat lai → Ready")
    truoc_rs = {n: r for n, _, r, _ in pods("link")}
    DB_LINK = "datn-demo-db-link"
    da_tat_db = False
    try:
        p = subprocess.run([DOCKER, "stop", DB_LINK], capture_output=True, text=True)
        da_tat_db = p.returncode == 0
        kiem("docker stop db-link", da_tat_db, p.stderr)
        kiem("pod link chuyen NotReady (<= 90 giay)", cho(lambda: so_ban_san_sang("link") == 0, 90, 2) is not None, pods("link"))
        # Pod van song: restartCount khong tang trong luc DB mat (liveness chi kiem tien trinh, khong kiem DB)
        time.sleep(35)
        sau_rs = {n: r for n, _, r, _ in pods("link")}
        kiem("liveness van dat: pod link khong bi khoi dong lai vi DB mat (sau 35 giay)", sau_rs == truoc_rs, (truoc_rs, sau_rs))
        ep = kubectl("get", "endpoints", "link", "-o", "jsonpath={.subsets[*].addresses[*].ip}")
        kiem("Service link khong con dia chi san sang (pod NotReady bi go khoi endpoints)", ep.stdout.strip() == "", ep.stdout)
        kiem("identity van san sang day du (chi link bi anh huong)", so_ban_san_sang("identity") >= 2, pods("identity"))
        r = requests.get(G + "/me", headers=A(), timeout=20)
        kiem("API khong lien quan link van chay (GET /me 200)", r.status_code == 200, r.status_code)
    finally:
        if da_tat_db:
            p = subprocess.run([DOCKER, "start", DB_LINK], capture_output=True, text=True)
            kiem("docker start db-link", p.returncode == 0, p.stderr)
    t0 = time.time()
    kiem("bat lai db-link → ca 2 pod link Ready (<= 3 phut)", doi_san_sang("link", 2, 180) is not None, pods("link"))
    print(f"  (ghi nhan) link san sang lai sau {time.time() - t0:.0f}s")

    # ---------------------------------------------------------------------------------------------
    print("\n[2] Xoa pod project giua luc nhieu labeler nop bai song song: khong bai nao mat / nop trung")
    N = int(os.environ.get("K8S_SO_LABELER", "20"))
    biz = dang_ky(["business"], "k8s-biz")
    h.nap(biz, 20_000_000)
    labs = [dang_ky(["labeler"], f"k8s-l{i}") for i in range(N)]
    print(f"  (chuan bi xong: {N} labeler)")
    VONG = int(os.environ.get("K8S_SO_VONG", "6"))   # moi labeler lam lien tiep VONG du an → tai keo dai du de pod bi xoa GIUA luc dang nop
    for kieu, lenh_xoa in (("xoa mem (graceful)", ["delete", "pod"]), ("giet cung (--force --grace-period=0)", ["delete", "pod", "--force", "--grace-period=0"])):
        da = [tao_du_an_nop(biz, f"K8S nop {kieu[:3]} {r}", N) for r in range(VONG)]
        pids = [x[0] for x in da]
        so_cau = da[0][1]
        THONG_KE.update({"5xx": 0, "ket_noi": 0, "thu_lai": 0})
        kqs = [dict() for _ in pids]
        xong = [0]

        def chay_nhom(u, pids=pids, kqs=kqs, xong=xong):
            for pid, kq in zip(pids, kqs):
                lam_va_nop(u, pid, kq)
                with KHOA_TK:
                    xong[0] += 1

        luong = [threading.Thread(target=chay_nhom, args=(u,)) for u in labs]
        for t in luong:
            t.start()
        # Xoa pod project khi ~1/3 so luot da xong (con ~2/3 dang / sap nop)
        cho(lambda: xong[0] >= N * VONG // 3, 300, 0.1)
        pj = [n for n, r, _, d in pods("project") if r and not d]
        muc_tieu = pj[0]
        luc_xoa = xong[0]
        p = kubectl(*lenh_xoa, muc_tieu)
        print(f"  [{kieu}] xoa pod {muc_tieu} khi {luc_xoa}/{N * VONG} luot da xong: rc={p.returncode} {(p.stdout or p.stderr).strip()[:80]}")
        for t in luong:
            t.join(600)
        tong_ok = sum(1 for kq in kqs for v in kq.values() if v["ok"])
        thua = [(e, v) for kq in kqs for e, v in kq.items() if not v["ok"]]
        kiem(f"[{kieu}] moi {N * VONG} luot nop ({N} labeler x {VONG} du an) deu thanh cong (ke ca sau thu lai)", tong_ok == N * VONG, thua[:3])
        print(f"  (ghi nhan) loi 5xx gap phai: {THONG_KE['5xx']}, dut ket noi: {THONG_KE['ket_noi']}, tong so lan thu lai: {THONG_KE['thu_lai']}")
        lech = []
        for pid, kq in zip(pids, kqs):
            ok = sum(1 for v in kq.values() if v["ok"])
            nop = int(sql("project", f"select count(*) from attempts where project_id = '{pid}' and submitted_at is not null") or -1)
            rieng = int(sql("project", f"select count(distinct labeler_id) from attempts where project_id = '{pid}' and submitted_at is not null") or -1)
            tong = int(sql("project", f"select count(*) from attempts where project_id = '{pid}'") or -1)
            ann = int(sql("project", f"select count(*) from annotations where project_id = '{pid}'") or -1)
            if not (nop == ok == rieng == tong and ann == nop * so_cau):
                lech.append({"pid": pid, "ok": ok, "da_nop": nop, "nguoi_rieng": rieng, "tong_bai": tong, "annotations": ann})
        kiem(f"[{kieu}] DB moi du an: bai da nop = luot thanh cong, khong labeler nao nop trung, du {so_cau} cau tra loi / bai (khong mat, khong trung)", not lech, lech[:3])
        kiem(f"[{kieu}] pod project moi len thay the, du >= 2 ban Ready", doi_san_sang("project", 2, 240) is not None, pods("project"))
        kiem(f"[{kieu}] bai nop di het qua outbox (project)", cho(lambda: sql("project", "select count(*) from outbox where published_at is null") == "0", 90, 2) is not None)

    # ---------------------------------------------------------------------------------------------
    print("\n[3] rollout restart lan luot project, gateway, identity, ledger trong luc co tai doc + ghi → 0 loi 5xx")
    biz2 = dang_ky(["business"], "k8s-roll-biz")
    h.nap(biz2, 5_000_000)
    pid_doc, _ = tao_du_an_nop(biz2, "K8S doc", 3)
    pid_nhap, _ = tao_du_an(biz2, "K8S ghi", {"x": "mau ghi"}, 1, 1, 10000)   # du an nhap: owner PATCH duoc
    lab_doc = dang_ky(["labeler"], "k8s-roll-lab")
    so_du_dau = vi(biz2)["businessAvailableVnd"]
    dung = threading.Event()
    DEM = {"ok": 0, "5xx": 0, "ket_noi": 0, "4xx": [], "nap_ok": 0, "nap_loi": []}
    KH = threading.Lock()
    DUONG_DOC = [(lab_doc["h"], "/me"), (biz2["h"], "/ledger/me/balance"), (lab_doc["h"], f"/projects/{pid_doc}"),
                 (lab_doc["h"], "/projects/feed"), (biz2["h"], f"/projects/{pid_nhap}")]

    def ghi_5xx(r, nhan):
        """Bang chung cho moi 5xx (goi khi da giu KH): gio, method + duong, ma, correlation id (tra trong lich su request / log gateway)."""
        DEM.setdefault("chi_tiet_5xx", []).append((time.strftime("%H:%M:%S"), nhan, r.request.method, r.request.path_url, r.status_code,
                                                   r.headers.get("X-Correlation-Id", ""), r.text[:120]))

    def doc(i):
        k = i
        while not dung.is_set():
            hd, d = DUONG_DOC[k % len(DUONG_DOC)]
            k += 1
            try:
                r = requests.get(G + d, headers=hd, timeout=30)
                with KH:
                    if r.status_code >= 500:
                        DEM["5xx"] += 1
                        ghi_5xx(r, d)
                    elif r.status_code >= 400:
                        DEM["4xx"].append((d, r.status_code))
                    else:
                        DEM["ok"] += 1
            except requests.RequestException as e:
                with KH:
                    DEM["ket_noi"] += 1
                    DEM.setdefault("chi_tiet_ket_noi", []).append((time.strftime("%H:%M:%S"), d, f"{type(e).__name__}: {str(e)[:160]}"))
            time.sleep(0.05)

    def ghi(i):
        n = 0
        while not dung.is_set():
            n += 1
            try:
                if i == 0:   # project: owner sua mo ta du an nhap
                    r = requests.patch(G + f"/projects/{pid_nhap}", headers=biz2["h"], json={"info": {"description": f"mo ta {n}"}}, timeout=30)
                elif i == 1:  # identity: labeler sua ho so
                    r = requests.put(G + "/me/profile", headers=lab_doc["h"], json={"displayName": "k8s-roll", "bio": f"b{n}"}, timeout=30)
                else:         # payment → ledger: nap tien (Idempotency-Key co dinh cho moi lan, thu lai cung khoa)
                    khoa = "k8s-" + uuid.uuid4().hex
                    r = requests.post(G + "/payments/deposits/manual", headers=dict(biz2["h"], **{"Idempotency-Key": khoa}), json={"amountVnd": 10000}, timeout=30)
                    if r.status_code < 300:
                        it = r.json()["intentId"]
                        r = requests.post(G + f"/payments/deposits/{it}/transferred", headers=biz2["h"], timeout=30)
                        if r.status_code < 300 and r.json().get("status") == "awaitingApproval":
                            # tren han muc tu duyet: admin doi chieu sao ke roi duyet (nhu nap_chuyen_khoan)
                            r = requests.post(G + f"/payments/admin/deposits/{it}/approve", headers=A(), json={"bankTxnRef": "E2E-" + uuid.uuid4().hex[:20]}, timeout=30)
                        if r.status_code < 300:
                            with KH:
                                DEM["nap_ok"] += 1
                        elif r.status_code < 500:
                            with KH:
                                DEM["nap_loi"].append(("transferred", r.status_code, r.text[:80]))
                with KH:
                    if r.status_code >= 500:
                        DEM["5xx"] += 1
                        ghi_5xx(r, f"ghi{i}")
                    elif r.status_code >= 400:
                        DEM["4xx"].append((f"ghi{i}", r.status_code))
                    else:
                        DEM["ok"] += 1
            except requests.RequestException as e:
                with KH:
                    DEM["ket_noi"] += 1
                    DEM.setdefault("chi_tiet_ket_noi", []).append((time.strftime("%H:%M:%S"), f"ghi{i}", f"{type(e).__name__}: {str(e)[:160]}"))
            time.sleep(0.6)

    luong = [threading.Thread(target=doc, args=(i,), daemon=True) for i in range(6)] + [threading.Thread(target=ghi, args=(i,), daemon=True) for i in range(3)]
    for t in luong:
        t.start()
    time.sleep(8)
    kiem("truoc rollout: tai doc + ghi chay sach (co request thanh cong, 0 loi)", DEM["ok"] > 20 and DEM["5xx"] == 0 and DEM["ket_noi"] == 0, DEM)
    for s in ("project", "gateway", "identity", "ledger"):
        with KH:
            a5, ak, a4, ao = DEM["5xx"], DEM["ket_noi"], len(DEM["4xx"]), DEM["ok"]
        t0 = time.time()
        p = kubectl("rollout", "restart", f"deploy/{s}")
        r = ap_k8s.cho_san_sang(s, 600)
        time.sleep(10)   # tiep tuc tai them mot luc sau khi xong
        with KH:
            b5, bk, b4, bo = DEM["5xx"], DEM["ket_noi"], len(DEM["4xx"]), DEM["ok"]
        kiem(f"rollout restart {s} xong ({time.time() - t0:.0f}s, rc={r.returncode})", p.returncode == 0 and r.returncode == 0, (p.stderr, r.stdout[-200:], r.stderr))
        kiem(f"{s}: 0 loi 5xx va 0 dut ket noi trong luc cuon chieu ({bo - ao} request thanh cong)", b5 - a5 == 0 and bk - ak == 0 and bo - ao > 30,
             {"5xx": b5 - a5, "ket_noi": bk - ak, "ok": bo - ao})
        kiem(f"{s}: khong co loi 4xx la trong luc cuon chieu", b4 - a4 == 0, DEM["4xx"][a4:b4][:5])
    dung.set()
    for t in luong:
        t.join(40)
    kiem("tong ket tai: 0 loi 5xx, 0 dut ket noi", DEM["5xx"] == 0 and DEM["ket_noi"] == 0, DEM)
    time.sleep(40)   # Filebeat gom log cua pod vua tat
    loi_tat = tat_pod_khong_sach(MOC_BAT_DAU)
    kiem("pod tat gon khi nhan SIGTERM (khong co 'Unhandled exception' trong log pod tu dau bo nay)", not loi_tat,
         f"{loi_tat} — xem GhiRequestKafka.Dispose (shared/request-log/GhiRequestKafka.cs:194): Flush tren handle da huy → ObjectDisposedException")
    # Tien nap: moi lan nap thanh cong dung 1 lan (khong mat khong trung) sau khi ledger xu ly het
    mong = so_du_dau + DEM["nap_ok"] * 10000
    kiem(f"so du nguoi thue = so du dau + {DEM['nap_ok']} lan nap x 10.000 (khong mat / khong cong doi qua rollout)",
         cho(lambda: vi(biz2)["businessAvailableVnd"] == mong, 90, 2) is not None, (vi(biz2)["businessAvailableVnd"], mong, DEM["nap_loi"][:3]))
    rec = requests.get(G + "/ledger/admin/reconciliation", headers=A()).json()
    kiem("doi soat so cai lanh sau rollout", rec.get("healthy") is True, rec)
    for s in DICH_VU:
        kiem(f"{s}: du ban Ready sau rollout", so_ban_san_sang(s) >= MIN_BAN[s], pods(s))

    # ---------------------------------------------------------------------------------------------
    print("\n[4] HPA: tao tai len gateway / project (k6 trong docker) → so ban tang; het tai → giam")
    k6 = subprocess.run([DOCKER, "image", "inspect", "grafana/k6:0.54.0"], capture_output=True)
    kiem("co image grafana/k6 (docker) de tao tai", k6.returncode == 0)
    # Sau cac lan rollout / khoi dong, CPU luc khoi dong co the da day HPA len; doi ve toi thieu theo behavior scaleDown cua chart
    # (on dinh hoa 120 giay, moi 60 giay bot 1 ban → toi da ~ 4 phut), roi moi bat dau do.
    cho(lambda: all((hpa_trang_thai(s) or {}).get("hien_tai") == 2 for s in HPA_DV), 600, 10)
    for s in HPA_DV:
        kiem(f"{s}: co HPA, ban dau o muc toi thieu", (hpa_trang_thai(s) or {}).get("hien_tai") == 2, hpa_trang_thai(s))
    HAN_TAI = int(os.environ.get("K8S_HPA_GIAY", "210"))
    VUS = int(os.environ.get("K8S_HPA_VUS", "60"))
    SCRIPT = """
import http from 'k6/http';
export const options = { vus: Number(__ENV.VUS), duration: __ENV.DUR + 's', discardResponseBodies: true };
export default function () {
  const h = { headers: { Authorization: 'Bearer ' + __ENV.TOKEN } };
  http.batch([['GET', __ENV.BASE + '/projects/feed', null, h], ['GET', __ENV.BASE + '/projects/' + __ENV.PID, null, h],
              ['GET', __ENV.BASE + '/me', null, h], ['GET', __ENV.BASE + '/projects/market', null, h]]);
}
export function handleSummary(d) {
  const v = d.metrics.http_req_duration.values;
  return { stdout: 'K6JSON ' + JSON.stringify({ p95: v['p(95)'], p50: v['med'], rps: d.metrics.http_reqs.values.rate,
    loi: d.metrics.http_req_failed.values.rate, n: d.metrics.http_reqs.values.count }) + '\\n' };
}
"""
    DO_LUONG = {}   # moc thoi gian → mau do (xem ben duoi)
    pha = {"v": "truoc"}
    do_p95 = {"truoc": [], "trong": [], "sau": []}
    do_dung = threading.Event()

    def do_do():
        lab = hdr(login_raw(lab_doc["email"]).json()["accessToken"])
        while not do_dung.is_set():
            t0 = time.time()
            try:
                r = requests.get(G + "/projects/feed", headers=lab, timeout=60)
                if r.status_code == 200:
                    do_p95[pha["v"]].append((time.time() - t0) * 1000)
            except requests.RequestException:
                pass
            time.sleep(0.25)

    def mau(nhan, t0):
        kq = {"t": round(time.time() - t0), "nhan": nhan}
        for s in ("gateway", "project", "reco"):
            tong, n = top_cpu(s)
            st = hpa_trang_thai(s) or {}
            kq[s] = {"ban": spec_ban(s), "san_sang": so_ban_san_sang(s), "cpu_m": tong, "hpa_cpu%": st.get("cpu_pct")}
        return kq

    def p95(v):
        if not v:
            return None
        v = sorted(v)
        return round(v[min(len(v) - 1, int(0.95 * len(v)))])

    tok = login_raw(lab_doc["email"]).json()["accessToken"]
    luong_do = threading.Thread(target=do_do, daemon=True)
    luong_do.start()
    t_bd = time.time()
    time.sleep(25)
    truoc = mau("truoc tai", t_bd)
    print("  (truoc tai)", json.dumps(truoc))
    pha["v"] = "trong"
    file_k6 = os.path.join(os.path.dirname(os.path.abspath(__file__)), "ket-qua", "k6_hpa.js")
    with open(file_k6, "w", encoding="utf-8") as f:
        f.write(SCRIPT)
    # Script gan vao container bang -v (khong dung stdin: tren Windows `docker run -i` khong thoat khi k6 xong).
    # stdout ra FILE (khong PIPE): neu khong ai doc, pipe day thi k6 bi treo o dong tien do.
    k6_out = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "ket-qua", "k6_hpa.out"), "wb")
    tien = subprocess.Popen([DOCKER, "run", "--rm", "--network", MANG_COMPOSE, "-v", file_k6.replace("\\", "/") + ":/k6.js:ro", "-e", f"VUS={VUS}", "-e", f"DUR={HAN_TAI}",
                             "-e", f"TOKEN={tok}", "-e", f"PID={pid_doc}", "-e", f"BASE={URL_NODE}", "grafana/k6:0.54.0", "run", "--quiet", "--no-color", "/k6.js"],
                            stdout=k6_out, stderr=subprocess.STDOUT)
    luot_do, dinh = [], {}
    t_tai = time.time()
    tang_dau = {}
    while tien.poll() is None and time.time() - t_tai < HAN_TAI + 120:
        time.sleep(15)
        m = mau("trong tai", t_bd)
        luot_do.append(m)
        print("  (trong tai)", json.dumps(m))
        for s in ("gateway", "project", "reco"):
            dinh[s] = max(dinh.get(s, 0), m[s]["ban"])
            if s not in tang_dau and m[s]["ban"] > MIN_BAN[s]:
                tang_dau[s] = round(time.time() - t_tai)
    if tien.poll() is None:
        tien.kill()
    k6_out.close()
    with open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "ket-qua", "k6_hpa.out"), encoding="utf-8", errors="replace") as f:
        out = f.read()
    k6j = None
    for dong in out.splitlines():
        if dong.startswith("K6JSON "):
            k6j = json.loads(dong[7:])
    kiem("k6 chay xong va tra tong ket", k6j is not None, out[-400:])
    if k6j:
        print(f"  (k6) {k6j['n']:.0f} request, {k6j['rps']:.0f} req/s, p50 {k6j['p50']:.0f} ms, p95 {k6j['p95']:.0f} ms, ti le loi {k6j['loi'] * 100:.2f}%")
        kiem("k6: ti le request loi < 1%", k6j["loi"] < 0.01, k6j)
    print(f"  (so ban cao nhat) {dinh}; thoi diem bat dau tang (giay ke tu luc co tai): {tang_dau}")
    kiem("HPA: it nhat MOT trong gateway / project tang so ban khi co tai", any(dinh.get(s, 0) > 2 for s in ("gateway", "project")), dinh)
    kiem("HPA: so ban khong vuot maxReplicas 4", all(v <= 4 for v in dinh.values()), dinh)
    pha["v"] = "sau"
    t_het = time.time()
    # Het tai: giam theo behavior HPA (on dinh hoa 120 giay, moi 60 giay bot 1 ban) → toi da ~ 4-5 phut
    ve_min = {}
    while time.time() - t_het < 420 and len(ve_min) < len([s for s in ("gateway", "project") if dinh.get(s, 0) > 2]):
        time.sleep(15)
        m = mau("sau tai", t_bd)
        print("  (sau tai)", json.dumps(m))
        for s in ("gateway", "project"):
            if dinh.get(s, 0) > 2 and s not in ve_min and m[s]["ban"] <= 2:
                ve_min[s] = round(time.time() - t_het)
    do_dung.set()
    luong_do.join(20)
    for s in ("gateway", "project"):
        if dinh.get(s, 0) > 2:
            kiem(f"HPA: {s} giam ve 2 ban khi het tai (<= 7 phut): {ve_min.get(s)}s", s in ve_min, mau("cuoi", t_bd)[s])
    print(f"  (p95 do tu client, /projects/feed, ms) truoc={p95(do_p95['truoc'])} (n={len(do_p95['truoc'])}), "
          f"trong tai={p95(do_p95['trong'])} (n={len(do_p95['trong'])}), sau tai={p95(do_p95['sau'])} (n={len(do_p95['sau'])})")
    kiem("sau khi het tai moi service van Ready", all(so_ban_san_sang(s) >= MIN_BAN[s] for s in DICH_VU), {s: so_ban_san_sang(s) for s in DICH_VU})

    # ---------------------------------------------------------------------------------------------
    print("\n[5a] IP that qua ingress: hai 'khach' khac X-Forwarded-For → gioi han dang nhap 20 / phut tinh RIENG tung khach")
    lam_moi_token(biz)   # token cua nguoi thue tao o dau bo da het han
    han_cu = requests.get(G + "/admin/settings/gateway.rate_limit_auth_per_minute", headers=A()).json()["value"]
    GOC_K8S["gateway.rate_limit_auth_per_minute"] = han_cu
    requests.put(G + "/admin/settings/gateway.rate_limit_auth_per_minute", headers=A(), json={"value": 20, "reason": "e2e k8s: kiem IP that"}).raise_for_status()
    time.sleep(10)   # settings.reload_interval 5s + chu ky nap cua gateway

    def dang_nhap_nhieu(ip, so=25):
        ma = []
        for i in range(so):
            r = requests.post(G + "/auth/login", headers={"X-Forwarded-For": ip}, json={"email": f"khong-co-{i}@crowd.local", "password": "sai"}, timeout=20)
            ma.append(r.status_code)
        return ma

    a = dang_nhap_nhieu("198.51.100.10")
    b = dang_nhap_nhieu("198.51.100.20", 20)
    kiem("khach A (198.51.100.10): 25 lan dang nhap sai → dau tien 401, sau ~20 lan bi 429", a[0] == 401 and 429 in a and a.index(429) >= 15 and a[-1] == 429,
         a)
    kiem("khach B (198.51.100.20) ngay sau khi A bi chan: 20 lan dau van 401 (khong bi chung bo dem voi A)", all(x == 401 for x in b), b)
    r429 = requests.post(G + "/auth/login", headers={"X-Forwarded-For": "198.51.100.10"}, json={"email": "x@crowd.local", "password": "sai"})
    kiem("429: ma qua_nhieu_yeu_cau, co Retry-After", r429.status_code == 429 and r429.json().get("code") == "qua_nhieu_yeu_cau" and "Retry-After" in r429.headers, (r429.status_code, r429.text[:200]))
    kiem("429: thong bao tieng Viet CO DAU (chu nguoi dung thay)", r429.json().get("detail", "") == "Gửi quá nhiều yêu cầu — thử lại sau ít giây.", r429.text[:200])
    # IP duoc chuyen toi service sau gateway: client_ip cua bai lam khac nhau theo khach
    pid_ip, _ = tao_du_an_nop(biz, "K8S IP", 3)
    ip_labs = [dang_ky(["labeler"], f"k8s-ip{i}") for i in range(3)]
    ips = {}
    for u, ip in zip(ip_labs, ("198.51.100.31", "198.51.100.32", None)):
        hd = dict(u["h"], **({"X-Forwarded-For": ip} if ip else {}))
        requests.post(G + f"/projects/{pid_ip}/join", headers=hd)
        r = cho(lambda: (lambda x: x if x.status_code in (200, 201) else None)(requests.post(G + f"/tasks/projects/{pid_ip}/attempt", headers=hd)), 20, 0.5)
        if r:
            ans = [{"sampleId": q["sampleId"], "data": {"nhan": {"labelIds": ["a"]}}} for q in r.json()["questions"]]
            requests.post(G + f"/tasks/attempts/{r.json()['attemptId']}/submit", headers=hd, json={"answers": ans})
        ips[u["id"]] = sql("project", f"select coalesce(client_ip,'') from attempts where project_id='{pid_ip}' and labeler_id='{u['id']}'")
    gia_tri = list(ips.values())
    kiem("project nhan IP rieng cho tung khach (2 khach XFF khac nhau → 2 gia tri client_ip khac nhau, khac khach khong XFF)",
         len(set(gia_tri)) == 3 and all(gia_tri), gia_tri)
    kiem("client_ip ghi o project = dung IP khach khai (XFF) — khong phai IP cau noi docker / pod ingress",
         gia_tri[:2] == ["198.51.100.31", "198.51.100.32"], gia_tri)
    kiem("khach khong co XFF: client_ip la IP nguon that cua ket noi (khong rong)", gia_tri[2] != "", gia_tri)
    requests.put(G + "/admin/settings/gateway.rate_limit_auth_per_minute", headers=A(), json={"value": han_cu, "reason": "e2e k8s: tra lai"})
    GOC_K8S.pop("gateway.rate_limit_auth_per_minute", None)
    time.sleep(7)

    # ---------------------------------------------------------------------------------------------
    print("\n[5b] Thu hoi phien: doi mat khau → token cu bi tu choi (401) o MOI pod gateway, ke ca pod vua len")
    nguoi = dang_ky(["labeler"], "k8s-thuhoi")
    gw = [n for n, r, _, d in pods("gateway") if r and not d]
    kiem("co >= 2 pod gateway Ready", len(gw) >= 2, gw)
    cu = nguoi["h"]
    cac = []
    for pod in gw:
        c = ChuyenCong(pod, 8080)
        c.__enter__()
        cac.append(c)
    try:
        for c in cac:
            r = requests.get(c.url + "/me", headers=cu, timeout=20)
            kiem(f"truoc khi doi mat khau: token hop le qua pod {c.pod}", r.status_code == 200, r.status_code)
        r = requests.post(G + "/me/password", headers=cu, json={"currentPassword": "Matkhau@123", "newPassword": "MatKhau@456new"})
        kiem("doi mat khau thanh cong", r.status_code in (200, 204), (r.status_code, r.text[:100]))
        moi = {"Authorization": "Bearer " + r.json()["accessToken"]} if r.status_code == 200 and "accessToken" in r.text else None
        for c in cac:
            ma = cho(lambda c=c: (lambda x: x if x == 401 else None)(requests.get(c.url + "/me", headers=cu, timeout=20).status_code), 15, 0.5)
            kiem(f"sau khi doi mat khau: token cu bi 401 qua pod {c.pod}", ma == 401, requests.get(c.url + "/me", headers=cu, timeout=20).status_code)
            if moi:
                kiem(f"token moi van dung duoc qua pod {c.pod}", requests.get(c.url + "/me", headers=moi, timeout=20).status_code == 200)
    finally:
        for c in cac:
            c.__exit__()
    # pod gateway vua len: xoa mot pod, cho pod thay the Ready, token cu van phai 401
    cu_pod = gw[0]
    kubectl("delete", "pod", cu_pod)
    doi_san_sang("gateway", 2, 240)
    moi_pod = [n for n, r, _, d in pods("gateway") if r and not d and n not in gw]
    kiem("co pod gateway moi thay the pod da xoa", len(moi_pod) >= 1, (moi_pod, gw))
    if moi_pod:
        with ChuyenCong(moi_pod[0], 8080) as c:
            kiem("pod gateway vua len: token da thu hoi van bi 401 (da nap moc thu hoi truoc khi Ready)",
                 requests.get(c.url + "/me", headers=cu, timeout=20).status_code == 401, requests.get(c.url + "/me", headers=cu, timeout=20).status_code)

    # ---------------------------------------------------------------------------------------------
    print("\n[5c] gRPC: project goi identity qua ClusterIP — quan sat phan bo theo pod dich (khong ep dung / sai)")

    def dem_grpc(svc, cong):
        """Tong so request gRPC moi pod `svc` da nhan (so lieu http_server_request_duration_seconds_count, duong dan gRPC)."""
        kq = {}
        for n, r, _, d in pods(svc):
            p = kubectl("get", "--raw", f"/api/v1/namespaces/datn/pods/{n}:{cong}/proxy/metrics")
            tong = 0
            for dong in p.stdout.splitlines():
                if dong.startswith("http_server_request_duration_seconds_count") and ("grpc" in dong.lower() or "rpc_service" in dong.lower() or "/crowd." in dong):
                    try:
                        tong += float(dong.rsplit(" ", 1)[1])
                    except ValueError:
                        pass
            kq[n] = tong
        return kq

    lam_moi_token(biz)
    truoc_g = dem_grpc("identity", 8101)
    pid_g, _ = tao_du_an_nop(biz, "K8S grpc", 12)
    gl = [dang_ky(["labeler"], f"k8s-g{i}") for i in range(12)]
    kq_g = {}
    luong = [threading.Thread(target=lam_va_nop, args=(u, pid_g, kq_g)) for u in gl]
    for t in luong:
        t.start()
    for t in luong:
        t.join(120)
    kiem("12 labeler mo + nop bai (project goi identity / quality qua gRPC) deu thanh cong", all(v["ok"] for v in kq_g.values()) and len(kq_g) == 12,
         [v for v in kq_g.values() if not v["ok"]][:2])
    sau_g = dem_grpc("identity", 8101)
    delta = {n: round(sau_g.get(n, 0) - truoc_g.get(n, 0)) for n in sau_g}
    print(f"  (quan sat) so request gRPC moi pod identity nhan them (duong dan gRPC trong so lieu): {delta}")
    tong_g = sum(delta.values())
    if tong_g > 0:
        lon = max(delta.values()) / tong_g
        print(f"  (quan sat) pod nhan nhieu nhat chiem {lon * 100:.0f}% — "
              + ("gRPC DON mot pod (ClusterIP + ket noi HTTP/2 dai, dung nhu docs/kiem-nhieu-ban.md 3.12)" if lon > 0.9 and len(delta) > 1 else "co chia tai giua cac pod"))
        kiem("so lieu gRPC cua identity doc duoc (>0 request)", True)
    else:
        print("  (quan sat) so lieu gRPC khong tach rieng duoc theo ten metric; bo qua phan bo")

    # ---------------------------------------------------------------------------------------------
    print("\n[5d] So ket noi Postgres theo so ban hien tai (pg_stat_activity) so voi max_connections")
    tong_toan = {}
    for db in ("identity", "project", "ledger", "payment", "link", "gate", "quality", "admin", "notification", "reco"):
        kq = subprocess.run([DOCKER, "exec", f"datn-demo-db-{db}", "psql", "-U", f"{db}_user", "-d", f"{db}_db", "-tAc",
                             f"select usename || ':' || count(*) from pg_stat_activity where datname = '{db}_db' group by usename union all select 'max:' || setting from pg_settings where name = 'max_connections'"],
                            capture_output=True, text=True).stdout.split()
        mx = int([x for x in kq if x.startswith("max:")][0][4:])
        dem = {x.split(":")[0]: int(x.split(":")[1]) for x in kq if not x.startswith("max:")}
        tong_toan[db] = (sum(dem.values()), mx)
        print(f"  {db:13s} {sum(dem.values()):3d} / {mx} ket noi  {dem}")
        kiem(f"{db}: ket noi {sum(dem.values())} < 85% max_connections ({mx})", sum(dem.values()) < 0.85 * mx, dem)

    # ---------------------------------------------------------------------------------------------
    print("\n[5e] Hai ban admin: doi setting o ban A → ban B thay gia tri moi trong chu ky nap lai")
    ad = [n for n, r, _, d in pods("admin") if r and not d]
    kiem("co >= 2 pod admin Ready", len(ad) >= 2, ad)
    KEY = "ops.dlq_alert_threshold"
    cu_v = requests.get(G + f"/admin/settings/{KEY}", headers=A()).json()["value"]
    chu_ky = float(requests.get(G + "/admin/settings/settings.reload_interval", headers=A()).json()["value"])
    GOC_K8S[KEY] = cu_v
    if len(ad) >= 2:
        with ChuyenCong(ad[0], 8111) as PA, ChuyenCong(ad[1], 8111) as PB:
            moi_v = 7 if cu_v != 7 else 8
            for ten, c in (("A", PA), ("B", PB)):
                kiem(f"ban {ten}: doc duoc setting truoc khi doi = {cu_v}", requests.get(c.url + f"/admin/settings/{KEY}", headers=A(), timeout=20).json().get("value") == cu_v)
            r = requests.put(PA.url + f"/admin/settings/{KEY}", headers=A(), json={"value": moi_v, "reason": "e2e k8s: hai ban admin"}, timeout=20)
            kiem("doi setting qua ban A (PUT)", r.status_code == 200, (r.status_code, r.text[:150]))
            kiem("ban A thay gia tri moi ngay", requests.get(PA.url + f"/admin/settings/{KEY}", headers=A(), timeout=20).json().get("value") == moi_v)
            t0 = time.time()
            thay = cho(lambda: requests.get(PB.url + f"/admin/settings/{KEY}", headers=A(), timeout=20).json().get("value") == moi_v, chu_ky * 2 + 10, 0.5)
            kiem(f"ban B thay gia tri moi trong chu ky nap lai ({chu_ky:.0f}s; thuc te {time.time() - t0:.1f}s)", thay is not None,
                 requests.get(PB.url + f"/admin/settings/{KEY}", headers=A(), timeout=20).text[:150])
            r = requests.put(PB.url + f"/admin/settings/{KEY}", headers=A(), json={"value": cu_v, "reason": "e2e k8s: tra lai"}, timeout=20)
            kiem("tra setting ve gia tri cu qua ban B", r.status_code == 200, r.text[:150])
            GOC_K8S.pop(KEY, None)
            kiem("ban A thay gia tri tra lai trong chu ky nap lai", cho(lambda: requests.get(PA.url + f"/admin/settings/{KEY}", headers=A(), timeout=20).json().get("value") == cu_v,
                                                                       chu_ky * 2 + 10, 0.5) is not None)
except Exception:  # noqa: BLE001
    import traceback
    traceback.print_exc()
    KQ["fail"] += 1
    KQ["loi"].append("NGOAI LE: xem Traceback o tren")
finally:
    print("\n[x] Tra lai trang thai")
    for key, v in GOC_K8S.items():
        r = requests.put(G + f"/admin/settings/{key}", headers=A(), json={"value": v, "reason": "e2e k8s: tra lai"})
        print("  tra", key, "=", v, r.status_code)
    for key, v in GOC.items():
        requests.put(G + f"/admin/settings/{key}", headers=A(), json={"value": v, "reason": "e2e k8s: tra lai han muc"})
    for s in DICH_VU:
        con = spec_ban(s)
        if con == 0:
            kubectl("scale", f"deploy/{s}", f"--replicas={MIN_BAN[s]}")
    print(f"\nKET QUA: {KQ['pass']} pass, {KQ['fail']} fail")
    for x in KQ["loi"]:
        print("   - FAIL:", x)
    sys.exit(1 if KQ["fail"] else 0)
