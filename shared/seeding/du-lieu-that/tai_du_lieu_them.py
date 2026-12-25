"""Tai DU LIEU THAT cho cac du an seed P15 tro di (shared/seeding/KichBanSeed.DuAnThem.cs).

Tach khoi tai_du_lieu.py (P1 - P14) de chay lai khong dung toi danh-muc.json cu. Chon theo chi so dong / ten file co
dinh nen chay lai ra cung mau; anh, ghi am, video duoc co lai nen can Pillow va ffmpeg:

    pip install requests pillow
    python shared/seeding/du-lieu-that/tai_du_lieu_them.py                 # tat ca
    python shared/seeding/du-lieu-that/tai_du_lieu_them.py bien_bao mon_an # chi vai bo

Ket qua (DUOC COMMIT, seed chay khong can mang): anh/*, am-thanh/*, video/* va danh-muc-them.json — moi bo la mot danh
sach mau gom noi dung, dap an goc ("answer", dung dinh dang cong cu cua Crowd.Labeling) va ban lam thu hai lech nhe
("answer2") de dung bai lam cua hai nguoi khac nhau. Nguon, giay phep, cach chon: NGUON-DU-LIEU.md.
"""

import csv
import hashlib
import io
import json
import math
import os
import random
import re
import subprocess
import sys
import tarfile
import time
import wave
import zipfile

import requests
from PIL import Image, ImageFilter

from tai_du_lieu import GOC, ghi, nfc

API = "https://datasets-server.huggingface.co/rows"
DAU = {"User-Agent": "seed-data-fetch/1.0 (generic client)"}
DANH_MUC = os.path.join(GOC, "danh-muc-them.json")
DEM = os.path.join(os.path.expanduser("~"), ".cache", "crowd-seed")

# ---------------------------------------------------------------------------------------------
# Ham chung
# ---------------------------------------------------------------------------------------------


def goi(url, **kw):
    """GET co tu cho khi bi gioi han tan suat."""
    r = None
    for lan in range(8):
        r = requests.get(url, headers=DAU, timeout=180, **kw)
        if r.status_code == 200:
            return r
        if r.status_code not in (429, 500, 502, 503):
            break
        cho = r.headers.get("Retry-After", "")
        time.sleep(min(int(cho), 60) if cho.isdigit() and int(cho) > 0 else 5 + lan * 5)
    raise RuntimeError(f"tai {url[:120]}: HTTP {r.status_code}")


