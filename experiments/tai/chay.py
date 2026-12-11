"""Chay bo do tai G3: moi kich ban mot lan k6 (tang tai theo bac) + lay mau tai nguyen song song.

  python experiments/tai/chay.py --nhan nen-1-ban [--kb cho,tim_kiem] [--bac 5] [--giay-bac 30]

Trong khi k6 chay, moi 3 giay ghi: CPU / RAM tung container (docker stats), tong tin dang cho trong RabbitMQ,
so ket noi dang CHO KHOA / IO o Postgres cua project + ledger + identity.
Ket qua: ket-qua/<nhan>/<kb>.json (tong k6), <kb>.csv.gz (tung yeu cau), <kb>-tai-nguyen.jsonl, va bang.md
(theo tung bac: tai dat, tai dat duoc, p50/p95/p99, ti le loi, CPU container nong nhat).
Phai chay MOT MINH tren stack demo (khong e2e nao chay cung).
"""
import argparse
import csv
import gzip
import json
import os
import statistics
import subprocess
import sys
import threading
import time
from collections import defaultdict

import requests

GOC = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, GOC)
from chuan_bi import FIXTURE, KET_QUA, dang_nhap_tat_ca  # noqa: E402
from moi_truong import RABBIT_MGMT, RABBIT_PASSWORD, RABBIT_USER, TIEN_TO_CONTAINER  # noqa: E402

MANG = os.environ.get("TAI_MANG", "datn-demo_default")
ANH_K6 = "grafana/k6:0.54.0"
# Tai dinh mac dinh (yeu cau / giay o bac cuoi) — du cao de cham tran tren may 16 nhan; chinh bang --dinh kb=so.
DINH = {"dang_nhap": 150, "cho": 600, "nop_bai": 40, "cong_link": 150, "thong_bao": 800, "tim_kiem": 500}
DB = {"project": ("db-project", "project_user", "project_db"), "ledger": ("db-ledger", "ledger_user", "ledger_db"),
      "identity": ("db-identity", "identity_user", "identity_db")}


def lay_mau(duong, dung):
    with open(duong, "w", encoding="utf-8") as f:
        while not dung.is_set():
            t = time.time()
            m = {"t": t, "cpu": {}, "ram_mib": {}}
            r = subprocess.run(["docker", "stats", "--no-stream", "--format", "{{json .}}"], capture_output=True, text=True, encoding="utf-8")
            for dong in r.stdout.splitlines():
                try:
                    d = json.loads(dong)
                except ValueError:
                    continue
                ten = d["Name"].replace(TIEN_TO_CONTAINER, "")
                m["cpu"][ten] = float(d["CPUPerc"].rstrip("%") or 0)
                dung_ram = d["MemUsage"].split("/")[0].strip()
                he = 1024 if dung_ram.endswith("GiB") else (1 / 1024 if dung_ram.endswith("KiB") else 1)
                m["ram_mib"][ten] = round(float(dung_ram.rstrip("GiMBK")) * he, 1)
            try:
                ds = requests.get(f"{RABBIT_MGMT}/api/queues", auth=(RABBIT_USER, RABBIT_PASSWORD), timeout=3).json()
                m["rabbit_cho"] = sum(q.get("messages", 0) for q in ds)
            except (requests.RequestException, ValueError):
                m["rabbit_cho"] = None
            m["pg_cho"] = {}
            for k, (c, u, d) in DB.items():
                q = ("select coalesce(sum(case when wait_event_type in ('Lock','LWLock','IO') then 1 else 0 end),0) || '/' || count(*) "
                     "from pg_stat_activity where state = 'active' and backend_type = 'client backend'")
                r = subprocess.run(["docker", "exec", TIEN_TO_CONTAINER + c, "psql", "-U", u, "-d", d, "-tAc", q], capture_output=True, text=True)
                m["pg_cho"][k] = r.stdout.strip()
            f.write(json.dumps(m) + "\n")
            f.flush()
            dung.wait(max(0.0, 3 - (time.time() - t)))


def chay_k6(kb, dinh, a, thu_muc, lech=0):
    ten = os.path.join(thu_muc, kb)
    goc_w = GOC.replace("\\", "/")
    tuong_doi = os.path.relpath(thu_muc, GOC).replace("\\", "/")
    lenh = ["docker", "run", "--rm", "--network", MANG, "-v", f"{goc_w}:/w", ANH_K6, "run", "-q",
            "--summary-export", f"/w/{tuong_doi}/{kb}.json", "--out", f"csv=/w/{tuong_doi}/{kb}.csv.gz",
            "-e", f"KB={kb}", "-e", f"DINH={dinh}", "-e", f"BAC={a.bac}", "-e", f"GIAY_BAC={a.giay_bac}",
            "-e", f"LECH={lech}", "-e", "GW=http://gateway:8080", "-e", "GATE=http://gate:8108", "/w/kich-ban/tai.js"]
    env = dict(os.environ, MSYS_NO_PATHCONV="1")
    with open(ten + "-k6.log", "w", encoding="utf-8") as log:
        return subprocess.run(lenh, stdout=log, stderr=subprocess.STDOUT, env=env).returncode


