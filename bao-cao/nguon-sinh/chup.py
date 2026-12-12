# Chup man hinh giao dien cho phan Ket qua cai dat (chay SAU khi stack demo vua seed lai).
#   python chup.py <thu_muc_ra>
import hashlib
import json
import os
import sys
import time
import uuid

import requests
from playwright.sync_api import sync_playwright

API = "http://127.0.0.1:18080"
FE = "http://localhost:5173"
RA = sys.argv[1] if len(sys.argv) > 1 else "anh"
os.makedirs(RA, exist_ok=True)
DANH_MUC = json.load(open(r"D:\datn\shared\seeding\du-lieu-that\danh-muc.json", encoding="utf-8"))
PW = "Matkhau@123"


# Tap nhan cua seed dung TEN DE DOC lam ma lop (shared/seeding/TenLopMau.cs) — nhap nhap phai dung ten do, khong dung ma goc.
TEN_LOP = {"TEN_NGUOI": "Tên người", "DIA_DIEM": "Địa điểm", "TO_CHUC": "Tổ chức", "giay": "Giấy", "nhua": "Nhựa", "kim_loai": "Kim loại", "thuy_tinh": "Thuỷ tinh",
           "tich_cuc": "Tích cực", "tieu_cuc": "Tiêu cực", "trung_tinh": "Trung tính", "giong_noi": "Giọng nói", "nhac": "Nhạc", "im_lang": "Im lặng"}


def seed_id(ten):
    g = bytearray(hashlib.sha256(("crowd-seed-v1:" + ten).encode("utf-8")).digest()[:16])
    g[7] = (g[7] & 0x0F) | 0x50
    g[8] = (g[8] & 0x3F) | 0x80
    return str(uuid.UUID(bytes_le=bytes(g)))


P = {k: seed_id("project:" + k) for k in ["p1", "p2", "p3", "p4", "p5", "p6", "p7", "p8"]}


def dang_nhap(email):
    r = requests.post(API + "/auth/login", json={"email": email, "password": PW}, timeout=30)
    r.raise_for_status()
    j = r.json()
    return {"accessToken": j["accessToken"], "refreshToken": j["refreshToken"], "expiresAt": int(time.time() * 1000) + j["expiresIn"] * 1000}


def h(tok):
    return {"Authorization": "Bearer " + tok["accessToken"], "X-Device-Id": "may-chup-bao-cao"}


TK = {k: dang_nhap(e) for k, e in {
    "admin": "admin@crowd.local", "biz1": "nguoithue1@crowd.local", "lab1": "labeler1@crowd.local",
    "lab2": "labeler2@crowd.local", "lab3": "labeler3@crowd.local"}.items()}

# ------------------------------------------------------------------ chuan bi bai lam + nhap
NHAP = {}  # account -> {attemptId: {sampleId: data}}

# P1: lab3 vao du an, bat dau bai; nhap dap an dung cho moi cau (nhan goc TrashNet)
ANH_P1 = ["glass11", "plastic1", "metal41", "paper1", "glass26", "plastic21", "metal1", "paper16", "glass81", "plastic106", "metal106", "paper81"]
nhan_anh = {a["id"]: TEN_LOP.get(a["label"], a["label"]) for a in DANH_MUC["trashnet"]}
dap_an_p1 = {seed_id("sample:p1:%d" % (i + 1)): nhan_anh[x] for i, x in enumerate(ANH_P1)}
r = requests.post(API + "/projects/%s/join" % P["p1"], headers=h(TK["lab3"]), timeout=30)
print("join p1", r.status_code)
a1 = requests.post(API + "/tasks/projects/%s/attempt" % P["p1"], headers=h(TK["lab3"]), json={}, timeout=60).json()
NHAP.setdefault("lab3", {})[a1["attemptId"]] = {
    q["sampleId"]: {"label": {"labelIds": [dap_an_p1[q["sampleId"]]]}} for q in a1["questions"] if q["sampleId"] in dap_an_p1}
print("p1 attempt", a1["attemptId"], len(a1["questions"]))

