"""Helper dung chung cua cac bo E2E Kafka cua cong link (kien truc 3.75: click.validated + gate.solved di bang Kafka).

Khong phai mot bo test (khong chay rieng). Cung cap:
  - doc / ghi Kafka qua cac cong cu trong container kafka (khong can thu vien Kafka cho Python);
  - dung du an cong link + nguoi chia se + link, vuot link that (qua gate), dem tien / nhan da ghi;
  - docker compose stop / start dich vu (bo pha hoai), Redis cua gate, Mailpit.
Dung lai helper cua tro_giup (dang ky, nap tien, publish + duyet, setting...) — khong viet lai.
"""
import hashlib
import json
import os
import re
import subprocess
import sys
import time
import uuid
from datetime import datetime, timezone

import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from tro_giup import *  # noqa: E402,F401,F403
from moi_truong import GOC_REPO, ok_lien_tiep, INTERNAL_KEY, MAILPIT, TIEN_TO_CONTAINER, URL_GATE  # noqa: E402,F401

DEMO = os.environ.get("E2E_PROFILE", "dev").lower() == "demo"
GATE = URL_GATE
TS = "XXXX.DUMMY.TOKEN.XXXX"          # token dummy cua khoa test Turnstile (luon dat)

KAFKA = TIEN_TO_CONTAINER + "kafka"
REDIS_GATE = TIEN_TO_CONTAINER + "redis-gate"
BIN = "/opt/kafka/bin/"
BROKER = "localhost:9092"             # dia chi trong chinh container kafka
TOPIC_CLICK = "gate.click-validated"
TOPIC_NHAN = "gate.solved"
NHOM_LEDGER = "ledger-svc.click-validated"
NHOM_PROJECT = "project-svc.gate-solved"
NS_EVENT = uuid.UUID("7f0a6c1e-3b52-4d8f-9a47-1c5e2d9b8a30")   # GateKafka.NamespaceEvent (shared/contracts/Gate/GateKafka.cs)


# ---------------------------------------------------------------- id tat dinh (UuidV5 cua contracts)
def uuid_v5_net(ns, ten):
    """Giong UuidV5.Tao (C#): SHA-256(ns.ToByteArray() + utf8(ten)) cat 16 byte, dat version 5 / variant RFC 4122."""
    g = bytearray(hashlib.sha256(ns.bytes_le + ten.encode("utf-8")).digest()[:16])
    g[7] = (g[7] & 0x0F) | 0x50
    g[8] = (g[8] & 0x3F) | 0x80
    return uuid.UUID(bytes_le=bytes(g))


def event_id_tat_dinh(click_id, event_type):
    """GateKafka.EventIdTatDinh: cung (click_id, loai event) → cung eventId."""
    return str(uuid_v5_net(NS_EVENT, f"{str(click_id).lower()}|{event_type}"))


def phong_bi(loai, version, payload, event_id=None, correlation_id=None):
    """Envelope event (CrowdJson: camelCase) do cong link 'gate-svc' phat. Dung dung truong hop dong (khong du truong nao)."""
    return {
        "eventId": event_id or str(uuid.uuid4()), "eventType": loai, "version": version,
        "occurredAt": datetime.now(timezone.utc).isoformat(), "producer": "gate-svc",
        "correlationId": correlation_id or str(uuid.uuid4()), "causationId": None, "actor": None, "payload": payload,
    }


def click_validated(click_id, link_id, sharer_id, project_id, nhan=2, sharer_vnd=2000, nen_tang_vnd=600):
    return {"clickId": str(click_id), "linkId": str(link_id), "sharerId": str(sharer_id), "projectId": str(project_id),
            "labelCount": nhan, "sharerAmountVnd": sharer_vnd, "platformAmountVnd": nen_tang_vnd,
            "validatedAt": datetime.now(timezone.utc).isoformat()}


def dong_json(d):
    """JSON mot dong, ASCII (an toan khi dua qua console producer; khong chua '|' hay xuong dong)."""
    return json.dumps(d, separators=(",", ":"))


# ---------------------------------------------------------------- Kafka qua container
def kafka_exec(args, input_text=None, timeout=120):
    chung = dict(capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=timeout)
    if input_text is None:
        return subprocess.run(["docker", "exec", KAFKA] + list(args), stdin=subprocess.DEVNULL, **chung)
    return subprocess.run(["docker", "exec", "-i", KAFKA] + list(args), input=input_text, **chung)


