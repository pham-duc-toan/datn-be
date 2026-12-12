# E2E DOI SOAT BANG JOB (kien truc 3.48): so cai chep sang ClickHouse, khep so tung ngay, doi chieu toan bo dinh ky,
# quet tien treo, doi soat lenh nap / rut cua payment voi so cai.
# Kiem:
#   [1] ket qua co san, khop; ban sao ClickHouse du so lan chuyen cua ngay da khep
#   [2] sua thang so du mot tai khoan (gia lap gian lan) → doi chieu toan bo bao LECH + email doi ky thuat; tra lai → khop
#   [3] payment co lenh nap thanh cong ma so cai khong ghi → doi soat lai ngay do bao lech + DUNG MOT email ky thuat (3.74: khong
#       con bang manual_actions / viec tay); xoa → khop
#   [4] lenh rut da duyet ma admin chua chuyen khoan (lui gio lenh) → admin nhan MOT thong bao "Lenh rut tien chua duoc chuyen" co
#       link /admin/chi-tien?id= (3.66; quet lai khong them); admin bam "Da chuyen" → het treo
# Chay: python e2e_doi_soat.py   (stack demo: E2E_PROFILE=demo). Chay MOT MINH (sua so du tai khoan).
import os, subprocess, sys, time, uuid
from datetime import datetime, timedelta, timezone
import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from tro_giup import *  # noqa: E402,F401,F403
from moi_truong import MAILPIT  # noqa: E402

VN = timezone(timedelta(hours=7))
OPS = "ops-e2e@crowd.local"


def ch(q):
    return subprocess.run(["docker", "exec", f"{TIEN_TO_CONTAINER}ch-gate", "clickhouse-client", "-q", q],
                          capture_output=True, text=True, encoding="utf-8").stdout.strip()


def so_cai():
    return requests.get(G + "/ledger/admin/reconciliation", headers=admin).json()


def cong(ngay=None):
    ds = requests.get(G + "/payments/admin/reconciliation?days=60", headers=admin).json()
    return ds if ngay is None else [d for d in ds if d["day"] == ngay]


def moi_hon(d, t0):
    return d is not None and datetime.fromisoformat(d["checkedAt"]) > t0


def email_canh_bao(tu_khoa, t0):
    r = requests.get(f"{MAILPIT}/api/v1/search", params={"query": f'to:"{OPS}"', "limit": 20}).json()
    return [m["Subject"] for m in r.get("messages", [])
            if tu_khoa in m["Subject"] and datetime.fromisoformat(m["Created"].replace("Z", "+00:00")) > t0]


