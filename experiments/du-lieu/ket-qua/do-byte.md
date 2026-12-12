# Dung luong that tren stack demo (seed)

## Postgres

| Dich vu | Bang | Dong | Tong | Chi muc | TOAST | Byte / dong |
|---|---|---|---|---|---|---|
| identity | users | 9 | 104.0 KB | 88.0 KB | 8.0 KB | 11832.9 |
| identity | identity_verifications | 4 | 80.0 KB | 64.0 KB | 8.0 KB | 20480.0 |
| project | attempts | 6 | 144.0 KB | 128.0 KB | 8.0 KB | 24576.0 |
| project | projects | 14 | 136.0 KB | 80.0 KB | 8.0 KB | 9947.4 |
| project | samples_p28 | 12 | 72.0 KB | 56.0 KB | 8.0 KB | 6144.0 |
| project | samples_p21 | 5 | 72.0 KB | 56.0 KB | 8.0 KB | 14745.6 |
| project | samples_p40 | 12 | 72.0 KB | 56.0 KB | 8.0 KB | 6144.0 |
| project | samples_p41 | 9 | 72.0 KB | 56.0 KB | 8.0 KB | 8192.0 |
| project | samples_p56 | 6 | 72.0 KB | 56.0 KB | 8.0 KB | 12288.0 |
| project | samples_p29 | 12 | 72.0 KB | 56.0 KB | 8.0 KB | 6144.0 |
| project | samples_p10 | 9 | 72.0 KB | 56.0 KB | 8.0 KB | 8192.0 |
| project | samples_p11 | 11 | 72.0 KB | 56.0 KB | 8.0 KB | 6702.5 |
| project | samples_p16 | 6 | 72.0 KB | 56.0 KB | 8.0 KB | 12288.0 |
| project | samples_p17 | 12 | 72.0 KB | 56.0 KB | 8.0 KB | 6144.0 |
| project | samples_p36 | 12 | 72.0 KB | 56.0 KB | 8.0 KB | 6144.0 |
| project | samples_p02 | 11 | 72.0 KB | 56.0 KB | 8.0 KB | 6702.5 |
| project | samples_p12 | 12 | 72.0 KB | 56.0 KB | 8.0 KB | 6144.0 |
| project | samples | 129 | 0 B | 0 B | 0 B | – |
| ledger | transfers | 19 | 88.0 KB | 80.0 KB | 0 B | 4742.7 |
| ledger | earnings | 2 | 72.0 KB | 64.0 KB | 0 B | 36864.0 |
| ledger | outbox | 1 | 64.0 KB | 48.0 KB | 8.0 KB | 65536.0 |
| payment | payment_intents | 4 | 112.0 KB | 96.0 KB | 8.0 KB | 28672.0 |
| quality | outbox | 3 | 64.0 KB | 48.0 KB | 8.0 KB | 21845.3 |
| notification | notifications | 1 | 88.0 KB | 72.0 KB | 8.0 KB | 90112.0 |
| admin | setting_history | 212 | 120.0 KB | 56.0 KB | 8.0 KB | 579.6 |
| admin | settings | 207 | 88.0 KB | 32.0 KB | 8.0 KB | 435.3 |
| admin | outbox | 5 | 64.0 KB | 48.0 KB | 8.0 KB | 13107.2 |
| admin | workspace_templates | 4 | 64.0 KB | 48.0 KB | 8.0 KB | 16384.0 |

## ClickHouse

| Bang | Dong | Tren dia | Chua nen | Byte / dong |
|---|---|---|---|---|
| admin.request_log | 66 | 34.0 KB | 571.6 KB | 527.3 |
| ledger.transfers | 21 | 4.9 KB | 3.7 KB | 239.0 |
| ledger.so_du_ngay | 29 | 3.7 KB | 2.4 KB | 129.8 |
| ledger.pg_bien_dong | 44 | 3.0 KB | 3.7 KB | 69.3 |
| ledger.pg_so_du | 34 | 2.9 KB | 2.6 KB | 86.4 |
| ledger.doi_soat | 11 | 2.4 KB | 1.4 KB | 222.8 |

## MinIO

| Bucket | Object | Byte | Byte / object |
|---|---|---|---|
| avatars | 0 | 4.0 KB | – |
| datasets | 70 | 4.3 MB | 62.8 KB |
| exports | 0 | 4.0 KB | – |
| identity-docs | 0 | 4.0 KB | – |
| media | 0 | 4.0 KB | – |
| ml-models | 0 | 4.0 KB | – |

## Redis

| Redis | Khoa | Bo nho |
|---|---|---|
| redis-gateway | 4 | 1.3 MB |
| redis-gate | 1 | 1.4 MB |
| redis-reco | 2 | 1.5 MB |
