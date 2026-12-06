"""Tai DU LIEU THAT cho kich ban seed (shared/seeding/KichBanSeed.cs).

Chay lai bat cu luc nao se ra DUNG cac file nay (chon theo chi so dong co dinh cua tung bo du lieu):

    pip install requests
    python shared/seeding/du-lieu-that/tai_du_lieu.py

Ket qua nam canh script nay va DUOC COMMIT (khoang 5 MB) de seed chay khong can mang:
    anh/rac-thai/*.jpg      TrashNet (MIT)                       — P1, P4, P8, P10
    anh/la-dau/*.jpg        Beans, Makerere AI Lab (MIT)         — P2
    anh/thu-cung/*.jpg      Oxford-IIIT Pet (CC BY-SA 4.0)       — P9
    am-thanh/*.wav          VLSP2020 VinAI 100h (CC BY 4.0)      — P6, P13
    danh-muc.json           nhan / van ban / cap cau tra loi + nguon goc tung mau

Nguon va giay phep chi tiet: NGUON-DU-LIEU.md. Chi chon mau TRUNG TINH: bo cac tin chinh tri, binh luan co ten
nhan vien that, doan ghi am ban tin chinh tri.
"""

import io
import json
import os
import sys
import time
import unicodedata
import wave
import zipfile

import requests

GOC = os.path.dirname(os.path.abspath(__file__))
API = "https://datasets-server.huggingface.co/rows"
HF = "https://huggingface.co/datasets"

# ---------------------------------------------------------------------------------------------
# CHON MAU — sua o day roi chay lai script. Id trong danh-muc.json chinh la ten o day.
# ---------------------------------------------------------------------------------------------

# TrashNet dataset-resized: ten file goc -> lop (ma lop cua tap nhan seed).
RAC_THAI = {
    # P1 (12 anh, anh cuoi la cau vang kiem tra)
    "glass11": "thuy_tinh", "plastic1": "nhua", "metal41": "kim_loai", "paper1": "giay",
    "glass26": "thuy_tinh", "plastic21": "nhua", "metal1": "kim_loai", "paper16": "giay",
    "glass81": "thuy_tinh", "plastic106": "nhua", "metal106": "kim_loai", "paper81": "giay",
    # P4 (8 anh de + 3 anh bai test dau vao)
    "glass46": "thuy_tinh", "plastic51": "nhua", "metal71": "kim_loai", "paper111": "giay",
    "glass31": "thuy_tinh", "plastic36": "nhua", "metal66": "kim_loai", "paper86": "giay",
    "glass1": "thuy_tinh", "plastic6": "nhua", "metal101": "kim_loai",
    # P8 (khung xoay, da giac, diem tam) — vat the nam cheo, de ve khung xoay
    "cardboard41": "hop", "glass56": "chai_lo", "plastic101": "chai_lo",
    "glass96": "chai_lo", "metal26": "lon", "plastic61": "hop",
    # P10 (6 nhom: them bia carton va rac khong tai che duoc)
    "cardboard1": "bia_carton", "trash1": "rac_khac", "glass121": "thuy_tinh", "plastic121": "nhua",
    "metal121": "kim_loai", "paper121": "giay", "cardboard101": "bia_carton", "trash21": "rac_khac",
    "glass141": "thuy_tinh", "plastic141": "nhua", "metal141": "kim_loai", "trash41": "rac_khac",
}

# Oxford-IIIT Pet (timm/oxford-iiit-pet, split test): row_idx -> lop — P9. Bon giong, ba anh moi giong.
THU_CUNG = {9: "meo_ba_tu", 36: "meo_xiem", 35: "cho_shiba", 67: "cho_samoyed",
            41: "meo_ba_tu", 42: "meo_xiem", 43: "cho_shiba", 153: "cho_samoyed",
            77: "meo_ba_tu", 53: "meo_xiem", 80: "cho_shiba", 163: "cho_samoyed"}
THU_CUNG_GOC = {"persian": "meo_ba_tu", "siamese": "meo_xiem", "shiba_inu": "cho_shiba", "samoyed": "cho_samoyed"}

# Beans (validation): row_idx -> lop. 0 angular_leaf_spot, 1 bean_rust, 2 healthy.
LA_DAU = {0: "dom_goc_la", 6: "dom_goc_la", 5: "dom_goc_la",
          45: "gi_sat", 51: "gi_sat", 50: "gi_sat",
          92: "khoe_manh", 94: "khoe_manh", 96: "khoe_manh"}
LA_DAU_GOC = {0: "angular_leaf_spot", 1: "bean_rust", 2: "healthy"}

# Tieu de bao tieng Viet gan cam xuc (cot "id" cua bo du lieu) — P5.
TIEU_DE = [9, 67, 7, 17, 182, 192, 141, 219, 24,
           # P11: tin xe co, cong nghe, am thuc — khong chinh tri, khong doi tu nguoi noi tieng
           34, 29, 31, 53, 55, 36, 66, 56, 49, 191, 65, 156]
CAM_XUC = {"POS": "tich_cuc", "NEG": "tieu_cuc", "NEU": "trung_tinh"}

