# E2E CONG LINK BO CAU DA LOAI (kien truc 3.50, cach A): cau bi loai SAU khi gate da nap du an vao bo nho thi gate bo
# cau do o lan doc lai ke tiep (doc tang dan view v_gate_excluded), khong phat cho khach nua. Phien mo truoc luc loai
# ma nop sau thi chi tinh tien cac cau con hieu luc; tien da tra truoc do khong dong toi.
# Chay: python e2e_cong_bo_cau_loai.py   (stack demo: E2E_PROFILE=demo)
import os, sys
import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from tro_giup import *  # noqa: E402,F401,F403
from moi_truong import INTERNAL_KEY, URL_GATE  # noqa: E402

pid = None
biz = None
TS = "XXXX.DUMMY.TOKEN.XXXX"  # token dummy cua khoa test Turnstile (luon dat)
CAU = {"t1": "Mot con cho nho", "t2": "Meo trang tren ghe", "t3": "Cho chay ngoai san", "t4": "Meo bat chuot",
       "v1": "Con cho dang sua", "v2": "Con meo dang ngu"}


def cong(pid):
    r = requests.get(URL_GATE + "/internal/catalog", headers={"X-Internal-Key": INTERNAL_KEY})
    r.raise_for_status()
    return next((p for p in r.json()["projects"] if p["projectId"] == pid), None)


def phien(code, ip):
    return requests.post(URL_GATE + f"/g/{code}/sessions", headers={"X-Forwarded-For": ip}, json={"turnstileToken": TS})


def cau_cua(s):
    return {q["sampleId"] for q in s["questions"]}


try:
    print("\n[1] Du an van ban bat cong link: gate nap 4 cau that + 2 cau vang")
    dat_va_cho("gate.cache_refresh_interval", 2, ("gate",))
    dat_va_cho("gate.countdown", 0, ("gate",))
    dat_va_cho("task.report_auto_exclude", 2, ("project",))
    biz = dang_ky(["business"], "cong-loai")
    nap_chuyen_khoan(biz, 500000)
    cho(lambda: vi(biz)["businessAvailableVnd"] >= 500000, 30)
    pid, ids = tao_du_an(biz, "Cong bo cau loai", CAU, classes=("cho", "meo"), thuong=10000, suat=3,
                         vang=[("v1", "cho", "qualityCheck"), ("v2", "meo", "qualityCheck")])
    requests.patch(G + f"/projects/{pid}", headers=biz["h"], json={"channels": {
        "allowProfessional": True, "allowLinkGateway": True, "allowCollaborative": False, "gateBudgetVnd": 12200}}).raise_for_status()
    publish_va_duyet(biz, pid)
    kiem("gate nap du an: 4 cau that, 2 cau vang", cho(lambda: (lambda p: p is not None and p["realSamples"] == 4
                                                                   and p["goldItems"] == 2)(cong(pid)), 40), cong(pid))

    sh = dang_ky(["labeler"], "cong-loai-sh")
    lk = requests.post(G + "/links", headers=sh["h"], json={"url": "https://example.com/cong-bo-cau-loai-" + TAG})
    lk.raise_for_status()
    code = lk.json()["code"]
    kiem("link len cong", cho(lambda: requests.get(URL_GATE + f"/g/{code}").status_code == 200, 40))

    # Mo phien den khi co mot phien chua cau t1 (gate chon ngau nhien 2 cau that moi phien) — nop SAU khi loai.
    mo_truoc = None
    for i in range(40):
        r = phien(code, f"198.51.100.{10 + i}")
        if r.status_code == 200 and ids["t1"] in cau_cua(r.json()):
            mo_truoc = (r.json(), f"198.51.100.{10 + i}")
            break
    kiem("truoc khi loai: gate van phat cau t1", mo_truoc is not None)

    print("\n[2] Hai labeler bao cung cau t1 → project-svc tu loai; gate bo cau o lan doc lai ke tiep")
    for ten in ("cong-loai-l1", "cong-loai-l2"):
        u = dang_ky(["labeler"], ten)
        tham_gia(u, pid)
        x = bat_dau(u, pid, 20)
        requests.post(G + f"/tasks/attempts/{x['attemptId']}/reports", headers=u["h"],
                      json={"sampleId": ids["t1"], "reason": "inappropriate"}).raise_for_status()
    kiem("cau t1 da loai (excluded_at), view v_gate_excluded co cau, v_gate_samples khong con",
         sql("project", f"select excluded_at is not null from samples where id = '{ids['t1']}'") == "t"
         and sql("project", f"select count(*) from v_gate_excluded where sample_id = '{ids['t1']}'") == "1"
         and sql("project", f"select count(*) from v_gate_samples where sample_id = '{ids['t1']}'") == "0")
    kiem("gate con 3 cau that (khong nap lai ca du an)", cho(lambda: (cong(pid) or {}).get("realSamples") == 3, 30), cong(pid))

    thay = set()
    for i in range(15):
        r = phien(code, f"198.51.100.{60 + i}")
        if r.status_code == 200:
            thay |= cau_cua(r.json())
    kiem("15 phien moi: khong phien nao co cau t1, van phat cac cau con lai",
         ids["t1"] not in thay and len(thay & {ids["t2"], ids["t3"], ids["t4"]}) > 0, thay)

    print("\n[3] Phien mo truoc luc loai, nop sau: chi tinh cau con hieu luc")
    if mo_truoc is not None:
        s, ip = mo_truoc
        tra = {}
        for q in s["questions"]:
            ten = next(k for k, v in CAU.items() if v == q["content"]["text"])
            tra[q["sampleId"]] = {"nhan": {"labelIds": ["cho" if ten in ("t1", "t3", "v1") else "meo"]}}
        n = requests.post(URL_GATE + f"/g/sessions/{s['sessionId']}/submit", headers={"X-Forwarded-For": ip}, json={"answers": tra})
        kiem("nop phien cu → 200 (khach van qua link)", n.status_code == 200, n.text)
        so_that = len([q for q in s["questions"] if q["sampleId"] in {ids["t2"], ids["t3"], ids["t4"]}])
        kiem("event gate.solved chi dem cau con hieu luc (bo cau t1)",
             cho(lambda: sql("gate", "select coalesce(max(jsonb_array_length(envelope_json->'payload'->'labels')), -1) from outbox "
                                     f"where event_type = 'gate.solved' and envelope_json->'payload'->>'projectId' = '{pid}'") == str(so_that), 20),
             sql("gate", f"select envelope_json->'payload' from outbox where event_type = 'gate.solved' "
                         f"and envelope_json->'payload'->>'projectId' = '{pid}'"))
finally:
    # Don du an: gate chia khach NGAU NHIEN giua cac du an cong link con ngan sach — de lai du an nay thi bo e2e_p2
    # chay sau nhan nham cau cua no. Tam dung roi huy (hoan ky quy con lai).
    if pid is not None and biz is not None:
        requests.post(G + f"/projects/{pid}/pause", headers=biz["h"])
        requests.post(G + f"/projects/{pid}/cancel", headers=biz["h"], json={"reason": "e2e don dep"})
        cho(lambda: cong(pid) is None, 30)
    for key, v in GOC.items():
        requests.put(G + f"/admin/settings/{key}", headers=admin, json={"value": v, "reason": "e2e cong bo cau loai: tra lai"})
    print(f"\nKET QUA: {KQ['pass']} pass, {KQ['fail']} fail")
    for x in KQ["loi"]:
        print("   - FAIL:", x)