tai_khoan_sua = None
lenh_gia = None
lenh_rut = None
t_bat_dau = datetime.now(timezone.utc)
try:
    dat_va_cho("ops.alert_email", OPS, ("notification", "ledger", "payment"))

    print("\n[1] Ket qua doi soat co san va khop")
    rec = so_cai()
    hom_qua = (datetime.now(VN).date() - timedelta(days=1)).isoformat()
    kiem("so noi bo: trang thai khop", rec.get("status") == "khop" and rec.get("healthy") is True, {k: rec.get(k) for k in ("status", "lastClosedDay")})
    kiem("da khep so toi hom qua (hoac hom kia neu vua qua nua dem)",
         rec.get("lastClosedDay") is not None and rec["lastClosedDay"] >= (datetime.now(VN).date() - timedelta(days=2)).isoformat(), rec.get("lastClosedDay"))
    kiem("moi ngay da khep deu khop", rec["days"] and all(d["status"] == "khop" for d in rec["days"]),
         [(d["day"], d["status"]) for d in rec["days"] if d["status"] != "khop"])
    kiem("da co lan doi chieu toan bo, khop", rec.get("lastFullCheck") and rec["lastFullCheck"]["status"] == "khop", rec.get("lastFullCheck"))
    kiem("quet tien treo co ket qua", rec.get("stuck") is not None, rec.get("stuck"))
    ngay = rec["lastClosedDay"]
    d0 = datetime.fromisoformat(ngay).replace(tzinfo=VN)
    pg = sql("ledger", f"select count(*) from transfers where created_at >= '{d0.isoformat()}' and created_at < '{(d0 + timedelta(days=1)).isoformat()}'")
    kiem(f"ban sao ClickHouse du so lan chuyen ngay {ngay} = Postgres = so tren ket qua",
         ch(f"select count() from ledger.transfers final where ngay = '{ngay}'") == pg == str(rec["days"][0]["transferCount"]),
         (ch(f"select count() from ledger.transfers final where ngay = '{ngay}'"), pg, rec["days"][0]["transferCount"]))
    kiem("lan chuyen moi sang ban sao trong vai giay",
         cho(lambda: ch("select count() from ledger.transfers final") == sql("ledger", "select count(*) from transfers"), 30),
         (ch("select count() from ledger.transfers final"), sql("ledger", "select count(*) from transfers")))
    r = requests.post(G + "/ledger/admin/reconciliation/run", headers=admin)
    kiem("admin bam doi soat ngay → 202", r.status_code == 202, r.status_code)
    kiem("labeler khong goi duoc", requests.post(G + "/ledger/admin/reconciliation/run",
                                                 headers=dang_ky(["labeler"], "doisoat-lab")["h"]).status_code == 403)

    print("\n[2] Sua thang so du mot tai khoan → doi chieu toan bo bao lech")
    tai_khoan_sua = sql("ledger", "select code from accounts where code like 'labeler:%:available' order by code limit 1")
    t0 = datetime.now(timezone.utc)
    sql("ledger", f"update accounts set balance = balance + 1 where code = '{tai_khoan_sua}'")
    requests.post(G + "/ledger/admin/reconciliation/run?full=true", headers=admin).raise_for_status()
    kiem("doi chieu toan bo phat hien 1 tai khoan lech",
         cho(lambda: moi_hon(so_cai().get("lastFullCheck"), t0) and so_cai()["lastFullCheck"]["status"] == "lech", 90),
         so_cai().get("lastFullCheck"))
    full = so_cai()
    kiem("trang tong: lech, khong lanh", full["status"] == "lech" and full["healthy"] is False, full["status"])
    kiem("chi tiet ky thuat neu dung tai khoan", tai_khoan_sua in full["lastFullCheck"]["technicalDetail"],
         full["lastFullCheck"]["technicalDetail"][:300])
    kiem("tom tat bang loi thuong (khong lo ma tai khoan)", tai_khoan_sua not in full["lastFullCheck"]["summary"], full["lastFullCheck"]["summary"])
    kiem("email bao doi ky thuat", cho(lambda: email_canh_bao("so_du_lech", t0), 60), email_canh_bao("", t0))
    sql("ledger", f"update accounts set balance = balance - 1 where code = '{tai_khoan_sua}'")
    tai_khoan_sua = None
    t1 = datetime.now(timezone.utc)
    requests.post(G + "/ledger/admin/reconciliation/run?full=true", headers=admin).raise_for_status()
    kiem("tra lai so du → doi chieu toan bo khop lai",
         cho(lambda: moi_hon(so_cai().get("lastFullCheck"), t1) and so_cai()["lastFullCheck"]["status"] == "khop", 90),
         so_cai().get("lastFullCheck"))

    print("\n[3] Payment co lenh nap thanh cong ma so cai khong ghi → doi soat lai ngay do")
    ds = [d for d in cong() if d["provider"] == "*"]
    kiem("doi soat payment ↔ so cai co ket qua, moi ngay khop", ds and all(d["ledgerStatus"] == "khop" for d in ds),
         [(d["day"], d["ledgerStatus"]) for d in ds if d["ledgerStatus"] != "khop"])
    ngay_cong = ds[0]["day"]
    luc = datetime.fromisoformat(ngay_cong).replace(tzinfo=VN) + timedelta(hours=10)
    ma_gia = str(uuid.uuid4())
    # Chep mot lenh nap thanh cong co san, doi ma + so tien + ngay: payment noi "da thu tien" nhung so cai khong co lan chuyen.
    sql("payment", f"create temp table t as select * from payment_intents where status = 'Succeeded' limit 1; "
                   f"update t set id = '{ma_gia}', idempotency_key = 'e2e-doisoat-{ma_gia}', provider = 'manual_transfer', "
                   f"provider_txn_id = 'E2E-{ma_gia[:12]}', transfer_code = null, amount_vnd = 123000, "
                   f"created_at = '{luc.isoformat()}', completed_at = '{luc.isoformat()}'; "
                   f"insert into payment_intents select * from t")
    lenh_gia = ma_gia
    kiem("da chen lenh nap gia (can it nhat mot lenh nap thanh cong trong seed)",
         sql("payment", f"select count(*) from payment_intents where id = '{ma_gia}'") == "1")
    t2 = datetime.now(timezone.utc)
    kiem("ngay sai dinh dang → 400", requests.post(G + "/payments/admin/reconciliation/run?day=04-12-2026", headers=admin).status_code == 400)
    requests.post(G + f"/payments/admin/reconciliation/run?day={ngay_cong}", headers=admin).raise_for_status()

    def dong_cong(p):
        ds = [d for d in cong(ngay_cong) if d["provider"] == p]
        return ds[0] if ds else None
    kiem(f"doi soat lai ngay {ngay_cong}: kenh chuyen khoan lech so cai",
         cho(lambda: moi_hon(dong_cong("manual_transfer"), t2) and dong_cong("manual_transfer")["ledgerStatus"] == "lech", 60),
         dong_cong("manual_transfer"))
    kiem("dong tong ngay cung lech, 1 truong hop", dong_cong("*")["ledgerStatus"] == "lech" and dong_cong("*")["mismatchCount"] == 1, dong_cong("*"))
    kiem("ket qua khong con cot phia cong", "gatewayStatus" not in dong_cong("*"), list(dong_cong("*").keys()))
    kiem("tom tat bang loi thuong (khong lo ma lenh)", "giao dịch" in dong_cong("manual_transfer")["summary"]
         and ma_gia not in dong_cong("manual_transfer")["summary"], dong_cong("manual_transfer")["summary"])
    kiem("chi tiet ky thuat neu dung ma lenh, loai chua_ghi_so",
         ma_gia in dong_cong("manual_transfer")["technicalDetail"] and "chua_ghi_so" in dong_cong("manual_transfer")["technicalDetail"],
         dong_cong("manual_transfer")["technicalDetail"][:300])
    ma_ngan = ma_gia.replace("-", "")[:8].upper()
    CHU_DE_NAP = "Nạp tiền thành công nhưng ví chưa được cộng"
    kiem("doi ky thuat nhan email ky thuat: nap thanh cong nhung vi chua duoc cong (nhac dung lenh)",
         bool(thu_toi(OPS, CHU_DE_NAP, ma_ngan, 60)), email_canh_bao(CHU_DE_NAP, t_bat_dau))
    kiem("bang manual_actions cua admin da bo (3.74)", sql("admin", "select to_regclass('public.manual_actions') is null") == "t")
    requests.post(G + f"/payments/admin/reconciliation/run?day={ngay_cong}", headers=admin).raise_for_status()
    time.sleep(3)
    kiem("doi soat lai lan nua khong gui email trung (ma ca tat dinh)", len(thu_toi(OPS, CHU_DE_NAP, ma_ngan, 5) or []) == 1)
    sql("payment", f"delete from payment_intents where id = '{ma_gia}'")
    lenh_gia = None
    t3 = datetime.now(timezone.utc)
    requests.post(G + f"/payments/admin/reconciliation/run?day={ngay_cong}", headers=admin).raise_for_status()
    kiem("bo lenh gia → ngay do khop lai",
         cho(lambda: moi_hon(dong_cong("*"), t3) and dong_cong("*")["ledgerStatus"] == "khop", 60), dong_cong("*"))

    print("\n[4] Lenh rut da duyet ma admin chua chuyen khoan qua lau → admin nhan MOT thong bao (3.66)")
    toi_thieu = int(sql("admin", "select value from v_settings where key = 'ledger.withdraw_min_vnd'") or "50000")
    lab = None
    for dong in sql("ledger", f"select split_part(code, ':', 2) from accounts where code like 'labeler:%:available' "
                              f"and balance >= {toi_thieu} order by balance desc limit 20").splitlines():
        # Chi dung tai khoan do E2E tao (khong rut tien cua du lieu seed ma bo khac dua vao).
        email = sql("identity", f"select email from users where id = '{dong}' and email like 'e2e-%'")
        r = login_raw(email) if email else None
        if r is not None and r.status_code == 200:
            lab = {"id": dong, "h": hdr(r.json()["accessToken"])}
            break
    kiem("co labeler E2E du tien de rut (chay e2e_so_cai_chuyen_khoan truoc neu DB vua seed lai)", lab is not None)
    dat_va_cho("ledger.withdraw_auto_approve", True, ("ledger",))
    dat_va_cho("ledger.withdraw_auto_approve_max_vnd", 100000000, ("ledger",))
    r = requests.post(G + "/ledger/withdrawals", headers=dict(lab["h"], **{"Idempotency-Key": uuid.uuid4().hex}),
                      json={"amountVnd": toi_thieu, "bankAccount": "VCB-0123456789"})
    kiem("rut tien → lenh duoc tu duyet, cho admin chuyen khoan", r.status_code == 200, r.text[:200])
    lenh_rut = r.json().get("withdrawalId") or r.json().get("id")
    kiem("lenh o trang thai Requested", sql("ledger", f"select state from withdrawals where id = '{lenh_rut}'") == "Requested",
         sql("ledger", f"select state from withdrawals where id = '{lenh_rut}'"))
    kiem("lenh chi nam trong hang cho chi cua admin",
         cho(lambda: sql("payment", f"select status from payouts where id = '{lenh_rut}'") == "Requested", 30),
         sql("payment", f"select status from payouts where id = '{lenh_rut}'"))
    # Gia lap da 2 ngay (setting nho nhat 15 phut — khong cho that).
    sql("ledger", f"update withdrawals set created_at = created_at - interval '2 days', "
                  f"reviewed_at = reviewed_at - interval '2 days' where id = '{lenh_rut}'")
    t4 = datetime.now(timezone.utc)
    requests.post(G + "/ledger/admin/reconciliation/run", headers=admin).raise_for_status()
    link_lenh = f"/admin/chi-tien?id={lenh_rut}"

    def thong_bao_admin():
        ds = requests.get(G + "/notifications/me?pageSize=100", headers=admin).json().get("items", [])
        return [x for x in ds if x.get("link") == link_lenh]
    tb = cho(thong_bao_admin, 60)
    kiem("quet tien treo: admin co MOT thong bao 'Lenh rut tien chua duoc chuyen' co link toi dung lenh (/admin/chi-tien?id=)",
         bool(tb) and len(tb) == 1 and tb[0]["title"] == "Lệnh rút tiền chưa được chuyển" and "chưa được chuyển" in tb[0]["body"], tb)
    kiem("thong bao bang loi thuong: nhac so tien + 'vao Chi tien rut', khong chu ky thuat",
         bool(tb) and f"{toi_thieu:,}".replace(",", ".") in tb[0]["body"] and "Chi tiền rút" in tb[0]["body"]
         and not any(t in (tb[0]["title"] + tb[0]["body"]).lower() for t in ("queue", "event", "outbox", "worker")), tb and tb[0]["body"])
    kiem("lenh da duoc danh dau da bao (payout_overdue_notified_at)",
         sql("ledger", f"select payout_overdue_notified_at is not null from withdrawals where id = '{lenh_rut}'") == "t")
    kiem("ket qua quet tien treo bao lech", cho(lambda: moi_hon(so_cai().get("stuck"), t4) and so_cai()["stuck"]["status"] == "lech", 30),
         so_cai().get("stuck"))
    kiem("khong con viec tay 'rut_tien_treo' (bang manual_actions da bo)", sql("admin", "select to_regclass('public.manual_actions') is null") == "t")
    t4b = datetime.now(timezone.utc)
    requests.post(G + "/ledger/admin/reconciliation/run", headers=admin).raise_for_status()
    cho(lambda: moi_hon(so_cai().get("stuck"), t4b), 60)
    kiem("quet lai khong them thong bao (moi lenh bao dung MOT lan)", len(thong_bao_admin()) == 1, thong_bao_admin())
    chi_tien_rut(lenh_rut, "E2E-DOISOAT-" + uuid.uuid4().hex[:8])
    kiem("admin xac nhan da chuyen → lenh rut hoan tat",
         cho(lambda: sql("ledger", f"select state from withdrawals where id = '{lenh_rut}'") == "Completed", 60),
         sql("ledger", f"select state from withdrawals where id = '{lenh_rut}'"))
    t5 = datetime.now(timezone.utc)
    requests.post(G + "/ledger/admin/reconciliation/run", headers=admin).raise_for_status()
    kiem("het treo → quet tien treo khop",
         cho(lambda: moi_hon(so_cai().get("stuck"), t5) and so_cai()["stuck"]["status"] == "khop", 60), so_cai().get("stuck"))
finally:
    if tai_khoan_sua:
        sql("ledger", f"update accounts set balance = balance - 1 where code = '{tai_khoan_sua}'")
    if lenh_gia:
        sql("payment", f"delete from payment_intents where id = '{lenh_gia}'")
        requests.post(G + f"/payments/admin/reconciliation/run?day={ngay_cong}", headers=admin)  # ket qua ngay ve lai khop
    if lenh_rut:
        sql("ledger", f"update withdrawals set created_at = created_at + interval '2 days', "
                      f"reviewed_at = reviewed_at + interval '2 days' where id = '{lenh_rut}' and created_at < now() - interval '1 day'")
    for key, v in GOC.items():
        requests.put(G + f"/admin/settings/{key}", headers=admin, json={"value": v, "reason": "e2e doi soat: tra lai"})
    print(f"\n== KET QUA: {KQ['pass']} PASS, {KQ['fail']} FAIL")
    for l in KQ["loi"]:
        print("   FAIL:", l)
