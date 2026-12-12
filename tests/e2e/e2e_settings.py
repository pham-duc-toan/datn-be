# E2E setting dong: admin doi setting qua API → service ap dung cho thao tac moi.
import hashlib
import json, os, subprocess, sys, time, uuid
import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from moi_truong import dat_cau_hoi_cong_cu  # noqa: E402
from moi_truong import G, GOC_REPO, RABBIT_MGMT, TIEN_TO_CONTAINER, URL_GATE, URL_LINK, cho_moi_noi_doc_lai_setting, rabbit_container, sql_container  # noqa: E402,F401
from tro_giup import chi_tien_rut, nap_mau  # noqa: E402
from tro_giup import HAN_CHOT  # noqa: E402
SO_KHOA = len(json.load(open(os.path.join(GOC_REPO, "shared", "settings", "catalog.json"), encoding="utf-8")))

PW = "Matkhau@123"
KQ = {"pass": 0, "fail": 0}
GOC = {}   # gia tri ban dau de tra lai cuoi bai


def kiem(ten, dk, ct=""):
    KQ["pass" if dk else "fail"] += 1
    print(("  PASS " if dk else "  FAIL ") + ten + ("" if dk else " | " + str(ct)[:600]))


def login(e, pw=PW):
    r = requests.post(G + "/auth/login", json={"email": e, "password": pw}); r.raise_for_status()
    return {"Authorization": "Bearer " + r.json()["accessToken"]}


def cho(f, giay=30, buoc=0.5):
    het = time.time() + giay
    while time.time() < het:
        v = f()
        if v:
            return v
        time.sleep(buoc)
    return None


def sql(db, q):
    return subprocess.run(["docker", "exec", sql_container(db), "psql", "-U", f"{db}_user", "-d", f"{db}_db", "-tAc", q],
                          capture_output=True, text=True).stdout.strip()


admin = login("admin@crowd.local"); biz = login("nguoithue1@crowd.local")
lab = {"lab1": login("labeler1@crowd.local"), "lab2": login("labeler2@crowd.local")}
ID = {"lab1": "1f5e19a7-9f58-589b-8c74-45334ff35d05", "lab2": "0398f264-d694-5176-9614-844201175b74"}


def dat(key, value, ly_do="e2e"):
    if key not in GOC:
        GOC[key] = requests.get(G + f"/admin/settings/{key}", headers=admin).json()["value"]
    r = requests.put(G + f"/admin/settings/{key}", headers=admin, json={"value": value, "reason": ly_do})
    return r


def dat_va_cho(key, value, db_kiem=("project",)):
    r = dat(key, value)
    assert r.status_code == 200, r.text
    ver = r.json()["version"]
    # 3.32: moi service doc view v_settings cua admin_db (khong con settings_replica) — cho mot chu ky doc lai.
    assert sql("admin", f"select version from v_settings where key='{key}'") == str(ver), f"v_settings chua co {key} v{ver}"
    cho_moi_noi_doc_lai_setting(G, admin)
    return r.json()


