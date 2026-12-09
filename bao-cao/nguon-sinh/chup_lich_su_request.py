# Chup trang "Lich su request" cua quan tri vien (kien truc 3.56) cho muc 3.4.5.
#   python chup_lich_su_request.py <thu_muc_ra>      (stack demo + FE dev o cong 5173 dang chay)
# Truoc khi chup tao mot lan gui email (quen mat khau) de danh sach co ca chieu "ra"; mo dong email do de hien noi dung.
import json
import os
import sys
import time

import requests
from playwright.sync_api import sync_playwright

API = "http://127.0.0.1:18080"
FE = "http://localhost:5173"
RA = sys.argv[1] if len(sys.argv) > 1 else "anh"
os.makedirs(RA, exist_ok=True)
HUONG_DAN = {"tourDone": True, "creatorTourDone": True}

j = requests.post(API + "/auth/login", json={"email": "admin@crowd.local", "password": "Matkhau@123"}, timeout=30).json()
tk = {"accessToken": j["accessToken"], "refreshToken": j["refreshToken"], "expiresAt": int(time.time() * 1000) + j["expiresIn"] * 1000}
requests.post(API + "/auth/forgot-password", json={"email": "labeler1@crowd.local"}, timeout=30)
time.sleep(20)  # email gui + ban ghi qua Kafka vao ClickHouse

with sync_playwright() as pw:
    b = pw.chromium.launch(channel="msedge", headless=True, args=["--host-resolver-rules=MAP localhost 127.0.0.1"])
    c = b.new_context(viewport={"width": 1440, "height": 900}, device_scale_factor=1.25, locale="vi-VN")
    c.add_init_script("try{localStorage.setItem('crowd.tokens',%s);localStorage.setItem('crowd:huong-dan:v1',%s);}catch(e){}"
                      % (json.dumps(json.dumps(tk)), json.dumps(json.dumps(HUONG_DAN))))
    pg = c.new_page()
    pg.goto(FE + "/admin/lich-su-request")
    pg.wait_for_load_state("networkidle")
    pg.wait_for_timeout(3000)
    dong = pg.locator("tr", has_text="Máy chủ email").first
    dong.click()
    pg.wait_for_load_state("networkidle")
    pg.wait_for_timeout(2500)
    dong.scroll_into_view_if_needed()
    pg.evaluate("window.scrollBy(0, -260)")
    pg.wait_for_timeout(500)
    pg.screenshot(path=os.path.join(RA, "ss23_admin_lich_su_request.png"))
    print("  chup ss23_admin_lich_su_request.png")
    b.close()