# P5: lab2 bat dau bai; cam xuc theo nhan goc, thuc the boi san
THUC_THE = {
    "Trần Đình Long": "TEN_NGUOI", "Hòa Phát": "TO_CHUC", "VinFast": "TO_CHUC", "Indonesia": "DIA_DIEM",
    "Bình Dương": "DIA_DIEM", "Tân Sơn Nhất": "DIA_DIEM", "Nvidia": "TO_CHUC",
    "Trường cao đẳng Kỹ thuật Cao Thắng": "TO_CHUC", "Hà Nam": "DIA_DIEM", "Vietnam Airlines": "TO_CHUC",
    "Việt Nam": "DIA_DIEM", "Chợ Lớn": "DIA_DIEM",
}
cam_xuc = {x["text"]: TEN_LOP.get(x["label"], x["label"]) for x in DANH_MUC["newsTitles"]}
a5 = requests.post(API + "/tasks/projects/%s/attempt" % P["p5"], headers=h(TK["lab2"]), json={}, timeout=60).json()
nhap5 = {}
for q in a5["questions"]:
    text = (q.get("content") or {}).get("text", "")
    spans = []
    for cum, nhan in THUC_THE.items():
        k = text.find(cum)
        if k >= 0:
            spans.append({"labelId": TEN_LOP.get(nhan, nhan), "start": k, "end": k + len(cum)})
    nhap5[q["sampleId"]] = {"cam_xuc": {"labelIds": [cam_xuc.get(text, "Trung tính")]}, "thuc_the": sorted(spans, key=lambda s: s["start"])}
NHAP.setdefault("lab2", {})[a5["attemptId"]] = nhap5
print("p5 attempt", a5["attemptId"], len(a5["questions"]))

# P6: lab1 bat dau bai; nhap doan dau
a6 = requests.post(API + "/tasks/projects/%s/attempt" % P["p6"], headers=h(TK["lab1"]), json={}, timeout=60).json()
q0 = a6["questions"][0]
dai = q0["metadata"].get("durationSec") or 10
NHAP.setdefault("lab1", {})[a6["attemptId"]] = {q0["sampleId"]: {
    "loi_noi": {"text": "khúc biến tấu sắc màu của phở, phở từ lâu đã trở thành món ăn ngon đặc trưng cho quốc hồn quốc túy của người Việt Nam"},
    "doan": [{"labelId": "Giọng nói", "start": 0, "end": round(min(dai, 9.5), 1)}]}}
print("p6 attempt", a6["attemptId"])

HUONG_DAN = json.dumps({"tourDone": True, "creatorTourDone": True,
                        "toolsLearned": ["classification", "bbox", "polygon", "keypoint", "span", "transcription", "temporalSegment", "pairwise", "ranking", "freeText", "number", "mask", "polyline", "relation", "track"]})


def init_script(tk, nhap):
    js = "try{if(!localStorage.getItem('crowd.tokens'))localStorage.setItem('crowd.tokens',%s);" % json.dumps(json.dumps(tk))
    js += "localStorage.setItem('crowd:huong-dan:v1',%s);" % json.dumps(HUONG_DAN)
    for aid, d in (nhap or {}).items():
        js += "if(!localStorage.getItem('crowd:attempt-draft:%s'))localStorage.setItem('crowd:attempt-draft:%s',%s);" % (aid, aid, json.dumps(json.dumps(d)))
    js += "}catch(e){}"
    return js


def chup(page, ten, cho=2500, full=False):
    page.wait_for_load_state("networkidle")
    page.wait_for_timeout(cho)
    duong = os.path.join(RA, ten)
    page.screenshot(path=duong, full_page=full)
    print("  chup", ten)


