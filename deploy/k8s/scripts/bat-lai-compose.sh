#!/usr/bin/env bash
# Chay lai 13 container ung dung cua compose (sau khi go app khoi cum: go-dich-vu.sh).
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
if K get deploy -n "$NAMESPACE" -o name 2>/dev/null | grep -q .; then
  echo "Trong cum con Deployment — chay go-dich-vu.sh truoc (tranh hai bo consumer cung doc mot hang doi)." >&2
  exit 1
fi
# up --no-deps (khong phai start): image da build lai trong luc chay cum thi container duoc TAO LAI bang image moi;
# image / cau hinh khong doi thi chi bat lai container cu. Khong dung toi volume, khong dung toi kho du lieu.
docker compose -f "$COMPOSE_FILE" up -d --no-deps "${DICH_VU[@]}"
