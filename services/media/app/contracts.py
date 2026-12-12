"""Payload event media-svc nhan: project.preview_requested (tao ban xem truoc dung chung tren the cho du an).

PHAI khop tung truong voi record C# trong shared/contracts (anh chup: contracts/payloads.snapshot.txt).
Ben C# them truong ma ben nay chua khai thi message bi tu choi → DLQ: lech hop dong phai lo ra ngay.

C23: da bo samples.ingested / video.prepared (cat san HLS) va truong watermark_text — media-svc khong con ve chu.
"""

import uuid

from app.messaging.envelope import Payload

# =====================================================================
# SETTING (admin-svc)
# =====================================================================


# Kien truc 3.32: media-svc khong nghe setting.changed / settings.snapshot nua — doc view v_settings (settings_sync.py).


# =====================================================================
# XEM TRUOC tren the cho du an (project-svc, kien truc 3.40) — xem_truoc.py
# =====================================================================


class ProjectPreviewRequested(Payload):
    EVENT_TYPE = "project.preview_requested"

    project_id: uuid.UUID
    sample_id: uuid.UUID
    modality: str
    storage_key: str
    segment_start_ms: int | None
    segment_end_ms: int | None
