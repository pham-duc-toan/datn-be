"""Don sau bo do tai G3: tra setting ve gia tri truoc khi do (fixture.json), xoa labeler gia.
Du an / tien / bai nop do tai de lai — sau dot do: drop + seed lai stack demo (CSDL chi chua du lieu seed)."""
import json
import os
import sys

import requests

GOC = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, GOC)
from chuan_bi import FIXTURE, SETTING_GOC, TIEN_TO_EMAIL  # noqa: E402
from moi_truong import cho_moi_noi_doc_lai_setting  # noqa: E402
from tro_giup import G, admin, sql  # noqa: E402


for k, v in json.load(open(SETTING_GOC, encoding="utf-8")).items():
    r = requests.put(G + f"/admin/settings/{k}", headers=admin, json={"value": v, "reason": "het do tai G3"})
    print(k, "→", v, r.status_code)
cho_moi_noi_doc_lai_setting(G, admin)
print("xoa labeler gia:", sql("identity", f"with x as (delete from users where email like '{TIEN_TO_EMAIL}%' returning 1) select count(*) from x"))
