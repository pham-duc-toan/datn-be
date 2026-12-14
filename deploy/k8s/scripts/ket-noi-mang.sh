#!/usr/bin/env bash
# Noi 3 container nut kind vao mang docker cua compose (datn-demo_default) de pod toi duoc kho du lieu theo TEN
# (db-identity, rabbitmq, kafka, minio, redis-*, ch-gate, es-search, mailpit...). Chay lai an toan.
# Chay lai SAU KHI compose tao lai mang (down roi up) hoac sau khi khoi dong lai Docker.
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

for n in "${NODES[@]}"; do
  if docker inspect "$n" --format '{{json .NetworkSettings.Networks}}' | grep -q "\"$MANG_COMPOSE\""; then
    echo "$n: da noi."
  else
    docker network connect "$MANG_COMPOSE" "$n"
    echo "$n: vua noi."
  fi
done
# Kiem tra phan giai ten tu nut (CoreDNS chuyen truy van ngoai cum toi DNS cua Docker).
for ten in db-identity rabbitmq kafka minio; do
  docker exec "${NODES[1]}" getent hosts "$ten" >/dev/null || { echo "KHONG phan giai duoc '$ten' tu nut kind" >&2; exit 1; }
done
echo "Phan giai ten kho du lieu tu nut kind: OK."
