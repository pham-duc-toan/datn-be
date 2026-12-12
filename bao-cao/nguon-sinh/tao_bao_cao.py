# Dung bao cao do an tu file Word mau (giu nguyen style, le trang, trang bia, chan trang, truong muc luc).
# Noi dung nam o cac module nd_*.py duoi dang danh sach khoi.
import copy
import os
import re
import sys
from xml.sax.saxutils import escape

from docx import Document
from docx.oxml import parse_xml
from docx.oxml.ns import nsdecls, qn
from docx.shared import Inches

GOC = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, GOC)

import nd_dau  # noqa: E402
import nd_c1  # noqa: E402
import nd_c2  # noqa: E402
import nd_c3a  # noqa: E402
import nd_c3b  # noqa: E402
import nd_the_dich_vu  # noqa: E402
import nd_c3c  # noqa: E402

# File mau (bao cao mau PTIT) lam khuon: giu styles, danh so, chan trang, trang bia. Doi duong dan bang bien MAU_DOCX.
MAU = os.environ.get("MAU_DOCX") or os.path.join(GOC, "..", "..", "Nguyễn Cảnh Huỳnh - B20DCCN338.docx")
RA = sys.argv[1] if len(sys.argv) > 1 else os.path.join(GOC, "bao-cao.docx")
HINH = os.path.join(GOC, "..", "hinh", "png")
# anh chup giao dien da cat phan trong phia duoi (cat_anh.py)
ANH = os.path.join(GOC, "..", "anh-giao-dien")

W = "{http://schemas.openxmlformats.org/wordprocessingml/2006/main}"
FONT = '<w:rFonts w:ascii="Times New Roman" w:hAnsi="Times New Roman" w:cs="Times New Roman"/>'
BULLET_NUM = "102"
ABS_SO = "69"     # danh sach so 1. 2. 3. (kich ban)
ABS_TLTK = "90"   # danh sach tai lieu tham khao


def rpr(sz=26, b=False, i=False, color=None):
    s = FONT
    if b:
        s += "<w:b/><w:bCs/>"
    if i:
        s += "<w:i/><w:iCs/>"
    if color:
        s += '<w:color w:val="%s"/>' % color
    s += '<w:sz w:val="%d"/><w:szCs w:val="%d"/>' % (sz, sz)
    return s


def runs(text, sz=26, b=False, i=False):
    """Chuoi co danh dau **dam**, *nghieng*, ***dam nghieng*** -> cac w:r."""
    out = []
    pos = 0
    for m in re.finditer(r"(\*\*\*(.+?)\*\*\*|\*\*(.+?)\*\*|\*(.+?)\*)", text):
        if m.start() > pos:
            out.append((text[pos:m.start()], b, i))
        if m.group(2) is not None:
            out.append((m.group(2), True, True))
        elif m.group(3) is not None:
            out.append((m.group(3), True, i))
        else:
            out.append((m.group(4), b, True))
        pos = m.end()
    if pos < len(text):
        out.append((text[pos:], b, i))
    xml = ""
    for t, bb, ii in out:
        xml += '<w:r><w:rPr>%s</w:rPr><w:t xml:space="preserve">%s</w:t></w:r>' % (rpr(sz, bb, ii), escape(t))
    return xml


def p_xml(ppr, text, sz=26, b=False, i=False):
    return '<w:p %s><w:pPr>%s<w:rPr>%s</w:rPr></w:pPr>%s</w:p>' % (nsdecls("w"), ppr, rpr(sz, b, i), runs(text, sz, b, i))


