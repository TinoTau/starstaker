# 代码规范（指向权威来源）

用户 2026-12-09 裁定：星际地主的代码规范参考 trailink 项目，并确保 SSOT 原则。

**权威来源在 trailink 仓库，这里不复制正文，避免出现第二份：**
- `D:\Programs\github\trailink\vibe coding代码规范`：总则（控制流简单、禁止补丁式开发、禁止多级降级、禁止过度抽象、测试与交付要求、多子代理独立核查）。
- `D:\Programs\github\trailink\.cursor\rules\ssot.mdc`：一个业务概念，一个权威定义，一条实现路径；改已有实现，不另开路径。
- `D:\Programs\github\trailink\.cursor\rules\execution-reports.mdc`：每轮可验证的工作写一份报告到 `docs/reports/`。

## 本项目的权威来源

| 内容 | 唯一权威 |
|---|---|
| 战斗、单位、武器、机器人、怪物的规则与数值 | 模拟核心 `packages/com.starstaker.sim`（`MatchRuleSet` 及其规则集） |
| 联网协议 | `packages/com.starstaker.sim/Runtime/Net/Protocol.cs` |
| 已冻结的玩法规则 | `docs/design/current/GDD-*.md` |
| 冻结之后的新裁定 | `docs/design/increments/` 下按日期的增量文档 |
| 已废弃的规则 | `docs/design/deprecated/DEPRECATED.md` |
| 每轮工作的事实记录 | `docs/reports/`（只追溯，不取代上面各项） |

## 已知的违反项

（2026-12-15 清掉了）2026-12-08 写的单机原型 `ZoneTestApp`、`ZoneLandform`、`ZonePve`、`WorkshopApp` 在模拟核心之外另写了移动、射击、机器人、怪物、八象限，PvE 搬入核心以后按本节原来的要求删除了（连同菜单里的两个入口、`Assets/P1` 下的两个场景）。`StarSystemApp`（星系与轨道）、`LeisureApp`（娱乐设施小游戏）只在客户端、不涉及核心概念，留着；`StarSystemApp` 原来降落以后接 `ZoneTestApp`，现在降落到云层为止。这两个原型已加进客户端编译检查。

代码地图见 `docs/CODE-MAP.md`（`python3 tools/code-map.py` 生成）。
