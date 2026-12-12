# Chuong 3, muc 3.5: danh gia hieu nang va kha nang mo rong.
# So do tai: experiments/tai/ket-qua/nen-1-ban/bang.md (6 kich ban, moi dich vu mot ban). Khong dung broker.md.
# So dung luong: mo hinh tang truong (UOC TINH) qua nd_so_lieu.
import os
import re

import nd_so_lieu as S

GOC = os.path.dirname(os.path.abspath(__file__))
BANG_MD = os.path.normpath(os.path.join(GOC, "..", "..", "experiments", "tai", "ket-qua", "nen-1-ban", "bang.md"))

TEN_KB = [("dang_nhap", "Đăng nhập"), ("cho", "Mở feed"), ("nop_bai", "Nộp bài"),
          ("cong_link", "Vượt link"), ("thong_bao", "Thông báo"), ("tim_kiem", "Tìm kiếm")]


def _doc_bang():
    """Doc bang.md -> {kich ban: [dong]}; moi dong la dict cac cot."""
    ket = {}
    if not os.path.exists(BANG_MD):
        return ket
    hien = None
    with open(BANG_MD, "r", encoding="utf-8") as f:
        for dong in f:
            dong = dong.rstrip("\n")
            m = re.match(r"## (\w+) ", dong)
            if m:
                hien = m.group(1)
                ket[hien] = []
                continue
            if hien is None or not dong.startswith("|") or dong.startswith("|---") or dong.startswith("| Bac"):
                continue
            o = [x.strip() for x in dong.strip("|").split("|")]
            ket[hien].append({"bac": o[0], "dat": o[1], "duoc": o[2], "p95": o[4],
                              "loi": o[6], "bo": o[7], "cpu": o[8]})
    return ket


def _vi(x):
    """So kieu tieng Viet: dau phay thap phan."""
    return str(x).replace(".", ",")


def _ms(x):
    v = float(x)
    if v >= 1000:
        return ("%.1f" % (v / 1000.0)).replace(".", ",") + " s"
    return "%.0f ms" % v


def _hang_bac():
    kq = _doc_bang()
    hang = []
    for khoa, ten in TEN_KB:
        for d in kq.get(khoa, []):
            cpu1 = d["cpu"].split(",")[0].strip()
            hang.append([ten, d["bac"], _vi(d["dat"]), _vi(d["duoc"]), _ms(d["p95"]), _vi(d["loi"]), d["bo"], cpu1])
    return hang


def _ten_kho(ten):
    return ten.replace(" · ", " – ")


def _cau_tran():
    """Cau chu thich kho nao cham tran truoc (tu ket qua mo hinh)."""
    ds = S.tran_nguoi_dung()
    if not ds:
        return "Chưa có kết quả mô hình tăng trưởng (chạy mo_hinh_tang_truong.py)."
    dau = ds[0]
    kho = None
    for r in ds:
        if r["mo_rong"].startswith("khó"):
            kho = r
            break
    s = ("Với bảng giả định trên, kho dùng nhiều nhất so với trần giả định là %s (%s), chạm trần ở khoảng %s người dùng đăng ký sau một "
         "năm; kho này mở rộng bằng cách thêm máy nên không phải việc khó." % (_ten_kho(dau["kho"]), dau["kieu"], S.so(dau["nmax"])))
    if kho is not None:
        s += (" Kho khó mở rộng nhất chạm trần trước là %s (%s), ở khoảng %s người dùng; đây là kho cần chuẩn bị sớm nhất vì mở rộng "
              "nó phải đổi cách lưu và truy vấn." % (_ten_kho(kho["kho"]), kho["kieu"], S.so(kho["nmax"])))
    return s


def _giay(khoa):
    t = S.tan_suat(khoa)
    return None if t is None else t / 86400.0


