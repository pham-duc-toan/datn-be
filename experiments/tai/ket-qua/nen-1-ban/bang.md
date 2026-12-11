# Do tai — nen-1-ban

## dang_nhap (k6 thoat 0)

| Bac | Dat (/s) | Dat duoc (/s) | p50 ms | p95 ms | p99 ms | Loi % | Luot bo | CPU nong nhat | RabbitMQ cho max | PG cho khoa/active |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | 30 | 29.1 | 2004.2 | 5434.5 | 6029.1 | 0.0 | 0 | identity 983%, rabbitmq 109%, kafka 89% | 0 | {'project': '0/1', 'ledger': '0/1', 'identity': '0/1'} |
| 2 | 60 | 17.4 | 11301.1 | 15992.8 | 16523.4 | 0.0 | 949 | identity 752%, kafka 104%, eloquent_tharp 52% | 0 | {'project': '0/1', 'ledger': '0/1', 'identity': '0/1'} |
| 3 | 90 | 20.0 | 29996.6 | 30012.0 | 30035.9 | 80.7 | 1867 | identity 1085%, rabbitmq 99%, ch-gate 66% | 0 | {'project': '0/1', 'ledger': '0/1', 'identity': '0/1'} |
| 4 | 120 | 29.1 | 29997.4 | 30052.1 | 30683.4 | 100.0 | 2702 | identity 1067%, rabbitmq 122%, kafka 62% | 0 | {'project': '0/1', 'ledger': '0/1', 'identity': '0/1'} |
| 5 | 150 | 32.8 | 29996.7 | 30003.3 | 30019.2 | 75.33 | 3452 | identity 1102%, rabbitmq 86%, kafka 81% | 0 | {'project': '0/1', 'ledger': '0/1', 'identity': '0/1'} |

## cho (k6 thoat 0)

| Bac | Dat (/s) | Dat duoc (/s) | p50 ms | p95 ms | p99 ms | Loi % | Luot bo | CPU nong nhat | RabbitMQ cho max | PG cho khoa/active |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | 120 | 120.0 | 126.4 | 1300.4 | 1657.3 | 0.0 | 0 | reco 207%, kafka 119%, gateway 104% | 0 | {'project': '0/1', 'ledger': '0/1', 'identity': '0/1'} |
| 2 | 240 | 230.3 | 2439.8 | 4512.4 | 5926.6 | 0.0 | 212 | reco 309%, gateway 152%, ch-gate 123% | 0 | {'project': '0/1', 'ledger': '0/1', 'identity': '0/1'} |
| 3 | 360 | 331.3 | 594.5 | 2428.6 | 2744.9 | 0.0 | 0 | reco 215%, gateway 155%, ch-gate 121% | 0 | {'project': '0/1', 'ledger': '0/1', 'identity': '0/1'} |
| 4 | 480 | 231.6 | 3477.4 | 12904.3 | 14174.8 | 0.0 | 6830 | reco 265%, gateway 219%, amazing_curie 112% | 0 | {'project': '0/1', 'ledger': '0/1', 'identity': '0/1'} |
| 5 | 600 | 68.9 | 23439.2 | 27841.0 | 28247.3 | 0.0 | 15313 | reco 338%, gateway 148%, amazing_curie 98% | 0 | {'project': '0/1', 'ledger': '0/1', 'identity': '0/1'} |

## thong_bao (k6 thoat 0)

| Bac | Dat (/s) | Dat duoc (/s) | p50 ms | p95 ms | p99 ms | Loi % | Luot bo | CPU nong nhat | RabbitMQ cho max | PG cho khoa/active |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | 160 | 154.8 | 56.3 | 608.2 | 805.7 | 0.0 | 0 | notification 193%, gateway 136%, db-notification 118% | 0 | {'project': '0/1', 'ledger': '0/1', 'identity': '0/1'} |
| 2 | 320 | 123.5 | 10897.1 | 15797.3 | 16524.1 | 0.0 | 4811 | notification 199%, rabbitmq 133%, exciting_lamarr 121% | 0 | {'project': '0/2', 'ledger': '0/1', 'identity': '0/1'} |
| 3 | 480 | 173.8 | 10052.5 | 12561.0 | 12760.6 | 0.0 | 8842 | notification 221%, db-notification 199%, rabbitmq 134% | 0 | {'project': '0/1', 'ledger': '0/1', 'identity': '0/1'} |
| 4 | 640 | 197.3 | 10067.5 | 12809.9 | 17258.8 | 0.0 | 13342 | notification 209%, rabbitmq 178%, db-notification 144% | 0 | {'project': '0/1', 'ledger': '0/1', 'identity': '0/1'} |
| 5 | 800 | 164.0 | 13914.2 | 21817.9 | 22226.3 | 0.02 | 18574 | notification 155%, gateway 148%, db-notification 127% | 0 | {'project': '0/6', 'ledger': '0/1', 'identity': '0/1'} |