# Binh luan Thegioididong (config thegioididong, split eval: row_idx) — P3.
BINH_LUAN = [0, 2, 3, 9, 55, 69, 108, 116, 154, 126, 77, 158,
             # P12: dot hai — khong co ten nhan vien cua hang
             4, 31, 13, 5, 52, 41, 54, 99, 20, 131, 12, 7]

# VLSP2020 VinAI 100h (split train: row_idx) — P6: doan dai cat 10 giay, doan ngan giu nguyen.
GHI_AM = [67, 140,
          # P13: doan ngan ve doi song, van hoa, am thuc (bo ban tin thoi su, chinh tri)
          48, 229, 230, 276, 393, 19]

# Cap cau tra loi Intel/orca_dpo_pairs ban goc tieng Anh (row_idx) — P7. Cau "chosen" la cau tot hon.
CAP = [198, 332, 802, 861, 954,
       # P14: cau "rejected" sai ro (bia them chi tiet, cham sao nguoc, khong dich du, giong noi tre con)
       1, 226, 273, 792, 1027, 1074]


def nfc(s):
    return unicodedata.normalize("NFC", s).strip()


def lay_dong(ds, config, split, offset, length=100):
    for lan in range(6):
        r = requests.get(API, params=dict(dataset=ds, config=config, split=split, offset=offset, length=length), timeout=90)
        if r.status_code == 200:
            return {x["row_idx"]: x["row"] for x in r.json()["rows"]}
        time.sleep(3 + lan * 4)
    raise RuntimeError(f"{ds} offset {offset}: HTTP {r.status_code} {r.text[:200]}")


