#!/bin/sh
# Tao role + user ung dung cho cum tim kiem (kien truc 3.62). Hai user, tach quyen:
#   project_search — project-svc, noi DUY NHAT GHI index: tao index / alias, ghi + xoa tai lieu tren projects*.
#   reco_search    — reco-svc, CHI DOC projects* (khong ghi, khong tao / xoa index).
# Chay lai moi lan up (PUT ghi de) — doi mat khau trong .env roi up lai la xong.
set -eu
ES="${ES_URL:-http://es-search:9200}"
AUTH="elastic:${ES_SEARCH_PASSWORD}"

until curl -sf -u "$AUTH" "$ES/_cluster/health?wait_for_status=yellow&timeout=5s" >/dev/null; do
  echo "cho es-search..."; sleep 3
done

curl -sf -u "$AUTH" -X PUT "$ES/_security/role/project_search" -H 'Content-Type: application/json' -d '{
  "cluster": ["monitor"],
  "indices": [{ "names": ["projects*"], "privileges": ["all"] }]
}' >/dev/null

curl -sf -u "$AUTH" -X PUT "$ES/_security/user/project_search" -H 'Content-Type: application/json' -d "{
  \"password\": \"${ES_SEARCH_WRITER_PASSWORD}\",
  \"roles\": [\"project_search\"]
}" >/dev/null

curl -sf -u "$AUTH" -X PUT "$ES/_security/role/reco_search" -H 'Content-Type: application/json' -d '{
  "cluster": ["monitor"],
  "indices": [{ "names": ["projects*"], "privileges": ["read", "view_index_metadata"] }]
}' >/dev/null

curl -sf -u "$AUTH" -X PUT "$ES/_security/user/reco_search" -H 'Content-Type: application/json' -d "{
  \"password\": \"${ES_SEARCH_APP_PASSWORD}\",
  \"roles\": [\"reco_search\"]
}" >/dev/null

echo "es-search: role + user project_search (ghi) va reco_search (doc) san sang"
