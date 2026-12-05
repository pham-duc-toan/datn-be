# E2E CONG THANH TOAN (FB-03): danh sach cong, ky lenh VNPay, IPN gia bi tu choi (VD-S-02), lenh het han (VD-M-09),
# nap chuyen khoan thu cong (admin duyet / tu choi), chi tien rut bang tay (admin xac nhan da chuyen / khong chuyen duoc).
# Cong that (VNPay / MoMo / ZaloPay) chi bat khi .env co khoa; buoc can cong nao thi bo qua neu cong do khong mo —
# kich ban nay KHONG tra tien that tren cong.
# Chay: python e2e_cong_thanh_toan.py   (stack demo: E2E_PROFILE=demo)
import os, sys, time, uuid
from urllib.parse import parse_qsl, urlsplit
import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from tro_giup import *  # noqa: E402,F401,F403


def nap(u, tien, cong, khoa=None):
    body = {"amountVnd": tien}
    if cong is not None:
        body["provider"] = cong
    return requests.post(G + "/payments/deposits", headers={**u["h"], "Idempotency-Key": khoa or uuid.uuid4().hex}, json=body)


def chuyen_khoan(u, tien):
    r = requests.post(G + "/payments/deposits/manual", headers={**u["h"], "Idempotency-Key": uuid.uuid4().hex}, json={"amountVnd": tien})
    r.raise_for_status()
    return r.json()


def lenh(u, iid):
    return requests.get(G + f"/payments/deposits/{iid}", headers=u["h"]).json()


def kha_dung(u):
    return vi(u).get("businessAvailableVnd", 0)


