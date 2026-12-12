"""Do dung luong THAT cua tung kho tren stack demo (G5) — chay MOT MINH, sau khi seed lai.

Postgres (moi container db-*): ANALYZE roi doc so dong uoc luong + byte bang / chi muc / TOAST cua tung bang.
ClickHouse (ch-gate): system.parts (dong, byte tren dia, byte chua nen) theo database.table.
MinIO: byte + so file theo bucket va theo thu muc cap 1 (thu muc du an).
Redis (gateway, gate, reco): used_memory + so khoa.

Ket qua: ket-qua/do-byte.json + ket-qua/do-byte.md. Khong ghi gi vao cac kho.
Chay: py -3.12 experiments/du-lieu/do_byte.py
"""
import json
import os
import subprocess
import sys

GOC = os.path.dirname(os.path.abspath(__file__))
KQ = os.path.join(GOC, "ket-qua")
TIEN_TO = os.environ.get("TIEN_TO", "datn-demo-")
DB = ["identity", "project", "ledger", "payment", "quality", "notification", "admin", "link", "gate", "reco", "ml"]
REDIS = ["redis-gateway", "redis-gate", "redis-reco"]


def chay(lenh, nhap=None):
    r = subprocess.run(lenh, input=nhap, capture_output=True, text=True, encoding="utf-8",
                       env=dict(os.environ, MSYS_NO_PATHCONV="1"))
    if r.returncode != 0:
        raise RuntimeError(" ".join(lenh) + "\n" + r.stderr)
    return r.stdout


def env(container, ten):
    return chay(["docker", "exec", container, "printenv", ten]).strip()


SQL_PG = """
ANALYZE;
SELECT c.relname,
       GREATEST(c.reltuples, 0)::bigint,
       pg_relation_size(c.oid),
       pg_indexes_size(c.oid),
       COALESCE(pg_total_relation_size(c.reltoastrelid), 0),
       pg_total_relation_size(c.oid)
FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
WHERE c.relkind IN ('r', 'p') AND n.nspname NOT IN ('pg_catalog', 'information_schema')
ORDER BY pg_total_relation_size(c.oid) DESC;
"""


def do_postgres():
    ra = {}
    for svc in DB:
        ct = TIEN_TO + "db-" + svc
        try:
            user = env(ct, "POSTGRES_USER")
            db = env(ct, "POSTGRES_DB")
            out = chay(["docker", "exec", "-i", ct, "psql", "-U", user, "-d", db, "-At", "-F", "\t", "-q"], SQL_PG)
        except RuntimeError as e:
            print("bo qua", ct, str(e).splitlines()[0], file=sys.stderr)
            continue
        bang = []
        for dong in out.strip().splitlines():
            p = dong.split("\t")
            if len(p) != 6:
                continue
            ten, so_dong, du_lieu, chi_muc, toast, tong = p[0], int(p[1]), int(p[2]), int(p[3]), int(p[4]), int(p[5])
            bang.append({"bang": ten, "dong": so_dong, "byte_du_lieu": du_lieu, "byte_chi_muc": chi_muc, "byte_toast": toast,
                         "byte_tong": tong, "byte_moi_dong": round(tong / so_dong, 1) if so_dong > 0 else None})
        ra[svc] = bang
    return ra


def do_clickhouse():
    ct = TIEN_TO + "ch-gate"
    user = env(ct, "CLICKHOUSE_USER")
    mk = env(ct, "CLICKHOUSE_PASSWORD")
    sql = ("SELECT database, table, sum(rows), sum(bytes_on_disk), sum(data_uncompressed_bytes) FROM system.parts "
           "WHERE active GROUP BY database, table ORDER BY sum(bytes_on_disk) DESC FORMAT TSV")
    out = chay(["docker", "exec", ct, "clickhouse-client", "--user", user, "--password", mk, "--query", sql])
    ra = []
    for dong in out.strip().splitlines():
        db, bang, so_dong, dia, chua_nen = dong.split("\t")
        so_dong, dia, chua_nen = int(so_dong), int(dia), int(chua_nen)
        if db == "system":
            continue
        ra.append({"bang": db + "." + bang, "dong": so_dong, "byte_dia": dia, "byte_chua_nen": chua_nen,
                   "byte_moi_dong": round(dia / so_dong, 1) if so_dong > 0 else None})
    return ra