try:
    print("\n[1] API admin/settings")
    r = requests.get(G + "/admin/settings", headers=admin)
    ds = r.json() if r.status_code == 200 else []
    kiem(f"admin liet ke setting ({SO_KHOA} khoa = catalog.json)", r.status_code == 200 and len(ds) == SO_KHOA, (r.status_code, len(ds)))
    kiem("moi setting co kieu, mac dinh, gioi han, nhom", all({"key", "type", "defaultValue", "value", "group", "effect"} <= set(x) for x in ds), ds[:1])
    r = requests.get(G + "/admin/settings", headers=biz)
    kiem("nguoi thue xem setting → 403", r.status_code == 403, r.status_code)
    r = requests.get(G + "/admin/settings", headers={})
    kiem("khong token → 401", r.status_code == 401, r.status_code)
    r = dat("fee.platform_percent", 95)
    kiem("phi 95% vuot tran 90 → 400", r.status_code == 400, r.text)
    r = dat("fee.platform_percent", "30")
    kiem("phi kieu chuoi → 400", r.status_code == 400, r.text)
    r = dat("fee.platform_percent", 25.5)
    kiem("phi so le → 400", r.status_code == 400, r.text)
    r = dat("project.auto_approve", 1)
    kiem("bool nhan so → 400", r.status_code == 400, r.text)
    r = dat("payment.deposit_min_vnd", 600000000)
    kiem("nap toi thieu > nap toi da → bi chan", r.status_code in (400, 409), r.text)
    r = requests.put(G + "/admin/settings/khong.ton.tai", headers=admin, json={"value": 1})
    kiem("khoa khong ton tai → 404", r.status_code == 404, r.status_code)

    print("\n[2] Phi nen tang: 30% → 20% (du an moi tinh theo phi moi)")
    v = dat_va_cho("fee.platform_percent", 20)
    h = requests.get(G + "/admin/settings/fee.platform_percent/history", headers=admin).json()
    kiem("lich su ghi gia tri cu → moi + nguoi doi + ly do", len(h) >= 1 and h[0]["oldValue"] == 30 and h[0]["newValue"] == 20 and h[0]["reason"] == "e2e", h[:1])
    r = requests.post(G + "/projects", headers=biz, json={"name": "[e2e-setting] Phi", "description": "x", "modality": "text", "visibility": "public"})
    pid = r.json()["id"]
    requests.patch(G + f"/projects/{pid}", headers=biz, json={"labelSchema": {"modality": "text", "tools": [
        {"name": "cam_xuc", "kind": "classification", "classes": ["tich_cuc", "tieu_cuc"]}]}}).raise_for_status()
    dat_cau_hoi_cong_cu(biz, pid)
    requests.patch(G + f"/projects/{pid}", headers=biz, json={"pricing": {"rewardVnd": 10000, "slots": 3,
                                                                    "deadline": HAN_CHOT}}).raise_for_status()
    rows = [{"text": "Hang dep, giao nhanh", "name": "a"}, {"text": "Chat luong te", "name": "b"}]
    nap_mau(pid, biz, rows)
    rd = requests.get(G + f"/projects/{pid}/readiness", headers=biz).json()
    kiem("readiness: phi 20%, 2.000d / bai dat, ky quy 3 suat x 12.000 = 36.000",
         rd["platformFeePercent"] == 20 and rd["platformFeePerPassVnd"] == 2000 and rd["estimatedCostVnd"] == 36000, rd)

    print("\n[3] Tu duyet du an (project.auto_approve) + nguong dat chung (project.pass_threshold_percent, chot luc dang — 3.70)")
    dat_va_cho("project.pass_threshold_percent", 70)
    r = requests.patch(G + f"/projects/{pid}", headers=biz, json={"pricing": {"rewardVnd": 10000, "slots": 3, "passThresholdPercent": 60,
                                                                      "deadline": HAN_CHOT}})
    rd = requests.get(G + f"/projects/{pid}/readiness", headers=biz).json()
    pd = requests.get(G + f"/projects/{pid}", headers=biz).json()
    kiem("nguoi thue gui t = 60% → duoc nhan roi BO QUA; du an Nhap hien nguong setting hien hanh 70% (khong con khoang x / y)",
         r.status_code == 200 and pd["passThresholdPercent"] == 70 and "nguong_dat_ngoai_khoang" not in rd["missing"]
         and "passThresholdMin" not in rd["limits"], (r.status_code, pd.get("passThresholdPercent"), rd["limits"]))
    dat_va_cho("project.auto_approve", True)
    requests.post(G + f"/projects/{pid}/publish", headers=biz).raise_for_status()
    st = cho(lambda: requests.get(G + f"/projects/{pid}", headers=biz).json()["status"] == "running", 25)
    kiem("ky quy xong → du an CHAY ngay, khong qua hang doi admin", st, requests.get(G + f"/projects/{pid}", headers=biz).json()["status"])
    kiem("phi chot vao du an la 20%", sql("project", f"select platform_fee_percent from projects where id='{pid}'") == "20",
         sql("project", f"select platform_fee_percent from projects where id='{pid}'"))
    kiem("nguong dat chot vao du an luc dang la 70%", sql("project", f"select pass_threshold_percent from projects where id='{pid}'") == "70",
         sql("project", f"select pass_threshold_percent from projects where id='{pid}'"))
    dat_va_cho("project.pass_threshold_percent", 50)
    kiem("admin ha nguong dat xuong 50% sau khi dang → du an dang chay van giu 70% (khong doi giua chung)",
         requests.get(G + f"/projects/{pid}", headers=biz).json()["passThresholdPercent"] == 70)
    for k in lab:
        cho(lambda: requests.post(G + f"/projects/{pid}/join", headers=lab[k]).status_code in (200, 201, 204, 409), 10)
    # Hai bai (< 3) → chi xet cau vang; du an khong co cau vang → ca hai dat, nhan thuong NGAY (khong treo — 3.52).
    truoc = {k: requests.get(G + "/ledger/me/balance", headers=lab[k]).json()["availableVnd"] for k in lab}
    for k in lab:
        b = None
        for _ in range(20):
            r = requests.post(G + f"/tasks/projects/{pid}/attempt", headers=lab[k])
            if r.status_code in (200, 201):
                b = r.json()
                break
            time.sleep(1)
        # Nhap o frontend (localStorage) — nop gui ca bai mot lan.
        tra_loi = []
        for q in b["questions"]:
            nhan = "tich_cuc" if "dep" in q["content"]["text"] else "tieu_cuc"
            tra_loi.append({"sampleId": q["sampleId"], "data": {"cam_xuc": {"labelIds": [nhan]}}})
        requests.post(G + f"/tasks/attempts/{b['attemptId']}/submit", headers=lab[k], json={"answers": tra_loi}).raise_for_status()
    requests.post(G + f"/projects/{pid}/finish", headers=biz).raise_for_status()
    ok = cho(lambda: all(requests.get(G + "/ledger/me/balance", headers=lab[k]).json()["availableVnd"] == truoc[k] + 10000 for k in lab), 60)
    kiem("2 bai dat → moi labeler +10.000 kha dung ngay (khong treo)", ok,
         {k: requests.get(G + "/ledger/me/balance", headers=lab[k]).json() for k in lab})
    kiem("ledger 2 khoan thu thuong bai dat",
         sql("ledger", f"select count(*) from earnings where project_id='{pid}' and kind='ProjectReward'") == "2",
         sql("ledger", f"select kind, amount_vnd from earnings where project_id='{pid}'"))
    kiem("phi chot 20% → nen tang thu 2 x 2.000",
         sql("ledger", f"select coalesce(sum(amount),0) from transfers where type='RewardPayout' "
                       f"and from_account='escrow:project:{pid}' and to_account='platform:fee'") == "4000",
         "")

    print("\n[4] Gioi han dong: ten du an, so file upload, mat khau")
    dat_va_cho("project.name_max_length", 10)
    r = requests.post(G + "/projects", headers=biz, json={"name": "Ten du an dai hon muoi", "description": "x", "modality": "text", "visibility": "public"})
    kiem("ten 22 ky tu > 10 → 400", r.status_code == 400, r.text)
    r = requests.post(G + "/projects", headers=biz, json={"name": "Ngan", "description": "x", "modality": "image", "visibility": "public"})
    kiem("ten 4 ky tu → tao duoc", r.status_code in (200, 201), r.text)
    pid2 = r.json()["id"]
    dat_va_cho("upload.max_files", 2)
    r = requests.post(G + f"/projects/{pid2}/uploads", headers=biz, json={"files": [{"name": f"{i}.png", "sizeBytes": 100} for i in range(3)]})
    kiem("xin 3 link upload khi tran 2 → 400", r.status_code == 400, r.text)
    r = requests.post(G + f"/projects/{pid2}/uploads", headers=biz, json={"files": [{"name": f"{i}.png", "sizeBytes": 100} for i in range(2)]})
    kiem("xin 2 link → 200", r.status_code == 200, r.text)
    dat_va_cho("identity.password_min_length", 12, ("identity",))
    email = f"e2e-setting-{uuid.uuid4().hex[:8]}@crowd.local"
    r = requests.post(G + "/auth/register", json={"email": email, "username": "u" + hashlib.sha1((email).encode()).hexdigest()[:20], "password": "Abc@12345", "displayName": "x", "roles": ["labeler"]})
    kiem("mat khau 9 ky tu khi toi thieu 12 → 400", r.status_code == 400 and "12" in r.text, r.text)
    r = requests.post(G + "/auth/register", json={"email": email, "username": "u" + hashlib.sha1((email).encode()).hexdigest()[:20], "password": "Abc@12345678", "displayName": "x", "roles": ["labeler"]})
    kiem("mat khau 12 ky tu → dang ky duoc", r.status_code in (200, 201), r.text)

    print("\n[5] Tran ZIP theo setting (3.41: ZIP upload thang len kho — tran kiem luc xin link)")
    dat("dataset.zip_max_bytes", 1048576)
    cho_moi_noi_doc_lai_setting(G, admin)  # 3.32: moi noi doc lai view v_settings moi chu ky
    r = requests.post(G + f"/projects/{pid2}/uploads", headers=biz, json={"files": [{"name": "lon.zip", "sizeBytes": 2 * 1048576}]})
    kiem("xin link ZIP 2 MB khi tran 1 MB → 400 zip_qua_lon", r.status_code == 400 and "zip_qua_lon" in r.text, (r.status_code, r.text[:200]))
    r = requests.post(G + f"/projects/{pid2}/uploads", headers=biz, json={"files": [{"name": "nho.zip", "sizeBytes": 1024}]})
    kiem("xin link ZIP 1 KB → 200, khoa nam trong thu muc zip cua du an", r.status_code == 200 and f"{pid2}/zip/" in r.json()[0]["key"], r.text[:200])

    print("\n[6] Rut tien: tu duyet theo nguong, con lai cho admin duyet / tu choi")
    if requests.get(G + "/ledger/me/balance", headers=lab["lab2"]).json()["availableVnd"] < 70000:
        print("  SKIP rut tien: vi lab2 seed khong du 70.000 (da phu bang tai khoan moi trong e2e_tong_the muc 8)")
    else:
        dat_va_cho("ledger.withdraw_min_vnd", 10000, ("ledger",))
        dat_va_cho("ledger.withdraw_auto_approve_max_vnd", 20000, ("ledger",))
        so_du = lambda: requests.get(G + "/ledger/me/balance", headers=lab["lab2"]).json()["availableVnd"]
        truoc = so_du()

        def rut(so):
            return requests.post(G + "/ledger/withdrawals", headers=dict(lab["lab2"], **{"Idempotency-Key": uuid.uuid4().hex}),
                                 json={"amountVnd": so, "bankAccount": "VCB 0123456789"})

        r = rut(15000)
        kiem("rut 15.000 (≤ nguong 20.000) → tu duyet, cho admin chuyen khoan", r.status_code == 200 and r.json()["state"] == "requested", r.text)
        w1 = r.json()["id"]
        chi_tien_rut(w1)
        xong = cho(lambda: sql("ledger", f"select state from withdrawals where id='{w1}'") == "Completed", 30)
        kiem("lenh tu duyet chuyen khoan xong", xong, sql("ledger", f"select state from withdrawals where id='{w1}'"))
        r = rut(30000)
        kiem("rut 30.000 (> nguong) → cho admin duyet", r.status_code == 200 and r.json()["state"] == "pendingApproval", r.text)
        w2 = r.json()["id"]
        kiem("tien da giu ngay (kha dung giam 45.000)", so_du() == truoc - 45000, (truoc, so_du()))
        time.sleep(3)
        kiem("lenh cho duyet CHUA gui payment-svc", sql("payment", f"select count(*) from payouts where id='{w2}'") == "0", "")
        hang = requests.get(G + "/ledger/admin/withdrawals", headers=admin).json()
        kiem("admin thay lenh trong hang doi", any(x["id"] == w2 for x in hang["items"]), hang)
        kiem("labeler khong vao duoc hang doi admin", requests.get(G + "/ledger/admin/withdrawals", headers=lab["lab2"]).status_code == 403)
        r = requests.post(G + f"/ledger/admin/withdrawals/{w2}/approve", headers=admin)
        kiem("admin duyet → requested", r.status_code == 200 and r.json()["state"] == "requested", r.text)
        r = requests.post(G + f"/ledger/admin/withdrawals/{w2}/approve", headers=admin)
        kiem("duyet lan 2 → 409", r.status_code == 409, r.text)
        chi_tien_rut(w2)
        xong = cho(lambda: sql("ledger", f"select state from withdrawals where id='{w2}'") == "Completed", 30)
        kiem("lenh admin duyet chuyen khoan xong", xong, sql("ledger", f"select state from withdrawals where id='{w2}'"))
        r = rut(25000); w3 = r.json()["id"]
        r = requests.post(G + f"/ledger/admin/withdrawals/{w3}/reject", headers=admin, json={"reason": ""})
        kiem("tu choi khong ly do → 400", r.status_code == 400, r.text)
        r = requests.post(G + f"/ledger/admin/withdrawals/{w3}/reject", headers=admin, json={"reason": "Sai so tai khoan"})
        kiem("admin tu choi → rejected + ly do", r.status_code == 200 and r.json()["state"] == "rejected" and r.json()["failureReason"] == "Sai so tai khoan", r.text)
        kiem("tien ve lai vi (kha dung = truoc - 45.000)", so_du() == truoc - 45000, (truoc, so_du()))
        rec = requests.get(G + "/ledger/admin/reconciliation", headers=admin).json()
        kiem("doi soat so cai van lanh", rec.get("healthy") is True and rec.get("status") != "lech", rec)

    print("\n[7] Nap tien chuyen khoan thu cong")
    vi_dn = lambda: requests.get(G + "/ledger/me/balance", headers=biz).json()["businessAvailableVnd"]
    truoc_dn = vi_dn()
    k = uuid.uuid4().hex
    r = requests.post(G + "/payments/deposits/manual", headers=dict(biz, **{"Idempotency-Key": k}), json={"amountVnd": 500000})
    d = r.json()
    kiem("tao lenh chuyen khoan: co ma noi dung + thong tin tai khoan, khong co link cong",
         r.status_code == 200 and d["transferCode"].startswith("CROWD") and d["bankInfo"] and d["checkoutUrl"] is None and d["provider"] == "manual_transfer", d)
    r2 = requests.post(G + "/payments/deposits/manual", headers=dict(biz, **{"Idempotency-Key": k}), json={"amountVnd": 500000})
    kiem("cung Idempotency-Key → cung lenh", r2.json()["intentId"] == d["intentId"], r2.text)
    r = requests.post(G + f"/payments/deposits/{d['intentId']}/transferred", headers=biz)
    kiem("bao da chuyen → cho admin (nguong tu duyet mac dinh 0)", r.status_code == 200 and r.json()["status"] == "awaitingApproval", r.text)
    hang = requests.get(G + "/payments/admin/deposits", headers=admin).json()
    kiem("admin thay lenh cho doi chieu", any(x["intentId"] == d["intentId"] for x in hang["items"]), hang)
    r = requests.post(G + f"/payments/admin/deposits/{d['intentId']}/approve", headers=admin, json={"bankTxnRef": "FT" + k[:10].upper()})
    kiem("admin duyet → succeeded", r.status_code == 200 and r.json()["status"] == "succeeded", r.text)
    vao = cho(lambda: vi_dn() == truoc_dn + 500000, 20)
    kiem("ledger cong 500.000 vao vi nguoi thue", vao, (truoc_dn, vi_dn()))
    # Dung lai ma sao ke cho lenh khac → chan.
    d2 = requests.post(G + "/payments/deposits/manual", headers=dict(biz, **{"Idempotency-Key": uuid.uuid4().hex}), json={"amountVnd": 100000}).json()
    r = requests.post(G + f"/payments/admin/deposits/{d2['intentId']}/approve", headers=admin, json={"bankTxnRef": "FT" + k[:10].upper()})
    kiem("mot ma sao ke dung cho hai lenh → 409", r.status_code == 409, r.text)
    r = requests.post(G + f"/payments/admin/deposits/{d2['intentId']}/reject", headers=admin, json={"reason": "Khong thay tien ve"})
    kiem("admin tu choi lenh → rejected", r.status_code == 200 and r.json()["status"] == "rejected", r.text)
    dat_va_cho("payment.manual_transfer_auto_approve_max_vnd", 1000000, ("payment",))
    d3 = requests.post(G + "/payments/deposits/manual", headers=dict(biz, **{"Idempotency-Key": uuid.uuid4().hex}), json={"amountVnd": 300000}).json()
    r = requests.post(G + f"/payments/deposits/{d3['intentId']}/transferred", headers=biz)
    kiem("duoi nguong tu duyet 1.000.000 → succeeded ngay", r.status_code == 200 and r.json()["status"] == "succeeded", r.text)
    vao = cho(lambda: vi_dn() == truoc_dn + 800000, 20)
    kiem("ledger cong them 300.000", vao, (truoc_dn, vi_dn()))
    dat_va_cho("payment.manual_transfer_enabled", False, ("payment",))
    r = requests.post(G + "/payments/deposits/manual", headers=dict(biz, **{"Idempotency-Key": uuid.uuid4().hex}), json={"amountVnd": 100000})
    kiem("tat chuyen khoan thu cong → 409", r.status_code == 409, r.text)
    dat_va_cho("payment.deposit_min_vnd", 200000, ("payment",))
    r = requests.post(G + "/payments/deposits", headers=dict(biz, **{"Idempotency-Key": uuid.uuid4().hex}), json={"amountVnd": 100000})
    kiem("nap qua cong 100.000 < toi thieu moi 200.000 → 400", r.status_code == 400, r.text)

    print("\n[8] quality-svc (Python) nhan setting")
    dat("quality.reputation_gold_weight", 0.8)
    # 3.32: quality doc view v_settings cua admin_db vao bo nho, log "Setting <key> = <gia tri>" khi gia tri doi.
    QC = f"{TIEN_TO_CONTAINER}quality"
    ok = cho(lambda: "Setting quality.reputation_gold_weight = 0.8" in subprocess.run(
        ["docker", "logs", "--since", "2m", QC], capture_output=True, text=True, encoding="utf-8", errors="replace").stderr
        + subprocess.run(["docker", "logs", "--since", "2m", QC], capture_output=True, text=True, encoding="utf-8", errors="replace").stdout, 20)
    kiem("quality-svc doc duoc gia tri moi 0.8 tu admin-svc", ok)
    kiem("quality_db khong con bang settings_replica",
         sql("quality", "select count(*) from pg_tables where tablename='settings_replica'") == "0")

finally:
    print("\n[9] Tra setting ve gia tri ban dau")
    for key, v in GOC.items():
        r = requests.put(G + f"/admin/settings/{key}", headers=admin, json={"value": v, "reason": "e2e: tra lai"})
        if r.status_code != 200:
            print("  KHONG tra lai duoc", key, r.text)
    # Cho moi service doc lai (3.32) — bo chay sau (vd e2e_modality) khong gap gioi han da ha (ten du an 10 ky tu...).
    try:
        cho_moi_noi_doc_lai_setting(G, admin)
    except requests.RequestException as ex:
        print("  khong cho duoc chu ky doc lai setting:", ex)
    print(f"\nKET QUA: {KQ['pass']} pass, {KQ['fail']} fail")
