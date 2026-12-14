#!/usr/bin/env bash
# Nap image datn/<service>:demo (da build bang compose) vao 2 nut worker cua kind — cum khong keo tu registry.
#   bash deploy/k8s/scripts/nap-image.sh            # ca 13 service
#   bash deploy/k8s/scripts/nap-image.sh gate reco  # chi mot so service
# Co image moi (docker compose build <svc>) thi chay lai roi: kubectl rollout restart deploy/<svc> -n datn
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

ds=("$@")
[ ${#ds[@]} -gt 0 ] || ds=("${DICH_VU[@]}")
nodes="$(IFS=,; echo "${WORKERS[*]}")"
for s in "${ds[@]}"; do
  echo "nap datn/$s:demo"
  kind load docker-image "datn/$s:demo" --name "$CUM" --nodes "$nodes"
done
