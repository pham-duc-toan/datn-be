# Chup lai TOAN BO anh giao dien cua bao cao tren stack demo vua seed sach (khong chay E2E truoc do: E2E de lai
# nguoi dung / du an "e2e-..." lam ban danh sach), roi cat phan trong va chep vao ../anh-giao-dien.
#   python chup_tat_ca.py            (stack demo + `npm run dev` o cong 5173 dang chay; Python 3.12 co playwright, requests, Pillow)
# Chi chay MOT lan tren seed moi: chup.py bat dau bai lam cua labeler1/2/3 (bai test dau vao cua P4 chi bat dau duoc mot lan / 30 phut).
import os
import subprocess
import sys
import tempfile

GOC = os.path.dirname(os.path.abspath(__file__))
THO = tempfile.mkdtemp(prefix="anh-tho-")
RA = os.path.join(GOC, "..", "anh-giao-dien")
env = dict(os.environ, PYTHONIOENCODING="utf-8")
for buoc in (["chup.py", THO], ["chup_lai.py", THO], ["chup_lich_su_request.py", THO], ["cat_anh.py", THO, RA]):
    print(">>", " ".join(buoc))
    subprocess.run([sys.executable, os.path.join(GOC, buoc[0])] + buoc[1:], check=True, cwd=GOC, env=env)
# ss02 (tong quan nguoi thue) khong con dung trong bao cao
try:
    os.remove(os.path.join(RA, "ss02_tong_quan_dn.png"))
except FileNotFoundError:
    pass
print("xong ->", os.path.abspath(RA))
