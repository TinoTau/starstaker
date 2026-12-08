# V0.24.2.1.9 规则基准库＋P0 原型规格
= V0.24.2.1.1 完整性及规则溯源修复 ＋ 2026-12-05 用户裁决。修复内容、发现及裁决见 REPAIR-LOG.md。

## 目录
- current/：仅 FROZEN 与 TEST_PENDING；后者机制有效，未定参数不得擅自冻结。可作为开发依据。
- pending/：待决、待核验、待命名条目（RULES.md）、汇总索引（COMBAT-PENDING.md）、V0.13 恢复稿逐条核验（V013-VERIFICATION.md）、审计关闭记录。不作为开发指令。
- deprecated/：废弃规则登记（DEPRECATED.md）。其中内容禁止恢复，开发不得实现。
- trace/：历史规则与现行规则的双向覆盖矩阵（COVERAGE.md）。
- prototype/：P0 技术原型规格（P0-PLAN.md 总计划与关卡；P0a-CLIENT-STRESS.md 客户端压力测试规格与开发任务）。是开发规格，可直接交给开发 Agent。
- increments/：V0.25 起的增量设计归档，尚未并入 current/ 的编号体系。先读 V0.26.0_gameplay_archive.md（汇总索引，第 8 节列出其后的增量）。2026-12-08 冻结的内容（星球世界、产区社区、蓝图搭建、种群与培育）先读 V0.26.8_archive_2026-12-08.md。
- roadmap/TDD-05.md：架构预留，规定代码须为 increments/ 中已归档的玩法留出的扩展位置。
- roadmap/：尚未展开的15个主题索引，不是开发规格。GDD-10 已修正狂潮周期措辞。

## 规则格式
每条规则包含：状态、规则、来源、证据、验收，可选备注。
- 来源：精确到“归档文件 § 章节/条目/变更编号”，例如“V0.9.48 §6 三角雷（变更索引 .37–38）”。
- 证据：A＝用户修订明确确认；B＝历史阶段归档列为规则（机制级重建，未核原始对话）；C＝归档自述为推导、建议或配套解释；N＝现存归档无来源。C 与 N 不得进入 current/。
- 状态：FROZEN、TEST_PENDING、DECISION_PENDING、SOURCE_UNVERIFIED、TERM_PENDING。

## 编号规则
- 原规则ID全部保留，不复用、不重排。
- 被拆分的原ID保留为“拆分索引”，不再单独作为约束；拆出的原子规则为“原ID.序号”（如 GDD-01-R003.1）。
- 新增规则接续该主题最大编号。
- 从 current 移到 pending 的条目，在原位置留下“已移至”说明。

## 效力与边界
- 历史来源为机制级重建摘要，未逐条核对原始对话；V0.1–V0.9.30 原始历史缺失。
- 禁止恢复 deprecated/ 中的机制。
- 展开 roadmap 主题前，先按 trace/COVERAGE.md 对该主题历史章节逐条反向核对。
- 下一步：按 prototype/ 开始 P0a（P0b 可并行）；工程规则库 V0.24.2.2 与原型并行推进。
