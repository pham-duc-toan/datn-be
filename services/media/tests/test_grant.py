"""Token link xem: giai DUNG vector ma test C# (MediaGrantTests) tao ra — hai ngon ngu phai khop."""

import uuid
from datetime import datetime, timezone

import pytest

from app.grant import TokenKhongHopLe, doc_khoa, giai_ma

KHOA_VECTOR = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8="
TOKEN_VECTOR = (
    "ZGVmZ2hpamtsbW5vMzmoREPYerxZQGXK61RbzHPzNzumXcJDlvydecqSiHml2HHtfSOqNczCSQ7Mc_v-OXe6lAJwYxrIw57k3bOXpzq-6Tz7eQk3"
    "uULfcSO4HNRWSi0Glfe_9O3DBOZXMT5ztFOhTVh-i02AyfP2kT6LxREYsyzsSooHgVSggumHO_QBrKubWgFgB-sidD-r8C7t_KKeMiNk5_BSvgZj"
    "kH_C2LwTSjOy5sOJBjnGks5Ygbu0y--dA4dm-0w1JWX2tCv65xsy3pw4QDV2S0ZXcQ7GPHR8ojazbDif3jplp87ff54iS47Z0KcRHHbNPrTEMPLz"
    "fPRuyofm1_rwxipbEg7Kq0dfqOUFWbbsjD_gtMiWLiOYuzDNSFqHKNmVKvj_FjTtge9h"
)


def test_giai_dung_vector_csharp():
    q = giai_ma(doc_khoa(KHOA_VECTOR), TOKEN_VECTOR)

    assert q.grant_id == uuid.UUID("11111111-1111-1111-1111-111111111111")
    assert q.sample_id == uuid.UUID("22222222-2222-2222-2222-222222222222")
    assert q.project_id == uuid.UUID("33333333-3333-3333-3333-333333333333")
    assert q.storage_key == "projects/abc/x.png"
    assert q.modality == "image"
    assert q.user_id == uuid.UUID("44444444-4444-4444-4444-444444444444")
    assert q.guest_session_id is None
    assert q.role == "labeler"
    assert q.issued_at == datetime.fromtimestamp(1760000000, timezone.utc)
    assert q.het_han(datetime.fromtimestamp(1760000300, timezone.utc))
    assert not q.het_han(datetime.fromtimestamp(1760000299, timezone.utc))


def test_sua_mot_ky_tu_hoac_khac_khoa_thi_tu_choi():
    sua = TOKEN_VECTOR[:40] + ("B" if TOKEN_VECTOR[40] == "A" else "A") + TOKEN_VECTOR[41:]
    with pytest.raises(TokenKhongHopLe):
        giai_ma(doc_khoa(KHOA_VECTOR), sua)
    with pytest.raises(TokenKhongHopLe):
        giai_ma(bytes(32), TOKEN_VECTOR)
    with pytest.raises(TokenKhongHopLe):
        giai_ma(doc_khoa(KHOA_VECTOR), "khong-phai-token")


@pytest.mark.parametrize("khoa", ["", "AAECAwQ=", "%%%"])
def test_khoa_sai_bi_tu_choi(khoa):
    with pytest.raises(ValueError):
        doc_khoa(khoa)


def _ma_hoa(khoa: bytes, noi_dung: dict) -> str:
    import base64
    import json
    import os

    from cryptography.hazmat.primitives.ciphers.aead import AESGCM

    from app.grant import AAD

    nonce = os.urandom(12)
    du = nonce + AESGCM(khoa).encrypt(nonce, json.dumps(noi_dung).encode(), AAD)
    return base64.urlsafe_b64encode(du).decode().rstrip("=")


def _noi_dung_goc() -> dict:
    return {"v": 1, "g": str(uuid.uuid4()), "s": str(uuid.uuid4()), "p": str(uuid.uuid4()), "k": "p/a.mp4", "mo": "video",
            "u": str(uuid.uuid4()), "gs": None, "r": "labeler", "iat": 1760000000, "exp": 1760000300}


def test_doan_video_a_b_tuy_chon():
    khoa = doc_khoa(KHOA_VECTOR)
    q = giai_ma(khoa, _ma_hoa(khoa, _noi_dung_goc() | {"a": 120.0, "b": 240.5}))
    assert (q.bat_dau, q.ket_thuc) == (120.0, 240.5)
    q = giai_ma(khoa, _ma_hoa(khoa, _noi_dung_goc()))
    assert q.bat_dau is None and q.ket_thuc is None