## tim_kiem (k6 thoat 0)

| Bac | Dat (/s) | Dat duoc (/s) | p50 ms | p95 ms | p99 ms | Loi % | Luot bo | CPU nong nhat | RabbitMQ cho max | PG cho khoa/active |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | 100 | 100.2 | 28.0 | 486.3 | 743.2 | 0.0 | 0 | es-search 279%, rabbitmq 165%, reco 76% | 0 | {'project': '0/1', 'ledger': '0/1', 'identity': '0/1'} |
| 2 | 200 | 200.0 | 30.7 | 200.9 | 336.7 | 0.0 | 0 | es-search 383%, reco 122%, gateway 121% | 0 | {'project': '0/1', 'ledger': '0/1', 'identity': '0/1'} |
| 3 | 300 | 300.4 | 29.2 | 877.7 | 1446.9 | 0.0 | 0 | es-search 246%, reco 165%, gateway 156% | 0 | {'project': '0/1', 'ledger': '0/1', 'identity': '0/1'} |
| 4 | 400 | 369.7 | 100.3 | 3642.9 | 4493.4 | 0.0 | 836 | es-search 333%, reco 153%, gateway 149% | 0 | {'project': '0/1', 'ledger': '0/1', 'identity': '0/1'} |
| 5 | 500 | 390.5 | 488.7 | 4572.4 | 5005.6 | 2.01 | 2188 | es-search 320%, reco 132%, gateway 124% | 0 | {'project': '0/1', 'ledger': '0/1', 'identity': '0/1'} |

## cong_link (k6 thoat 0)

| Bac | Dat (/s) | Dat duoc (/s) | p50 ms | p95 ms | p99 ms | Loi % | Luot bo | CPU nong nhat | RabbitMQ cho max | PG cho khoa/active |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | 30 | 60.3 | 30.9 | 51.6 | 80.2 | 0.0 | 0 | rabbitmq 116%, kafka 62%, gate 58% | 11 | {'project': '0/1', 'ledger': '0/1', 'identity': '0/1'} |
| 2 | 60 | 120.2 | 31.5 | 51.5 | 161.9 | 0.0 | 0 | gate 102%, rabbitmq 94%, kafka 46% | 6 | {'project': '0/1', 'ledger': '0/2', 'identity': '0/1'} |
| 3 | 90 | 180.3 | 34.7 | 60.0 | 79.5 | 0.0 | 0 | gate 139%, rabbitmq 112%, kafka 58% | 5 | {'project': '0/2', 'ledger': '0/1', 'identity': '0/1'} |
| 4 | 120 | 240.4 | 34.0 | 62.4 | 152.2 | 0.0 | 0 | rabbitmq 165%, gate 160%, ledger 50% | 4 | {'project': '0/2', 'ledger': '0/1', 'identity': '0/1'} |
| 5 | 150 | 290.2 | 37.3 | 105.1 | 168.2 | 0.0 | 0 | gate 193%, flamboyant_bartik 104%, rabbitmq 83% | 6 | {'project': '0/1', 'ledger': '1/2', 'identity': '0/1'} |

## nop_bai (k6 thoat 0)

| Bac | Dat (/s) | Dat duoc (/s) | p50 ms | p95 ms | p99 ms | Loi % | Luot bo | CPU nong nhat | RabbitMQ cho max | PG cho khoa/active |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | 8 | 24.0 | 51.7 | 142.8 | 231.8 | 0.0 | 0 | rabbitmq 109%, project 93%, kafka 60% | 7 | {'project': '0/1', 'ledger': '0/1', 'identity': '0/1'} |
| 2 | 16 | 43.2 | 682.2 | 2178.0 | 2550.9 | 0.0 | 0 | project 118%, rabbitmq 89%, db-project 82% | 194 | {'project': '7/9', 'ledger': '0/1', 'identity': '0/1'} |
| 3 | 24 | 46.2 | 2928.3 | 5697.5 | 6569.5 | 0.0 | 165 | rabbitmq 118%, project 101%, db-project 61% | 505 | {'project': '8/11', 'ledger': '0/1', 'identity': '0/2'} |
| 4 | 32 | 52.8 | 4782.1 | 7367.3 | 7946.5 | 0.63 | 437 | project 115%, rabbitmq 75%, db-project 68% | 954 | {'project': '7/8', 'ledger': '0/1', 'identity': '0/1'} |
| 5 | 40 | 45.9 | 5148.8 | 8843.5 | 9461.0 | 0.0 | 732 | project 130%, kafka 105%, rabbitmq 97% | 1462 | {'project': '6/7', 'ledger': '0/1', 'identity': '0/1'} |