def do_minio():
    ct = TIEN_TO + "minio"
    # Image MinIO khong co find / grep: doc `du -ab` roi dem trong Python. Dinh dang xl: moi object la thu muc chua
    # xl.meta (+ part.N khi lon) — so dong ket thuc bang /xl.meta = so object; byte = tong cua thu muc bucket.
    ra = []
    ds = chay(["docker", "exec", ct, "ls", "/data"]).split()
    for b in ds:
        if b.startswith("."):
            continue
        out = chay(["docker", "exec", ct, "du", "-ab", "/data/" + b])
        dong = out.strip().splitlines()
        tong = int(dong[-1].split("\t")[0]) if dong else 0
        so = sum(1 for d in dong if d.endswith("/xl.meta"))
        ra.append({"bucket": b, "byte": tong, "object": so, "byte_moi_object": round(tong / so, 1) if so > 0 else None})
    return ra


def do_redis():
    ra = {}
    for r in REDIS:
        ct = TIEN_TO + r
        try:
            mk = ""
            try:
                mk = env(ct, "REDIS_PASSWORD")
            except RuntimeError:
                pass
            co = ["docker", "exec", ct, "redis-cli"] + (["-a", mk, "--no-auth-warning"] if mk else [])
            info = chay(co + ["INFO", "memory"])
            dbsize = int(chay(co + ["DBSIZE"]).strip())
        except RuntimeError as e:
            print("bo qua", ct, str(e).splitlines()[0], file=sys.stderr)
            continue
        used = next(int(l.split(":")[1]) for l in info.splitlines() if l.startswith("used_memory:"))
        ra[r] = {"used_memory": used, "khoa": dbsize}
    return ra


def kb(x):
    if x is None:
        return "–"
    if x >= 1024 * 1024:
        return "%.1f MB" % (x / 1024 / 1024)
    if x >= 1024:
        return "%.1f KB" % (x / 1024)
    return "%d B" % x


def ghi(kq):
    os.makedirs(KQ, exist_ok=True)
    with open(os.path.join(KQ, "do-byte.json"), "w", encoding="utf-8") as f:
        json.dump(kq, f, ensure_ascii=False, indent=2)
    d = ["# Dung luong that tren stack demo (seed)", ""]
    d += ["## Postgres", "", "| Dich vu | Bang | Dong | Tong | Chi muc | TOAST | Byte / dong |", "|---|---|---|---|---|---|---|"]
    for svc, bang in kq["postgres"].items():
        for b in bang:
            if b["byte_tong"] < 64 * 1024 and b["dong"] < 100:
                continue
            d.append("| %s | %s | %d | %s | %s | %s | %s |" % (svc, b["bang"], b["dong"], kb(b["byte_tong"]), kb(b["byte_chi_muc"]),
                                                       kb(b["byte_toast"]), b["byte_moi_dong"] if b["byte_moi_dong"] else "–"))
    d += ["", "## ClickHouse", "", "| Bang | Dong | Tren dia | Chua nen | Byte / dong |", "|---|---|---|---|---|"]
    for b in kq["clickhouse"]:
        d.append("| %s | %d | %s | %s | %s |" % (b["bang"], b["dong"], kb(b["byte_dia"]), kb(b["byte_chua_nen"]), b["byte_moi_dong"]))
    d += ["", "## MinIO", "", "| Bucket | Object | Byte | Byte / object |", "|---|---|---|---|"]
    for b in kq["minio"]:
        d.append("| %s | %d | %s | %s |" % (b["bucket"], b["object"], kb(b["byte"]), kb(b["byte_moi_object"])))
    d += ["", "## Redis", "", "| Redis | Khoa | Bo nho |", "|---|---|---|"]
    for r, v in kq["redis"].items():
        d.append("| %s | %d | %s |" % (r, v["khoa"], kb(v["used_memory"])))
    with open(os.path.join(KQ, "do-byte.md"), "w", encoding="utf-8") as f:
        f.write("\n".join(d) + "\n")


def main():
    kq = {"postgres": do_postgres(), "clickhouse": do_clickhouse(), "minio": do_minio(), "redis": do_redis()}
    ghi(kq)
    print("ghi", os.path.join(KQ, "do-byte.md"))


if __name__ == "__main__":
    main()