try:
    biz = dang_ky(["business"], "congtt")
    lab = dang_ky(["labeler"], "congtt-lab")

    # =================================================================================
    print("\n[1] Danh sach cong; chon cong khong mo")
    r = requests.get(G + "/payments/deposits/providers", headers=biz["h"])
    cong = set(r.json()["providers"]) if r.status_code == 200 else set()
    kiem("co chuyen khoan thu cong, khong con cong gia lap", "manual_transfer" in cong and "sandbox" not in cong, r.text)
    kiem("chi gom cong that da cau hinh", cong <= {"vnpay", "momo", "zalopay", "manual_transfer"}, cong)
    r = nap(biz, 50000, "sandbox")
    kiem("cong gia lap da bo → 400 cong_khong_ho_tro", r.status_code == 400 and "cong_khong_ho_tro" in r.text, r.text)
    r = nap(biz, 50000, "paypal")
    kiem("cong la → 400 cong_khong_ho_tro", r.status_code == 400 and "cong_khong_ho_tro" in r.text, r.text)
    r = nap(biz, 50000, None)
    kiem("khong chon cong → 400 thieu_cong", r.status_code == 400 and "thieu_cong" in r.text, r.text)
    kiem("labeler khong nap duoc", nap(lab, 50000, "vnpay").status_code == 403)

    # =================================================================================
    print("\n[2] VNPay: ky lenh, IPN gia bi tu choi")
    if "vnpay" not in cong:
        print("  SKIP: cong VNPay chua cau hinh khoa (.env VNPAY_*)")
    else:
        r = nap(biz, 50000, "vnpay")
        kiem("tao lenh VNPay → checkoutUrl co vnp_SecureHash", r.status_code == 200 and "vnp_SecureHash=" in (r.json()["checkoutUrl"] or ""), r.text)
        d = r.json()
        q = dict(parse_qsl(urlsplit(d["checkoutUrl"]).query))
        kiem("so tien gui VNPay = x100, ma don = intentId", q["vnp_Amount"] == "5000000" and q["vnp_TxnRef"] == d["intentId"].replace("-", ""), q)
        kiem("vnp_IpAddr la IP nguoi dung (khong rong)", len(q.get("vnp_IpAddr", "")) >= 7, q)
        ipn = {"vnp_TxnRef": q["vnp_TxnRef"], "vnp_Amount": q["vnp_Amount"], "vnp_ResponseCode": "00",
               "vnp_TransactionStatus": "00", "vnp_TransactionNo": "99999999", "vnp_SecureHash": "ab" * 64}
        r = requests.get(G + "/payments/webhooks/vnpay", params=ipn)
        kiem("IPN gia (chu ky sai) → RspCode 97", r.status_code == 200 and r.json()["RspCode"] == "97", r.text)
        time.sleep(1)
        kiem("IPN gia khong cong tien: lenh van pending", lenh(biz, d["intentId"])["status"] == "pending", lenh(biz, d["intentId"]))
        khac = dang_ky(["business"], "congtt-khac")
        kiem("doanh nghiep khac sync lenh nay → 404 (BOLA)",
             requests.post(G + f"/payments/deposits/{d['intentId']}/sync", headers=khac["h"]).status_code == 404)

        print("\n[3] Doi soat (VD-M-09): lenh qua cong qua han chua tra → het_han")
        dat_va_cho("payment.deposit_lookup_after", 60, ["payment"])
        dat_va_cho("payment.deposit_reconcile_interval", 5, ["payment"])
        d = nap(biz, 15000, "vnpay").json()
        sql("payment", f"update payment_intents set created_at = now() - interval '3 days' where id = '{d['intentId']}'")
        ok = cho(lambda: lenh(biz, d["intentId"])["status"] == "failed", 60, 1)
        l = lenh(biz, d["intentId"])
        kiem("lenh qua payment.deposit_expire_after → failed het_han", ok and l["failureCode"] == "het_han", l)

    if "momo" in cong:
        r = requests.post(G + "/payments/webhooks/momo", json={"partnerCode": "MOMO", "orderId": uuid.uuid4().hex, "amount": 75000,
                                                              "resultCode": 0, "signature": "ab"})
        kiem("IPN MoMo gia (chu ky sai) → 400", r.status_code == 400, r.status_code)

    # =================================================================================
    print("\n[4] Nap chuyen khoan: bao da chuyen → admin tu choi / duyet; mot ma giao dich chi duyet mot lan")
    d = chuyen_khoan(biz, 60000)
    kiem("lenh chuyen khoan co noi dung CROWD... va thong tin tai khoan", d["transferCode"].startswith("CROWD") and d["bankInfo"], d)
    r = requests.post(G + f"/payments/deposits/{d['intentId']}/transferred", headers=biz["h"])
    kiem("bao da chuyen → cho admin doi chieu", r.status_code == 200 and r.json()["status"] == "awaitingApproval", r.text)
    hang = requests.get(G + "/payments/admin/deposits", headers=admin).json()
    kiem("admin thay lenh trong hang cho duyet", any(x["intentId"] == d["intentId"] for x in hang["items"]), hang)
    r = requests.post(G + f"/payments/admin/deposits/{d['intentId']}/reject", headers=admin, json={"reason": ""})
    kiem("tu choi khong ly do → 400", r.status_code == 400, r.text)
    r = requests.post(G + f"/payments/admin/deposits/{d['intentId']}/reject", headers=admin, json={"reason": "Không thấy tiền về tài khoản"})
    kiem("tu choi co ly do → rejected", r.status_code == 200 and r.json()["status"] == "rejected", r.text)

    truoc = kha_dung(biz)
    ma = "E2E-CK-" + uuid.uuid4().hex[:12]
    d1 = chuyen_khoan(biz, 70000)
    requests.post(G + f"/payments/deposits/{d1['intentId']}/transferred", headers=biz["h"]).raise_for_status()
    r = requests.post(G + f"/payments/admin/deposits/{d1['intentId']}/approve", headers=admin, json={"bankTxnRef": ma})
    kiem("admin duyet → succeeded", r.status_code == 200 and r.json()["status"] == "succeeded", r.text)
    kiem("vi +70.000", cho(lambda: kha_dung(biz) == truoc + 70000, 20), (truoc, vi(biz)))
    d2 = chuyen_khoan(biz, 70000)
    requests.post(G + f"/payments/deposits/{d2['intentId']}/transferred", headers=biz["h"]).raise_for_status()
    r = requests.post(G + f"/payments/admin/deposits/{d2['intentId']}/approve", headers=admin, json={"bankTxnRef": ma})
    kiem("dung lai ma giao dich ngan hang cho lenh khac → bi chan", r.status_code == 409 or "ma_giao_dich_trung" in r.text, r.text)

    # =================================================================================
    print("\n[5] Chi tien rut bang tay: quyen, lenh khong ton tai")
    kiem("doanh nghiep vao hang chi tien → 403", requests.get(G + "/payments/admin/payouts", headers=biz["h"]).status_code == 403)
    r = requests.get(G + "/payments/admin/payouts", headers=admin)
    kiem("admin xem hang cho chi", r.status_code == 200 and "items" in r.json(), r.text)
    r = requests.post(G + f"/payments/admin/payouts/{uuid.uuid4()}/paid", headers=admin, json={"bankTxnRef": "X"})
    kiem("xac nhan lenh chi khong ton tai → 404", r.status_code == 404, r.text)

    # =================================================================================
    if "momo" in cong and "vnpay" in cong:
        print("\n[6] Admin tat cong MoMo")
        dat_va_cho("payment.enabled_providers", "vnpay", ["payment"])
        r = nap(biz, 50000, "momo")
        kiem("momo bi tat → 400", r.status_code == 400 and "cong_khong_ho_tro" in r.text, r.text)
        kiem("danh sach cong khong con momo", "momo" not in requests.get(G + "/payments/deposits/providers", headers=biz["h"]).json()["providers"])
finally:
    for k, v in GOC.items():
        requests.put(G + f"/admin/settings/{k}", headers=admin, json={"value": v, "reason": "tra lai sau e2e"})
    print(f"\n== KET QUA: {KQ['pass']} PASS, {KQ['fail']} FAIL")
    for l in KQ["loi"]:
        print("   FAIL:", l)
