# E2E GOP THE CHU DE (Q12, tong-hop-dlq muc 4): admin gop the "A" vao "B" → identity doi ho so ky nang moi labeler,
# project doi nhan moi du an — bang MOT cau UPDATE trong CSDL (khong nap moi nguoi vao bo nho roi sua tung nguoi).
#
# Phu:
#   - dung: nguoi chi co A → B; nguoi co ca A lan B → chi con B (khong trung); nguoi khong co A → khong doi;
#     du an co A → B;
#   - so luong lon: chen thang N labeler gia (mac dinh 200.000) co the A vao CSDL identity, gop, do thoi gian va bo
#     nho dich vu identity (cach cu nap het N nguoi → phinh vai tram MB, co the het bo nho / qua han → DLQ);
#   - khong vao DLQ; don sach labeler gia.
#
# Chi chay voi stack Docker (E2E_PROFILE=demo). Bien GOP_THE_N doi so labeler gia.
import os
import subprocess
import sys
import threading
import time

import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from moi_truong import RABBIT_MGMT, RABBIT_PASSWORD, RABBIT_USER, TIEN_TO_CONTAINER  # noqa: E402
from tro_giup import G, KQ, TAG, admin, cho, dang_ky, ho_so, kiem, sql  # noqa: E402

if os.environ.get("E2E_PROFILE", "dev").lower() != "demo":
    print("  SKIP e2e_gop_the: chi chay voi stack Docker (E2E_PROFILE=demo)")
    sys.exit(0)

N = int(os.environ.get("GOP_THE_N", "200000"))
EMAIL_GIA = f"e2e-gopthe-{TAG}-"


def tao_the(ten):
    r = requests.post(G + "/admin/tags", headers=admin, json={"kind": "domain", "name": ten})
    assert r.status_code in (200, 201), r.text
    return r.json()


def bo_nho_mb(container):
    """RAM dang dung cua container (MiB) theo docker stats."""
    r = subprocess.run(["docker", "stats", "--no-stream", "--format", "{{.MemUsage}}", container],
                       capture_output=True, text=True).stdout.strip()
    so = r.split("/")[0].strip()
    if so.endswith("GiB"):
        return float(so[:-3]) * 1024
    if so.endswith("MiB"):
        return float(so[:-3])
    if so.endswith("KiB"):
        return float(so[:-3]) / 1024
    return 0.0


def tong_dlq():
    ds = requests.get(f"{RABBIT_MGMT}/api/queues", auth=(RABBIT_USER, RABBIT_PASSWORD)).json()
    return sum(q.get("messages", 0) for q in ds if q["name"].endswith(".dlq"))


def chen_labeler_gia(ma_a, ma_b, mau_id):
    """N dong users chep tu mot labeler mau: nua co {A}, nua co {A, B} (kiem bo trung o quy mo lon)."""
    cot = sql("identity", "select string_agg(column_name, ',' order by ordinal_position) from information_schema.columns "
                          "where table_name = 'users' and table_schema = 'public'").split(",")
    gia_tri = []
    for c in cot:
        if c == "id":
            gia_tri.append("gen_random_uuid()")
        elif c == "email":
            gia_tri.append(f"'{EMAIL_GIA}' || g || '@crowd.local'")
        elif c == "username":
            gia_tri.append(f"'gt{TAG}' || g")
        elif c == "skill_domains":
            gia_tri.append(f"case when g % 2 = 0 then array['{ma_a}']::text[] else array['{ma_a}', '{ma_b}']::text[] end")
        elif c == "viewer_code":
            gia_tri.append("lpad(to_hex(g), 8, '0')")  # unique + khong dung chu cai nen khong trung ma that (C24)
        else:
            gia_tri.append("t." + c)
    q = (f"insert into users ({','.join(cot)}) select {','.join(gia_tri)} from users t, generate_series(1, {N}) g "
         f"where t.id = '{mau_id}'")
    r = subprocess.run(["docker", "exec", TIEN_TO_CONTAINER + "db-identity", "psql", "-U", "identity_user", "-d", "identity_db",
                        "-v", "ON_ERROR_STOP=1", "-c", q], capture_output=True, text=True, encoding="utf-8")
    return r.returncode == 0, (r.stdout + r.stderr).strip()


