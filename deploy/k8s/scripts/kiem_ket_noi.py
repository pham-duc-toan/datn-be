"""Tinh so ket noi Postgres XAU NHAT cua tung database khi moi service o so ban toi da, so voi max_connections.

    py -3.12 deploy/k8s/scripts/kiem_ket_noi.py            # in bang, thoat 1 neu database nao vuot nguong
    py -3.12 deploy/k8s/scripts/kiem_ket_noi.py --nguong 0.8

Cach tinh (docs/kiem-nhieu-ban.md muc 9):
  - So ban toi da cua service = hpa.maxReplicas (HPA bat) hoac replicaCount, CONG maxSurge 1 cua RollingUpdate
    (luc cuon chieu co them mot pod moi truoc khi pod cu tat). Gia dinh moi service cung luc o muc do: xau nhat.
  - Moi chuoi ket noi .NET (ConnectionStrings__* trong values/_dotnet.yaml + values/<svc>.yaml) phai co
    "Maximum Pool Size": Npgsql gom pool theo chuoi ket noi, moi tien trinh giu toi da bay nhieu ket noi
    (ke ca ket noi cua khoa tu van KhoaTuVan — cung chuoi nen cung pool). Thieu = mac dinh 100 → bao loi.
  - Python: pool doc tu code (create_async_engine pool_size + max_overflow, asyncpg.create_pool max_size).
  - Cong them postgres-exporter cua bo giam sat (1 ket noi / database).
  - Nguong: tong <= nguong x (max_connections - superuser_reserved_connections 3). max_connections doc tu lenh
    "postgres -c max_connections=..." cua docker-compose.demo.yml, khong co thi 100 (mac dinh Postgres).
"""

import argparse
import os
import re
import sys

import yaml

K8S = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
GOC = os.path.dirname(os.path.dirname(K8S))
PYTHON = ("quality", "ml", "media")
DU_TRU_SUPERUSER = 3
EXPORTER_MOI_DB = 1
MAX_SURGE = 1


def doc_yaml(duong):
    with open(duong, encoding="utf-8") as f:
        return yaml.safe_load(f) or {}


def hop(chung, rieng):
    """Gop values nhu helm: khoa cua file sau de len (dict long nhau gop de quy)."""
    kq = dict(chung)
    for k, v in rieng.items():
        if isinstance(v, dict) and isinstance(kq.get(k), dict):
            kq[k] = hop(kq[k], v)
        else:
            kq[k] = v
    return kq


def so_ban_toi_da(v):
    hpa = v.get("hpa") or {}
    if hpa.get("enabled"):
        return int(hpa["maxReplicas"]) + MAX_SURGE
    return int(v.get("replicaCount", 1)) + MAX_SURGE


def ket_noi_dotnet(env, svc, loi):
    """[(db_host, pool)] tu moi ConnectionStrings__* tro toi Postgres."""
    kq = []
    for k, gt in env.items():
        if not k.startswith("ConnectionStrings__") or not isinstance(gt, str) or "Host=db-" not in gt:
            continue
        host = re.search(r"Host=(db-[a-z]+)", gt).group(1)
        m = re.search(r"Maximum Pool Size=(\d+)", gt)
        if not m:
            loi.append("%s: %s khong dat Maximum Pool Size (mac dinh Npgsql 100 ket noi / tien trinh)" % (svc, k))
            kq.append((host, 100))
        else:
            kq.append((host, int(m.group(1))))
    return kq


def doc_code(duong, mau, ten):
    with open(os.path.join(GOC, duong), encoding="utf-8") as f:
        m = re.search(mau, f.read())
    if not m:
        raise SystemExit("Khong doc duoc %s trong %s — sua kiem_ket_noi.py cho khop code" % (ten, duong))
    return sum(int(x) for x in m.groups())


def pool_python():
    """Pool moi tien trinh Python, doc thang tu code (doi code thi bang nay tu doi theo)."""
    engine = r"create_async_engine\(.*?pool_size=(\d+), max_overflow=(\d+)"
    cai_dat = r"asyncpg\.create_pool\(.*?max_size=(\d+)\)"
    return {
        ("quality", "DATABASE_URL"): doc_code("services/quality/app/db.py", engine, "pool quality"),
        ("ml", "DATABASE_URL"): doc_code("services/ml/app/db.py", engine, "pool ml"),
        ("quality", "SETTINGS_DATABASE_URL"): doc_code("services/quality/app/settings_sync.py", cai_dat, "pool setting quality"),
        ("media", "SETTINGS_DATABASE_URL"): doc_code("services/media/app/settings_sync.py", cai_dat, "pool setting media"),
    }


