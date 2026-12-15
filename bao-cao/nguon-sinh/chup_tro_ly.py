# Kiem giao dien khung "Tro ly" bang trinh duyet that + chup anh cho bao cao (ke hoach chatbot GD 5).
#   python chup_tro_ly.py <thu_muc_ra>      (stack demo + Ollama + FE o cong 5173 — `npm run dev` hoac `npm run build && npm start`)
# Moi vai: mo khung → gui mot cau co the hanh dong → BAM THE → URL doi dung trang, khung van mo → gui cau tiep o trang moi,
# request mang `page` moi (bat bang page.on("request")). Chup 1 anh khung dang mo (ss30..ss32). Thoat ma 1 neu co kiem hong.
import json
import os
import sys
import time

import requests
from playwright.sync_api import sync_playwright

API = "http://127.0.0.1:18080"
FE = "http://localhost:5173"      # trinh duyet map localhost → 127.0.0.1 (arg ben duoi)
RA = sys.argv[1] if len(sys.argv) > 1 else "anh"
os.makedirs(RA, exist_ok=True)
PW = "Matkhau@123"
HUONG_DAN = {"tourDone": True, "creatorTourDone": True}
KQ = {"pass": 0, "fail": 0}


def kiem(ten, dk, ct=""):
    KQ["pass" if dk else "fail"] += 1
    print(("  PASS " if dk else "  FAIL ") + ten + ("" if dk else " | " + str(ct)[:300]), flush=True)


def dang_nhap(email):
    j = requests.post(API + "/auth/login", json={"email": email, "password": PW}, timeout=30).json()
    return {"accessToken": j["accessToken"], "refreshToken": j["refreshToken"], "expiresAt": int(time.time() * 1000) + j["expiresIn"] * 1000}


def hoi(pg, text, ghi):
    """Go cau hoi, Enter, cho tra loi that (request POST messages xong) → tra (page da gui, response json)."""
    with pg.expect_response(lambda r: "/assistant/conversations/" in r.url and r.url.endswith("/messages") and r.request.method == "POST", timeout=120000) as ev:
        pg.get_by_label("Câu hỏi cho trợ lý").fill(text)
        pg.get_by_label("Câu hỏi cho trợ lý").press("Enter")
    r = ev.value
    body = json.loads(r.request.post_data)
    ghi.append(body["page"])
    pg.wait_for_timeout(800)
    return body["page"], (r.json() if r.status == 200 else None)


def chay_vai(pw, ten_vai, email, bat_dau, cau1, cau2, trang_dich_re, ten_anh):
    print(f"\n== {ten_vai} ({email})")
    tk = dang_nhap(email)
    b = pw.chromium.launch(channel="msedge", headless=True, args=["--host-resolver-rules=MAP localhost 127.0.0.1"])
    c = b.new_context(viewport={"width": 1440, "height": 900}, device_scale_factor=1.25, locale="vi-VN")
    c.add_init_script("try{localStorage.setItem('crowd.tokens',%s);localStorage.setItem('crowd:huong-dan:v1',%s);}catch(e){}"
                      % (json.dumps(json.dumps(tk)), json.dumps(json.dumps(HUONG_DAN))))
    pg = c.new_page()
    pg.goto(FE + bat_dau)
    pg.wait_for_load_state("networkidle")
    pg.wait_for_timeout(4000)  # cho hydrate (dev server bien dich trang lan dau)
    nut = pg.get_by_label("Mở trợ lý")
    nut.wait_for(timeout=60000)
    nut.click()
    pg.get_by_text("Trợ lý", exact=True).first.wait_for(timeout=20000)
    kiem("mo khung 'Tro ly' bang nut tron goc duoi phai", pg.get_by_role("dialog").count() == 1)
    pg.wait_for_timeout(2500)
    goi_y = pg.get_by_role("dialog").locator("button.h-auto").count()
    kiem("cuoc trong hien cau hoi mau theo trang", goi_y >= 1, goi_y)

    ghi = []
    p1, j1 = hoi(pg, cau1, ghi)
    kiem(f"cau 1 gui voi page = {bat_dau}", p1 == bat_dau, p1)
    the = pg.get_by_role("dialog").locator('a[href^="/"]')
    kiem("cau tra loi that co the hanh dong (nut dan trang)", the.count() >= 1 and j1 is not None and len(j1["reply"]["actions"]) >= 1, j1 and j1["reply"])
    href = the.first.get_attribute("href")
    print(f"      tra loi: {j1['reply']['text'][:140]!r}  the: {[a['href'] for a in j1['reply']['actions']]}")
    the.first.click()
    pg.wait_for_url(lambda u: u.split("5173", 1)[1] == href, timeout=30000)
    pg.wait_for_timeout(2500)
    kiem(f"bam the → URL doi sang {href}", pg.url.endswith(href), pg.url)
    kiem("  khung van mo (tieu de 'Tro ly' + o nhap con)", pg.get_by_label("Câu hỏi cho trợ lý").is_visible(), "khung dong sau khi chuyen trang")

    p2, j2 = hoi(pg, cau2, ghi)
    kiem(f"cau 2 o trang moi mang page moi = {href}", p2 == href and p2 != p1, (p1, p2))
    kiem("  cau 2 tra loi 200", j2 is not None and j2["reply"]["text"], j2)
    print(f"      tra loi: {(j2 or {'reply': {'text': ''}})['reply']['text'][:140]!r}")
    pg.wait_for_timeout(500)
    # Dua thanh cuon len dau khung de anh co ca hai luot hoi dap.
    pg.screenshot(path=os.path.join(RA, ten_anh))
    print("  chup", ten_anh)
    b.close()


with sync_playwright() as pw:
    chay_vai(pw, "labeler", "labeler1@crowd.local", "/cho", "Số dư của tôi bao nhiêu?", "Tôi muốn rút tiền", "/vi", "ss30_tro_ly_labeler.png")
    chay_vai(pw, "người thuê", "nguoithue1@crowd.local", "/du-an", "Tiến độ dự án Gán nhãn cảm xúc và thực thể cho tiêu đề báo thế nào?", "Dự án này đã chi bao nhiêu tiền rồi?", "/du-an/", "ss31_tro_ly_nguoi_thue.png")
    chay_vai(pw, "admin", "admin@crowd.local", "/admin", "Có bao nhiêu lệnh rút tiền đang chờ duyệt?", "Trang này dùng để làm gì?", "/admin/", "ss32_tro_ly_admin.png")
print(f"\nKET QUA GIAO DIEN: {KQ['pass']} pass, {KQ['fail']} fail")
sys.exit(1 if KQ["fail"] else 0)