def dong(ds, split, can, config="default"):
    kq = {}
    for trang in sorted({i // 100 for i in can}):
        trong = [i for i in can if i // 100 == trang]
        dau = min(trong)
        for x in goi(API, params=dict(dataset=ds, config=config, split=split, offset=dau, length=max(trong) - dau + 1)).json()["rows"]:
            kq[x["row_idx"]] = x["row"]
        time.sleep(0.4)
    thieu = [i for i in can if i not in kq]
    if thieu:
        raise RuntimeError(f"{ds}: thieu dong {thieu}")
    return kq


def tep_dem(ten, url):
    """File nen lon tai mot lan, giu o thu muc dem ngoai kho ma."""
    os.makedirs(DEM, exist_ok=True)
    p = os.path.join(DEM, ten)
    if not os.path.exists(p):
        print("  tai " + ten + "...")
        b = goi(url).content
        with open(p, "wb") as f:
            f.write(b)
    return p


def luu_anh(tep, b, rong_toi_da=None):
    """Ghi JPEG; anh lon hon rong_toi_da thi thu nho. Tra (rong, cao, ti le)."""
    im = Image.open(io.BytesIO(b))
    ti_le = 1.0
    if rong_toi_da and im.width > rong_toi_da:
        ti_le = rong_toi_da / im.width
        im = im.convert("RGB").resize((rong_toi_da, round(im.height * ti_le)), Image.LANCZOS)
    elif im.format == "JPEG":
        ghi(tep, b)
        return im.width, im.height, 1.0
    ra = io.BytesIO()
    im.convert("RGB").save(ra, "JPEG", quality=88)
    ghi(tep, ra.getvalue())
    return im.width, im.height, ti_le


def ffmpeg(vao, ra, *tuy_chon, truoc=()):
    os.makedirs(os.path.dirname(ra), exist_ok=True)
    subprocess.run(["ffmpeg", "-v", "error", "-y", *truoc, "-i", vao, "-map_metadata", "-1", "-fflags", "+bitexact",
                    "-flags:v", "+bitexact", "-flags:a", "+bitexact", *tuy_chon, ra], check=True)


def wav16k(vao, tep):
    day_du = os.path.join(GOC, tep)
    ffmpeg(vao, day_du, "-vn", "-ac", "1", "-ar", "16000", "-c:a", "pcm_s16le")
    with wave.open(day_du) as w:
        return round(w.getnframes() / w.getframerate(), 3)


def mp4(vao, tep, cao, giay=None, crf=30, fps=None):
    """H.264 khong tieng, xem duoc ngay tren trinh duyet. Tra (rong, cao, fps, giay)."""
    day_du = os.path.join(GOC, tep)
    loc = f"scale=-2:{cao}" + (f",fps={fps}" if fps else "")
    ffmpeg(vao, day_du, *(["-t", str(giay)] if giay else []), "-an", "-vf", loc, "-c:v", "libx264", "-preset", "slow",
           "-crf", str(crf), "-pix_fmt", "yuv420p", "-movflags", "+faststart")
    o = json.loads(subprocess.run(["ffprobe", "-v", "error", "-select_streams", "v:0", "-show_entries",
                                   "stream=width,height,avg_frame_rate:format=duration", "-of", "json", day_du],
                                  check=True, capture_output=True, text=True).stdout)
    s = o["streams"][0]
    tu, mau = s["avg_frame_rate"].split("/")
    return s["width"], s["height"], round(int(tu) / int(mau), 3), round(float(o["format"]["duration"]), 3)


def ngau_nhien(khoa):
    return random.Random(int(hashlib.sha1(khoa.encode()).hexdigest()[:12], 16))


def tron(v):
    return round(float(v), 1)


def kep(v, duoi, tren):
    return max(duoi, min(tren, v))


def khung(nhan, x, y, w, h, rong, cao, **them):
    """Khung nam gon trong anh."""
    x1, y1 = kep(x, 0, rong - 1), kep(y, 0, cao - 1)
    x2, y2 = kep(x + w, x1 + 1, rong), kep(y + h, y1 + 1, cao)
    x1, y1 = tron(x1), tron(y1)
    return {"labelId": nhan, "x": x1, "y": y1, "w": math.floor((x2 - x1) * 10) / 10, "h": math.floor((y2 - y1) * 10) / 10, **them}


def khung_lech(ds, rong, cao, khoa):
    """Ban lam cua nguoi thu hai: cung doi tuong, tay ve lech vai phan tram canh khung."""
    r = ngau_nhien(khoa)
    ra = []
    for k in ds:
        them = {a: b for a, b in k.items() if a not in ("labelId", "x", "y", "w", "h")}
        dx, dy = k["w"] * r.uniform(-.04, .04), k["h"] * r.uniform(-.04, .04)
        ra.append(khung(k["labelId"], k["x"] + dx, k["y"] + dy, k["w"] * r.uniform(.96, 1.05), k["h"] * r.uniform(.96, 1.05), rong, cao, **them))
    return ra


def diem_lech(diem, rong, cao, r, px):
    return [[tron(kep(x + r.uniform(-px, px), 0, rong)), tron(kep(y + r.uniform(-px, px), 0, cao))] for x, y in diem]


def anh_mau(ma, tep, rong, cao, nguon, **them):
    return {"id": ma, "file": tep, "width": rong, "height": cao, **them, "source": nguon}


# ---------------------------------------------------------------------------------------------
# ANH
# ---------------------------------------------------------------------------------------------

# Bo goc chi co anh; khung bien bao duoi day do nguoi lam seed ve tay tren anh 960 x 540.
RO, CAT, MO = "Rõ", "Bị che hoặc bị cắt", "Xa, khó đọc"
CAM, NGUY, PHU, DAN = "Biển cấm", "Biển cảnh báo", "Biển phụ", "Biển chỉ dẫn"
BIEN_BAO = {
    200: [(CAM, 364, 177, 73, 79, RO)],
    420: [(CAM, 343, 143, 33, 32, RO), (CAM, 343, 179, 34, 32, RO)],
    660: [(CAM, 60, 133, 50, 47, RO), (CAM, 423, 133, 48, 49, RO)],
    860: [(NGUY, 806, 0, 154, 127, CAT), (NGUY, 814, 150, 146, 194, CAT)],
    1190: [(CAM, 436, 149, 54, 54, RO), (PHU, 430, 203, 58, 73, RO), (NGUY, 380, 254, 28, 30, MO), (NGUY, 380, 284, 28, 30, MO)],
    1520: [(CAM, 449, 258, 28, 27, MO)],
    1850: [(CAM, 428, 353, 132, 130, RO), (PHU, 424, 474, 132, 62, RO)],
    3170: [(CAM, 420, 282, 60, 62, RO), (DAN, 0, 253, 74, 46, CAT)],
}


def bien_bao():
    d = dong_tung_cai("thanhhiepvos/vietnam_traffic_sign", "train", BIEN_BAO)
    ds = []
    for i, ks in BIEN_BAO.items():
        tep = f"anh/bien-bao/bien-bao-{i:04d}.jpg"
        w, h, _ = luu_anh(tep, goi(d[i]["image"]["src"]).content, 960)
        a = [khung(n, x, y, rw, rh, w, h, attributes={"tinh_trang": tt}) for n, x, y, rw, rh, tt in ks]
        ds.append(anh_mau(f"bien-bao-{i:04d}", tep, w, h, f"vietnam_traffic_sign train row {i}",
                          answer={"bien": a}, answer2={"bien": khung_lech(a, w, h, f"bien{i}")}))
    return ds


def dong_tung_cai(ds, split, can):
    kq = {}
    for i in can:
        kq.update(dong(ds, split, [i]))
    return kq


TE_BAO = [0, 1, 2, 4, 6, 9, 12, 15]
TE_BAO_TEN = {1: "Tiểu cầu", 2: "Hồng cầu", 3: "Bạch cầu"}


def te_bao():
    d = dong("Francesco/bccd-ouzjz", "test", TE_BAO)
    ds = []
    for i in TE_BAO:
        r = d[i]
        tep = f"anh/te-bao-mau/bccd-{i:03d}.jpg"
        w, h, _ = luu_anh(tep, goi(r["image"]["src"]).content)
        a = [khung(TE_BAO_TEN[c], *b, w, h) for b, c in zip(r["objects"]["bbox"], r["objects"]["category"])]
        so = sum(1 for k in a if k["labelId"] == "Hồng cầu")
        ds.append(anh_mau(f"bccd-{i:03d}", tep, w, h, f"bccd-ouzjz test row {i} (image_id {r['image_id']})",
                          answer={"te_bao": a, "so_hong_cau": {"value": so}},
                          answer2={"te_bao": khung_lech(a, w, h, f"bccd{i}"), "so_hong_cau": {"value": so}}))
    return ds


MON_AN = [0, 1, 2, 5, 8, 20, 22, 35]
MON_AN_TEN = {9: "Phô mai", 20: "Nam việt quất khô", 35: "Ô liu", 37: "Chanh", 40: "Dứa", 46: "Bít tết", 48: "Thịt gia cầm", 52: "Nước sốt",
              54: "Cá", 56: "Tôm", 58: "Bánh mì", 66: "Cơm", 70: "Khoai tây", 72: "Súp lơ trắng", 73: "Cà chua", 84: "Cà rốt",
              87: "Bông cải xanh", 89: "Rau mùi, bạc hà", 95: "Đậu que", 96: "Đậu que", 98: "Nấm hương"}


def rle(bat, rong, cao):
    """RLE khong nen kieu COCO: quet theo COT, bat dau bang so pixel 0."""
    dem, hien, chay = [], 0, 0
    for x in range(rong):
        for y in range(cao):
            v = 1 if bat[y * rong + x] else 0
            if v != hien:
                dem.append(chay)
                chay, hien = 0, v
            chay += 1
    dem.append(chay)
    return {"size": [cao, rong], "counts": dem}


def mon_an():
    d = dong("EduardoPacheco/FoodSeg103", "validation", MON_AN)
    ds = []
    for i in MON_AN:
        r = d[i]
        tep = f"anh/mon-an/foodseg-{i:03d}.jpg"
        w, h, _ = luu_anh(tep, goi(r["image"]["src"]).content)
        # API tra mat na dang JPEG nen gia tri lop bi nhoe: dua ve lop gan nhat CO trong anh roi loc nhieu.
        lop = r["classes_on_image"]
        tra = [min(lop, key=lambda c: abs(c - v)) for v in range(256)]
        m = Image.open(io.BytesIO(goi(r["label"]["src"]).content)).convert("L").resize((w, h), Image.NEAREST)
        m = m.point(tra).filter(ImageFilter.ModeFilter(9))
        diem = m.tobytes()
        a, b = [], []
        for c in lop:
            if c == 0 or sum(1 for v in diem if v == c) < w * h * .006:
                continue
            nen = Image.new("L", (w, h))
            nen.putdata([255 if v == c else 0 for v in diem])
            a.append({"labelId": MON_AN_TEN[c], "rle": rle(nen.tobytes(), w, h)})
            b.append({"labelId": MON_AN_TEN[c], "rle": rle(nen.filter(ImageFilter.MinFilter(3)).tobytes(), w, h)})
        ds.append(anh_mau(f"foodseg-{i:03d}", tep, w, h, f"FoodSeg103 validation row {i} (id {r['id']})",
                          answer={"mon": a}, answer2={"mon": b}))
    return ds


# Bo BDD100K tren Hugging Face chi co anh; vach ke do nguoi lam seed ve tay tren anh 1280 x 720.
LIEN, DUT, MEP = "Vạch liền", "Vạch đứt", "Mép đường"
LAN_DUONG = {
    0: [(LIEN, [(190, 702), (380, 520), (535, 371)]), (MEP, [(0, 598), (240, 478), (454, 375)])],
    3: [(LIEN, [(0, 500), (230, 442), (454, 386)])],
    13: [(LIEN, [(0, 636), (270, 500), (529, 373)]), (MEP, [(656, 343), (960, 486), (1276, 636)])],
    14: [(DUT, [(276, 716), (430, 597), (553, 484), (570, 472)]), (LIEN, [(713, 440), (960, 575), (1217, 716)]),
         (LIEN, [(727, 434), (769, 440), (1044, 536), (1278, 577)])],
    18: [(LIEN, [(192, 624), (360, 482), (521, 345)])],
    25: [(MEP, [(283, 638), (470, 545), (656, 452)]), (DUT, [(858, 478), (1010, 598), (1155, 702)])],
    26: [(DUT, [(353, 638), (440, 581), (600, 476), (646, 444)]), (DUT, [(808, 440), (838, 484), (955, 608), (1040, 682)])],
}


def lan_duong():
    d = dong("dgural/bdd100k", "train", list(LAN_DUONG))
    ds = []
    for i, vs in LAN_DUONG.items():
        tep = f"anh/lan-duong/bdd-{i:03d}.jpg"
        w, h, _ = luu_anh(tep, goi(d[i]["image"]["src"]).content)
        r = ngau_nhien(f"bdd{i}")
        ds.append(anh_mau(f"bdd-{i:03d}", tep, w, h, f"bdd100k train row {i} ({d[i]['image']['src'].split('/')[-1].split('?')[0]})",
                          answer={"vach": [{"labelId": n, "points": [list(p) for p in ps]} for n, ps in vs]},
                          answer2={"vach": [{"labelId": n, "points": diem_lech(ps, w, h, r, 5)} for n, ps in vs]}))
    return ds


# Bo hoa don co ten nguoi dong dau o dau trang (dong 0, 1).
HOA_DON = [2, 3, 6, 7, 8]


def hoa_don():
    d = dong("jsdnrs/ICDAR2019-SROIE", "test", HOA_DON)
    ds = []
    for i in HOA_DON:
        r = d[i]
        e = r["entities"]
        tep = f"anh/hoa-don/sroie-{i:03d}.jpg"
        w, h, tl = luu_anh(tep, goi(r["image"]["src"]).content, 700)

        def gon(s):
            return re.sub(r"[^A-Z0-9]", "", s.upper())

        dong_chu = [(gon(t), t, b) for t, b in zip(r["words"], r["bboxes"])]
        chon = {
            "Tên cửa hàng": [b for g, _, b in dong_chu if g and g in gon(e["company"]) and len(g) > 5][:1],
            "Địa chỉ": [b for g, _, b in dong_chu if len(g) > 1 and g in gon(e["address"]) and b[1] < r["image_size"]["height"] * .33],
            "Ngày": [b for _, t, b in dong_chu if e["date"] in t][:1],
            "Tổng tiền": [b for _, t, b in dong_chu if re.search(r"(^|[^0-9.])" + re.escape(e["total"]) + "$", t.strip())][-1:],
        }
        noi_dung = {"Tên cửa hàng": e["company"], "Địa chỉ": e["address"], "Ngày": e["date"], "Tổng tiền": e["total"]}
        a = []
        for n, bs in chon.items():
            if not bs:
                raise RuntimeError(f"sroie {i}: khong thay {n}")
            x1, y1 = min(b[0] for b in bs) * tl, min(b[1] for b in bs) * tl
            x2, y2 = max(b[2] for b in bs) * tl, max(b[3] for b in bs) * tl
            a.append(khung(n, x1, y1, x2 - x1, y2 - y1, w, h, attributes={"noi_dung": noi_dung[n]}))
        ds.append(anh_mau(f"sroie-{i:03d}", tep, w, h, f"ICDAR2019-SROIE test row {i} ({r['key']})",
                          answer={"truong": a}, answer2={"truong": khung_lech(a, w, h, f"sroie{i}")}))
    return ds


CHU_VIET_TAY = [1, 3, 5, 7, 9, 11, 14, 16, 18, 22]


def chu_viet_tay():
    d = dong("HenryBui/vietnamese_handwriting_line_ocr", "test", CHU_VIET_TAY)
    ds = []
    for i in CHU_VIET_TAY:
        tep = f"anh/chu-viet-tay/chu-viet-tay-{i:03d}.jpg"
        w, h, _ = luu_anh(tep, goi(d[i]["image"]["src"]).content, 1400)
        chu = nfc(d[i]["content"])
        ds.append(anh_mau(f"chu-viet-tay-{i:03d}", tep, w, h, f"vietnamese_handwriting_line_ocr test row {i}",
                          answer={"chu": {"text": chu}}, answer2={"chu": {"text": chu.rstrip(".,?")}}))
    return ds


CANH_DUONG = [105, 210, 420, 525, 840, 1050, 1365, 1470]  # moi anh co 5 cau mo ta lien tiep


def canh_duong():
    ds = []
    for i in CANH_DUONG:
        d = dong("pqthinh232/HCMUS-Vietnamese-Image-captioning-for-visually-impaired", "train", [i, i + 1])
        tep = f"anh/canh-duong/canh-duong-{i:04d}.jpg"
        w, h, _ = luu_anh(tep, goi(d[i]["image"]["src"]).content)
        ds.append(anh_mau(f"canh-duong-{i:04d}", tep, w, h, f"HCMUS image captioning train row {i}",
                          answer={"mo_ta": {"text": nfc(d[i]["caption"])}}, answer2={"mo_ta": {"text": nfc(d[i + 1]["caption"])}}))
    return ds


HO = [0, 40, 83, 115, 148, 184, 218, 254]
HO_TEN = ["Mũi", "Tai", "Vai", "Gốc đuôi", "Khớp chân sau phải", "Bàn chân sau phải", "Bàn chân sau trái", "Khớp chân sau trái",
          "Khớp chân trước phải", "Bàn chân trước phải", "Khớp chân trước trái", "Bàn chân trước trái"]


def ho():
    z = zipfile.ZipFile(tep_dem("tiger-pose.zip", "https://github.com/ultralytics/assets/releases/download/v0.0.0/tiger-pose.zip"))
    ten = {os.path.basename(n): n for n in z.namelist()}
    ds = []
    for i in HO:
        tep = f"anh/ho/tiger-{i:03d}.jpg"
        w, h, _ = luu_anh(tep, z.read(ten[f"Frame_{i}.jpg"]), 960)
        v = [float(x) for x in z.read(ten[f"Frame_{i}.txt"]).split()][5:]
        a = [{"labelId": HO_TEN[k], "x": tron(v[2 * k] * w), "y": tron(v[2 * k + 1] * h)} for k in range(12) if v[2 * k] > 0 or v[2 * k + 1] > 0]
        r = ngau_nhien(f"ho{i}")
        b = []
        for p in a:
            (x, y), = diem_lech([(p["x"], p["y"])], w, h, r, 6)
            b.append({"labelId": p["labelId"], "x": x, "y": y})
        ds.append(anh_mau(f"tiger-{i:03d}", tep, w, h, f"tiger-pose Frame_{i}.jpg", answer={"diem": a}, answer2={"diem": b}))
    return ds


ANH_VE_TINH = ["P0012__682__1396___0", "P0041__682__1047___698", "P0254__682__349___698", "P0817__682__0___349", "P0888__682__3839___0",
               "P1174__1024__2096___2620", "P2764__682__2094___2443", "P1059__682__2094___698"]
DOTA_TEN = {0: "Máy bay", 1: "Tàu thuyền", 2: "Bồn chứa", 4: "Sân tennis", 7: "Bến cảng", 9: "Xe lớn", 10: "Xe nhỏ"}


def khung_xoay(p):
    """4 dinh -> (x, y, w, h, goc -90..90); x, y la goc tren-trai cua khung CHUA xoay quanh cung tam."""
    cx, cy = sum(q[0] for q in p) / 4, sum(q[1] for q in p) / 4
    w = (math.dist(p[0], p[1]) + math.dist(p[2], p[3])) / 2
    h = (math.dist(p[1], p[2]) + math.dist(p[3], p[0])) / 2
    g = math.degrees(math.atan2(p[1][1] - p[0][1], p[1][0] - p[0][0]))
    while g > 90:
        g -= 180
    while g < -90:
        g += 180
    return cx - w / 2, cy - h / 2, w, h, g


def trong_anh(k, rong, cao):
    cx, cy, g = k["x"] + k["w"] / 2, k["y"] + k["h"] / 2, math.radians(k["angle"])
    for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
        x, y = a * k["w"] / 2, b * k["h"] / 2
        px, py = cx + x * math.cos(g) - y * math.sin(g), cy + x * math.sin(g) + y * math.cos(g)
        if px < 0 or py < 0 or px > rong or py > cao:
            return False
    return True


def anh_ve_tinh():
    z = zipfile.ZipFile(tep_dem("dota128.zip", "https://github.com/ultralytics/assets/releases/download/v0.0.0/dota128.zip"))
    ten = {os.path.basename(n): n for n in z.namelist()}
    ds = []
    for n in ANH_VE_TINH:
        ma = "dota-" + n.replace("___", "-").replace("__", "-").lower()
        tep = f"anh/ve-tinh/{ma}.jpg"
        w, h, _ = luu_anh(tep, z.read(ten[n + ".jpg"]))
        r = ngau_nhien(n)
        a, b = [], []
        for d in z.read(ten[n + ".txt"]).decode().splitlines():
            v = d.split()
            x, y, kw, kh, g = khung_xoay([(float(v[k]) * w, float(v[k + 1]) * h) for k in (1, 3, 5, 7)])
            k = {"labelId": DOTA_TEN[int(v[0])], "x": tron(x), "y": tron(y), "w": tron(kw), "h": tron(kh), "angle": tron(g)}
            if min(k["w"], k["h"]) < 3 or not trong_anh(k, w, h):
                continue  # vat the bi mep anh cat: khung xoay phai nam tron trong anh
            a.append(k)
            l = dict(k, x=tron(k["x"] + r.uniform(-1.5, 1.5)), y=tron(k["y"] + r.uniform(-1.5, 1.5)), angle=tron(kep(k["angle"] + r.uniform(-2, 2), -90, 90)))
            b.append(l if trong_anh(l, w, h) else k)
        ds.append(anh_mau(ma, tep, w, h, f"DOTA (dota128) train/{n}.jpg", answer={"vat_the": a}, answer2={"vat_the": b}))
    return ds


TOA_NHA = [2, 9, 10, 18, 19, 22]


def toa_nha():
    d = dong("merve/satellite-building-segmentation", "test", TOA_NHA)
    ds = []
    for i in TOA_NHA:
        r = d[i]
        tep = f"anh/toa-nha/toa-nha-{i:03d}.jpg"
        w, h, _ = luu_anh(tep, goi(r["image"]["src"]).content)
        rn = ngau_nhien(f"nha{i}")
        a, b = [], []
        for s in r["objects"]["segmentation"]:
            v = s[0]
            p = []
            for k in range(0, len(v) - 1, 2):
                q = [tron(kep(v[k], 0, w)), tron(kep(v[k + 1], 0, h))]
                if not p or p[-1] != q:
                    p.append(q)
            if len(p) > 1 and p[0] == p[-1]:
                p.pop()
            dt = abs(sum(p[k][0] * p[(k + 1) % len(p)][1] - p[(k + 1) % len(p)][0] * p[k][1] for k in range(len(p)))) / 2
            if len(p) < 3 or dt < 60:
                continue
            a.append({"labelId": "Toà nhà", "points": p})
            b.append({"labelId": "Toà nhà", "points": diem_lech(p, w, h, rn, 1.5)})
        ds.append(anh_mau(f"toa-nha-{i:03d}", tep, w, h, f"satellite-building-segmentation test row {i}", answer={"mai_nha": a}, answer2={"mai_nha": b}))
    return ds


LA_LUA = [140, 365, 590, 725, 275, 5, 185, 410, 635, 770, 320, 50]
LA_LUA_TEN = {0: "Bạc lá", 1: "Đốm nâu", 2: "Khoẻ mạnh", 3: "Đạo ôn", 4: "Bỏng lá", 5: "Gạch nâu"}


def la_lua():
    d = dong_tung_cai("Project-AgML/rice_leaf_disease_classification_bd", "train", LA_LUA)
    ds = []
    for i in LA_LUA:
        tep = f"anh/la-lua/la-lua-{i:03d}.jpg"
        w, h, _ = luu_anh(tep, goi(d[i]["image"]["src"]).content)
        ten = LA_LUA_TEN[d[i]["label"]]
        ds.append(anh_mau(f"la-lua-{i:03d}", tep, w, h, f"rice_leaf_disease_classification_bd train row {i}",
                          label=ten, answer={"tinh_trang": {"labelIds": [ten]}}))
    return ds


# ---------------------------------------------------------------------------------------------
# VAN BAN, CAP, DANH SACH
# ---------------------------------------------------------------------------------------------


def lien(s):
    """Bo khoang trang do tach tu truoc dau cau ("tốt ." -> "tốt."). Khong sua tu ngu."""
    s = re.sub(r"\s+([,.;:!?)%])", r"\1", nfc(s))
    s = re.sub(r"([(])\s+", r"\1", s)
    s = re.sub(r"(?<=[a-zà-ỹ)])\.(?=[A-ZĐÀ-Ỹ])", ". ", s)
    return re.sub(r"[ \t]+", " ", s)


# 3 dong cuoi la cau hoi bai kiem tra dau vao.
Y_KIEN = [3, 4, 13, 17, 19, 25, 31, 35, 39, 40, 42, 43, 8, 11, 36]


def y_kien():
    d = dong("hkab/vietnamese_students_feedback", "test", Y_KIEN)
    cx = {0: "Tiêu cực", 1: "Trung tính", 2: "Tích cực"}
    cd = {0: "Giảng viên", 1: "Chương trình đào tạo", 2: "Cơ sở vật chất", 3: "Khác"}
    ds = []
    for i in Y_KIEN:
        a = {"cam_xuc": {"labelIds": [cx[d[i]["sentiment"]]]}, "chu_de": {"labelIds": [cd[d[i]["topic"]]]}}
        ds.append({"id": f"uit-vsfc-{i:03d}", "content": {"text": lien(d[i]["sentence"])}, "answer": a, "source": f"UIT-VSFC test row {i}"})
    return ds


TIN_Y_TE = [22, 68, 83, 85, 130, 133, 139, 220]
THUC_THE = {"DATE": "Thời gian", "LOCATION": "Địa điểm", "ORGANIZATION": "Tổ chức", "SYMPTOM_AND_DISEASE": "Triệu chứng, bệnh",
            "TRANSPORTATION": "Phương tiện"}


def tin_y_te():
    d = dong("phucdev/PhoNER_COVID19", "test", TIN_Y_TE, "syllable")
    ds = []
    for i in TIN_Y_TE:
        chu, doan, mo = "", [], None
        for tu, the in zip(d[i]["words"], d[i]["tags"]):
            tu = nfc(tu)
            if chu and not (tu in ",.;:!?)" or chu.endswith("(")):
                chu += " "
            dau = len(chu)
            chu += tu
            if the.startswith("B-") or (the.startswith("I-") and mo is None):
                mo = {"labelId": THUC_THE.get(the[2:]), "start": dau, "end": len(chu)}
                doan.append(mo)
            elif the.startswith("I-"):
                mo["end"] = len(chu)
            else:
                mo = None
        ds.append({"id": f"phoner-{i:03d}", "content": {"text": chu}, "answer": {"thuc_the": [x for x in doan if x["labelId"]]},
                   "source": f"PhoNER_COVID19 test row {i}"})
    return ds


DICH = [380, 381, 382, 383, 384, 385, 386, 387]


def dich():
    d = dong("tronghuynguyen/PhoMT_verified", "train", DICH)
    ds = []
    for i in DICH:
        en = re.sub(r"\s+n't", "n't", nfc(d[i]["en"]))
        ds.append({"id": f"phomt-{i:03d}", "content": {"text": en}, "answer": {"ban_dich": {"text": lien(d[i]["vi"])}},
                   "source": f"PhoMT_verified train row {i}"})
    return ds


TOM_TAT = [8, 51, 68, 107, 113, 259]  # bo cac bai bao neu ten nguoi dan


def tom_tat():
    d = dong_tung_cai("LakoreAI/vietnamese-summarization-dataset-0001", "test", TOM_TAT)
    return [{"id": f"tom-tat-{i:03d}", "content": {"text": lien(d[i]["document"])}, "answer": {"tom_tat": {"text": lien(d[i]["summary"])}},
             "source": f"vietnamese-summarization-dataset-0001 test row {i}"} for i in TOM_TAT]


CAU_GIONG = [1, 4, 6, 11, 12, 16, 19, 21, 22, 30, 33, 37]


def cau_giong():
    d = dong("nemixo/stsbenchmark-sts-vietnamese", "test", CAU_GIONG)
    ds = []
    for i in CAU_GIONG:
        r = d[i]
        diem = float(r["score"])
        ds.append({"id": f"sts-{i:03d}", "content": {"a": nfc(r["sentence1"]), "b": nfc(r["sentence2"])},
                   "answer": {"do_giong": {"value": math.floor(diem + .5)}}, "answer2": {"do_giong": {"value": math.floor(diem)}},
                   "source": f"stsbenchmark-sts-vietnamese test row {i} (diem goc {diem})"})
    return ds


def xep(diem):
    """Thu tu muc tu tot nhat; diem bang nhau thi muc dung truoc xep truoc."""
    return sorted(range(len(diem)), key=lambda k: (-diem[k], k))


CAU_TRA_LOI = [12007, 12011, 12033, 12052, 12056]


def cau_tra_loi():
    d = dong("openbmb/UltraFeedback", "train", CAU_TRA_LOI)
    ds = []
    for i in CAU_TRA_LOI:
        c = d[i]["completions"]
        thu_tu = xep([float(x["overall_score"]) for x in c])
        ds.append({"id": f"ultrafeedback-{i}", "content": {"items": [re.sub(r"[ \t]+", " ", nfc(x["response"])) for x in c]},
                   "question": nfc(d[i]["instruction"]), "answer": {"xep_hang": {"order": thu_tu}}, "source": f"UltraFeedback train row {i}"})
    return ds


# Binh luan cung mot san pham, so sao khac nhau; thu tu dung cua nguoi xep = so sao giam dan.
XEP_BINH_LUAN = [[105, 106, 103, 97], [154, 162, 168, 155], [31, 81, 58], [193, 185, 195], [212, 206, 215, 209]]


def xep_binh_luan():
    ds = []
    for so, nhom in enumerate(XEP_BINH_LUAN, 1):
        d = dong("p-storm/vietnamese-electronics-product-reviews", "eval", nhom, "thegioididong")
        if len({d[i]["product"] for i in nhom}) != 1:
            raise RuntimeError(f"nhom {nhom}: khac san pham")
        sao = [int(d[i]["rating"]) for i in nhom]
        ds.append({"id": f"nhom-binh-luan-{so}", "content": {"items": [nfc(d[i]["text"]) for i in nhom]},
                   "answer": {"xep_hang": {"order": xep(sao)}}, "source": f"thegioididong eval rows {nhom} (sao {sao})"})
    return ds


# ---------------------------------------------------------------------------------------------
# AM THANH, VIDEO
# ---------------------------------------------------------------------------------------------

HOI, NGHI, KE = "Câu hỏi", "Câu yêu cầu", "Câu kể"
CAU_NOI = {5: HOI, 7: KE, 12: HOI, 17: KE, 23: HOI, 45: HOI, 47: NGHI, 55: KE, 57: NGHI, 83: NGHI}  # kieu cau gan tay


def cau_noi():
    d = dong("doof-ferb/fpt_fosd", "train", list(CAU_NOI))
    ds = []
    for i, kieu in CAU_NOI.items():
        tam = os.path.join(DEM, f"fosd-{i:03d}.mp3")
        os.makedirs(DEM, exist_ok=True)
        with open(tam, "wb") as f:
            f.write(goi(d[i]["audio"][0]["src"]).content)
        tep = f"am-thanh/fosd-{i:03d}.wav"
        giay = wav16k(tam, tep)
        ds.append({"id": f"fosd-{i:03d}", "file": tep, "seconds": giay,
                   "answer": {"loi_noi": {"text": nfc(d[i]["transcription"])}, "kieu_cau": {"labelIds": [kieu]}}, "source": f"fpt_fosd train row {i}"})
    return ds


TIENG_DONG = ["1-100032-A-0", "1-26806-A-1", "1-17124-A-43", "1-31482-A-42", "1-101336-A-30", "1-13613-A-37", "1-17367-A-10",
              "1-30226-A-0", "1-34119-A-1", "1-24074-A-43", "1-103995-A-30", "1-21189-A-10"]
TIENG_DONG_TEN = {"dog": "Chó sủa", "rooster": "Gà gáy", "car_horn": "Còi ô tô", "siren": "Còi hú", "door_wood_knock": "Gõ cửa",
                  "clock_alarm": "Chuông báo thức", "rain": "Tiếng mưa"}


def khoang_co_tieng(tep):
    """Cac khoang co tieng cua file 5 giay: nang luong tung o 50 ms vuot 4% muc lon nhat, gop khoang cach duoi 0,6 giay."""
    with wave.open(os.path.join(GOC, tep)) as w:
        n, sr = w.getnframes(), w.getframerate()
        b = w.readframes(n)
    m = [int.from_bytes(b[k:k + 2], "little", signed=True) for k in range(0, len(b), 2)]
    o = sr // 20
    nl = [math.sqrt(sum(v * v for v in m[k:k + o]) / len(m[k:k + o])) for k in range(0, len(m), o)]
    nguong, ra = max(nl) * .04, []
    for k, v in enumerate(nl):
        if v <= nguong:
            continue
        if ra and k * .05 - ra[-1][1] < .6:
            ra[-1][1] = (k + 1) * .05
        else:
            ra.append([k * .05, (k + 1) * .05])
    return [[round(a, 2), round(min(c, n / sr), 2)] for a, c in ra if c - a >= .1]


def tieng_dong():
    goc = "https://raw.githubusercontent.com/karolpiczak/ESC-50/master/"
    lop = {r["filename"]: r["category"] for r in csv.DictReader(io.StringIO(goi(goc + "meta/esc50.csv").text))}
    ds = []
    for n in TIENG_DONG:
        tam = os.path.join(DEM, f"esc50-{n}.wav")
        with open(tam, "wb") as f:
            f.write(goi(goc + "audio/" + n + ".wav").content)
        tep = f"am-thanh/esc50-{n.lower()}.wav"
        giay = wav16k(tam, tep)
        ten = TIENG_DONG_TEN[lop[n + ".wav"]]
        ds.append({"id": f"esc50-{n.lower()}", "file": tep, "seconds": giay, "label": ten,
                   "answer": {"loai": {"labelIds": [ten]},
                              "doan": [{"labelId": "Có tiếng động", "start": a, "end": c} for a, c in khoang_co_tieng(tep)]},
                   "source": f"ESC-50 audio/{n}.wav ({lop[n + '.wav']})"})
    return ds


COMMONS = "https://upload.wikimedia.org/wikipedia/commons/"


def video(ma, ten_dem, url, cao, giay, doan, nguon, crf=30, fps=None):
    """Mot file video chia thanh cac doan [dau, cuoi]; moi doan la mot mau, dung chung file."""
    tep = f"video/{ma}.mp4"
    w, h, f, dai = mp4(tep_dem(ten_dem, url), tep, cao, giay, crf, fps)
    ds = []
    for k, (a, b) in enumerate(doan, 1):
        ds.append({"id": f"{ma}-{k}", "file": tep, "seconds": dai, "width": w, "height": h, "fps": f,
                   "segment": [a, min(b, dai)], "source": nguon})
    return ds


SAIGON = "c/c6/Saigon_traffic-oVbn3HeLDA0.webm"
LONDON = "transcoded/3/38/London_roundabout.ogg/London_roundabout.ogg.480p.vp9.webm"


def video_giao_thong():
    return (video("giao-thong-sai-gon", "saigon.webm", COMMONS + SAIGON, 480, 40, [(0, 10), (10, 20), (20, 30), (30, 40)],
                  "Wikimedia Commons: Saigon traffic-oVbn3HeLDA0.webm (Karel Bilek)", 31)
            + video("vong-xuyen-london", "london.webm", COMMONS + LONDON, 480, 15, [(0, 10), (10, 15)],
                    "Wikimedia Commons: London roundabout.ogg (Vcohen)", 30))


SAO = "4/4a/A_pale_breasted_thrush_feeding_offspring_in_northern_Maracay%2C_Venezuela.webm"
KAKA = "transcoded/e/e1/Kaka_feeding_its_mate.webm/Kaka_feeding_its_mate.webm.480p.vp9.webm"
NGUA = "transcoded/4/45/Dominance_hierarchy_in_a_herd_of_horses.webm/Dominance_hierarchy_in_a_herd_of_horses.webm.480p.vp9.webm"
SE = ("transcoded/a/a2/Fringilla_montifringilla_and_Carduelis_chloris_feeding_on_bird_feeding_seeds_in_Sweden.ogv/"
      "Fringilla_montifringilla_and_Carduelis_chloris_feeding_on_bird_feeding_seeds_in_Sweden.ogv.480p.vp9.webm")


def video_dong_vat():
    return (video("chim-hoet-moi-moi", "sao.webm", COMMONS + SAO, 480, 40, [(0, 20), (20, 40)],
                  "Wikimedia Commons: A pale breasted thrush feeding offspring (Bobjgalindo)")
            + video("vet-kaka", "kaka.webm", COMMONS + KAKA, 480, 20, [(0, 20)], "Wikimedia Commons: Kaka feeding its mate (Mcbeath k)", 32)
            + video("dan-ngua", "ngua.webm", COMMONS + NGUA, 480, 36, [(0, 20), (20, 36)],
                    "Wikimedia Commons: Dominance hierarchy in a herd of horses (Field of Dreams)", 32)
            + video("chim-se-nui", "thuydien.webm", COMMONS + SE, 480, 20, [(0, 20)],
                    "Wikimedia Commons: Fringilla montifringilla and Carduelis chloris feeding (Calandrella)", 32))


THE_THAO = ["Archery_g17_c04", "BalanceBeam_g11_c02", "BandMarching_g05_c06", "BaseballPitch_g11_c02", "Basketball_g02_c06", "BenchPress_g05_c02",
            "Archery_g21_c04", "BalanceBeam_g20_c01", "BandMarching_g11_c07", "BaseballPitch_g20_c02", "Basketball_g05_c04", "BenchPress_g09_c04"]
THE_THAO_TEN = {"Archery": "Bắn cung", "BalanceBeam": "Cầu thăng bằng", "BandMarching": "Diễu hành nhạc kèn", "BaseballPitch": "Ném bóng chày",
                "Basketball": "Bóng rổ", "BenchPress": "Nằm đẩy tạ"}


def the_thao():
    goi_nen = tep_dem("ucf101-subset.tar.gz", "https://huggingface.co/datasets/sayakpaul/ucf101-subset/resolve/main/UCF101_subset.tar.gz")
    can = {f"v_{n}.avi": n for n in THE_THAO}
    with tarfile.open(goi_nen) as t:
        for m in t:
            ten = os.path.basename(m.name)
            if m.isfile() and ten in can:
                with open(os.path.join(DEM, ten), "wb") as f:
                    f.write(t.extractfile(m).read())
    ds = []
    for n in THE_THAO:
        lop = n.split("_")[0]
        ma = "ucf101-" + n.lower().replace("_", "-")
        tep = f"video/{ma}.mp4"
        w, h, f, dai = mp4(os.path.join(DEM, f"v_{n}.avi"), tep, 240, None, 26)
        ten = THE_THAO_TEN[lop]
        ds.append({"id": ma, "file": tep, "seconds": dai, "width": w, "height": h, "fps": f, "label": ten,
                   "answer": {"mon": {"labelIds": [ten]}}, "source": f"UCF101 v_{n}.avi"})
    return ds


BO = [bien_bao, te_bao, mon_an, lan_duong, hoa_don, chu_viet_tay, canh_duong, ho, anh_ve_tinh, toa_nha, la_lua, y_kien, tin_y_te, dich,
      tom_tat, cau_noi, tieng_dong, video_giao_thong, video_dong_vat, the_thao, cau_giong, cau_tra_loi, xep_binh_luan]


def luu_bo(ten, mau):
    """Ghi mot bo vao danh muc ngay khi xong — hong giua chung khong mat cac bo truoc. Co khoa: chay song song vai bo van dung."""
    khoa = os.path.join(DEM, "danh-muc-them.khoa")
    while True:
        try:
            os.close(os.open(khoa, os.O_CREAT | os.O_EXCL))
            break
        except FileExistsError:
            time.sleep(.2)
    try:
        dm = {}
        if os.path.exists(DANH_MUC):
            with open(DANH_MUC, encoding="utf-8") as f:
                dm = json.load(f)
        dm[ten] = mau
        # Moi mau mot dong: mat na dai hang nghin so, thut le tung so se thanh file chuc nghin dong.
        khoi = [json.dumps(h.__name__) + ": [\n" + ",\n".join("  " + json.dumps(x, ensure_ascii=False, separators=(",", ":")) for x in dm[h.__name__]) + "\n]"
                for h in BO if h.__name__ in dm]
        with open(DANH_MUC, "w", encoding="utf-8", newline="\n") as f:
            f.write("{\n" + ",\n".join(khoi) + "\n}\n")
    finally:
        os.remove(khoa)


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    chon = set(sys.argv[1:])
    la = chon - {h.__name__ for h in BO}
    if la:
        raise SystemExit(f"Khong co bo: {sorted(la)}")
    os.makedirs(DEM, exist_ok=True)
    for h in BO:
        if not chon or h.__name__ in chon:
            mau = h()
            luu_bo(h.__name__, mau)
            print(f"  {h.__name__}: {len(mau)} mau", flush=True)


if __name__ == "__main__":
    main()
