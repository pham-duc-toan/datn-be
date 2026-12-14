#!/usr/bin/env bash
# Kiem nhanh app trong cum (KHONG phai bo E2E hoi quy). Can: cai-dich-vu.sh da xong, compose app dang DUNG.
#   bash deploy/k8s/scripts/kiem-tra.sh [gateway-url]     # mac dinh http://127.0.0.1:28080
# Thoat khac 0 neu co buoc hong.
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
GW="${1:-http://127.0.0.1:28080}"
loi=0
ok() { echo "  OK   $*"; }
hong() { echo "  HONG $*"; loi=1; }

thong_bao "1. Moi Deployment san sang"
K -n "$NAMESPACE" get deploy,hpa
for s in "${DICH_VU[@]}"; do
  muon="$(K -n "$NAMESPACE" get deploy "$s" -o jsonpath='{.status.replicas}')"
  san="$(K -n "$NAMESPACE" get deploy "$s" -o jsonpath='{.status.readyReplicas}')"
  if [ -n "$san" ] && [ "$san" = "$muon" ]; then ok "$s $san/$muon"; else hong "$s ${san:-0}/$muon"; fi
done

thong_bao "2. Dang nhap qua gateway trong cum ($GW)"
dang_nhap() { # $1 = email -> in accessToken (rong neu loi)
  curl -s -m 15 -X POST "$GW/auth/login" -H 'Content-Type: application/json' \
    -d "{\"email\":\"$1\",\"password\":\"Matkhau@123\"}" \
    | python -c "import json,sys; print(json.load(sys.stdin)['accessToken'])" 2>/dev/null || true
}
ADMIN_TOKEN="$(dang_nhap admin@crowd.local)"
if [ -n "$ADMIN_TOKEN" ]; then ok "POST /auth/login admin@crowd.local -> co accessToken"; else hong "dang nhap admin that bai"; fi
TOKEN="$(dang_nhap labeler1@crowd.local)"
if [ -n "$TOKEN" ]; then ok "POST /auth/login labeler1@crowd.local -> co accessToken"; else hong "dang nhap labeler1 that bai"; fi

thong_bao "3. API doc co token"
for p in /me /projects/feed /projects/market /notifications/me; do
  ma="$(curl -s -o "$NULO" -w '%{http_code}' -m 20 -H "Authorization: Bearer $TOKEN" "$GW$p" || true)"
  if [ "$ma" = 200 ]; then ok "GET $p -> $ma"; else hong "GET $p -> $ma"; fi
done

# Vong curl nen: ghi ma HTTP moi lan goi vao file, dem ket qua khi dung.
vong_bat() { # $1 = file ket qua, $2 = file co dung
  ( while [ ! -f "$2" ]; do
      curl -s -o "$NULO" -w '%{http_code}\n' -m 10 -H "Authorization: Bearer $TOKEN" "$GW$DUONG_VONG" >> "$1" || echo 000 >> "$1"
      sleep 0.1
    done ) &
  VONG_PID=$!
}
vong_ket() { # $1 = ten, $2 = file ket qua, $3 = file co dung
  touch "$3"; wait "$VONG_PID" 2>/dev/null || true
  echo "  $1: $(sort "$2" | uniq -c | tr -s ' ' | tr '\n' ';')"
  if [ "$(grep -vc '^200$' "$2")" = 0 ] && [ "$(wc -l < "$2")" -gt 20 ]; then ok "$1: 0 loi / $(wc -l < "$2") request"; else hong "$1: co request khac 200"; fi
}
DUONG_VONG=/projects/market   # project-svc (feed la cua reco)
TMP="$(mktemp -d)"; trap 'rm -rf "$TMP"' EXIT

thong_bao "4. Xoa mot pod project -> ban kia phuc vu tiep"
POD="$(K -n "$NAMESPACE" get pod -l app.kubernetes.io/name=project -o jsonpath='{.items[0].metadata.name}')"
vong_bat "$TMP/a" "$TMP/a.dung"
sleep 3
echo "  xoa $POD"
K -n "$NAMESPACE" delete pod "$POD" --wait=false >/dev/null
sleep 20
K -n "$NAMESPACE" rollout status deploy/project --timeout=5m >/dev/null
vong_ket "xoa pod project" "$TMP/a" "$TMP/a.dung"

thong_bao "5. rollout restart khong loi request"
for s in project gateway identity; do
  vong_bat "$TMP/$s" "$TMP/$s.dung"
  sleep 2
  K -n "$NAMESPACE" rollout restart "deploy/$s" >/dev/null
  K -n "$NAMESPACE" rollout status "deploy/$s" --timeout=10m >/dev/null
  sleep 3
  vong_ket "rollout restart $s" "$TMP/$s" "$TMP/$s.dung"
done

thong_bao "Ket qua"
if [ "$loi" = 0 ]; then echo "TAT CA OK"; else echo "CO BUOC HONG"; fi
exit "$loi"
