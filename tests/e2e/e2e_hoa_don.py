# E2E THONG KE CHI TIEU CUA NGUOI THUE + XUAT BAN KE PDF (C30, kien truc 3.72) — thay trang "Hoa don" cu.
# Da bo hoa don tu xuat (worker, bang invoices, so tang dan, API /ledger/invoices*). Con: bang tong hop theo (nguoi thue, ngay VN,
# du an) cong CUNG giao dich ghi so, 3 API doc (summary / projects / monthly) + "Xuat hoa don" = file PDF dung khi bam
# (toi da 12 thang, gateway gioi han so lan / phut). Khong tinh thue (kien truc 3.50): ban ke ghi "khong phai hoa don GTGT".
# Chay: python e2e_hoa_don.py   (stack demo: E2E_PROFILE=demo)
import os, sys, time, uuid
from datetime import datetime, timedelta, timezone
import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from tro_giup import *  # noqa: E402,F401,F403

VN = timezone(timedelta(hours=7))
HOM_NAY = datetime.now(VN).date()
# Tai khoan tao moi trong test nay → moi khoang chua hom nay deu cho cung ket qua. Lay [hom qua, ngay mai] de khong lech qua nua dem.
TU = (HOM_NAY - timedelta(days=1)).isoformat()
DEN = (HOM_NAY + timedelta(days=1)).isoformat()
KHOANG = f"from={TU}&to={DEN}"
SPENDING = "/ledger/me/spending"


def code(r):
    try:
        return r.json().get("code")
    except ValueError:
        return None


def lay(u, duong, **tham_so):
    return requests.get(G + SPENDING + duong, headers=u["h"], params=tham_so)