with sync_playwright() as pw:
    # localhost tren may nay co the phan giai sang IPv6 (wslrelay) va treo — ep ve 127.0.0.1.
    trinh_duyet = pw.chromium.launch(channel="msedge", headless=True, args=["--host-resolver-rules=MAP localhost 127.0.0.1"])

    def ngu_canh(tk_ten):
        ctx = trinh_duyet.new_context(viewport={"width": 1440, "height": 900}, device_scale_factor=1.25, locale="vi-VN")
        if tk_ten:
            ctx.add_init_script(init_script(TK[tk_ten], NHAP.get(tk_ten)))
        else:
            ctx.add_init_script("try{localStorage.setItem('crowd:huong-dan:v1',%s);}catch(e){}" % json.dumps(HUONG_DAN))
        return ctx

    # ---- khach: dang nhap
    c = ngu_canh(None)
    pg = c.new_page()
    pg.goto(FE + "/dang-nhap")
    pg.wait_for_load_state("networkidle")
    try:
        o = pg.locator("input").all()
        if len(o) >= 2:
            o[0].fill("nguoithue1@crowd.local")
            o[1].fill("Matkhau@123")
    except Exception as ex:
        print("dien form loi", ex)
    chup(pg, "ss01_dang_nhap.png", 1200)
    c.close()

    # ---- doanh nghiep
    c = ngu_canh("biz1")
    pg = c.new_page()
    for duong, ten in [
        ("/tong-quan", "ss02_tong_quan_dn.png"),
        ("/du-an", "ss03_du_an_ds.png"),
        ("/du-an/moi", "ss04_du_an_moi.png"),
        ("/du-an/%s?tab=cau-hinh" % P["p3"], "ss05_tap_nhan.png"),
        ("/du-an/%s?tab=du-lieu" % P["p1"], "ss06_du_lieu.png"),
        ("/du-an/%s?tab=tong-quan" % P["p3"], "ss07_san_sang.png"),
        ("/vi", "ss09_vi_dn.png"),
        ("/du-an/%s?tab=ket-qua" % P["p7"], "ss17_ket_qua.png"),
        ("/du-an/%s?tab=chat-luong" % P["p7"], "ss18_chat_luong.png"),
    ]:
        pg.goto(FE + duong)
        chup(pg, ten, 3500)
    c.close()

    # ---- quan tri vien
    c = ngu_canh("admin")
    pg = c.new_page()
    for duong, ten in [
        ("/admin/du-an/%s" % P["p2"], "ss08_admin_duyet.png"),
        ("/admin/nguoi-dung", "ss21_admin_tong_quan.png"),
        ("/admin/cai-dat", "ss22_admin_cai_dat.png"),
    ]:
        pg.goto(FE + duong)
        chup(pg, ten, 3500)
    c.close()

    # ---- lab3: cho, chi tiet, lam bai anh, nop bai
    c = ngu_canh("lab3")
    pg = c.new_page()
    pg.goto(FE + "/cho")
    chup(pg, "ss10_cho.png", 5000)
    pg.goto(FE + "/cho/%s" % P["p1"])
    chup(pg, "ss11_cho_ct.png", 3500)
    pg.goto(FE + "/lam-viec/%s" % P["p1"])
    chup(pg, "ss13_lam_anh.png", 5000)
    try:
        pg.get_by_role("button", name="Nộp bài").first.click()
        chup(pg, "ss16_nop_bai.png", 2000)
    except Exception as ex:
        print("nop bai", ex)
    c.close()

    # ---- lab2: van ban
    c = ngu_canh("lab2")
    pg = c.new_page()
    # bai test dau vao: lab2 lam (lab3 da co mot bai test dang mo tu lan chay truoc -> "Ban dang co mot bai test chua nop")
    pg.goto(FE + "/cho/%s/bai-test" % P["p4"])
    chup(pg, "ss12_bai_test.png", 3500)
    try:
        nut = pg.get_by_role("button", name="Bắt đầu").first
        if nut.count() > 0:
            nut.click()
            chup(pg, "ss12_bai_test.png", 3500)
    except Exception as ex:
        print("bai test", ex)
    pg.goto(FE + "/lam-viec/%s" % P["p5"])
    chup(pg, "ss14_lam_van_ban.png", 4500)
    c.close()

    # ---- lab1: am thanh, viec cua toi, vi
    c = ngu_canh("lab1")
    pg = c.new_page()
    pg.goto(FE + "/lam-viec/%s" % P["p6"])
    chup(pg, "ss15_lam_am_thanh.png", 6000)
    pg.goto(FE + "/viec-cua-toi")
    chup(pg, "ss19_viec_cua_toi.png", 3500)
    pg.goto(FE + "/vi")
    chup(pg, "ss20_vi_labeler.png", 3500)
    c.close()

    trinh_duyet.close()
print("xong")
