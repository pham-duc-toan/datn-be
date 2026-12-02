# Chup lai 2 man hinh cua P7 (ket qua, chat luong) sau khi doi sang Orca DPO ban goc tieng Anh.
import json, os, sys, time
import requests
from playwright.sync_api import sync_playwright
API = "http://127.0.0.1:18080"; FE = "http://localhost:5173"; RA = sys.argv[1]
P7 = "12d52faa-09b4-5cd1-b21d-16984c952fec"
j = requests.post(API + "/auth/login", json={"email": "doanhnghiep1@crowd.local", "password": "Matkhau@123"}, timeout=30).json()
tk = {"accessToken": j["accessToken"], "refreshToken": j["refreshToken"], "expiresAt": int(time.time() * 1000) + j["expiresIn"] * 1000}
hd = json.dumps({"tourDone": True, "creatorTourDone": True, "toolsLearned": ["classification", "pairwise"]})
js = "try{localStorage.setItem('crowd.tokens',%s);localStorage.setItem('crowd:huong-dan:v1',%s);}catch(e){}" % (json.dumps(json.dumps(tk)), json.dumps(hd))
with sync_playwright() as pw:
    b = pw.chromium.launch(channel="msedge", headless=True, args=["--host-resolver-rules=MAP localhost 127.0.0.1"])
    c = b.new_context(viewport={"width": 1440, "height": 900}, device_scale_factor=1.25, locale="vi-VN")
    c.add_init_script(js)
    pg = c.new_page()
    for tab, ten in [("ket-qua", "ss17_ket_qua.png"), ("chat-luong", "ss18_chat_luong.png")]:
        pg.goto(FE + "/du-an/%s?tab=%s" % (P7, tab)); pg.wait_for_load_state("networkidle"); pg.wait_for_timeout(3500)
        pg.screenshot(path=os.path.join(RA, ten)); print("chup", ten)
    b.close()