def test_token_cu_con_truong_watermark_van_doc_duoc_truong_thua_bi_bo_qua():
    # C23: token tao truoc khi bo watermark con song vai phut — co "m", "wt", "ws" — phai doc binh thuong.
    khoa = doc_khoa(KHOA_VECTOR)
    cu = _noi_dung_goc() | {"m": "watermarked", "wt": "nguồn: u - gannhan.vn", "ws": "nguồn: gannhan.vn"}
    q = giai_ma(khoa, _ma_hoa(khoa, cu))
    assert q.storage_key == "p/a.mp4" and q.role == "labeler"
    assert not hasattr(q, "mode") and not hasattr(q, "chu_ca_nhan")


def test_co_xem_truoc_dung_chung():
    khoa = doc_khoa(KHOA_VECTOR)
    nd = _noi_dung_goc() | {"u": None, "r": "preview", "xt": 1}
    q = giai_ma(khoa, _ma_hoa(khoa, nd))
    assert q.xem_truoc and q.user_id is None
    assert not giai_ma(khoa, _ma_hoa(khoa, _noi_dung_goc())).xem_truoc


def test_thieu_truong_bat_buoc_hoac_sai_phien_ban_thi_tu_choi():
    khoa = doc_khoa(KHOA_VECTOR)
    for sai in ({"v": 2}, {"k": None}):
        nd = _noi_dung_goc() | sai
        if sai.get("k", 1) is None:
            nd.pop("k")
        with pytest.raises(TokenKhongHopLe):
            giai_ma(khoa, _ma_hoa(khoa, nd))


# Token xem truoc TAT DINH (C# MediaGrant.MaHoaTatDinh): nonce = HMAC-SHA256(khoa con HKDF, toan bo ban ro) cat 12 byte.
# Python chi GIAI MA (nonce nam trong token) nen khong phu thuoc cach sinh nonce; vector nay duoc tinh doc lap bang Python
# (HKDF + HMAC + AES-GCM) roi C# (TokenXemTruocTatDinhTests) phai ra DUNG chuoi do.
TOKEN_TAT_DINH_VECTOR = (
    "rZmDBBHQ9BAh1oIQ1HzUzozKSMnLNuwzf4OIq6uewt8QTx7PCMMeAxaaiv0SZ9Fe-R8j5PenK4I12kT4SNPDkDtdN5LcNwrCgkHnZ1EiwZj9BATa"
    "GY6R6-nZMPtH-9vGRuuo70C9KkBYwE10U5O5mN3gURFxdgUaPAHqWw83OdEreeS3HwWkz-hVClZSKED7xBXjPait9ur8lrCnBRNT_6GAkJxX04h6"
    "EjeQW_XNpJwB1zQz0rgD6PPk0ADFxkoX5pE2gHapuk8bs7ggmrrbapr7aS9W_2PPLxmNesHQ1mtuxsr-0Xgr46QeKKZk93ZJWOxzg9VUcFW1wVRs"
    "JXSVDBUv-T26pNNcWHpHYBLRWm7cgCoA"
)


def test_giai_dung_vector_token_tat_dinh_va_nonce_dung_cong_thuc_synthetic_iv():
    import base64
    import hashlib
    import hmac

    from cryptography.hazmat.primitives import hashes
    from cryptography.hazmat.primitives.kdf.hkdf import HKDF

    khoa = doc_khoa(KHOA_VECTOR)
    q = giai_ma(khoa, TOKEN_TAT_DINH_VECTOR)
    assert q.xem_truoc and q.user_id is None and q.role == "preview"
    assert q.sample_id == uuid.UUID("22222222-2222-2222-2222-222222222222")

    # Nonce trong token == HMAC(khoa con, ban ro) cat 12 byte; ban ro giai ra tu chinh token.
    from app.grant import giai_ma_tho

    khoa_con = HKDF(algorithm=hashes.SHA256(), length=32, salt=None, info=b"crowd-media-grant-preview-siv-v1").derive(khoa)
    du = base64.urlsafe_b64decode(TOKEN_TAT_DINH_VECTOR + "=" * (-len(TOKEN_TAT_DINH_VECTOR) % 4))
    assert du[:12] == hmac.new(khoa_con, giai_ma_tho(khoa, TOKEN_TAT_DINH_VECTOR), hashlib.sha256).digest()[:12]
