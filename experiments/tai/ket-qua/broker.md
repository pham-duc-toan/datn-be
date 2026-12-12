# Tran broker tren may demo

## RabbitMQ (quorum, persistent, tin 1 KB, 30s)

| Cau hinh | Gui (tin/s) | Nhan (tin/s) | Tre trung vi / p99 |
|---|---|---|---|
| a) 1 nguoi gui, xac nhan tung tin | 9 | 9 | 67906 / 607201 µs |
| b) 4 nguoi gui, cua so xac nhan 500 | 1359 | 1323 | 1232549 / 4258952 µs |

## Kafka (3 phan vung, acks=all, idempotence, tin 1 KB, 3 trieu tin)

Gui: `3000000 records sent, 17708.517797 records/sec (16.89 MB/sec), 1783.24 ms avg latency, 5645.00 ms max latency, 1728 ms 50th, 3098 ms 95th, 4503 ms 99th, 5536 ms 99.9th.`

Doc (header + ket qua):

```
start.time, end.time, data.consumed.in.MB, MB.sec, data.consumed.in.nMsg, nMsg.sec, rebalance.time.ms, fetch.time.ms, fetch.MB.sec, fetch.nMsg.sec
2026-12-11 23:41:12:203, 2026-12-11 23:43:04:083, 2861.0229, 25.5722, 3000000, 26814.4440, 6357, 105523, 27.1128, 28429.8210
```

<details><summary>Log tho perf-test</summary>

```
3.0 msg/s, nacked: 0 msg/s, received: 3.0 msg/s, min/median/75th/95th/99th consumer latency: 141557/192704/607201/607201/607201 µs, confirm latency: 140701/191958/606928/606928/606928 µs
id: test-233544-262, time 27.001 s, sent: 6.0 msg/s, confirmed: 6.0 msg/s, nacked: 0 msg/s, received: 6.0 msg/s, min/median/75th/95th/99th consumer latency: 44039/166265/299029/306219/306219 µs, confirm latency: 43626/165728/298675/305929/305929 µs
id: test-233544-262, time 28.001 s, sent: 12 msg/s, confirmed: 12 msg/s, nacked: 0 msg/s, received: 12 msg/s, min/median/75th/95th/99th consumer latency: 26519/78708/99441/186262/186262 µs, confirm latency: 26027/78225/99094/186056/186056 µs
id: test-233544-262, time 29.001 s, sent: 7.0 msg/s, confirmed: 7.0 msg/s, nacked: 0 msg/s, received: 7.0 msg/s, min/median/75th/95th/99th consumer latency: 35055/78655/260107/293109/293109 µs, confirm latency: 34662/78015/259862/290340/290340 µs
id: test-233544-262, time 30.001 s, sent: 12 msg/s, confirmed: 12 msg/s, nacked: 0 msg/s, received: 12 msg/s, min/median/75th/95th/99th consumer latency: 28244/62214/75341/254206/254206 µs, confirm latency: 27942/66637/75004/253957/253957 µs
test stopped (Reached time limit)
id: test-233544-262, sending rate avg: 9.8 msg/s
id: test-233544-262, receiving rate avg: 9.8 msg/s
id: test-233544-262, consumer latency min/median/75th/95th/99th 11525/67906/120467/284462/607201 µs
id: test-233544-262, confirm latency min/median/75th/95th/99th 11107/67526/116309/289103/606928 µs

----
ency: 364290/1251572/1511258/1857326/1923926 µs, confirm latency: 292647/1077776/1374517/1789759/1816989 µs
id: test-233655-013, time 28.002 s, sent: 1813 msg/s, confirmed: 1725 msg/s, nacked: 0 msg/s, received: 2277 msg/s, min/median/75th/95th/99th consumer latency: 291179/945803/1025764/1254003/1372354 µs, confirm latency: 274389/835442/984557/1237280/1438733 µs
id: test-233655-013, time 29.001 s, sent: 1476 msg/s, confirmed: 1476 msg/s, nacked: 0 msg/s, received: 1476 msg/s, min/median/75th/95th/99th consumer latency: 1003329/1216103/1291534/1499958/1659210 µs, confirm latency: 908035/1143669/1229890/1486104/1652774 µs
id: test-233655-013, time 30.002 s, sent: 2488 msg/s, confirmed: 2488 msg/s, nacked: 0 msg/s, received: 2415 msg/s, min/median/75th/95th/99th consumer latency: 379007/1068251/1342370/1650570/1860931 µs, confirm latency: 368592/1089629/1312742/1604859/1826019 µs
id: test-233655-013, time 31.002 s, sent: 1416 msg/s, confirmed: 1416 msg/s, nacked: 0 msg/s, received: 1489 msg/s, min/median/75th/95th/99th consumer latency: 668338/1038944/1139150/1421894/1433380 µs, confirm latency: 629482/943316/1120223/1331775/1418434 µs
test stopped (Reached time limit)
id: test-233655-013, sending rate avg: 1359 msg/s
id: test-233655-013, receiving rate avg: 1323 msg/s
id: test-233655-013, consumer latency min/median/75th/95th/99th 293068/1232549/1832512/3132324/4258952 µs
id: test-233655-013, confirm latency min/median/75th/95th/99th 312261/1215856/1785846/2904899/4300254 µs

```
</details>