try:
    # So lan xuat PDF / phut tinh o gateway (mac dinh 5): dua len cao de cac buoc duoi khong bi chan nham; muc [5] tu ha thap de thu.
    dat_va_cho("gateway.rate_limit_export_per_minute", 1000000, ["gateway"])

    print("\n[1] Tao chi tieu: nap 1.000.000, du an 3 cau (thuong 60.000 / suat, phi 30%, 3 suat), 1 labeler lam, ket thuc som → cham → tra thuong → hoan phan du")
    biz = dang_ky(["business"], "hoadon")
    lab = dang_ky(["labeler"], "hoadon-lab")
    nap_chuyen_khoan(biz, 1000000)
    cho(lambda: vi(biz)["businessAvailableVnd"] == 1000000, 20)
    pid, _ = tao_du_an(biz, "Chi tieu", {"h1": "mot", "h2": "hai", "h3": "ba"}, 1, 1, 20000)
    ten_du_an = requests.get(G + f"/projects/{pid}", headers=biz["h"]).json()["name"]
    publish_va_duyet(biz, pid)
    tham_gia(lab, pid)
    kiem("labeler lam ca bai 3 cau", lam_het(lab, pid, lambda t: "a") == 3)
    ket_thuc_som(biz, pid)
    kiem("bai dat → ledger tra thuong", cho(lambda: requests.get(G + f"/ledger/projects/{pid}/cost", headers=biz["h"]).json().get("paidAttempts") == 1, 60))
    # Ky quy = 3 suat x (60.000 + phi 30% = 18.000) = 234.000; 1 bai dat: thuong 60.000 + phi 18.000; hoan 2 suat con lai = 156.000.
    kiem("du an Hoan thanh → ledger hoan phan ky quy du ve vi (vi = 1.000.000 - 78.000)",
         cho(lambda: vi(biz)["businessAvailableVnd"] == 1000000 - 78000, 60), vi(biz))
    time.sleep(2)

    print("\n[2] Thong ke: so tong, bang theo du an, bieu do theo thang — cung so voi so cai")
    r = lay(biz, "/summary", **{"from": TU, "to": DEN})
    s = r.json()
    kiem("tong: da nap 1.000.000, ky quy 234.000, thuong 60.000, cong link 0, phi 18.000, hoan 156.000",
         r.status_code == 200 and (s["depositedVnd"], s["reservedVnd"], s["rewardPaidVnd"], s["gatePaidVnd"], s["platformFeeVnd"], s["refundedVnd"])
         == (1000000, 234000, 60000, 0, 18000, 156000), s)
    kiem("khoang ngay tra lai dung from / to", s.get("from") == TU and s.get("to") == DEN and s.get("projectId") is None, s)
    kiem("bo trong from / to → mac dinh THANG NAY (tu mung 1 den hom nay, gio VN): cung so vi tai khoan moi tao hom nay",
         lay(biz, "/summary").json()["depositedVnd"] == 1000000, lay(biz, "/summary").text)
    kiem("so khop so cai: tien ky quy - hoan - thuong - phi = 0 (du an da ket thuc het)",
         s["reservedVnd"] - s["refundedVnd"] - s["rewardPaidVnd"] - s["platformFeeVnd"] - s["gatePaidVnd"] == 0, s)
    r = lay(biz, "/summary", projectId=pid, **{"from": TU, "to": DEN})
    sp = r.json()
    kiem("loc mot du an: da nap = 0 (tien nap khong thuoc du an nao), cac cot khac nhu tren",
         r.status_code == 200 and sp["depositedVnd"] == 0 and sp["reservedVnd"] == 234000 and sp["platformFeeVnd"] == 18000 and sp["projectId"] == pid, sp)

    r = lay(biz, "/projects", **{"from": TU, "to": DEN})
    pj = r.json()
    dong = next((x for x in pj.get("items", []) if x["projectId"] == pid), None)
    kiem("bang theo du an: dung 1 du an (tien nap khong thanh dong), co ten du an", r.status_code == 200 and pj["total"] == 1 and dong and dong["name"] == ten_du_an, pj)
    kiem("dong du an: ky quy 234.000, thuong 60.000, cong link 0, phi 18.000, hoan 156.000, da ket thuc (running = false), co thoi gian chay",
         dong and (dong["reservedVnd"], dong["rewardPaidVnd"], dong["gatePaidVnd"], dong["platformFeeVnd"], dong["refundedVnd"]) == (234000, 60000, 0, 18000, 156000)
         and dong["running"] is False and dong["runFrom"] and dong["runTo"], dong)
    kiem("bang theo du an co phan trang (pageSize toi da 100: 1000 → ve mac dinh 20)", lay(biz, "/projects", pageSize=1000, **{"from": TU, "to": DEN}).json()["pageSize"] == 20)

    r = lay(biz, "/monthly", **{"from": TU, "to": DEN})
    th = r.json()
    thang_nay = HOM_NAY.strftime("%Y-%m")
    cot = [x for x in th.get("items", []) if x["month"] == thang_nay]
    kiem("bieu do theo thang: co cot thang nay (thuong 60.000, cong link 0, phi 18.000)",
         r.status_code == 200 and cot and (cot[0]["rewardPaidVnd"], cot[0]["gatePaidVnd"], cot[0]["platformFeeVnd"]) == (60000, 0, 18000), th)
    ba_thang_truoc = (HOM_NAY.replace(day=1) - timedelta(days=75)).replace(day=1).isoformat()
    th2 = lay(biz, "/monthly", **{"from": ba_thang_truoc, "to": DEN}).json()["items"]
    kiem("khoang nhieu thang: du moi thang, thang khong phat sinh = 0", len(th2) >= 3 and th2[0]["rewardPaidVnd"] == 0 and th2[-1]["month"] == thang_nay
         and all(th2[i]["month"] < th2[i + 1]["month"] for i in range(len(th2) - 1)), th2)

    print("\n[3] Phan quyen + khoang ngay sai")
    kiem("labeler → 403", lay(lab, "/summary").status_code == 403)
    kiem("khong dang nhap → 401", requests.get(G + SPENDING + "/summary").status_code == 401)
    biz2 = dang_ky(["business"], "hoadon2")
    s2 = lay(biz2, "/summary", **{"from": TU, "to": DEN}).json()
    kiem("nguoi thue khac chi thay so cua MINH (khong thay du an nguoi khac) → toan 0", all(s2[k] == 0 for k in
         ("depositedVnd", "reservedVnd", "rewardPaidVnd", "gatePaidVnd", "platformFeeVnd", "refundedVnd")), s2)
    kiem("nguoi thue khac loc theo du an cua nguoi khac → toan 0, khong 404 / khong lo ten",
         lay(biz2, "/projects", projectId=pid, **{"from": TU, "to": DEN}).json()["total"] == 0)
    r = lay(biz, "/summary", **{"from": DEN, "to": TU})
    kiem("tu ngay > den ngay → 400 khoang_ngay_khong_hop_le", r.status_code == 400 and code(r) == "khoang_ngay_khong_hop_le", r.text)
    r = lay(biz, "/summary", **{"from": "2020-01-01", "to": DEN})
    kiem("khoang xem tren man hinh > 60 thang → 400 khoang_qua_dai", r.status_code == 400 and code(r) == "khoang_qua_dai", r.text)

    print("\n[4] Xuat hoa don = file PDF (ban ke chi tieu), tao khi bam")
    r = requests.get(G + SPENDING + "/statement", headers=biz["h"])
    kiem("thieu from / to → 400 thieu_khoang_ngay", r.status_code == 400 and code(r) == "thieu_khoang_ngay", r.text)
    r = requests.get(G + SPENDING + "/statement", headers=biz["h"], params={"from": "2025-01-01", "to": "2026-01-02"})
    kiem("khoang > 12 thang → 400 khoang_qua_dai, cau 'Moi lan xuat chi duoc toi da 12 thang'",
         r.status_code == 400 and code(r) == "khoang_qua_dai" and "tối đa 12 tháng" in r.text, r.text)
    r = requests.get(G + SPENDING + "/statement", headers=biz["h"], params={"from": "2025-01-01", "to": "2025-12-31"})
    kiem("dung 12 thang (01/01 - 31/12) → hop le (khong bi chan do do dai)", r.status_code == 200, (r.status_code, r.text[:200]))
    r = requests.get(G + SPENDING + "/statement", headers=biz["h"], params={"from": TU, "to": DEN})
    kiem("xuat bang ke → 200 application/pdf, la file PDF that (bat dau %PDF-, khong rong)",
         r.status_code == 200 and r.headers.get("Content-Type", "").startswith("application/pdf") and r.content[:5] == b"%PDF-" and len(r.content) > 1500,
         (r.status_code, r.headers.get("Content-Type"), r.content[:20], len(r.content)))
    kiem("tai ve voi ten bang-ke-chi-tieu-{tu}-{den}.pdf, khong luu dem",
         f'bang-ke-chi-tieu-{TU}-{DEN}.pdf' in r.headers.get("Content-Disposition", "") and "attachment" in r.headers.get("Content-Disposition", "")
         and "no-store" in r.headers.get("Cache-Control", ""), dict(r.headers))
    r = requests.get(G + SPENDING + "/statement", headers=biz["h"], params={"from": TU, "to": DEN, "projectId": pid})
    kiem("loc mot du an → van ra PDF", r.status_code == 200 and r.content[:5] == b"%PDF-", (r.status_code, r.text[:200]))
    kiem("labeler xuat → 403", requests.get(G + SPENDING + "/statement", headers=lab["h"], params={"from": TU, "to": DEN}).status_code == 403)
    kiem("khong dang nhap → 401", requests.get(G + SPENDING + "/statement", params={"from": TU, "to": DEN}).status_code == 401)

    print("\n[5] Gioi han so lan xuat moi phut (gateway, setting gateway.rate_limit_export_per_minute)")
    dat_va_cho("gateway.rate_limit_export_per_minute", 2, ["gateway"])
    biz3 = dang_ky(["business"], "hoadon3")   # tai khoan moi: bo dem lan xuat bat dau tu 0
    kq = [requests.get(G + SPENDING + "/statement", headers=biz3["h"], params={"from": TU, "to": DEN}) for _ in range(3)]
    kiem("gioi han 2 lan / phut: 2 lan dau 200, lan thu 3 → 429 qua_nhieu_yeu_cau kem Retry-After",
         kq[0].status_code == 200 and kq[1].status_code == 200 and kq[2].status_code == 429 and code(kq[2]) == "qua_nhieu_yeu_cau"
         and int(kq[2].headers.get("Retry-After", "0")) > 0, [(x.status_code, x.headers.get("Retry-After")) for x in kq])
    kiem("gioi han chi ap cho viec XUAT: xem thong ke van binh thuong", lay(biz3, "/summary", **{"from": TU, "to": DEN}).status_code == 200)
    kiem("nguoi khac khong bi anh huong (dem theo tung nguoi: biz2 chua xuat lan nao)", requests.get(G + SPENDING + "/statement", headers=biz2["h"], params={"from": TU, "to": DEN}).status_code == 200)

    print("\n[6] Hoa don tu xuat da bo")
    kiem("GET /ledger/invoices → 404", requests.get(G + "/ledger/invoices", headers=biz["h"]).status_code in (404, 405))
    kiem("POST /ledger/invoices → 404", requests.post(G + "/ledger/invoices", headers=biz["h"], json={"period": HOM_NAY.strftime("%Y-%m")}).status_code in (404, 405))
    kiem("GET /ledger/invoices/preview → 404", requests.get(G + f"/ledger/invoices/preview?period={HOM_NAY.strftime('%Y-%m')}", headers=biz["h"]).status_code in (404, 405))
    kiem("GET /ledger/invoices/admin → 404 (admin khong con trang Hoa don)", requests.get(G + "/ledger/invoices/admin", headers=admin).status_code in (404, 405))
    kiem("bang invoices da xoa khoi CSDL ledger", sql("ledger", "select to_regclass('public.invoices') is null") == "t", sql("ledger", "select to_regclass('public.invoices')"))
    kiem("setting hoa don tu xuat da bo (invoice.auto_issue, invoice.allow_open_period → 404); con ten / dia chi don vi cung cap in tren ban ke",
         requests.get(G + "/admin/settings/invoice.auto_issue", headers=admin).status_code == 404
         and requests.get(G + "/admin/settings/invoice.allow_open_period", headers=admin).status_code == 404
         and requests.get(G + "/admin/settings/invoice.seller_name", headers=admin).status_code == 200)
    kiem("bang tong hop business_spending_daily co dong cua nguoi thue nay (cong cung giao dich ghi so)",
         int(sql("ledger", f"select count(*) from business_spending_daily where business_id = '{biz['id']}'") or "0") >= 2,
         sql("ledger", f"select count(*) from business_spending_daily where business_id = '{biz['id']}'"))
finally:
    for k, v in GOC.items():
        requests.put(G + f"/admin/settings/{k}", headers=admin, json={"value": v, "reason": "tra lai sau e2e"})
    print(f"\n== KET QUA: {KQ['pass']} PASS, {KQ['fail']} FAIL")
    for l in KQ["loi"]:
        print("   FAIL:", l)
sys.exit(1 if KQ["fail"] else 0)
