import json, os, sys, time
import requests
from playwright.sync_api import sync_playwright
API = "http://127.0.0.1:18080"; FE = "http://localhost:5173"; RA = sys.argv[1]
sys.argv = [sys.argv[0], RA]
import importlib.util
def dang_nhap(email):
    j = requests.post(API + "/auth/login", json={"email": email, "password": "Matkhau@123"}, timeout=30).json()
    return {"accessToken": j["accessToken"], "refreshToken": j["refreshToken"], "expiresAt": int(time.time()*1000) + j["expiresIn"]*1000}
HD = json.dumps({"tourDone": True, "creatorTourDone": True, "toolsLearned": ["classification","transcription","temporalSegment","span","bbox","polygon","keypoint","pairwise"]})
def ctx_for(b, tk, extra=""):
    c = b.new_context(viewport={"width": 1440, "height": 900}, device_scale_factor=1.25, locale="vi-VN")
    c.add_init_script("try{if(!localStorage.getItem('crowd.tokens'))localStorage.setItem('crowd.tokens',%s);localStorage.setItem('crowd:huong-dan:v1',%s);%s}catch(e){}" % (json.dumps(json.dumps(tk)), json.dumps(HD), extra))
    return c
lab1 = dang_nhap("labeler1@crowd.local"); admin = dang_nhap("admin@crowd.local")
P6 = sys.argv[1] and None
import hashlib, uuid
def seed_id(t):
    g = bytearray(hashlib.sha256(("crowd-seed-v1:"+t).encode()).digest()[:16]); g[7]=(g[7]&15)|80; g[8]=(g[8]&63)|128
    return str(uuid.UUID(bytes_le=bytes(g)))
p6 = seed_id("project:p6")
a6 = requests.post(API + "/tasks/projects/%s/attempt" % p6, headers={"Authorization": "Bearer " + lab1["accessToken"], "X-Device-Id": "may-chup-bao-cao"}, json={}, timeout=60).json()
q0 = next(q for q in a6["questions"] if (q["metadata"].get("segmentStart") or 0) == 0 and q["metadata"].get("segmentEnd"))
so_cau = q0["index"] + 1 if q0["index"] == 0 or a6["questions"][0]["index"] == 0 else q0["index"]
print("cau", so_cau, q0["metadata"])
nhap = {q0["sampleId"]: {"loi_noi": {"text": "khúc biến tấu sắc màu của phở, phở từ lâu đã trở thành món ăn ngon đặc trưng cho quốc hồn quốc túy của người Việt Nam"},
                        "doan": [{"labelId": "Giọng nói", "start": 0, "end": 9.5}]}}
extra = "localStorage.setItem('crowd:attempt-draft:%s',%s);" % (a6["attemptId"], json.dumps(json.dumps(nhap)))
with sync_playwright() as pw:
    b = pw.chromium.launch(channel="msedge", headless=True, args=["--host-resolver-rules=MAP localhost 127.0.0.1"])
    c = ctx_for(b, lab1, extra); pg = c.new_page()
    pg.goto(FE + "/lam-viec/%s" % p6); pg.wait_for_load_state("networkidle"); pg.wait_for_timeout(4000)
    try:
        pg.get_by_role("button", name=str(so_cau), exact=True).first.click(); pg.wait_for_timeout(2500)
    except Exception as ex:
        print("chon cau 1:", ex)
    pg.screenshot(path=os.path.join(RA, "ss15_lam_am_thanh.png")); print("chup ss15"); c.close()
    b.close()
