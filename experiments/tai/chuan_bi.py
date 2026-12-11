"""Chuan bi du lieu cho bo do tai G3 (kien truc / bao cao muc do tai).

Lam gi:
  1. Noi gioi han tan suat cua gateway (bo do chay tu MOT IP) + dem nguoc cong link = 0 — ghi gia tri cu de tra lai.
  2. N labeler gia (chep tu mot labeler mau vua dang ky — cung mat khau, da xac thuc email) bang mot cau INSERT.
  3. 4 du an "nop bai": 2 cau van ban, N suat — moi labeler gia nop moi du an mot lan.
  4. Du an bat cong link + mot link dang chay (ngan sach lon) cho kich ban vuot link.
  5. Dang nhap moi labeler gia → ket-qua/fixture.json (token song 15 phut — chay.py dang nhap lai truoc moi kich ban).

Chay: python experiments/tai/chuan_bi.py [--n 400]   (stack demo, E2E_PROFILE=demo, goi 127.0.0.1)
Don: python experiments/tai/don_dep.py — tra setting, xoa labeler gia. Do xong: drop + seed lai stack demo.
"""
import argparse
import json
import os
import subprocess
import sys
import time
import uuid
from concurrent.futures import ThreadPoolExecutor

import requests

GOC = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(GOC, "..", "..", "tests", "e2e"))
os.environ.setdefault("E2E_PROFILE", "demo")
import e2e_cong_cu_helpers as h  # noqa: E402
from moi_truong import TIEN_TO_CONTAINER, URL_GATE, cho_moi_noi_doc_lai_setting, dat_cau_hoi_cong_cu  # noqa: E402
from tro_giup import G, HAN_CHOT, PW, admin, cho, dang_ky, nap_mau, publish_va_duyet, sql  # noqa: E402

KET_QUA = os.path.join(GOC, "ket-qua")
FIXTURE = os.path.join(KET_QUA, "fixture.json")
SETTING_GOC = os.path.join(KET_QUA, "setting_goc.json")   # ghi MOT lan — chay lai khong de gia tri do len
TIEN_TO_EMAIL = "tai-g3-"
SO_DU_AN_NOP = 4   # moi labeler gia nop moi du an mot lan → n x 4 luot nop

SETTING_DO = {
    "gateway.rate_limit_per_minute": 1000000,
    "gateway.rate_limit_auth_per_minute": 1000000,
    "gateway.rate_limit_money_per_minute": 1000000,
    "project.max_slots": 1000000,
    "gate.max_labels_per_sample": 1000,
    "gate.countdown": 0,
    "gate.cache_refresh_interval": 2,
}

# 100 cau that (biet dap an) + 2 cau vang: tran gate.max_labels_per_sample (toi da 1000) x 100 mau du cho ca dot tang tai.
CAU_CONG = {f"t{i}": (f"Con {'cho' if i % 2 else 'meo'} so {i} trong anh", "cho" if i % 2 else "meo") for i in range(1, 101)}
CAU_CONG.update({"v1": ("Cho chay ngoai san", "cho"), "v2": ("Meo bat chuot", "meo")})


def dat(key, value, goc):
    if key not in goc:
        goc[key] = requests.get(G + f"/admin/settings/{key}", headers=admin).json()["value"]
    r = requests.put(G + f"/admin/settings/{key}", headers=admin, json={"value": value, "reason": "do tai G3"})
    assert r.status_code == 200, r.text


def chen_labeler(n, mau_id):
    cot = sql("identity", "select string_agg(column_name, ',' order by ordinal_position) from information_schema.columns "
                          "where table_name = 'users' and table_schema = 'public'").split(",")
    gia_tri = []
    for c in cot:
        if c == "id":
            gia_tri.append("gen_random_uuid()")
        elif c == "email":
            gia_tri.append(f"'{TIEN_TO_EMAIL}' || g || '@crowd.local'")
        elif c == "username":
            gia_tri.append("'taig3' || g")
        else:
            gia_tri.append("t." + c)
    q = (f"insert into users ({','.join(cot)}) select {','.join(gia_tri)} from users t, generate_series(1, {n}) g "
         f"where t.id = '{mau_id}' on conflict do nothing")
    r = subprocess.run(["docker", "exec", TIEN_TO_CONTAINER + "db-identity", "psql", "-U", "identity_user", "-d", "identity_db",
                        "-v", "ON_ERROR_STOP=1", "-c", q], capture_output=True, text=True, encoding="utf-8")
    assert r.returncode == 0, r.stderr


def dang_nhap_tat_ca(n, luong=16):
    """Dang nhap n labeler gia song song → danh sach access token (bo qua tai khoan dang nhap loi)."""
    def mot(i):
        r = requests.post(G + "/auth/login", json={"email": f"{TIEN_TO_EMAIL}{i}@crowd.local", "password": PW}, timeout=30)
        return r.json()["accessToken"] if r.status_code == 200 else None

    with ThreadPoolExecutor(luong) as ex:
        return [t for t in ex.map(mot, range(1, n + 1)) if t]