try:
    print(f"\n[1] Tao hai the linh vuc trung nhau + du lieu that")
    a = tao_the(f"E2E gop {TAG} cu")
    b = tao_the(f"E2E gop {TAG} moi")
    ma_a, ma_b = a["code"], b["code"]
    print(f"  the A = {ma_a}, the B = {ma_b}")

    chi_a = dang_ky(["labeler"], "gopthea", so_thich={"domains": [ma_a], "languages": ["vi"], "modalities": ["text"]})
    ca_hai = dang_ky(["labeler"], "gopthe2", so_thich={"domains": [ma_b, ma_a], "languages": ["vi"], "modalities": ["text"]})
    khac = dang_ky(["labeler"], "gopthek", so_thich={"domains": [ma_b], "languages": ["vi"], "modalities": ["text"]})
    chu = dang_ky(["business"], "gopthechu")
    pid = requests.post(G + "/projects", headers=chu["h"], json={"name": f"[e2e-tong] Gop the {TAG}", "description": "e2e",
                                                                 "modality": "text", "visibility": "public"}).json()["id"]
    r = requests.patch(G + f"/projects/{pid}", headers=chu["h"], json={"tags": {"domains": [ma_a], "languages": ["vi"]}})
    kiem("du an gan the A", r.status_code == 200 and sql("project", f"select domains from projects where id = '{pid}'") == "{" + ma_a + "}", r.text[:200])

    print(f"\n[2] Chen {N:,} labeler gia co the A (quy mo that: vai tram nghin labeler cung mot the)")
    t0 = time.time()
    ok, ra = chen_labeler_gia(ma_a, ma_b, chi_a["id"])
    kiem(f"chen {N:,} dong ({time.time() - t0:.1f}s)", ok, ra[-300:])
    so_co_a = int(sql("identity", f"select count(*) from users where skill_domains @> array['{ma_a}']::text[]"))
    kiem(f"co {N + 2:,} tai khoan mang the A", so_co_a == N + 2, so_co_a)

    print("\n[3] Admin gop A vao B — do thoi gian + bo nho identity")
    cont = TIEN_TO_CONTAINER + "identity"
    nen = bo_nho_mb(cont)
    dinh = [nen]
    dung = threading.Event()

    def theo_doi():
        while not dung.is_set():
            dinh.append(bo_nho_mb(cont))

    luong = threading.Thread(target=theo_doi, daemon=True)
    luong.start()
    dlq_truoc = tong_dlq()
    t0 = time.time()
    r = requests.post(G + f"/admin/tags/{a['id']}/merge", headers=admin, json={"targetId": b["id"]})
    kiem("admin gop → 200", r.status_code == 200, r.text[:200])
    xong = cho(lambda: sql("identity", f"select count(*) from users where skill_domains @> array['{ma_a}']::text[]") == "0", 300, 1)
    giay = time.time() - t0
    dung.set()
    luong.join(10)
    tang = max(dinh) - nen
    kiem(f"identity doi het {N + 2:,} tai khoan trong {giay:.1f}s", xong, giay)
    kiem(f"bo nho identity tang {tang:.0f} MiB (< 64 — khong nap nguoi dung vao bo nho)", tang < 64, (nen, max(dinh)))
    print(f"     bo nho identity: nen {nen:.0f} MiB, dinh {max(dinh):.0f} MiB; thoi gian {giay:.1f}s")

    print("\n[4] Ket qua dung tung truong hop")
    def the_cua(u):
        return sql("identity", f"select skill_domains from users where id = '{u['id']}'")
    kiem("chi co A → thanh B", the_cua(chi_a) == "{" + ma_b + "}", the_cua(chi_a))
    kiem("co ca B lan A → chi con B (khong trung)", the_cua(ca_hai) == "{" + ma_b + "}", the_cua(ca_hai))
    kiem("khong co A → khong doi", the_cua(khac) == "{" + ma_b + "}", the_cua(khac))
    kiem("labeler gia: khong dong nao con A, khong dong nao trung B",
         sql("identity", f"select count(*) from users where email like '{EMAIL_GIA}%' and skill_domains <> array['{ma_b}']::text[]") == "0",
         sql("identity", f"select skill_domains, count(*) from users where email like '{EMAIL_GIA}%' group by 1"))
    kiem("du an co A → B", cho(lambda: sql("project", f"select domains from projects where id = '{pid}'") == "{" + ma_b + "}", 60, 1),
         sql("project", f"select domains from projects where id = '{pid}'"))
    # Goi y (G9): the cu danh dau "da gop vao" the moi trong tu dien the — ho so khong quet lai, luc doc cong vao the moi.
    kiem("goi y: ho so 'chi co A' doc ra the B (a = 2), khong con A",
         cho(lambda: abs(ho_so(chi_a["id"]).get("domain:" + ma_b, (0, 0))[0] - 2) < 1e-3
             and "domain:" + ma_a not in ho_so(chi_a["id"]), 60, 1), ho_so(chi_a["id"]))
    kiem("goi y: ho so 'co ca B lan A' cong hai bo dem vao B (a = 4)",
         abs(ho_so(ca_hai["id"]).get("domain:" + ma_b, (0, 0))[0] - 4) < 1e-3, ho_so(ca_hai["id"]))
    kiem("goi y: tu dien the ghi A da gop vao B",
         sql("reco", f"select count(*) from tag_dictionary a join tag_dictionary b on a.merged_into = b.idx "
                     f"where a.kind = 'domain' and a.code = '{ma_a}' and b.code = '{ma_b}'") == "1")
    kiem("khong tin nao vao DLQ", tong_dlq() == dlq_truoc, (dlq_truoc, tong_dlq()))
except Exception:
    import traceback
    traceback.print_exc()
    KQ["fail"] += 1
    KQ["loi"].append("ngoai le — xem traceback")
finally:
    sql("identity", f"delete from users where email like '{EMAIL_GIA}%'")
    print(f"\n  (da xoa labeler gia: con {sql('identity', f'select count(*) from users where email like {chr(39)}{EMAIL_GIA}%{chr(39)}')})")
    print(f"\n== KET QUA: {KQ['pass']} PASS, {KQ['fail']} FAIL")
    for l in KQ["loi"]:
        print("   FAIL:", l)
sys.exit(1 if KQ["fail"] else 0)
