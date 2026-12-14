#!/usr/bin/env bash
# Cai (hoac cap nhat) cac service vao namespace datn bang chart charts/dich-vu + values/<ten>.yaml.
#   bash deploy/k8s/scripts/cai-dich-vu.sh                        # ca 13
#   bash deploy/k8s/scripts/cai-dich-vu.sh gate reco              # chi mot so
#   bash deploy/k8s/scripts/cai-dich-vu.sh --probe-hop-dong       # probe httpGet /health/live + /health/ready cho ca 13
#                                                                 # (khi image da co hop dong muc 2.1)
#   bash deploy/k8s/scripts/cai-dich-vu.sh --tuan-tu [ds...]      # cai TUNG service theo thu tu, cho rollout xong roi moi toi service ke
#                                                                 # (khong ds = thu tu "ben nhan truoc, cong vao sau cung" ben duoi)
#
# QUY TAC KHI DOI HOP DONG SU KIEN HOAC SCHEMA (docs/kien-truc-backend.md 3.77, deploy/k8s/README.md):
#   payload su kien chat (UnmappedMemberHandling = Disallow) → them truong moi thi BEN NHAN phai len truoc BEN PHAT, neu khong ben
#   nhan ban cu day tin vao DLQ khi cuon chieu. Chay hai buoc:  --tuan-tu <cac ben nhan>  roi  --tuan-tu <cac ben phat>.
#   Migration: "mo rong roi thu hep" (them cot / bang o ban N, bo o ban N+1) — khong dung lan voi doi hop dong trong cung mot dot.
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

# Thu tu mac dinh cua --tuan-tu khi khong neu service: cac service CHU YEU NHAN su kien (notification, ledger, payment, quality, reco)
# truoc, cac service phat / cung cap du lieu sau, cong vao (gateway) CUOI CUNG. Co vong phu thuoc (ledger <-> payment, project <-> quality)
# nen day chi la thu tu hop ly cho dot bao tri; doi hop dong cu the thi neu ro ben nhan truoc roi ben phat.
THU_TU_NHAN_TRUOC=(notification ledger payment quality reco identity project link gate admin ml media gateway)

probe=()
ds=()
tuan_tu=false
for a in "$@"; do
  case "$a" in
    --probe-hop-dong) probe=(-f "$K8S_WIN/values/_probe-hop-dong.yaml") ;;
    --tuan-tu) tuan_tu=true ;;
    *) ds+=("$a") ;;
  esac
done
if [ ${#ds[@]} -eq 0 ]; then
  if $tuan_tu; then ds=("${THU_TU_NHAN_TRUOC[@]}"); else ds=("${DICH_VU[@]}"); fi
fi

# An toan: khong de hai bo consumer cung doc mot hang doi (compose + cum).
dang_chay=()
for s in "${ds[@]}"; do
  if [ "$(docker inspect -f '{{.State.Running}}' "datn-demo-$s" 2>/dev/null || echo false)" = true ]; then dang_chay+=("$s"); fi
done
if [ ${#dang_chay[@]} -gt 0 ]; then
  echo "Container compose dang chay: ${dang_chay[*]}" >&2
  echo "Dung truoc: bash deploy/k8s/scripts/tam-dung-compose.sh" >&2
  exit 1
fi
K -n "$NAMESPACE" get secret datn-secrets >/dev/null 2>&1 || { echo "Chua co Secret — chay tao-secret.sh" >&2; exit 1; }

# So ket noi Postgres xau nhat (moi service o maxReplicas + 1 pod cuon chieu) phai duoi 80% max_connections cua tung DB:
# them ban / tang pool / them chuoi doc cheo ma vuot tran thi DUNG o day, khong de pod moi bi "too many clients" luc tai cao.
py -3.12 "$(WP "$K8S_DIR")/scripts/kiem_ket_noi.py" || { echo "Vuot tran ket noi Postgres — xem bang tren (docs/kiem-nhieu-ban.md muc 9)" >&2; exit 1; }

for s in "${ds[@]}"; do
  case "$s" in quality|ml|media) chung=_python.yaml ;; *) chung=_dotnet.yaml ;; esac
  H upgrade --install "$s" "$K8S_WIN/charts/dich-vu" -n "$NAMESPACE" \
    -f "$K8S_WIN/values/$chung" -f "$K8S_WIN/values/$s.yaml" "${probe[@]}" >/dev/null
  echo "da cai: $s"
  if $tuan_tu; then
    # Cuon chieu xong (moi ban cu da thay) roi moi cai service ke: ben nhan o ban moi truoc khi ben phat phat truong moi.
    K -n "$NAMESPACE" rollout status "deploy/$s" --timeout=10m
  fi
done

if ! $tuan_tu; then
  thong_bao "Cho Deployment san sang (toi da 10 phut moi service)"
  for s in "${ds[@]}"; do
    K -n "$NAMESPACE" rollout status "deploy/$s" --timeout=10m
  done
fi