def du_an_nop_bai(biz, n):
    r = requests.post(G + "/projects", headers=biz["h"], json={"name": f"[tai-g3] Nop bai {uuid.uuid4().hex[:6]}", "description": "do tai",
                                                             "modality": "text", "visibility": "public"})
    pid = r.json()["id"]
    requests.patch(G + f"/projects/{pid}", headers=biz["h"], json={"labelSchema": {"modality": "text", "tools": [
        {"name": "nhan", "kind": "classification", "classes": ["a", "b"]}]}}).raise_for_status()
    dat_cau_hoi_cong_cu(biz["h"], pid)
    requests.patch(G + f"/projects/{pid}", headers=biz["h"], json={"pricing": {"rewardVnd": 10000, "slots": n, "passThresholdPercent": 60,
                                                                             "deadline": HAN_CHOT}}).raise_for_status()
    nap_mau(pid, biz["h"], [{"text": "Cau do tai 1", "name": "t1"}, {"text": "Cau do tai 2", "name": "t2"}], ma=202)
    publish_va_duyet(biz, pid)
    return pid


def du_an_cong_link(biz, sharer):
    r = requests.post(G + "/projects", headers=biz["h"], json={"name": f"[tai-g3] Cong link {uuid.uuid4().hex[:6]}", "description": "do tai",
                                                             "modality": "text", "visibility": "public"})
    pid = r.json()["id"]
    requests.patch(G + f"/projects/{pid}", headers=biz["h"], json={"labelSchema": {"modality": "text", "tools": [
        {"name": "loai", "kind": "classification", "classes": ["cho", "meo"]}]}}).raise_for_status()
    dat_cau_hoi_cong_cu(biz["h"], pid)
    requests.patch(G + f"/projects/{pid}", headers=biz["h"], json={"pricing": {"rewardVnd": 10000, "slots": 3, "passThresholdPercent": 60,
                                                                             "deadline": HAN_CHOT}}).raise_for_status()
    requests.patch(G + f"/projects/{pid}", headers=biz["h"], json={"channels": {"allowProfessional": True, "allowLinkGateway": True,
                                                                              "allowCollaborative": False, "gateBudgetVnd": 50_000_000}}).raise_for_status()
    nap_mau(pid, biz["h"], [{"text": v[0], "name": k} for k, v in CAU_CONG.items()])
    mau = dict(x.split("|")[::-1] for x in sql("project", f"select id || '|' || original_name from samples where project_id = '{pid}'").splitlines())
    requests.post(G + f"/projects/{pid}/gold-items", headers=biz["h"], json={"items": [
        {"sampleId": mau["v1"], "purpose": "qualityCheck", "expectedPayload": {"loai": {"labelIds": ["cho"]}}},
        {"sampleId": mau["v2"], "purpose": "qualityCheck", "expectedPayload": {"loai": {"labelIds": ["meo"]}}}]}).raise_for_status()
    publish_va_duyet(biz, pid)
    lk = requests.post(G + "/links", headers=sharer["h"], json={"url": "https://example.com/do-tai-g3"}).json()
    assert cho(lambda: requests.get(G + f"/links/{lk['id']}", headers=sharer["h"]).json()["status"] == "active", 30), "link chua active"
    assert cho(lambda: requests.get(URL_GATE + f"/g/{lk['code']}").status_code == 200, 30), "gate chua phuc vu link"
    return pid, lk["code"]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--n", type=int, default=400, help="so labeler gia")
    a = ap.parse_args()
    os.makedirs(KET_QUA, exist_ok=True)

    goc = json.load(open(SETTING_GOC, encoding="utf-8")) if os.path.exists(SETTING_GOC) else {}
    for k in SETTING_DO:
        if k not in goc:
            goc[k] = requests.get(G + f"/admin/settings/{k}", headers=admin).json()["value"]
    json.dump(goc, open(SETTING_GOC, "w", encoding="utf-8"))
    for k, v in SETTING_DO.items():
        dat(k, v, goc)
    cho_moi_noi_doc_lai_setting(G, admin)
    print("setting do tai:", SETTING_DO)

    mau = dang_ky(["labeler"], "taig3mau", so_thich={"domains": ["Y te"], "languages": ["vi"], "modalities": ["text"]})
    chen_labeler(a.n, mau["id"])
    print(f"da chen {a.n} labeler gia")

    biz = dang_ky(["business"], "taig3biz")
    h.nap(biz, 200_000_000)
    sharer = dang_ky(["labeler"], "taig3sh")
    p_nop = [du_an_nop_bai(biz, a.n + 10) for _ in range(SO_DU_AN_NOP)]
    p_cong, ma_link = du_an_cong_link(biz, sharer)
    print("du an nop bai:", p_nop, "| du an cong link:", p_cong, "link", ma_link)

    t0 = time.time()
    tok = dang_nhap_tat_ca(a.n)
    print(f"dang nhap {len(tok)}/{a.n} labeler trong {time.time() - t0:.1f}s")
    json.dump({"setting_goc": goc, "n": a.n, "tokens": tok, "du_an_nop": p_nop, "du_an_cong": p_cong, "ma_link": ma_link,
               "cau_cong": {v[0]: v[1] for v in CAU_CONG.values()}, "gateway": G, "gate": URL_GATE, "tao_luc": time.time()},
              open(FIXTURE, "w", encoding="utf-8"), ensure_ascii=False)
    print("ghi", FIXTURE)


if __name__ == "__main__":
    main()