class BoDung:
    def __init__(self):
        self.doc = Document(MAU)
        self.body = self.doc.element.body
        self.so_hinh = {}   # chuong -> dem
        self.so_bang = {}
        self.nhan = {}      # khoa -> "Hinh 3.1"
        self.num_ke_tiep = 200
        self.loi = []

    # ------------------------------------------------------------ chen
    def chen(self, xml):
        el = parse_xml(xml)
        self.body.insert(len(self.body) - 1, el)  # truoc sectPr cuoi
        return el

    # ------------------------------------------------------------ danh so
    def gan_so(self, khoi_tat_ca):
        chuong = 0
        for k in khoi_tat_ca:
            if k[0] == "h1":
                m = re.match(r"Chương (\d+)", k[1])
                chuong = int(m.group(1)) if m else chuong
            elif k[0] == "img":
                self.so_hinh[chuong] = self.so_hinh.get(chuong, 0) + 1
                so = "Hình %d.%d" % (chuong, self.so_hinh[chuong])
                if k[3]:
                    self.nhan["H:" + k[3]] = so
            elif k[0] == "tbl":
                self.so_bang[chuong] = self.so_bang.get(chuong, 0) + 1
                so = "Bảng %d.%d" % (chuong, self.so_bang[chuong])
                if k[1]:
                    self.nhan["B:" + k[1]] = so
        self.so_hinh = {}
        self.so_bang = {}

    def thay_nhan(self, text):
        def f(m):
            khoa = m.group(1)
            if khoa not in self.nhan:
                self.loi.append("thieu nhan " + khoa)
                return "??"
            truoc = text[:m.start()].rstrip().lower()
            # "nhu Hinh 3.7", "trong Bang 3.8" doc tron cau; con lai dat trong ngoac: "... du lieu (Hinh 1.1)."
            if truoc.endswith(("như", "trong", "tại", "ở")):
                return self.nhan[khoa]
            return "(" + self.nhan[khoa] + ")"
        return re.sub(r"\{([HB]:[a-z0-9_]+)\}", f, text)

    # ------------------------------------------------------------ cac khoi
    def h1(self, t):
        self.chen(p_xml('<w:pStyle w:val="Heading1"/><w:pageBreakBefore/><w:spacing w:before="0"/><w:jc w:val="center"/>', t, 36, b=True))

    def h2(self, t):
        self.chen(p_xml('<w:pStyle w:val="Heading2"/><w:spacing w:after="0"/><w:jc w:val="both"/>', t, 30, b=True))

    def h3(self, t):
        self.chen(p_xml('<w:pStyle w:val="Heading3"/><w:jc w:val="both"/>', t, 26, b=True))

    def p(self, t):
        self.chen(p_xml('<w:ind w:firstLine="720"/><w:jc w:val="both"/>', t))

    def cong_thuc(self, t):
        """Dong cong thuc dung rieng, can giua, khong doc dau ** / * (cong thuc co the chua dau sao)."""
        self.chen('<w:p %s><w:pPr><w:spacing w:before="60" w:after="60"/><w:jc w:val="center"/></w:pPr>'
                  '<w:r><w:rPr>%s</w:rPr><w:t xml:space="preserve">%s</w:t></w:r></w:p>' % (nsdecls("w"), rpr(26, False, True), escape(t)))

    def ma_gia(self, dong):
        """Khoi ma gia: moi dong mot doan, phong Consolas 10pt, giu khoang trang dau dong."""
        for k, d in enumerate(dong):
            sau = '<w:keepNext/>' if k < len(dong) - 1 else ''
            self.chen('<w:p %s><w:pPr>%s<w:spacing w:before="0" w:after="0" w:line="240" w:lineRule="auto"/><w:ind w:left="360"/></w:pPr>'
                      '<w:r><w:rPr><w:rFonts w:ascii="Consolas" w:hAnsi="Consolas" w:cs="Consolas"/><w:sz w:val="20"/><w:szCs w:val="20"/></w:rPr>'
                      '<w:t xml:space="preserve">%s</w:t></w:r></w:p>' % (nsdecls("w"), sau, escape(d)))

    def nhan_dong(self, t, b=False, i=False):
        self.chen(p_xml('<w:keepNext/><w:spacing w:after="0"/><w:jc w:val="both"/>', t, 26, b=b, i=i))

    def gach(self, t, giu_voi_sau=False):
        # cau dan ngay truoc hinh: giu cung trang voi hinh
        self.chen(p_xml(('<w:keepNext/><w:keepLines/>' if giu_voi_sau else '') + '<w:spacing w:after="0"/><w:jc w:val="both"/>', "- " + t))

    def bullet(self, t, cap=0):
        self.chen(p_xml('<w:pStyle w:val="ListParagraph"/><w:numPr><w:ilvl w:val="%d"/><w:numId w:val="%s"/></w:numPr>'
                        '<w:spacing w:line="240" w:lineRule="auto"/><w:jc w:val="both"/>' % (cap, BULLET_NUM), t))

    def num_moi(self, abs_id):
        nid = str(self.num_ke_tiep)
        self.num_ke_tiep += 1
        numbering = self.doc.part.numbering_part.element
        numbering.append(parse_xml(
            '<w:num %s w:numId="%s"><w:abstractNumId w:val="%s"/><w:lvlOverride w:ilvl="0"><w:startOverride w:val="1"/></w:lvlOverride></w:num>'
            % (nsdecls("w"), nid, abs_id)))
        return nid

    def so(self, ds):
        nid = self.num_moi(ABS_SO)
        for t in ds:
            self.chen(p_xml('<w:numPr><w:ilvl w:val="0"/><w:numId w:val="%s"/></w:numPr><w:spacing w:after="0" w:line="240" w:lineRule="auto"/>'
                            '<w:ind w:left="720" w:hanging="360"/><w:jc w:val="both"/>' % nid, t))

    def tltk(self, ds):
        nid = self.num_moi(ABS_TLTK)
        for t in ds:
            self.chen(p_xml('<w:pStyle w:val="ListParagraph"/><w:numPr><w:ilvl w:val="0"/><w:numId w:val="%s"/></w:numPr><w:jc w:val="both"/>' % nid, t))

    def anh(self, tep, rong, chu_thich, chuong):
        duong = tep if os.path.isabs(tep) else (os.path.join(HINH, tep) if tep.startswith("h") else os.path.join(ANH, tep))
        if not os.path.exists(duong):
            self.loi.append("thieu anh " + duong)
            self.p("[THIẾU HÌNH: %s]" % tep)
        else:
            para = self.doc.add_paragraph()
            ppr = parse_xml('<w:pPr %s><w:keepNext/><w:spacing w:before="120" w:after="80" w:line="240" w:lineRule="auto"/><w:jc w:val="center"/></w:pPr>' % nsdecls("w"))
            para._p.insert(0, ppr)
            para.add_run().add_picture(duong, width=Inches(rong))
        self.so_hinh[chuong] = self.so_hinh.get(chuong, 0) + 1
        so = "Hình %d.%d" % (chuong, self.so_hinh[chuong])
        # kieu Heading4 co keepNext: tat o chu thich de chuoi "cau dan - hinh - chu thich" khong noi sang hinh sau
        self.chen(p_xml('<w:pStyle w:val="Heading4"/><w:keepNext w:val="0"/><w:spacing w:before="40" w:after="160"/><w:jc w:val="center"/>',
                        so + ". " + chu_thich, 26))

    def bang(self, chu_thich, tieu_de, hang, rong_cot, chuong, dong_dau_dam=True, can_giua_cot=None):
        self.so_bang[chuong] = self.so_bang.get(chuong, 0) + 1
        so = "Bảng %d.%d" % (chuong, self.so_bang[chuong])
        self.chen(p_xml('<w:pStyle w:val="Heading5"/><w:keepNext/><w:spacing w:before="120" w:after="60"/>', so + ". " + chu_thich, 26, i=True))
        can_giua_cot = can_giua_cot or []
        tong = sum(rong_cot)
        grid = "".join('<w:gridCol w:w="%d"/>' % c for c in rong_cot)
        xml = ('<w:tbl %s><w:tblPr><w:tblStyle w:val="TableGrid"/><w:tblW w:w="%d" w:type="dxa"/><w:jc w:val="center"/>'
               '<w:tblLayout w:type="fixed"/><w:tblCellMar><w:left w:w="80" w:type="dxa"/><w:right w:w="80" w:type="dxa"/></w:tblCellMar>'
               '<w:tblLook w:val="04A0" w:firstRow="1" w:lastRow="0" w:firstColumn="1" w:lastColumn="0" w:noHBand="0" w:noVBand="1"/></w:tblPr>'
               '<w:tblGrid>%s</w:tblGrid>' % (nsdecls("w"), tong, grid))

        def o(text, rong, dam, giua, nen=None):
            dong = []
            for doan in str(text).split("\n"):
                jc = "center" if giua else "left"
                dong.append('<w:p><w:pPr><w:spacing w:before="20" w:after="20" w:line="240" w:lineRule="auto"/><w:jc w:val="%s"/>'
                            '<w:rPr>%s</w:rPr></w:pPr>%s</w:p>' % (jc, rpr(24, dam), runs(doan, 24, dam)))
            shade = '<w:shd w:val="clear" w:color="auto" w:fill="%s"/>' % nen if nen else ""
            return '<w:tc><w:tcPr><w:tcW w:w="%d" w:type="dxa"/>%s<w:vAlign w:val="center"/></w:tcPr>%s</w:tc>' % (rong, shade, "".join(dong))

        if tieu_de:
            xml += '<w:tr><w:trPr><w:tblHeader/><w:cantSplit/></w:trPr>' + "".join(
                o(t, rong_cot[k], dong_dau_dam, True, "DCE6F2") for k, t in enumerate(tieu_de)) + "</w:tr>"
        for h in hang:
            xml += '<w:tr><w:trPr><w:cantSplit/></w:trPr>' + "".join(
                o(t, rong_cot[k], False, k in can_giua_cot) for k, t in enumerate(h)) + "</w:tr>"
        xml += "</w:tbl>"
        self.chen(xml)
        # doan trong sau bang de bang khong dinh vao doan sau
        self.chen('<w:p %s><w:pPr><w:spacing w:after="60"/></w:pPr></w:p>' % nsdecls("w"))

    # ------------------------------------------------------------ chay noi dung
    def chay(self, khoi):
        chuong = 0
        for vt, k in enumerate(khoi):
            loai = k[0]
            sau = khoi[vt + 1][0] if vt + 1 < len(khoi) else None
            if loai == "h1":
                m = re.match(r"Chương (\d+)", k[1])
                chuong = int(m.group(1)) if m else chuong
                self.h1(k[1])
            elif loai == "h2":
                self.h2(k[1])
            elif loai == "h3":
                self.h3(k[1])
            elif loai == "p":
                self.p(self.thay_nhan(k[1]))
            elif loai == "ct":
                self.cong_thuc(k[1])
            elif loai == "ma":
                self.ma_gia(k[1])
            elif loai == "li":
                self.nhan_dong(self.thay_nhan(k[1]), i=True)
            elif loai == "lbi":
                self.nhan_dong(self.thay_nhan(k[1]), b=True, i=True)
            elif loai == "lb":
                self.nhan_dong(self.thay_nhan(k[1]), b=True)
            elif loai == "d":
                self.gach(self.thay_nhan(k[1]), sau == "img")
            elif loai == "b":
                self.bullet(self.thay_nhan(k[1]))
            elif loai == "b2":
                self.bullet(self.thay_nhan(k[1]), 1)
            elif loai == "n":
                self.so([self.thay_nhan(x) for x in k[1]])
            elif loai == "img":
                self.anh(k[1], k[2], self.thay_nhan(k[4]), chuong)
            elif loai == "tbl":
                _, _, chu_thich, tieu_de, hang, rong = k[:6]
                giua = k[6] if len(k) > 6 else None
                self.bang(chu_thich, tieu_de, [[self.thay_nhan(str(x)) for x in h] for h in hang], rong, chuong, can_giua_cot=giua)
            elif loai == "tltk":
                self.tltk(k[1])
            else:
                raise ValueError("khoi la: %r" % (k,))

    # ------------------------------------------------------------ trang dau
    def sua_doan(self, el, moi):
        """Dat noi dung moi cho mot doan: giu run dau tien (dinh dang), xoa cac run con lai."""
        rs = el.findall(W + "r")
        rs_text = [r for r in rs if r.find(W + "t") is not None]
        if not rs_text:
            return
        dau = rs_text[0]
        for r in rs:
            if r is not dau:
                el.remove(r)
        ts = dau.findall(W + "t")
        ts[0].text = moi
        ts[0].set("{http://www.w3.org/XML/1998/namespace}space", "preserve")
        for t in ts[1:]:
            dau.remove(t)

    def thay_trong(self, el, cu, moi):
        for p in el.iter(W + "p"):
            text = "".join(t.text or "" for t in p.iter(W + "t"))
            if cu in text:
                self.sua_doan(p, text.replace(cu, moi))

    def trang_dau(self, nd):
        con = list(self.body)
        # 0..13 bia; 14 LOI CAM ON; 15..19 doan; 20 bang ky; 23 MUC LUC; 24 sdt; 27 DM HINH; 28 sdt; 30 DM BANG; 31 sdt;
        # 33 DM CHU VIET TAT; 35 bang; 36 doan co sectPr (ket thuc phan dau)
        # DANH MUC HINH sang trang moi (muc luc dai hon mot trang)
        ppr = con[27].find(W + "pPr")
        ppr.insert(1, parse_xml('<w:pageBreakBefore %s/>' % nsdecls("w")))
        self.sua_doan(con[8], nd["ten_de_tai_dong_2"])
        self.sua_doan(con[7], nd["ten_de_tai_dong_1"])
        for cu, moi in nd["thong_tin_sv"]:
            self.thay_trong(con[11], cu, moi)
        # loi cam on: dung 5 doan san co, them doan neu can
        mau_doan = con[15]
        doan_cu = con[15:20]
        for k, t in enumerate(nd["loi_cam_on"]):
            if k < len(doan_cu):
                self.sua_doan(doan_cu[k], t)
            else:
                moi = copy.deepcopy(mau_doan)
                self.sua_doan(moi, t)
                doan_cu[-1].addnext(moi)
                doan_cu.append(moi)
        for el in doan_cu[len(nd["loi_cam_on"]):]:
            self.body.remove(el)
        for cu, moi in nd["chu_ky"]:
            self.thay_trong(con[20], cu, moi)
        # bang chu viet tat: giu hang dau (tieu de) + hang 1 lam mau
        bang = con[35]
        hang = bang.findall(W + "tr")
        mau_hang = hang[1]
        for h in hang[1:]:
            bang.remove(h)
        for k, (viet_tat, nghia) in enumerate(nd["viet_tat"]):
            h = copy.deepcopy(mau_hang)
            o = h.findall(W + "tc")
            for oo, gt in zip(o, [str(k + 1), viet_tat, nghia]):
                p = oo.find(W + "p")
                self.sua_doan(p, gt)
            bang.append(h)
        # xoa toan bo noi dung cu sau doan sectPr cua phan dau (giu sectPr cuoi body)
        con = list(self.body)
        vt = next(k for k, el in enumerate(con) if el.tag == W + "p" and el.find(W + "pPr") is not None
                  and el.find(W + "pPr").find(W + "sectPr") is not None)
        for el in con[vt + 1:]:
            if el.tag != W + "sectPr":
                self.body.remove(el)
        # chan trang bia
        for rel in self.doc.part.rels.values():
            if "footer" in rel.reltype:
                goc = rel.target_part._element
                for t in goc.iter(W + "t"):
                    if t.text and "Hà Nội" in t.text:
                        t.text = nd["chan_trang_bia"]

    def luu(self):
        # Word hoi cap nhat truong (muc luc, danh muc hinh / bang) khi mo
        settings = self.doc.settings.element
        if settings.find(qn("w:updateFields")) is None:
            settings.append(parse_xml('<w:updateFields %s w:val="true"/>' % nsdecls("w")))
        self.doc.save(RA)


def main():
    b = BoDung()
    khoi = nd_dau.MO_DAU + nd_c1.KHOI + nd_c2.KHOI + nd_c3a.KHOI + nd_c3b.KHOI + nd_the_dich_vu.KHOI + nd_c3c.KHOI
    b.gan_so(khoi)
    b.trang_dau(nd_dau.TRANG_DAU)
    b.chay(khoi)
    b.luu()
    print("Da ghi", RA)
    for l in b.loi:
        print("LOI:", l)


if __name__ == "__main__":
    main()