def phan_tich(kb, dinh, a, thu_muc):
    """Gop tung yeu cau theo bac (cua so thoi gian) → tai dat duoc, do tre, loi; ghep CPU tu file tai nguyen."""
    yc = []
    with gzip.open(os.path.join(thu_muc, kb + ".csv.gz"), "rt", encoding="utf-8") as f:
        for d in csv.DictReader(f):
            if d["metric_name"] == "http_req_duration":
                yc.append((int(d["timestamp"]), float(d["metric_value"]), d.get("status", ""), d.get("buoc", "")))
            elif d["metric_name"] == "dropped_iterations":
                yc.append((int(d["timestamp"]), None, "bo", ""))
    if not yc:
        return []
    t0 = min(x[0] for x in yc)
    do_dai = a.giay_bac + 5
    mau = [json.loads(x) for x in open(os.path.join(thu_muc, kb + "-tai-nguyen.jsonl"), encoding="utf-8")]
    dong = []
    for b in range(a.bac):
        dau, cuoi = t0 + b * do_dai + 5, t0 + (b + 1) * do_dai   # bo 5 giay chuyen bac
        o = [x for x in yc if dau <= x[0] < cuoi]
        thoi = [x[1] for x in o if x[1] is not None]
        loi = sum(1 for x in o if x[1] is not None and not x[2].startswith("2"))
        bo = sum(1 for x in o if x[1] is None)
        m = [x for x in mau if dau <= x["t"] < cuoi]
        cpu = defaultdict(list)
        for x in m:
            for k, v in x["cpu"].items():
                cpu[k].append(v)
        nong = sorted(((statistics.mean(v), k) for k, v in cpu.items()), reverse=True)[:3]
        q = sorted(thoi)
        pct = (lambda p: round(q[min(len(q) - 1, int(p * len(q)))], 1)) if q else (lambda p: None)
        dong.append({"bac": b + 1, "dat_rps": round(dinh * (b + 1) / a.bac), "duoc_rps": round(len(thoi) / max(1, cuoi - dau), 1),
                     "p50": pct(0.5), "p95": pct(0.95), "p99": pct(0.99), "loi_pct": round(100 * loi / max(1, len(thoi)), 2),
                     "luot_bo": bo, "cpu_nong": ", ".join(f"{k} {v:.0f}%" for v, k in nong),
                     "rabbit_cho_max": max((x["rabbit_cho"] or 0 for x in m), default=0),
                     "pg_cho": m[-1]["pg_cho"] if m else {}})
    return dong


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--nhan", required=True)
    ap.add_argument("--kb", default="dang_nhap,cho,thong_bao,tim_kiem,cong_link,nop_bai")
    ap.add_argument("--bac", type=int, default=5)
    ap.add_argument("--giay-bac", type=int, default=30)
    ap.add_argument("--dinh", default="", help="vd cho=800,tim_kiem=300")
    a = ap.parse_args()
    for cap in filter(None, a.dinh.split(",")):
        k, v = cap.split("=")
        DINH[k] = int(v)
    thu_muc = os.path.join(KET_QUA, a.nhan)
    os.makedirs(thu_muc, exist_ok=True)
    fx = json.load(open(FIXTURE, encoding="utf-8"))
    bang = []
    for kb in a.kb.split(","):
        fx["tokens"] = dang_nhap_tat_ca(fx["n"])   # token song 15 phut
        json.dump(fx, open(FIXTURE, "w", encoding="utf-8"), ensure_ascii=False)
        # nop_bai: moi token nop mot lan → tong luot cua ca dot khong vuot so token chua dung (fixture "da_nop").
        con = len(fx["tokens"]) * len(fx["du_an_nop"]) - fx.get("da_nop", 0)
        dinh = min(DINH[kb], max(1, int(con / ((a.bac + 1) / 2 * (a.giay_bac + 5))))) if kb == "nop_bai" else DINH[kb]
        print(f"[{kb}] tai dinh {dinh}/s, {a.bac} bac x {a.giay_bac}s ...", flush=True)
        dung = threading.Event()
        th = threading.Thread(target=lay_mau, args=(os.path.join(thu_muc, kb + "-tai-nguyen.jsonl"), dung), daemon=True)
        th.start()
        ma = chay_k6(kb, dinh, a, thu_muc, fx.get("da_nop", 0) if kb == "nop_bai" else 0)
        if kb == "nop_bai":
            fx["da_nop"] = fx.get("da_nop", 0) + int(dinh * (a.bac + 1) / 2 * (a.giay_bac + 5)) + dinh * 5
            json.dump(fx, open(FIXTURE, "w", encoding="utf-8"), ensure_ascii=False)
        dung.set()
        th.join()
        kq = phan_tich(kb, dinh, a, thu_muc)
        for d in kq:
            print("   ", d, flush=True)
        bang.append((kb, ma, kq))
        time.sleep(20)   # cho hang doi tieu het truoc kich ban sau
    with open(os.path.join(thu_muc, "bang.md"), "w", encoding="utf-8") as f:
        f.write(f"# Do tai — {a.nhan}\n\n")
        for kb, ma, kq in bang:
            f.write(f"## {kb} (k6 thoat {ma})\n\n| Bac | Dat (/s) | Dat duoc (/s) | p50 ms | p95 ms | p99 ms | Loi % | Luot bo | CPU nong nhat | RabbitMQ cho max | PG cho khoa/active |\n"
                    "|---|---|---|---|---|---|---|---|---|---|---|\n")
            for d in kq:
                f.write(f"| {d['bac']} | {d['dat_rps']} | {d['duoc_rps']} | {d['p50']} | {d['p95']} | {d['p99']} | {d['loi_pct']} | {d['luot_bo']} | "
                        f"{d['cpu_nong']} | {d['rabbit_cho_max']} | {d['pg_cho']} |\n")
            f.write("\n")
    print("ghi", os.path.join(thu_muc, "bang.md"))


if __name__ == "__main__":
    main()