def ket_noi_python(env, svc, pools, loi):
    kq = []
    for k, gt in env.items():
        if not isinstance(gt, str) or not k.endswith("DATABASE_URL"):
            continue
        m = re.search(r"@(db-[a-z]+):", gt)
        if not m:
            continue
        loai = "SETTINGS_DATABASE_URL" if k.endswith("SETTINGS_DATABASE_URL") else "DATABASE_URL"
        if (svc, loai) not in pools:
            loi.append("%s: %s chua co trong bang pool Python cua kiem_ket_noi.py" % (svc, k))
            continue
        kq.append((m.group(1), pools[(svc, loai)]))
    return kq


def max_connections():
    """{db-x: max_connections} theo lenh postgres trong docker-compose.demo.yml (khong co = 100)."""
    compose = doc_yaml(os.path.join(GOC, "docker-compose.demo.yml"))
    kq = {}
    for ten, dv in (compose.get("services") or {}).items():
        if not ten.startswith("db-"):
            continue
        lenh = dv.get("command") or []
        lenh = " ".join(lenh) if isinstance(lenh, list) else str(lenh)
        m = re.search(r"max_connections=(\d+)", lenh)
        kq[ten] = int(m.group(1)) if m else 100
    return kq


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--nguong", type=float, default=0.8)
    a = ap.parse_args()

    chart = doc_yaml(os.path.join(K8S, "charts", "dich-vu", "values.yaml"))
    dotnet = doc_yaml(os.path.join(K8S, "values", "_dotnet.yaml"))
    python = doc_yaml(os.path.join(K8S, "values", "_python.yaml"))
    pools = pool_python()
    loi = []
    tong = {}      # db -> [(svc, so_ban, pool)]
    for ten in sorted(os.listdir(os.path.join(K8S, "values"))):
        if ten.startswith("_") or not ten.endswith(".yaml"):
            continue
        svc = ten[:-5]
        chung = python if svc in PYTHON else dotnet
        v = hop(hop(chart, chung), doc_yaml(os.path.join(K8S, "values", ten)))
        env = v.get("env") or {}
        ban = so_ban_toi_da(v)
        ds = ket_noi_python(env, svc, pools, loi) if svc in PYTHON else ket_noi_dotnet(env, svc, loi)
        for db, pool in ds:
            tong.setdefault(db, []).append((svc, ban, pool))

    gioi_han = max_connections()
    vuot = []
    print("%-16s %6s %6s %6s  %s" % ("database", "xau", "tran", "ti le", "chi tiet (service x so ban toi da x pool)"))
    for db in sorted(tong):
        so = sum(b * p for _, b, p in tong[db]) + EXPORTER_MOI_DB
        if db not in gioi_han:
            loi.append("%s: khong thay trong docker-compose.demo.yml" % db)
            continue
        tran = int(a.nguong * (gioi_han[db] - DU_TRU_SUPERUSER))
        chi_tiet = ", ".join("%s %dx%d" % (s, b, p) for s, b, p in tong[db]) + ", exporter %d" % EXPORTER_MOI_DB
        print("%-16s %6d %6d %5.0f%%  %s" % (db, so, tran, 100.0 * so / (gioi_han[db] - DU_TRU_SUPERUSER), chi_tiet))
        if so > tran:
            vuot.append("%s: %d ket noi > %d (%.0f%% cua %d)" % (db, so, tran, a.nguong * 100, gioi_han[db] - DU_TRU_SUPERUSER))
    for l in loi + vuot:
        print("LOI  " + l, file=sys.stderr)
    if loi or vuot:
        sys.exit(1)
    print("DAT  moi database duoi %.0f%% max_connections o so ban toi da (+%d pod cuon chieu)" % (a.nguong * 100, MAX_SURGE))


if __name__ == "__main__":
    main()