def gui_kafka(topic, khoa, noi_dung):
    """Ghi MOT ban ghi (khoa, noi dung) vao topic bang console producer (khong header). noi_dung: mot dong."""
    assert "|" not in khoa and "|" not in noi_dung and "\n" not in noi_dung, (khoa, noi_dung)
    kafka_gui(topic, khoa, noi_dung)     # tro_giup.kafka_gui (console producer trong container kafka)


def doc_topic(topic, giay=8):
    """Doc TOAN BO topic tu dau (dung khi het ban ghi `giay` giay). Tra [{partition, offset, headers, key, value}]."""
    r = kafka_exec([BIN + "kafka-console-consumer.sh", "--bootstrap-server", BROKER, "--topic", topic, "--from-beginning",
                    "--timeout-ms", str(giay * 1000), "--property", "print.partition=true", "--property", "print.offset=true",
                    "--property", "print.headers=true", "--property", "print.key=true"], timeout=giay + 90)
    ket = []
    for dong in r.stdout.splitlines():
        m = re.match(r"^Partition:(\d+)\tOffset:(\d+)\t(.*)$", dong)
        if m:
            # Phan con lai = headers \t key \t value; header (vd dlt-ly-do) co the chua dau tab → lay key / value tu CUOI.
            p = m.group(3).split("\t")
            if len(p) >= 3:
                ket.append({"partition": int(m.group(1)), "offset": int(m.group(2)),
                            "headers": "\t".join(p[:-2]), "key": p[-2], "value": p[-1]})
        elif ket:
            ket[-1]["value"] += "\n" + dong     # gia tri / header co xuong dong
    return ket


def header(ban, ten):
    """Gia tri header `ten` cua mot ban ghi doc tu doc_topic (None neu khong co). Header dang 'k1:v1,k2:v2'."""
    m = re.search(r"(?:^|,)" + re.escape(ten) + r":([^,]*)", ban["headers"])
    return m.group(1) if m else None


def tong_ban_ghi(topic):
    """Tong offset cuoi cac phan vung = tong so ban ghi da ghi vao topic tu truoc toi gio (chi tang)."""
    r = kafka_exec([BIN + "kafka-get-offsets.sh", "--bootstrap-server", BROKER, "--topic", topic])
    tong = 0
    for dong in r.stdout.splitlines():
        p = dong.strip().split(":")
        if len(p) == 3 and p[2].isdigit():
            tong += int(p[2])
    return tong


def so_phan_vung(topic):
    r = kafka_exec([BIN + "kafka-topics.sh", "--bootstrap-server", BROKER, "--describe", "--topic", topic])
    m = re.search(r"PartitionCount:\s*(\d+)", r.stdout)
    return int(m.group(1)) if m else None


def lag_nhom(nhom, topic):
    """Tong lag cua nhom doc topic (cac phan vung da co offset da commit). None = chua doc duoc / nhom chua co offset."""
    r = kafka_exec([BIN + "kafka-consumer-groups.sh", "--bootstrap-server", BROKER, "--describe", "--group", nhom])
    tong = None
    for dong in r.stdout.splitlines():
        c = dong.split()
        if len(c) >= 6 and c[1] == topic and c[5].isdigit():
            tong = (tong or 0) + int(c[5])
    return tong


# ---------------------------------------------------------------- Redis cua gate, docker compose, Mailpit
def redis(*lenh):
    r = subprocess.run(["docker", "exec", REDIS_GATE, "redis-cli"] + list(lenh), capture_output=True, text=True, encoding="utf-8", errors="replace")
    return r.stdout.strip()


def do_dai_dead():
    """So muc de rieng o gate:events:dead (stream hoac list tuy cai dat)."""
    kieu = redis("type", "gate:events:dead")
    if kieu == "stream":
        return int(redis("xlen", "gate:events:dead") or 0)
    if kieu == "list":
        return int(redis("llen", "gate:events:dead") or 0)
    return 0


def compose(*lenh):
    """docker compose -f docker-compose.demo.yml <lenh> (chay o goc repo)."""
    return subprocess.run(["docker", "compose", "-f", "docker-compose.demo.yml"] + list(lenh), cwd=GOC_REPO, capture_output=True,
                          text=True, encoding="utf-8", errors="replace")


