#!/usr/bin/env python3
# 生成 docs/CODE-MAP.md：把每个 .cs 文件第一行的说明汇总成一张代码地图。在仓库根目录跑：python3 tools/code-map.py
import datetime
import glob
import os

GROUPS = [
    ("模拟核心（服务器与客户端共用）", "packages/com.starstaker.sim/Runtime"),
    ("模拟核心：联网（协议、房间、客户端预测）", "packages/com.starstaker.sim/Runtime/Net"),
    ("Unity 客户端", "packages/com.starstaker.p0c/Runtime"),
    ("Unity 编辑器菜单", "packages/com.starstaker.p0c/Editor"),
]

# 这一段是手写的导读；文件表是自动生成的。
GUIDE = """规矩见 `docs/CODING-STANDARDS.md`：一件事只写一套逻辑；单个代码文件不超过 500 行；模拟核心是唯一的规则实现，客户端只画、只预测。

## 从哪里看起

- **一局对战怎么走**：`Simulation.Step.cs`（每个 tick 的先后）→ `Simulation.Players.cs`、`Simulation.Units.cs`、`Simulation.Move.cs`、`Simulation.Weapons.cs`、`Simulation.Damage.cs`。
- **人的移动（服务器与客户端预测是同一段）**：`Motor.cs`、`MotorState.cs`、`MotorField.cs`。
- **规则与数值**：`Rules.cs`、`RuleTypes.cs`、`Rules.Create.cs`（单位、武器表）、`Rules.Sets.cs`（各玩法的规则集）、`PveRules.cs`。调参串（`A.B.C=值`）由 `MatchRuleSet.ApplyTuning` 套上。
- **首领**：身体与招式的数据 `BossBody.cs`；模拟里的姿势、选招、生效 `Simulation.Boss.cs`；巨大化 `Simulation.Grow.cs`；卡肉与腿部倒地 `Simulation.BossHits.cs`；部位破坏 `Simulation.Damage.cs`（HitPart）；命中体积 `Hit.cs`；客户端 `P0cApp.Boss.cs`、`P0cApp.HitStop.cs`、`ArenaView.Boss.cs`。
- **堡垒与载具**：`Blueprint.cs`、`Fortress.cs`、`FortSpec.cs`、`FortPower.cs`、`FortRepair.cs`、`CommandRoom.cs`、`Vehicle*.cs`、`ZoneFort.cs`。
- **内部世界**：`Level*.cs`、`Mech*.cs`、`TerrainSolids*.cs`、`Infiltration.cs`。
- **协议**：`Net/Protocol.Ids.cs`（版本号与每一版改了什么、消息编号）、`Net/Protocol.cs`、`Net/Protocol.Segments.cs`、`Net/ArenaHost*.cs`（房间）、`Net/ClientCore*.cs`（客户端）。
- **检查**：模拟测试 `tests/P0b.Sim.Tests`；客户端编译检查 `tools/client-compile-check`；自动对局 `server/P1k.PveMatch`、基线 `server/P1e.BotBattle`。
"""


def main():
    groups = list(GROUPS)
    for d in sorted(glob.glob("server/*")):
        groups.append(("服务器与工具：" + os.path.basename(d), d))
    for d in sorted(glob.glob("tests/*")):
        groups.append(("测试：" + os.path.basename(d), d))
    out = [
        "# 代码地图（自动生成，%s）" % datetime.date.today().isoformat(),
        "",
        "每个代码文件第一行的说明汇总在这里。**改了文件第一行的说明、加了或删了文件，就重新生成**：在仓库根目录跑 `python3 tools/code-map.py`。"
        "没有说明的文件标“（没有说明）”；新写的文件请在第一行写一句它管什么。",
        "",
        GUIDE,
    ]
    for title, d in groups:
        files = sorted(glob.glob(d + "/*.cs"))
        if not files:
            continue
        out += ["## %s（`%s`，%d 个文件）" % (title, d, len(files)), "", "| 文件 | 行数 | 说明 |", "|---|---|---|"]
        for f in files:
            with open(f, encoding="utf-8-sig") as fh:
                lines = fh.read().split("\n")
            first = lines[0].strip()
            desc = first[2:].strip() if first.startswith("//") else "（没有说明）"
            desc = desc.replace("|", "／")
            if len(desc) > 150:
                desc = desc[:148] + "…"
            out.append("| `%s` | %d | %s |" % (os.path.basename(f), len(lines), desc))
        out.append("")
    with open("docs/CODE-MAP.md", "w", encoding="utf-8") as fh:
        fh.write("\n".join(out))
    print("docs/CODE-MAP.md: %d lines" % len(out))


if __name__ == "__main__":
    main()
