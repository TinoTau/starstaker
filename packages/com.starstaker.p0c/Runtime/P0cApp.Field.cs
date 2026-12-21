// 对局里画在场上的东西（代码审查 2026-12-14：从 P0cApp.cs 里拆出来，原样搬过来）：PvE 的场上标记，副武器放出来的东西、地上的掉落（元素、血瓶充能、素材、装备、一堆钱）。
using System;
using System.Collections.Generic;
using UnityEngine;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Terrain = StarStaker.Sim.Terrain;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        /// <summary>堡垒的八个象限（按耐久着色）、信标、飓风与沙虫的位置。</summary>
        void RenderPve()
        {
            var pv = core.Pve;
            var t = core.Terrain;
            if (t == null || !t.HasFort) return;
            view.InsideRoom = CloseView ? -1 : IndoorRoom;   // 俯视才透视屋顶、把墙画矮；第一、第三人称在屋里看到的是完整的屋子，从大门看出去（ARC-R376）
            view.DrawFort(t, pv.FortBuilding01, pv.FortArmDeploy01, null, FortTilts(t), FortTumbles(t), pv.FortDown);   // 坠落的半路上歪着晃、上面的设施滚落（只是画面，ARC-R48、R434）
            view.DrawFloatBars(t, core.FortFloat01, core.Rules.Pve.Defenders);   // 浮空组件的耐久条（ARC-R416）
            view.DrawLightColumns(t, core.Rules.Pve.Fort.ColumnRadius);   // 升降光柱在地上的图案（ARC-R400、R420）
            RenderCommandInside();
            // 正在修的建筑头上的维修标志（ARC-R328：己方玩家在附近才修）
            for (int k = 0; k < t.FortBuildings; k++)
                if (pv.FortRepairing.Has(k)) { var u = t.Fort.Units[k]; view.DrawRepairSign(new Vector3((u.Min.X + u.Max.X) * 0.5f, u.Max.Y + 1.6f, (u.Min.Z + u.Max.Z) * 0.5f)); }
            RenderEntrances(pv.FortBuilding01, pv.FortDown);
            view.DrawMarker(new Vector3(pv.Beacon.X, GroundY(pv.Beacon.X, pv.Beacon.Z) + 0.05f, pv.Beacon.Z), ArenaView.Yellow, 1.2f);
            if (pv.Hurricane)
            {
                float gy = GroundY(pv.ZonePos.X, pv.ZonePos.Z);
                for (int k = 0; k < 4; k++) view.DrawBlast(new Vector3(pv.ZonePos.X, gy + 1f + k * 5f, pv.ZonePos.Z), core.Rules.Pve.HurricaneRadius * (0.5f + 0.15f * k), new Color(0.75f, 0.85f, 0.9f));
            }
            if (pv.Worm != ZoneStage.End && t.CurveCount > 0)
            {
                // 预兆：这一段流沙带上的一排标记；经过时：虫头处一个大标记。ZonePos.X 是虫头，ZonePos.Z 是这一段的中点（都是 x 坐标）
                float stretch = core.Rules.Pve.WormStretch;
                if (pv.Worm == ZoneStage.Warning)
                    for (float x = pv.ZonePos.Z - stretch; x <= pv.ZonePos.Z + stretch; x += 12f) view.DrawMarker(new Vector3(x, GroundY(x, t.Curve(0, x)) + 0.1f, t.Curve(0, x)), new Color(0.8f, 0.6f, 0.25f), 3f);
                else view.DrawBlast(new Vector3(pv.ZonePos.X, GroundY(pv.ZonePos.X, t.Curve(0, pv.ZonePos.X)) + 2f, t.Curve(0, pv.ZonePos.X)), 6f, new Color(0.7f, 0.4f, 0.15f));
            }
            if (core.Growth.Seen) RenderGrowth();
        }

        /// <summary>局内成长的占位画面（美术未定）：地上的元素是按维度上色的标记；三角雷是红色标记加爆炸范围；烟是一团灰；真眼是绿色标记；屏障是一排蓝色光束；能量站是黄色的球。</summary>
        void RenderGrowth()
        {
            var g = core.Growth;
            for (int k = 0; k < g.Pickups; k++)
            {
                if (view.OtherRoom(g.PickupRoom[k])) continue;   // 别的房间里的不画
                view.DrawIn(g.PickupRoom[k]);
                Vec2 p = g.PickupPos[k];
                byte dim = g.PickupDim[k];
                var at = new Vector3(p.X, GroundY(p.X, p.Z) + 0.4f + 0.15f * Mathf.Sin((float)clockMs * 0.005f + k), p.Z);
                if (dim == Pickup.Gear || dim >= Pickup.MaterialBase)
                {
                    // 素材与装备：一道光柱，颜色与高度按稀有程度（PVE-128、EQP-60；颜色是占位，等美术定）。素材的一堆越多，底下的标记越大
                    int extra = g.PickupExtra[k];
                    string gearText = dim == Pickup.Gear ? core.GearText(extra) : null;   // 别人自己造的装备：定义还没到的那一瞬间按最低的稀有度画
                    int rarity = dim == Pickup.Gear ? (gearText != null ? EquipRules.RarityOf(gearText) : 0) : core.Rules.MaterialRarity[Mathf.Min(dim - Pickup.MaterialBase, core.Rules.MaterialRarity.Length - 1)];
                    Color c = LootColor(rarity);
                    Vector3 foot = new Vector3(p.X, GroundY(p.X, p.Z), p.Z);
                    view.DrawBeam(foot, foot + Vector3.up * (5f + 2.5f * rarity), c, dim == Pickup.Gear ? 0.35f : 0.2f);
                    view.DrawMarker(at, c, dim == Pickup.Gear ? 0.9f : Mathf.Min(1.2f, 0.5f + 0.05f * extra));
                    continue;
                }
                if (dim == Pickup.Coins) { view.DrawMarker(at, new Color(1f, 0.82f, 0.2f), Mathf.Min(1.4f, 0.6f + 0.004f * g.PickupExtra[k])); continue; }   // 一堆钱（ARC-R345；金色是占位）：越多越大
                view.DrawMarker(at, dim == Pickup.FlaskCharge ? new Color(1f, 0.35f, 0.4f) : RogColors[dim % 3], 0.7f);
            }
            view.DrawIn(view.Room);
            if (ZonePvpMatch && g.SpawnPoints != null && g.SpawnPoints.Length > 1)
                for (int k = 0; k < g.SpawnPoints.Length; k++)   // 己方的出生点：地上一个标记，选中的那个更亮（占位的画法）
                    view.DrawMarker(new Vector3(g.SpawnPoints[k].X, GroundY(g.SpawnPoints[k].X, g.SpawnPoints[k].Z), g.SpawnPoints[k].Z), k == g.SpawnChoice ? new Color(0.4f, 1f, 0.5f) : new Color(0.8f, 0.8f, 0.8f), k == g.SpawnChoice ? 1.2f : 0.8f);
            if (SquadMatch && core.Terrain != null)   // 小队：旗在哪是场地定的（Terrain.FlagSpot），谁在占随复活点那一段下发
            {
                // 中场的旗（SQD-04）：一根柱子和一个标记，谁在占就是谁的颜色，没人占或双方都在是白的。占位的画法
                Color fc = g.FlagHolder >= 0 ? ArenaView.FactionColor(g.FlagHolder) : Color.white;
                Vec2 flagAt = core.Terrain.FlagSpot;
                Vector3 foot = new Vector3(flagAt.X, GroundY(flagAt.X, flagAt.Z), flagAt.Z);
                view.DrawBeam(foot, foot + Vector3.up * 9f, fc, 0.3f);
                for (int k = 0; k < 12; k++)
                {
                    float ang = k * Mathf.PI / 6f, rr = core.Rules.Squad.FlagRadius;
                    view.DrawMarker(foot + new Vector3(Mathf.Cos(ang) * rr, 0.2f, Mathf.Sin(ang) * rr), fc, 0.35f);
                }
            }
            var bar = core.Rules.Growth.Barrier;
            for (int k = 0; k < g.Objects; k++)
            {
                var o = g.Obj[k];
                float gy = GroundY(o.Pos.X, o.Pos.Z);
                if ((o.Flags & ObjFlags.Unseen) != 0 || view.OtherRoom(o.Room)) continue;   // 别的房间里的不画 // 看不见的引力雷：只用于预测自己被拉动，不画
                view.DrawIn(o.Room);
                var at = new Vector3(o.Pos.X, gy, o.Pos.Z);
                switch (o.Kind)
                {
                    case SecondaryKind.Mine:
                    {
                        // 占位画法：隐形的画淡；巨大化的掩体画成一个大球；不炸的不画爆炸范围
                        float alpha = (o.Flags & ObjFlags.Hidden) != 0 ? 0.35f : 1f;
                        bool solid = (o.Flags & ObjFlags.Solid) != 0;
                        float body = core.Rules.Growth.SetNumbers.GiantRadius;
                        if (solid) view.DrawBlast(at + Vector3.up * body * 0.5f, body, new Color(0.55f, 0.2f, 0.15f, 0.85f * alpha));
                        else view.DrawMarker(at + Vector3.up * 0.15f, new Color(1f, 0.2f, 0.15f, alpha), 0.8f);
                        if ((o.Flags & ObjFlags.NoBlast) == 0) view.DrawBlast(at + Vector3.up * 0.1f, o.Radius, new Color(1f, 0.3f, 0.2f, 0.12f * alpha));
                        break;
                    }
                    case SecondaryKind.Smoke:
                        view.DrawBlast(at + Vector3.up * 1f, o.Radius, new Color(0.6f, 0.6f, 0.62f, 0.45f));
                        break;
                    case SecondaryKind.Eye:
                        // 占位画法：隐形的画淡；头顶的眼（跟着主人、不隐形）画高一些
                        view.DrawMarker(at + Vector3.up * Mathf.Max(0.5f, o.Lift), new Color(0.3f, 1f, 0.5f, (o.Flags & ObjFlags.Hidden) != 0 ? 0.4f : 1f), 0.6f);
                        break;
                    case SecondaryKind.Afterimage:
                        // 残影（肉鸽速度 6 级）：和人物同样的模型（ROG-07，用户 2026-12-10：“残影先以人物同样的模型来展示”），头顶的条显示它自己的耐久
                        if (o.OwnerUnit < core.Rules.Units.Length)
                            view.DrawPlayer(at, o.Facing, o.Faction, o.OwnerUnit, false, false, false, o.Hp01, false, core.Rules.Units[o.OwnerUnit].Radius, new ArenaView.Pose { Time = (float)(clockMs * 0.001) });
                        break;
                    case SecondaryKind.Station:
                        view.DrawBlast(at + Vector3.up * 0.8f, 0.6f, new Color(1f, 0.9f, 0.3f, 0.8f));
                        view.DrawBlast(at + Vector3.up * 0.1f, o.Radius, new Color(1f, 0.9f, 0.3f, 0.12f));
                        break;
                    case SecondaryKind.Barrier:
                    {
                        var c = (o.Flags & ObjFlags.Solid) != 0 ? new Color(0.85f, 0.8f, 0.7f) : Color.Lerp(new Color(1f, 0.4f, 0.3f), new Color(0.4f, 0.75f, 1f), o.Hp01); // 物理掩体：不透明的浅色
                        int n = BarrierShape.Segments(o.Arc, bar);
                        for (int s = 0; s < n; s++)
                        {
                            Vec2 a, b;
                            BarrierShape.Segment(o.Pos, o.Facing, o.Width, o.Arc, bar, s, out a, out b);
                            for (int row = 0; row < 3; row++)
                                view.DrawBeam(new Vector3(a.X, GroundY(a.X, a.Z) + 0.4f + row * 0.8f, a.Z), new Vector3(b.X, GroundY(b.X, b.Z) + 0.4f + row * 0.8f, b.Z), c, 0.12f);
                        }
                        break;
                    }
                }
            }
            view.DrawIn(view.Room);
        }
    }
}
