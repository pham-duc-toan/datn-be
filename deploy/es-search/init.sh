#!/bin/sh
# Tao role + user ung dung cho cum tim kiem (kien truc 3.62): reco_search CHI co quyen tren index projects* (doc, ghi,
# tao index / alias). Chay lai moi lan up (PUT ghi de) — doi mat khau trong .env roi up lai la xong.
set -eu
ES="${ES_URL:-http://es-search:9200}"
AUTH="elastic:${ES_SEARCH_PASSWORD}"

until curl -sf -u "$AUTH" "$ES/_cluster/health?wait_for_status=yellow&timeout=5s" >/dev/null; do
  echo "cho es-search..."; sleep 3
done

curl -sf -u "$AUTH" -X PUT "$ES/_security/role/reco_search" -H 'Content-Type: application/json' -d '{
  "cluster": ["monitor"],
  "indices": [{ "names": ["projects*"], "privileges": ["all"] }]
}' >/dev/null

curl -sf -u "$AUTH" -X PUT "$ES/_security/user/reco_search" -H 'Content-Type: application/json' -d "{
  \"password\": \"${ES_SEARCH_APP_PASSWORD}\",
  \"roles\": [\"reco_search\"]
}" >/dev/null

echo "es-search: role + user reco_search san sang"