def trang_thai_container(ten):
    r = subprocess.run(["docker", "inspect", "-f", "{{if .State.Health}}{{.State.Health.Status}}{{else}}{{.State.Status}}{{end}}", ten],
                       capture_output=True, text=True)
    return r.stdout.strip()


def cho_khoe(ten, giay=120):
    """Cho container 'healthy' (hoac 'running' neu khong co healthcheck)."""
    return cho(lambda: trang_thai_container(ten) in ("healthy", "running") and trang_thai_container(ten), giay, 2)


def thu_gui_toi(dia_chi, tieu_de=None):
    """Cac email trong Mailpit gui toi `dia_chi` (tieu de chua `tieu_de` neu co): [{Subject, Text, ...}]."""
    r = requests.get(f"{MAILPIT}/api/v1/search", params={"query": f'to:"{dia_chi}"', "limit": 200}).json()
    ket = []
    for m in r.get("messages", []):
        if tieu_de and tieu_de not in m.get("Subject", ""):
            continue
        ket.append(requests.get(f"{MAILPIT}/api/v1/message/{m['ID']}").json())
    return ket


# ---------------------------------------------------------------- cong link: du an, nguoi chia se, vuot link
def khach(ip):
    return {"X-Forwarded-For": ip}


_IP = [int(uuid.uuid4().hex[:6], 16) % 40000]


def ip_moi():
    """IP gia moi lan goi (khong trung ca giua cac lan chay): 198.18.x.y."""
    _IP[0] += 1
    return f"198.18.{(_IP[0] // 250) % 250}.{_IP[0] % 250 + 1}"


def cong(pid=None):
    """Bo nho cong link cua gate (/internal/catalog). pid=None → tom tat; co pid → du an do (None neu gate khong phuc vu)."""
    r = requests.get(GATE + "/internal/catalog", headers={"X-Internal-Key": INTERNAL_KEY})
    r.raise_for_status()
    t = r.json()
    if pid is None:
        return t
    return next((p for p in t["projects"] if p["projectId"] == pid), None)


def dang_chay():
    return [p["projectId"] for p in cong()["projects"] if p["status"] == "Running"]


def phien(code, ip, extra=None):
    h = khach(ip)
    if extra:
        h.update(extra)
    return requests.post(GATE + f"/g/{code}/sessions", headers=h, json={"turnstileToken": TS})


def cho_dem_nguoc(s):
    con = time.mktime(time.strptime(s["answerableAt"][:19], "%Y-%m-%dT%H:%M:%S")) - time.mktime(time.gmtime())
    if con > 0:
        time.sleep(con + 0.3)


def tra_loi(questions, sai_vang=False):
    """Van ban cau co dang '<ten> <nhan> <TAG>': dap an = tu thu hai; cau vang ten bat dau 'v'. sai_vang: lat dap an cau vang."""
    ket = {}
    for q in questions:
        phan = q["content"]["text"].split()
        dung = phan[1]
        if sai_vang and phan[0].startswith("v"):
            dung = "meo" if dung == "cho" else "cho"
        ket[q["sampleId"]] = {"loai": {"labelIds": [dung]}}
    return ket


def vuot_hop_le(code, ip=None):
    """Mo phien + tra loi DUNG + nop. Tra (response nop dat, phien). Dat → tinh tien neu IP / link chua dung."""
    ip = ip or ip_moi()
    r = phien(code, ip)
    assert r.status_code == 200, r.text
    s = r.json()
    cho_dem_nguoc(s)
    n = requests.post(GATE + f"/g/sessions/{s['sessionId']}/submit", headers=khach(ip), json={"answers": tra_loi(s["questions"])})
    assert n.status_code == 200 and n.json()["passed"], n.text
    return n.json(), s


def don_cong_link_khac():
    """Tam dung + huy cac du an cong link con chay cua tai khoan seed nguoithue1 (giong e2e_p2) de gate chi con du an cua bo nay."""
    chu = hdr(login_raw("admin@crowd.local").json()["accessToken"])  # admin dung duoc du an cua moi chu (bo khac chet giua chung de lai du an chay)
    for cu in dang_chay():
        requests.post(G + f"/projects/{cu}/pause", headers=chu)
        requests.post(G + f"/projects/{cu}/cancel", headers=chu, json={"reason": "e2e don dep"})
    cho(lambda: dang_chay() == [], 25)