def _cau_noi_tai():
    """Noi so lieu mo hinh voi nguong do duoc cua nop bai va mo feed."""
    if not S.CO:
        return ""
    bai = _giay("bai")
    feed = S.gia_dinh("feed_ngay") * S.tan_suat("dau") / 86400.0
    return ("Nối với số đo ở mục 3.5.2: ở 1 triệu người dùng đăng ký, mô hình cho khoảng %s bài nộp mỗi giây trung bình, khoảng %s bài mỗi "
            "giây ở giờ cao điểm (gấp 10 lần); ngưỡng đo được của một bản project là 8 bài mỗi giây không lỗi và 16 bài mỗi giây "
            "với độ trễ p95 2,2 giây, nên cần ít nhất hai bản project và cơ sở dữ liệu project khoẻ hơn máy thử. Mở feed khoảng "
            "%s lượt mỗi giây trung bình, %s lượt ở cao điểm, dưới ngưỡng 120 lượt mỗi giây của một bản reco."
            % (_vi("%.1f" % bai), _vi("%.0f" % (bai * 10)), _vi("%.1f" % feed), _vi("%.0f" % (feed * 10))))


def _bang_gia_dinh():
    if not S.CO:
        return [["(chưa chạy mô hình)", ""]]
    g = S.DU_LIEU["gia_dinh"]
    chon = [("dau", "Người hoạt động mỗi ngày (DAU) trên tổng số đăng ký"),
            ("ty_le_labeler", "Tỉ lệ người gán nhãn (còn lại là người thuê)"),
            ("ty_le_chia_se", "Người gán nhãn có tạo link kiếm tiền, trên tổng số đăng ký"),
            ("request_ngay", "Request mỗi người hoạt động mỗi ngày (mỗi request một dòng lịch sử)"),
            ("bai_nop_ngay", "Bài nộp mỗi người gán nhãn hoạt động mỗi ngày"),
            ("nhan_moi_bai", "Câu trả lời (nhãn) trong một bài nộp"),
            ("click_ngay", "Lượt vượt link hợp lệ mỗi người tạo link hoạt động mỗi ngày"),
            ("thong_bao_ngay", "Thông báo cá nhân mỗi người hoạt động mỗi ngày"),
            ("mau_du_an", "Mẫu mỗi dự án (mỗi mẫu được 3 người gán nhãn cùng làm)")]
    hang = []
    for k, ten in chon:
        v = g[k]["gia_tri"]
        vs = _vi(("%g" % v)) if isinstance(v, float) and v < 1 else _vi("%g" % v)
        if k in ("dau", "ty_le_labeler", "ty_le_chia_se"):
            vs = "%s %%" % _vi("%g" % (v * 100))
        hang.append([ten, vs])
    return hang


