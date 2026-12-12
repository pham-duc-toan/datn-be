"""Cau hinh doc tu bien moi truong (tien to MEDIA_). Mac dinh = moi truong dev.

Vi du: MEDIA_MINIO_ENDPOINT, MEDIA_GRANT_KEY. media-svc KHONG co database: setting giu trong bo nho
(settings_sync.py doc view v_settings cua admin_db). Chi thu gan voi HA TANG o day (ket noi, khoa bi mat);
gia tri chinh duoc la SETTING DONG cua admin-svc (settings_store.py).
"""

from functools import lru_cache

from pydantic_settings import BaseSettings, SettingsConfigDict


class Settings(BaseSettings):
    model_config = SettingsConfigDict(env_prefix="MEDIA_", extra="ignore")

    service_name: str = "media-svc"
    port: int = 8109
    environment: str = "Development"

    # Setting dong: doc thang view v_settings cua admin_db bang role settings_reader (kien truc 3.32).
    settings_database_url: str = "postgresql://settings_reader:dev_reader_settings_pw@localhost:5411/admin_db"

    rabbit_host: str = "localhost"
    rabbit_port: int = 5672
    rabbit_user: str = "datn"
    rabbit_password: str = "dev_rabbit_pw"
    rabbit_vhost: str = "/"
    exchange: str = "datn.events"
    dead_letter_exchange: str = "datn.dlx"
    delivery_limit: int = 5

    jwt_issuer: str = "crowd-identity"
    jwt_audience: str = "crowd-api"
    jwks_url: str = "http://localhost:8101/.well-known/jwks.json"

    # MinIO: doc file mau (bucket private) de phat qua proxy.
    minio_endpoint: str = "localhost:9000"
    minio_access_key: str = "datn"
    minio_secret_key: str = "dev_minio_pw"
    minio_secure: bool = False
    minio_bucket: str = "datasets"

    # Khoa AES-256 (base64) dung CHUNG voi cac service C# tao link (MediaLinks:GrantKey).
    grant_key: str = "pgZwtqPVxGvu3oA5esvFaUio+ltJ2sSfgOWqYQNHwyU="

    settings_catalog_path: str | None = None


# S-08: gia tri DEV cong khai trong repo — chi duoc dung o moi truong Development.
_KHOA_DEV = ("pgZwtqPVxGvu3oA5esvFaUio+ltJ2sSfgOWqYQNHwyU=", "demo_internal_key")


def vi_pham_bi_mat_dev(cfg: BaseSettings) -> list[str]:
    """Ten truong cau hinh dang mang mat khau / khoa dev. Ham thuan — test duoc."""
    import re
    ra = []
    for ten, gia_tri in cfg.model_dump().items():
        if isinstance(gia_tri, str) and (re.search(r"dev_[a-z0-9]+_pw", gia_tri, re.I) or any(k in gia_tri for k in _KHOA_DEV)):
            ra.append(ten)
    return sorted(ra)


@lru_cache
def settings() -> Settings:
    cfg = Settings()
    if cfg.environment != "Development":
        vi_pham = vi_pham_bi_mat_dev(cfg)
        if vi_pham:
            # Fail closed: khong chay moi truong that voi bi mat dev.
            raise RuntimeError("S-08: moi truong " + cfg.environment + " dang dung mat khau / khoa DEV o: " + ", ".join(vi_pham))
    return cfg
