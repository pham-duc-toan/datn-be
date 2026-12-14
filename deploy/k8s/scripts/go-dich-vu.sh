#!/usr/bin/env bash
# Go app khoi cum (helm uninstall), GIU cum + ingress + metrics-server + Secret. Roi chay bat-lai-compose.sh de tra
# stack demo ve nhu cu.
#   bash deploy/k8s/scripts/go-dich-vu.sh            # ca 13
#   bash deploy/k8s/scripts/go-dich-vu.sh gate reco
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
ds=("$@")
[ ${#ds[@]} -gt 0 ] || ds=("${DICH_VU[@]}")
for s in "${ds[@]}"; do
  H uninstall "$s" -n "$NAMESPACE" 2>/dev/null || echo "$s: chua cai"
done