KHOI = [
    ("h2", "3.5. Đánh giá hiệu năng và khả năng mở rộng"),
    ("p", "Mục này trả lời hai câu hỏi: đường nóng của hệ thống chịu được bao nhiêu lượt mỗi giây và nghẽn ở đâu (số đo ở 3.5.1 – 3.5.2); "
          "khi số người dùng và thời gian tăng thì kho dữ liệu nào đầy trước và xử lý theo thứ tự nào (ước tính ở 3.5.4). Giữa hai phần là "
          "phân tích lý thuyết về việc chọn Kafka cho hai luồng sự kiện của cổng link (3.5.3)."),

    ("h3", "3.5.1. Điều kiện đo"),
    ("b", "Toàn bộ hệ thống chạy trên **một máy** (16 luồng xử lý, 28 GB RAM) bằng Docker: bộ sinh tải k6, mười ba thành phần, mỗi thành "
          "phần một bản, cùng PostgreSQL của từng dịch vụ, RabbitMQ, Kafka, Redis, ClickHouse, Elasticsearch, MinIO và ELK. Máy vừa phát tải "
          "vừa chạy hệ thống nên **số tuyệt đối thấp hơn máy chủ thật**; giá trị của phép đo là so sánh giữa các kịch bản, tìm điểm nghẽn "
          "và biết nên mở rộng cái gì trước."),
    ("b", "Dữ liệu là dữ liệu seed (1.500 người gán nhãn đăng nhập sẵn, 36 dự án mở cổng link, 4 dự án nhận bài cho kịch bản nộp bài)."),
    ("b", "Mô hình tải mở: k6 tăng dần năm bậc, mỗi bậc giữ 30 giây (bỏ 5 giây chuyển bậc khi tính), gửi đúng số lượt mỗi giây đã định kể cả "
          "khi hệ thống chưa trả lời kịp – giống người dùng thật đến theo lịch của họ. *Đặt* là số lượt mỗi giây đã định; *Đạt* là số request "
          "HTTP hoàn thành mỗi giây (một lượt vượt link gồm 2 request, một lượt nộp bài gồm 3); *Bỏ* là số lượt k6 không gửi được vì thiếu "
          "luồng; CPU lấy từ Docker, 100% tương ứng một nhân."),
    ("b", "**Ngưỡng chịu được** là bậc cao nhất không có lỗi, k6 không bỏ lượt và độ trễ p95 (phân vị 95) không quá 2 giây; **điểm bão hoà** "
          "là bậc đầu tiên có lượt bị bỏ, lỗi, hoặc số đạt thấp hơn rõ so với số đặt."),
    ("b", "Cổng link được đo **trước khi** chuyển hai sự kiện của nó sang Kafka (khi đó đi qua outbox PostgreSQL và RabbitMQ); đường "
          "mới ngắn hơn một vòng ghi cơ sở dữ liệu nhưng chưa đo lại."),

    ("h3", "3.5.2. Kết quả sáu kịch bản"),
    ("p", "Sáu kịch bản đại diện cho các đường nóng: đăng nhập, mở feed chợ dự án, nộp bài, vượt link kiếm tiền (đến lúc ghi nhận và chi "
          "tiền), mở danh sách thông báo và tìm kiếm dự án. Ngưỡng, điểm nghẽn và cách mở rộng được tóm tắt trong {B:bang_tai_tom_tat}; số đo "
          "theo từng bậc nằm trong {B:bang_tai_bac}."),
    ("tbl", "bang_tai_tom_tat", "Tóm tắt kết quả đo sáu kịch bản (một bản mỗi dịch vụ)",
     ["Kịch bản", "Ngưỡng chịu được và điểm bão hoà", "Điểm nghẽn và nguyên nhân", "Cách mở rộng"], [
         ["Đăng nhập", "Bậc 30 lượt/s: không lỗi nhưng p95 5,4 s, chưa đạt mốc 2 s ngay từ bậc đầu. Từ 60 lượt/s bão hoà: chỉ đạt 17 – 33 lượt/s, quá hạn 30 s.",
          "identity dùng 752 – 1.102% CPU (7 – 11 nhân); cơ sở dữ liệu identity chỉ 22%. Nguyên nhân: băm mật khẩu PBKDF2 tốn CPU có chủ đích.",
          "Thêm bản identity, không trạng thái nên tăng gần tuyến tính; không giảm độ khó băm. Đăng nhập thưa hơn làm mới token nên tải thực thấp hơn."],
         ["Mở feed", "120 lượt/s: p95 1,3 s, không lỗi. Đến khoảng 330 lượt/s vẫn không lỗi nhưng p95 2,4 s. Bão hoà ở 480 lượt/s (đạt 232, bỏ 6.830 lượt).",
          "reco 207 – 338% CPU, gateway 104 – 219%, ClickHouse 121 – 123%. Nguyên nhân: xếp hạng và dựng thẻ cho từng người, ghi lượt phục vụ feed.",
          "Thêm bản reco (mỗi bản giữ ảnh dự án trong RAM, không trạng thái) và bản gateway; bộ đệm ảnh feed theo người trong Redis."],
         ["Nộp bài", "8 bài/s (24 request/s): p95 143 ms, không lỗi. 16 bài/s: p95 2,2 s, sát mốc. Từ 24 bài/s: p95 5,7 s, bỏ lượt, hàng chờ RabbitMQ tăng 505 → 1.462 tin.",
          "project 93 – 130% CPU, cơ sở dữ liệu project 61 – 82% và 6 – 8 trong 7 – 11 phiên đang chờ khoá; RabbitMQ ~100% (mức nền ở mọi kịch bản). Nguyên nhân khả dĩ: 4 dự án nhận bài nên lượt nộp dồn vào cùng vài dòng dự án (chưa kiểm bằng phân tích truy vấn).",
          "Thêm bản project; nhiều dự án hơn thì ít tranh khoá; sau đó tách bản đọc, kho lạnh cho nhãn dự án đã đóng, chia cụm theo mã dự án."],
         ["Vượt link", "150 lượt/s (290 request/s): không lỗi, p95 105 ms; chưa bão hoà trong dải đo.",
          "gate 58 – 193% CPU, RabbitMQ 83 – 165%; ledger chỉ 50%; hàng chờ tối đa 11 tin. Chưa tìm được điểm nghẽn.",
          "Thêm bản gate (trạng thái ở Redis chung); phân vùng Kafka để thêm bản ledger / project đọc song song; Redis chia cụm theo mã dự án."],
         ["Thông báo", "160 lượt/s: p95 0,6 s, không lỗi. Từ 320 lượt/s bão hoà: đạt khoảng 120 – 200, p95 10 – 16 s, bỏ tới 18.574 lượt.",
          "notification 193 – 221% CPU và cơ sở dữ liệu thông báo 118 – 199%; RabbitMQ 133 – 178%. Nguyên nhân khả dĩ: mỗi lần mở danh sách ghép thông báo riêng với thông báo chung theo vai trò, truy vấn nặng hơn một khoá đơn.",
          "Giữ số chưa đọc trong Redis; bản đọc PostgreSQL; chia phân vùng thông báo theo thời gian; thêm bản notification."],
         ["Tìm kiếm", "300 lượt/s: p95 0,88 s, không lỗi. 400 lượt/s: p95 3,6 s. 500 lượt/s: lỗi 2%, p95 4,6 s.",
          "es-search 246 – 383% CPU (một nút, heap 512 MB), reco 76 – 165%. Nguyên nhân: truy vấn văn bản mờ trên một nút Elasticsearch.",
          "Thêm nút và bản sao phân mảnh cho Elasticsearch; bộ đệm kết quả cho từ khoá phổ biến."],
     ], [1000, 2800, 3400, 2400]),
    ("tbl", "bang_tai_bac", "Kết quả đo theo từng bậc tải (đặt và đạt tính bằng lượt/s và request/s)",
     ["Kịch bản", "Bậc", "Đặt", "Đạt", "p95", "Lỗi %", "Bỏ", "CPU nóng nhất"], _hang_bac() or [["(thiếu bang.md)", "", "", "", "", "", "", ""]],
     [1100, 600, 800, 900, 1000, 900, 900, 3400], [1, 2, 3, 4, 5, 6]),
    ("p", "Ba nhận xét chung rút ra từ sáu kịch bản. Thứ nhất, đường tiền và cổng link – phần cần chắc chắn nhất – chịu tải tốt nhất: "
          "cổng link không lỗi tới 290 request mỗi giây và ledger chỉ dùng nửa nhân, vì đường nóng của cổng chỉ chạm Redis và bộ nhớ, "
          "việc ghi tiền chạy nền sau đó. Thứ hai, những đường đọc ghép dữ liệu cho từng người (feed, thông báo, tìm kiếm) và đường "
          "băm mật khẩu bão hoà trước; cả bốn đều không giữ trạng thái nên tăng thêm bản là hướng đầu tiên. Thứ ba, nộp bài là đường duy "
          "nhất có dấu hiệu tranh khoá trong cơ sở dữ liệu, nên đây là chỗ cần tối ưu bằng thiết kế (không chỉ thêm bản) khi lượng "
          "bài nộp tăng. RabbitMQ và Kafka dùng 70 – 255% CPU ở mọi kịch bản, kể cả khi kịch bản không dùng tới, nên đó là mức nền của "
          "máy thử chứ chưa phải dấu hiệu nghẽn."),

    ("h3", "3.5.3. Kafka hay RabbitMQ cho hai luồng sự kiện của cổng link"),
    ("p", "Phần này là phân tích theo cơ chế, không có số đo so sánh. Hai sự kiện click.validated và gate.solved phát sinh theo từng "
          "lượt khách vượt link nên số lượng gắn với người ngoài hệ thống chứ không với số người dùng đăng ký; mỗi sự kiện phải được xử "
          "lý đúng một lần về tác dụng (trả tiền một lần, ghi nhãn một lần), ví của mỗi người tạo link được cộng theo đúng thứ tự, và "
          "bên nhận phải đuổi kịp khi tăng thêm bản chạy. Việc so sánh hai kênh theo các tiêu chí đó nằm trong {B:bang_kafka_rabbit}."),
    ("tbl", "bang_kafka_rabbit", "So sánh RabbitMQ và Kafka cho hai luồng sự kiện của cổng link",
     ["Tiêu chí", "RabbitMQ", "Kafka"], [
         ["Thứ tự theo khoá", "Một hàng đợi đọc tuần tự bởi một bên nhận thì giữ thứ tự; thêm bên nhận song song thì mất thứ tự trừ khi dùng thêm cơ chế phân khoá hoặc chỉ một bên nhận hoạt động.",
          "Khoá phân vùng (mã người tạo link, mã dự án) đưa mọi sự kiện cùng khoá vào cùng phân vùng, mỗi phân vùng chỉ một bên nhận trong nhóm: thứ tự theo khoá được giữ khi tăng bên nhận tới số phân vùng."],
         ["Mở rộng bên nhận", "Thêm bên nhận cùng một hàng đợi chia việc cho nhau nhưng không còn thứ tự.",
          "Tối đa bằng số phân vùng (6); muốn nhiều hơn phải thêm phân vùng, và đổi ánh xạ khoá làm xáo thứ tự trong khoảnh khắc chuyển."],
         ["Lưu trữ và phát lại", "Tin bị xoá khi đã xác nhận; phát lại phải giữ bản ở nơi khác (outbox trong cơ sở dữ liệu).",
          "Nhật ký giữ theo thời gian (7 ngày); phát lại bằng đặt lại vị trí đọc, thêm nhóm nhận mới không ảnh hưởng nhóm cũ."],
         ["Độ trễ bên nhận", "Đo bằng độ dài hàng đợi; hàng đợi dài tốn bộ nhớ hoặc đĩa của broker và làm broker chậm.",
          "Đo bằng độ chênh vị trí đọc (consumer lag); nhật ký nối thêm tuần tự trên đĩa nên chịu được tồn đọng dài mà không đổi cách làm việc."],
         ["Xác nhận và lỗi", "Xác nhận và thử lại từng tin, hàng đợi lỗi riêng cho từng hàng đợi, giãn cách thử lại dễ cấu hình.",
          "Xác nhận bằng vị trí đọc theo lô nên xử lý có thể lặp lại và bên nhận phải idempotent; thử lại từng bản ghi và topic lỗi (.dlt) phải tự cài."],
         ["Vận hành", "Đơn giản, một nút là đủ cho hầu hết việc.",
          "Nặng hơn: cụm nhiều nút, nhân bản phân vùng, số bản đồng bộ tối thiểu."],
     ], [1700, 3900, 4000]),
    ("p", "Kết luận của phân tích: hai luồng này cần thứ tự theo khoá khi có nhiều bên nhận, khả năng phát lại sau sự cố và tồn đọng dài mà "
          "không hại broker – đúng thế mạnh của Kafka; còn phần sự kiện nghiệp vụ còn lại thưa hơn nhiều, cần xác nhận và thử lại giãn cách "
          "từng tin cùng định tuyến linh hoạt nên giữ ở RabbitMQ. Quyết định này còn bỏ được một vòng ghi – cập nhật – xoá trong "
          "PostgreSQL của gate cho mỗi lượt (outbox). Chưa có số đo cho thấy RabbitMQ không đủ ở mức tải đã đo (cổng link không lỗi tới "
          "290 request mỗi giây qua đường cũ), nên lý do chọn là thiết kế cho quy mô lớn hơn, không phải khắc phục lỗi đã thấy."),

    ("h3", "3.5.4. Dung lượng dữ liệu theo số người dùng (ước tính)"),
    ("p", "Phần này là **ước tính bằng số học**, không phải đo, và không sinh người dùng ảo. Với mỗi bảng: số dòng = tần suất hành vi × "
          "số ngày (không vượt hạn giữ của bảng) và dung lượng = số dòng × byte mỗi dòng. Byte mỗi dòng đo thật trên dữ liệu seed khi bảng "
          "đủ dòng, ngược lại dùng giá trị dự phòng theo kiểu cột. Hạn giữ lấy theo thiết kế: bản ghi outbox đã gửi 7 ngày, dấu chống trùng "
          "14 ngày, lịch sử request 30 ngày, lượt click 13 tháng, hành vi gợi ý 90 ngày, thông báo 180 ngày, topic Kafka 7 ngày, log "
          "Elasticsearch 7 ngày; dữ liệu nghiệp vụ (người dùng, dự án, nhãn, bút toán) giữ mãi. Các giả định chính được liệt kê trong {B:bang_gia_dinh} (danh sách đầy đủ "
          "nằm trong tệp kết quả của mô hình); đổi một giả định và chạy lại mô hình thì số trong mục này đổi theo."),
    ("tbl", "bang_gia_dinh", "Một số giả định hành vi của mô hình tăng trưởng", ["Giả định", "Giá trị"], [
        [h[0], h[1]] for h in _bang_gia_dinh()
    ], [7200, 2400], [1]),
    ("p", "Dung lượng từng kho sau một năm ở ba quy mô, thêm cột một triệu người sau một tháng và trần giả định của một nút phổ "
          "thông, nằm trong {B:bang_dung_luong}."),
    ("tbl", "bang_dung_luong", "Dung lượng ước tính sau một năm theo số người dùng đăng ký",
     ["Kho", "10 nghìn", "100 nghìn", "1 triệu", "1 triệu, 1 tháng", "Trần giả định"],
     S.bang_kho(365) or [["(chưa chạy mô hình)", "", "", "", "", ""]], [2900, 1100, 1200, 1200, 1700, 1500], [1, 2, 3, 4, 5]),
    ("p", _cau_tran()),
    ("p", _cau_noi_tai()),
    ("lb", "Phương án xử lý theo thứ tự chi phí tăng dần"),
    ("b", "Chỉ mục, kiểu cột, nén: bỏ chỉ mục thừa, thu hẹp kiểu cột, nén cột chữ (ClickHouse); không đổi kiến trúc."),
    ("b", "Hạn giữ (TTL) và việc dọn nền: rút hạn giữ thông báo, outbox, lịch sử request; thêm việc dọn cho các bảng đang giữ mãi mà không ai "
          "đọc lại (bộ đệm vector, vector câu mở, phiên đăng nhập hết hạn)."),
    ("b", "Phân vùng theo thời gian cho bảng tăng đều (outbox, thông báo) để xoá bằng DROP PARTITION; riêng bút toán của ledger phải đổi "
          "ràng buộc duy nhất vì ràng buộc phải chứa khoá phân vùng."),
    ("b", "Kho lạnh: dữ liệu cũ ít đọc (nhãn của dự án đã đóng, bút toán quá 13 tháng) chuyển sang ClickHouse hoặc tệp Parquet trong "
          "MinIO; PostgreSQL chỉ giữ cửa sổ nóng."),
    ("b", "Tách đọc khỏi ghi: bản đọc PostgreSQL cho báo cáo, xuất kết quả, đối soát và danh sách thông báo."),
    ("b", "Mở rộng ngang: thêm phân vùng Kafka, shard ClickHouse, nút Elasticsearch, máy MinIO, cụm Redis; cuối cùng mới chia cụm "
          "PostgreSQL theo mã dự án hoặc người dùng – phương án đắt nhất vì phải đổi truy vấn chéo."),
    ("p", "Giới hạn của mô hình: sai số lớn nhất nằm ở kích thước thật của một dòng lịch sử request (phụ thuộc thân request) và ở tần "
          "suất hành vi; chưa tính bản sao lưu, WAL, bản sao nhân bản và phình bảng giữa hai lần dọn. Vì vậy kết quả cho biết kho nào "
          "cần chú ý trước và theo thứ tự nào, chứ không phải con số cần mua phần cứng."),
]
