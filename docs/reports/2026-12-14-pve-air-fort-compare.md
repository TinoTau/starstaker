# PvE 自动对局：内置堡垒 对 外墙浮空的内置堡垒（2026-12-14，r318 重跑）

r317 那一次的数字作废：当时远程土著停在平着量的射程上，子弹飞不到 12 米高的外墙（r318 修了，见 V0.27.4 §157）。下面是修了以后重跑的。

命令：P1k.PveMatch --landform plain --civ 1 --seeds 3 --players 2 --jobs 2 --fort-file <下面这份蓝图> --compare
（平原、文明 1、种子 1 至 3、两名代打的队友。defaults = 内置堡垒；overrides = 四段外墙各粘一件浮空组件、设施留在地面。）

```
pve match | 2 bot players | terrain seed 1 | 3 matches, 2 at a time
(more than one match at a time: results are unaffected, but the ms columns are not a performance measurement)
overrides: Pve.Fort.Layout=fort:9d658c86801d8214

== defaults (the numbers in the rule set) ==
landform     civ seed outcome  time   kills elites octants fort% boss% broke sever pdeath robots- animal moved eaten | units  ms mean   p99    max | kbps mean peak
plain          1    1 Won       860    1527   9/9        2    59     0     1     0      2      23      0    58     0 |   227    0.491   2.24  49.41 |    94.2  134.7
plain          1    2 Won       894    1577   9/9        4    43     0     0     0      0      36      0    48     0 |   227    0.626   2.83  49.37 |   126.6  190.1
plain          1    3 Won       896    1553   9/9        3    53     0     0     0      1      30      0    89     0 |   225    0.462   1.93  21.92 |   104.4  152.2

== with overrides ==
landform     civ seed outcome  time   kills elites octants fort% boss% broke sever pdeath robots- animal moved eaten | units  ms mean   p99    max | kbps mean peak
plain          1    1 Won       773    1296   9/9        0    91     0     0     0      2      19      0    63     0 |   229    0.504   1.71  22.38 |   110.7  171.7
plain          1    2 Won       791    1322   9/9        0    84     0     0     0      1      18      0    41     0 |   227    0.455   1.59  22.46 |   109.4  157.0
plain          1    3 Won       881    1467   9/9        0    86     0     0     0      2      21      0    62     0 |   227    0.640   2.77  21.17 |   117.6  166.4

defaults:
  won/held/lost   civ 1  
  plain           3/0/0  
overrides:
  won/held/lost   civ 1  
  plain           3/0/0  

  metric                defaults overrides    change
  matches                    3.0       3.0       0.0
  defenders_win_pct        100.0     100.0       0.0
  chief_killed_pct         100.0     100.0       0.0
  lost_pct                   0.0       0.0       0.0
  lost_at_sec                0.0       0.0       0.0
  match_sec                883.2     815.2     -68.0
  octants_lost               3.0       0.0      -3.0
  fort_left_pct             51.8      86.8     +35.0
  chief_damaged_pct        100.0     100.0       0.0
  chief_left_pct             0.0       0.0       0.0
  parts_broken               0.3       0.0      -0.3
  parts_severed              0.0       0.0       0.0
  player_deaths              1.0       1.7      +0.7
  player_kills             227.7     334.0    +106.3
  player_kill_share_pct      14.7      24.5      +9.9
  kills_per_death          227.7     200.4     -27.3
  robots_lost               29.7      19.3     -10.3
  kills                   1552.3    1361.7    -190.7
  animals_captured           0.0       0.0       0.0
  elements_dropped          23.0      23.0       0.0
  levels_per_player          6.2      10.8      +4.7
```

## 用的蓝图

```
blueprint pve-fort-air 4
part wall -1 -13.5 3 -23 10.5 3 1 0 0 0
part wall -1 -23 3 -12.5 1 3 9.5 0 0 0
part wall -1 13.5 3 -23 10.5 3 1 0 0 0
part wall -1 23 3 -12.5 1 3 9.5 0 0 0
part wall -1 -13.5 3 23 10.5 3 1 0 0 0
part wall -1 -23 3 12.5 1 3 9.5 0 0 0
part wall -1 13.5 3 23 10.5 3 1 0 0 0
part wall -1 23 3 12.5 1 3 9.5 0 0 0
part cannon -1 -23 6.25 -23 0.5 0.25 0.2 0 0 0
part laser -1 -21.7 6.2 -23 0.3 0.2 0.2 0 0 0
part laser -1 -20.4 6.2 -23 0.3 0.2 0.2 0 0 0
part laser -1 -19.1 6.2 -23 0.3 0.2 0.2 0 0 0
part cannon -1 23 6.25 -23 0.5 0.25 0.2 0 0 0
part laser -1 21.7 6.2 -23 0.3 0.2 0.2 0 0 0
part laser -1 20.4 6.2 -23 0.3 0.2 0.2 0 0 0
part laser -1 19.1 6.2 -23 0.3 0.2 0.2 0 0 0
part cannon -1 -23 6.25 23 0.5 0.25 0.2 0 0 0
part laser -1 -21.7 6.2 23 0.3 0.2 0.2 0 0 0
part laser -1 -20.4 6.2 23 0.3 0.2 0.2 0 0 0
part laser -1 -19.1 6.2 23 0.3 0.2 0.2 0 0 0
part cannon -1 23 6.25 23 0.5 0.25 0.2 0 0 0
part laser -1 21.7 6.2 23 0.3 0.2 0.2 0 0 0
part laser -1 20.4 6.2 23 0.3 0.2 0.2 0 0 0
part laser -1 19.1 6.2 23 0.3 0.2 0.2 0 0 0
part energy -1 -11 2 -11 3 2 3 0 0 0
part workshop -1 11 2 11 3 2 3 0 0 0
part command -1 -11 2 11 3 2 3 0 0 0
part vehicle-workshop -1 11 2 -11 3 2 3 0 0 0
part hover -1 -13.5 0.5 -21 1 0.5 1 0 0 0
part hover -1 13.5 0.5 -21 1 0.5 1 0 0 0
part hover -1 -13.5 0.5 21 1 0.5 1 0 0 0
part hover -1 13.5 0.5 21 1 0.5 1 0 0 0
inner 0 panel side-test
inner 2 door side-test
inner 4 blast side-test
inner 6 panel side-test
inner 24 door box-test
inner 25 blast box-test
inner 27 door box-test
```

## 2 级、3 级文明（2026-12-15，r322；平原，种子 1–3，2 个代打玩家；内置堡垒 → 外墙浮在空中）

| 指标 | 2 级 | 3 级 |
| --- | --- | --- |
| 赢 / 守住 / 输 | 1/1/1 → 2/1/0 | 3/0/0 → 2/1/0 |
| 打掉首领 | 33% → 67% | 100% → 67% |
| 丢的片区 | 4.7 → 0.3 | 3.3 → 1.3 |
| 堡垒剩下 | 26.9% → 76.7% | 39.4% → 69.3% |
| 对局时长（秒） | 884 → 860 | 848 → 837 |
| 玩家阵亡 | — | 4.7 → 4.3 |
| 损失机器人 | 37.0 → 25.0 | 42.7 → 36.7 |
| 击杀总数 | 1509 → 1489 | 1554 → 1494 |

三档文明里外墙浮空都更好守。只有 3 个种子，看方向用。
