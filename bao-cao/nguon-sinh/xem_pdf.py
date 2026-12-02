import sys, pymupdf
from PIL import Image
pdf, ra, trang = sys.argv[1], sys.argv[2], sys.argv[3]
d = pymupdf.open(pdf)
ds = []
for phan in trang.split(","):
    if "-" in phan:
        a, b = phan.split("-"); ds += list(range(int(a), int(b) + 1))
    else:
        ds.append(int(phan))
ims = []
for i in ds:
    if 1 <= i <= d.page_count:
        pix = d[i - 1].get_pixmap(dpi=int(sys.argv[4]) if len(sys.argv) > 4 else 55)
        ims.append(Image.frombytes("RGB", (pix.width, pix.height), pix.samples))
w = max(i.size[0] for i in ims); h = max(i.size[1] for i in ims)
cot = 5 if len(ims) > 4 else len(ims)
rows = (len(ims) + cot - 1) // cot
s = Image.new("RGB", (w * cot, h * rows), "white")
for k, im in enumerate(ims):
    s.paste(im, ((k % cot) * w, (k // cot) * h))
s.save(ra); print(s.size, len(ims))
