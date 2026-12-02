# Cat phan trong phia duoi anh chup giao dien va xoa nut "N" (chi bao che do dev cua Next.js) o goc trai duoi.
#   python cat_anh.py <thu_muc_vao> <thu_muc_ra>
import os
import sys

from PIL import Image, ImageChops

VAO, RA = sys.argv[1], sys.argv[2]
os.makedirs(RA, exist_ok=True)


def xoa_nut_dev(im):
    """Nut tron 'N' nam trong o vuong ~ (0.8%..5%) x (93%..99%) cua anh; to lai bang mau nen thanh ben."""
    w, h = im.size
    x0, x1 = int(w * 0.005), int(w * 0.055)
    y0, y1 = int(h * 0.915), int(h * 0.995)
    mau = im.getpixel((int(w * 0.07), int(h * 0.96)))  # nen thanh ben, ngay ben phai nut
    vung = Image.new("RGB", (x1 - x0, y1 - y0), mau)
    im.paste(vung, (x0, y0))
    return im


def dong_cuoi_co_noi_dung(im):
    """Hang cuoi cung khac hang day anh (nen trong). Tra ve chi so hang."""
    w, h = im.size
    day = im.crop((0, h - 1, w, h))
    nen = day.resize((w, h))
    khac = ImageChops.difference(im, nen).convert("L").point(lambda v: 255 if v > 12 else 0)
    hop = khac.getbbox()
    return hop[3] if hop else h


for ten in sorted(os.listdir(VAO)):
    if not ten.lower().endswith(".png"):
        continue
    im = Image.open(os.path.join(VAO, ten)).convert("RGB")
    im = xoa_nut_dev(im)
    w, h = im.size
    cuoi = dong_cuoi_co_noi_dung(im)
    le = int(h * 0.03)
    moi_h = min(h, cuoi + le)
    if moi_h < h * 0.97:
        im = im.crop((0, 0, w, moi_h))
    im.save(os.path.join(RA, ten), optimize=True)
    print("%-28s %dx%d -> %dx%d" % (ten, w, h, im.size[0], im.size[1]))