def lay_cac_dong(ds, config, split, can):
    """Doc cac dong can (row_idx) theo tung trang 100 dong."""
    kq = {}
    for trang in sorted({i // 100 for i in can}):
        kq.update(lay_dong(ds, config, split, trang * 100))
    thieu = [i for i in can if i not in kq]
    if thieu:
        raise RuntimeError(f"{ds}: thieu dong {thieu}")
    return kq


def ghi(duong_dan, du_lieu):
    day_du = os.path.join(GOC, duong_dan)
    os.makedirs(os.path.dirname(day_du), exist_ok=True)
    with open(day_du, "wb") as f:
        f.write(du_lieu)


def tai(url):
    for lan in range(5):
        r = requests.get(url, timeout=180)
        if r.status_code == 200:
            return r.content
        time.sleep(3 + lan * 4)
    raise RuntimeError(f"tai {url}: HTTP {r.status_code}")


def kich_thuoc_jpg(b):
    """(rong, cao) cua JPEG — doc marker SOF, khong can Pillow."""
    i = 2
    while i < len(b):
        if b[i] != 0xFF:
            i += 1
            continue
        loai = b[i + 1]
        dai = int.from_bytes(b[i + 2:i + 4], "big")
        if loai in (0xC0, 0xC1, 0xC2):
            return int.from_bytes(b[i + 7:i + 9], "big"), int.from_bytes(b[i + 5:i + 7], "big")
        i += 2 + dai
    raise ValueError("khong doc duoc kich thuoc JPEG")


def rac_thai(bo_nho_dem):
    zip_path = os.path.join(bo_nho_dem, "trashnet-dataset-resized.zip")
    if not os.path.exists(zip_path):
        print("  tai TrashNet dataset-resized.zip (43 MB)...")
        ghi_tam = tai(f"{HF}/garythung/trashnet/resolve/main/dataset-resized.zip")
        with open(zip_path, "wb") as f:
            f.write(ghi_tam)
    z = zipfile.ZipFile(zip_path)
    ds = []
    for ten, lop in RAC_THAI.items():
        thu_muc = "".join(c for c in ten if c.isalpha())
        b = z.read(f"dataset-resized/{thu_muc}/{ten}.jpg")
        rong, cao = kich_thuoc_jpg(b)
        tep = f"anh/rac-thai/{ten}.jpg"
        ghi(tep, b)
        ds.append({"id": ten, "file": tep, "label": lop, "sourceLabel": thu_muc, "width": rong, "height": cao,
                   "source": f"trashnet: dataset-resized/{thu_muc}/{ten}.jpg"})
    return ds


def la_dau():
    dong = lay_cac_dong("AI-Lab-Makerere/beans", "default", "validation", list(LA_DAU))
    ds = []
    for idx, lop in LA_DAU.items():
        r = dong[idx]
        goc = LA_DAU_GOC[r["labels"]]
        if lop != {"angular_leaf_spot": "dom_goc_la", "bean_rust": "gi_sat", "healthy": "khoe_manh"}[goc]:
            raise RuntimeError(f"beans {idx}: nhan goc {goc} khong khop {lop}")
        b = tai(r["image"]["src"])
        rong, cao = kich_thuoc_jpg(b)
        ten = f"beans-val-{idx:03d}"
        tep = f"anh/la-dau/{ten}.jpg"
        ghi(tep, b)
        ds.append({"id": ten, "file": tep, "label": lop, "sourceLabel": goc, "width": rong, "height": cao,
                   "source": f"beans validation row {idx} ({r['image_file_path'].split('/')[-1]})"})
    return ds


def thu_cung():
    dong = lay_cac_dong("timm/oxford-iiit-pet", "default", "test", list(THU_CUNG))
    ten_lop = requests.get(API, params=dict(dataset="timm/oxford-iiit-pet", config="default", split="test", offset=0, length=1),
                           timeout=90).json()["features"][1]["type"]["names"]
    ds = []
    for idx, lop in THU_CUNG.items():
        r = dong[idx]
        goc = ten_lop[r["label"]]
        if THU_CUNG_GOC.get(goc) != lop:
            raise RuntimeError(f"oxford pet {idx}: nhan goc {goc} khong khop {lop}")
        b = tai(r["image"]["src"])
        rong, cao = kich_thuoc_jpg(b)
        ten = f"oxford-pet-test-{idx:03d}"
        tep = f"anh/thu-cung/{ten}.jpg"
        ghi(tep, b)
        ds.append({"id": ten, "file": tep, "label": lop, "sourceLabel": goc, "width": rong, "height": cao,
                   "source": f"oxford-iiit-pet test row {idx} ({r['image_id']})"})
    return ds


def tieu_de():
    can = [i - 1 for i in TIEU_DE]  # cot id bat dau tu 1, row_idx tu 0
    dong = lay_cac_dong("phong02468/Vietnamese_newspaper_titles_sentimental_labeled", "default", "train", can)
    ds = []
    for idx in can:
        r = dong[idx]
        text = nfc(r["title"])
        for duoi in (" - Báo VnExpress", " - VnExpress"):
            if text.endswith(duoi):
                text = text[: -len(duoi)]
        ds.append({"id": f"tieu-de-{r['id']}", "text": text, "label": CAM_XUC[r["sentiment_label"]],
                   "sourceLabel": r["sentiment_label"], "source": f"newspaper titles id {r['id']}"})
    return ds


def binh_luan():
    dong = lay_cac_dong("p-storm/vietnamese-electronics-product-reviews", "thegioididong", "eval", BINH_LUAN)
    ds = []
    for idx in BINH_LUAN:
        r = dong[idx]
        sao = int(r["rating"])
        nhan = "tieu_cuc" if sao <= 2 else ("trung_tinh" if sao == 3 else "tich_cuc")
        ds.append({"id": f"binh-luan-{idx:03d}", "text": nfc(r["text"]), "rating": sao, "label": nhan,
                   "product": r["product"], "source": f"thegioididong eval row {idx} (comment {r['comment_id']})"})
    return ds


def ghi_am():
    dong = lay_cac_dong("doof-ferb/vlsp2020_vinai_100h", "default", "train", GHI_AM)
    ds = []
    for idx in GHI_AM:
        r = dong[idx]
        b = tai(r["audio"][0]["src"])
        w = wave.open(io.BytesIO(b))
        giay = w.getnframes() / w.getframerate()
        if w.getnchannels() != 1 or w.getsampwidth() != 2:
            raise RuntimeError(f"vlsp {idx}: can WAV mono 16 bit")
        ten = f"vlsp2020-{idx:03d}"
        tep = f"am-thanh/{ten}.wav"
        ghi(tep, b)
        ds.append({"id": ten, "file": tep, "seconds": round(giay, 3), "sampleRate": w.getframerate(),
                   "transcript": nfc(r["transcription"]), "source": f"vlsp2020_vinai_100h train row {idx}"})
    return ds


def cap_tra_loi():
    # Ban goc tieng Anh (Intel/orca_dpo_pairs, Apache-2.0) — giu nguyen van, khong dich.
    dong = lay_cac_dong("Intel/orca_dpo_pairs", "default", "train", CAP)
    ds = []
    for idx in CAP:
        r = dong[idx]
        ds.append({"id": f"cap-{idx:04d}", "question": nfc(r["question"]).strip(), "chosen": nfc(r["chosen"]).strip(),
                   "rejected": nfc(r["rejected"]).strip(), "source": f"Intel/orca_dpo_pairs train row {idx}"})
    return ds


def main():
    bo_nho_dem = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.expanduser("~"), ".cache", "crowd-seed")
    os.makedirs(bo_nho_dem, exist_ok=True)
    danh_muc = {
        "_comment": "SINH TU DONG boi tai_du_lieu.py — khong sua tay. Nguon / giay phep: NGUON-DU-LIEU.md.",
        "trashnet": rac_thai(bo_nho_dem),
        "beans": la_dau(),
        "pets": thu_cung(),
        "newsTitles": tieu_de(),
        "productReviews": binh_luan(),
        "speech": ghi_am(),
        "preferencePairs": cap_tra_loi(),
    }
    with open(os.path.join(GOC, "danh-muc.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(danh_muc, f, ensure_ascii=False, indent=2)
        f.write("\n")
    for k, v in danh_muc.items():
        if isinstance(v, list):
            print(f"  {k}: {len(v)} muc")
    print("Xong: " + GOC)


if __name__ == "__main__":
    main()