def tao_du_an_cong_link(biz, ten, so_that=12, ngan_sach=60000):
    """Du an van ban BAT cong link: so_that cau that + 2 cau vang (v1 → cho, v2 → meo), ngan sach cong link rieng. Da publish + duyet,
    gate da nap vao bo nho. Tra (pid, ten_mau → sample_id). Van ban cau: '<ten_mau> <nhan> <ten> <TAG>' (xem tra_loi)."""
    r = requests.post(G + "/projects", headers=biz["h"], json={"name": f"[e2e-kafka] {ten} {TAG}", "description": "e2e", "modality": "text", "visibility": "public"})
    assert r.status_code in (200, 201), r.text
    pid = r.json()["id"]
    requests.patch(G + f"/projects/{pid}", headers=biz["h"], json={"labelSchema": {"modality": "text", "tools": [
        {"name": "loai", "kind": "classification", "classes": ["cho", "meo"]}]}}).raise_for_status()
    dat_cau_hoi_cong_cu(biz["h"], pid)
    dat_gia(biz, pid, 10000, 3)
    requests.patch(G + f"/projects/{pid}", headers=biz["h"], json={"channels": {
        "allowProfessional": True, "allowLinkGateway": True, "allowCollaborative": False, "gateBudgetVnd": ngan_sach}}).raise_for_status()
    rows = [{"text": f"t{i} {'cho' if i % 2 else 'meo'} {ten} {TAG}", "name": f"t{i}"} for i in range(1, so_that + 1)]
    rows += [{"text": f"v1 cho {ten} {TAG}", "name": "v1"}, {"text": f"v2 meo {ten} {TAG}", "name": "v2"}]
    nap_mau(pid, biz["h"], rows)
    mau = {m["originalName"]: m["id"] for m in requests.get(G + f"/projects/{pid}/samples?pageSize=100", headers=biz["h"]).json()["items"]}
    r = requests.post(G + f"/projects/{pid}/gold-items", headers=biz["h"], json={"items": [
        {"sampleId": mau["v1"], "purpose": "qualityCheck", "expectedPayload": {"loai": {"labelIds": ["cho"]}}},
        {"sampleId": mau["v2"], "purpose": "qualityCheck", "expectedPayload": {"loai": {"labelIds": ["meo"]}}}]})
    assert r.status_code == 200, r.text
    publish_va_duyet(biz, pid)
    assert cho(lambda: (lambda p: p is not None and p["status"] == "Running" and p["goldItems"] == 2)(cong(pid)), 60), cong(pid)
    return pid, mau


def tao_nguoi_chia_se(ten, url):
    """Nguoi chia se (tai khoan labeler) + mot link tro toi `url`; doi trang vuot link mo duoc. Tra (nguoi, link)."""
    sh = dang_ky(["labeler"], ten)
    r = requests.post(G + "/links", headers=sh["h"], json={"url": url})
    assert r.status_code == 201, r.text
    lk = r.json()
    assert cho(lambda: ok_lien_tiep(lambda: requests.get(GATE + f"/g/{lk['code']}").status_code == 200), 40), lk
    return sh, lk


def so_luot_tinh_tien(pid):
    """So khoan thu GateClick cua du an trong ledger (moi luot tinh tien dung mot dong)."""
    return int(sql("ledger", f"select count(*) from earnings where project_id='{pid}' and kind='GateClick'") or 0)


def so_nhan_cong_link(pid):
    """So nhan nguon cong link da ghi o project-svc."""
    return int(sql("project", f"select count(*) from annotations where project_id='{pid}' and source='LinkGateway'") or 0)


def ngan_sach_da_chi(pid):
    """spent_vnd cua view v_gate_budgets (ledger da chi that cho cong link)."""
    v = sql("ledger", f"select spent_vnd from v_gate_budgets where project_id='{pid}'")
    return int(v) if v else None


def nap_vi(u, so):
    nap_chuyen_khoan(u, so)
    assert cho(lambda: vi(u)["businessAvailableVnd"] >= so, 30), vi(u)
