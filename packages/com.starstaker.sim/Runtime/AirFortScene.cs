// 空中堡垒的演示场景（ARC-R434，用户 2026-12-14 22:45：“请为空中堡垒设计一个场景，远程土著打浮空堡垒的底部，把外墙打破，
// 让我看到堡垒坠落的动画，以及内部设施滚落的效果”）。测试用，不是玩法。
//
// 场景：平原上一座空中堡垒——地面上一座能源设施（供电）和指挥室（玩家出生在这里，站在地面上看）；一块 16×16 米的浮空平台（四块 8×8 的板粘成一栋外墙），
// 两侧各粘一件浮空组件、定在 6 米高（ARC-R439；默认的 12 米太高），平台上立着三座设施（赌场、酒吧、健身房——都是娱乐设施，不出机器人，免得把土著打跑）。土著只出投射的那一种（远程），开局就来，站在地面上打平台的底；
// 平台这栋外墙被打破，整组坠落（ARC-R406），上面的设施跟着落到地面、照常在（ARC-R402）。数值都是占位，只为了开局后一分钟以内看得到坠落。
using System;

namespace StarStaker.Sim
{
    public static class AirFortScene
    {
        public const string Layout = "air-fort-test", RuleSet = "air-fort-test";

        const string Text =
            "blueprint air-fort-test 1\n" +
            "part energy -1 -16 2 -14 3 2 3 0 0 0\n" +
            "part command -1 -16 2 14 3 2 3 0 0 0\n" +
            "part wall -1 4 0.5 -4 4 0.5 4 0 0 0\n" +
            "part wall -1 12 0.5 -4 4 0.5 4 0 0 0\n" +
            "part wall -1 4 0.5 4 4 0.5 4 0 0 0\n" +
            "part wall -1 12 0.5 4 4 0.5 4 0 0 0\n" +
            "part hover -1 8 0.5 9 1 0.5 1 0 0 0 6\n" +
            "part hover -1 8 0.5 -9 1 0.5 1 0 0 0 6\n" +
            "part casino -1 4 3 -4 3 2 3 0 0 0\n" +
            "part bar -1 12 3 -4 3 2 3 0 0 0\n" +
            "part gym -1 4 3 4 3 2 3 0 0 0\n";

        /// <summary>场景里的那座堡垒（原点在堡垒中心、地面高度）。</summary>
        public static Blueprint Fort() { return Blueprint.Parse(Text); }

        // 场景的规则集在 MatchRuleSet.AirFortTest()（Rules.Sets.cs）。

        /// <summary>远程土著在离堡垒中心多远的一圈上登场（占位）。</summary>
        public const float EntryDist = 60f;
        /// <summary>每秒来几只远程土著（占位：让平台在开局后一分钟左右被打破）。</summary>
        public const float SpawnPerSec = 3f;
    }
}
