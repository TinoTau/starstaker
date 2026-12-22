// 玩家搭的堡垒（ARC-R299 编辑器堡垒模式、R301 能放什么、R302 限制、R303 建房时选）。
// 与载具一样只有一种存法：蓝图。这里只有验证（FortSpec）与登记（Forts）；编辑器、服务器收上传、房间开局都走这同一段。
// 原点是堡垒的中心、地面的高度（与内置蓝图 Blueprints.PveFort 一样），所以编辑器里摆在哪，对局里就在堡垒中心的哪个方位。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>一份堡垒蓝图能不能用、用电够不够（边搭边显示，存的时候再查一次）。</summary>
    public sealed class FortSpec
    {
        /// <summary>单个堡垒最多几件零件（STN-R126.1“只要给单个堡垒限定部件数量上限就可以了”；数是占位）。产区里可以立好几座，不按这个数。</summary>
        public const int MaxParts = 600;
        /// <summary>零件离堡垒中心最远多少米：不是玩法上的限制，是摆在地图上装得下（峡谷里堡垒的中心离地图边最近约 204 米）。</summary>
        public const float MaxHalf = 200f;
        public bool Valid;
        public readonly List<string> Problems = new List<string>();
        /// <summary>Problems 里“还缺东西”的那几条（没有能源设施、没有指挥室、电不够）：对局里一栋一栋当场建的时候不拦（FortBuild.cs），别处照旧算问题。</summary>
        public readonly List<string> Missing = new List<string>();
        void Lacks(string what) { Problems.Add(what); Missing.Add(what); }
        public int Buildings, Walls, Facilities, Energy, Workshops, VehicleWorkshops, Commands, WithLevels, Doors;
        /// <summary>空中堡垒（ARC-R398、R405）：浮空组件几件、浮空组几个、会浮在空中的零件几件。</summary>
        public int Floats, FloatGroups, FloatingParts;   // WithLevels：挂了内部关卡的建筑（ARC-R203）
        /// <summary>每件零件属于第几个浮空组（不浮空是 -1）；蓝图有问题、没定型成时是 null。编辑器用它画“升起来的样子”（VehicleEditor.Lifted）。</summary>
        public int[] LiftGroup;
        /// <summary>每个浮空组浮多高（米）：玩家定的（ARC-R436），没定的是默认的高度。蓝图没定型成时是 null。</summary>
        public float[] LiftHeight;
        public float Supply, Demand;   // 全部完好时的发电与耗电

        /// <summary>
        /// 规矩（ARC-R302“必须有一座能源设施，耗电不能超过发电，先不限制”；ARC-R352 必须有指挥室），再加上对局里放得下所需的几条（Claude 先定，见文档）：
        /// 只能有外墙段、功能设施、攻击组件、门和机关（R301）；攻击组件、门和机关要粘在一栋建筑上（Bake）；不超过 MaxParts 件、离中心 MaxHalf 以内（STN-R126.1：原来的 48 米地块不限了）；
        /// 建筑不超过技术上的顶（Terrain.MaxFortBuildings，玩家实际碰不到，TPL-R25、R26）。
        /// </summary>
        /// <param name="findLevel">
        /// 按名字找建筑挂的内部关卡（内置的或玩家上传的）：给了就查“外墙挂横版、功能设施挂箱庭”（ARC-R14）和关卡在不在；不给（对局开局时）不查——存的时候查过了。
        /// </param>
        /// <param name="zone">
        /// false：编辑器里搭的、存的那一份——原点是堡垒中心，零件离中心 MaxHalf 以内、不低于地面。
        /// true：落在产区里的那一份（ZoneFort，ARC-R314 至 R318）——坐标就是产区里的位置，零件都在产区里（离边 ZoneEdgeMargin 以上）、不碰进攻方落点（WLD-52）；
        /// 每栋按它脚下的地面放（R316），所以不查“不低于零”。
        /// </param>
        public const string NeedsCommandRoom = "a fortress needs a command room";
        public static FortSpec Of(Blueprint bp, MatchRuleSet rules, Func<string, LevelBlueprint> findLevel = null, bool zone = false)
        {
            var s = new FortSpec();
            var f = rules.Pve.Fort;
            if (bp.Parts.Length == 0) { s.Problems.Add("a fortress needs parts"); return s; }
            for (int i = 0; i < bp.Parts.Length; i++)
            {
                var p = bp.Parts[i];
                if (p.Class == PartClass.Vehicle && !Bake.IsAttachment(p)) s.Problems.Add("part " + i + " (" + p.Vehicle.ToString().ToLowerInvariant() + ") cannot go on a fortress: only wall pieces, facilities, doors, attack components and mechanisms");
            }
            if (s.Problems.Count > 0) return s;
            Baked baked;
            try { baked = Bake.Run(bp, new Vec3(0f, 0f, 0f)); }
            catch (ArgumentException e) { s.Problems.Add(e.Message); return s; }
            if (findLevel != null)
            {
                try { Bake.CheckInnerLevels(baked, findLevel); }
                catch (ArgumentException e) { s.Problems.Add(e.Message); }
            }
            foreach (var u in baked.Units) if (u.InnerLevel != null) s.WithLevels++;
            if (zone) ZoneFort.CheckInZone(baked, rules, s.Problems);
            if (!zone && bp.Parts.Length > MaxParts) s.Problems.Add(bp.Parts.Length + " parts; one fortress holds at most " + MaxParts);
            // 每一块都离中心 MaxHalf 以内、不低于地面（对局里整平的是它占的那一块，Terrain.PlaceFortress）
            float half = MaxHalf;
            for (int i = 0; i < baked.Solids.Items.Length && !zone; i++)
            {
                var b = baked.Solids.Items[i];
                if (b.Min.X < -half - 1e-3f || b.Max.X > half + 1e-3f || b.Min.Z < -half - 1e-3f || b.Max.Z > half + 1e-3f) { s.Problems.Add("part " + i + " is too far from the fortress centre (at most " + half.ToString("0") + " m)"); break; }
                if (b.Min.Y < -1e-3f) { s.Problems.Add("part " + i + " goes below the ground"); break; }
            }
            Furnishings.Check(bp, f.Command.WallThick, f.Command.Scale, s.Problems);   // 设施屋里的家具（ARC-R446）
            FortParking.Check(baked, f, s.Problems);   // 载具车间门口的车位、机器人车间门口的展示位，别的零件不能压（TPL-R44、R50）
            s.Buildings = baked.Units.Length;
            s.FloatGroups = baked.LiftGroups; s.LiftGroup = baked.LiftGroup;
            s.LiftHeight = new float[baked.LiftGroups];
            for (int g = 0; g < baked.LiftGroups; g++) s.LiftHeight[g] = baked.LiftHeight[g] > 0f ? baked.LiftHeight[g] : f.FloatHeight;
            // 浮空组件定的高度（ARC-R436、R438）：没定（0），或者 FloatHeightMin 到 FloatHeight 之间、落在 FloatHeightStep 的档上
            for (int i = 0; i < bp.Parts.Length; i++)
            {
                float h = bp.Parts[i].Travel;
                if (!Bake.IsFloat(bp.Parts[i]) || h == 0f) continue;
                if (h < f.FloatHeightMin - 1e-3f || h > f.FloatHeight + 1e-3f || Math.Abs(h / f.FloatHeightStep - (float)Math.Round(h / f.FloatHeightStep)) > 1e-3f)
                { s.Problems.Add("part " + i + " (float component) is set to float at " + h.ToString("0.##") + " m; the height goes from " + f.FloatHeightMin.ToString("0") + " to " + f.FloatHeight.ToString("0") + " m in steps of " + f.FloatHeightStep.ToString("0.##") + " m"); break; }
            }
            for (int i = 0; i < baked.LiftGroup.Length; i++) { if (baked.LiftGroup[i] >= 0) s.FloatingParts++; if (Bake.IsFloat(bp.Parts[i])) s.Floats++; }
            foreach (var p in bp.Parts) if (p.Class == PartClass.Door) s.Doors++;
            if (s.Floats > Terrain.MaxFortFloats) s.Problems.Add(s.Floats + " float components; a fortress holds at most " + Terrain.MaxFortFloats);   // 当场建造放第 33 件时原来会让模拟抛异常（审查 S5）
            if (s.Doors > Terrain.MaxFortDoors) s.Problems.Add(s.Doors + " doors; a fortress holds at most " + Terrain.MaxFortDoors);
            if (s.Buildings > Terrain.MaxFortBuildings) s.Problems.Add(s.Buildings + " buildings; a fortress holds at most " + Terrain.MaxFortBuildings);
            for (int b = 0; b < baked.Units.Length; b++)
            {
                var u = baked.Units[b];
                if (u.Class == PartClass.Wall) s.Walls++; else s.Facilities++;
                if (u.Class == PartClass.Facility && u.Kind == FacilityKind.Energy) { s.Energy++; s.Supply += f.EnergyOutput; }
                if (u.Class == PartClass.Facility && u.Kind == FacilityKind.Workshop) s.Workshops++;
                if (u.Class == PartClass.Facility && u.Kind == FacilityKind.VehicleWorkshop) s.VehicleWorkshops++;
                if (u.IsCommand)
                {
                    s.Commands++;
                    if (u.InnerLevel != null) s.Problems.Add("a command room cannot carry an inner world (it is a room of its own; enemies cannot enter or infiltrate it)");   // ARC-R354
                }
                PowerClass cls; s.Demand += Simulation.BuildingPower(baked, b, rules, out cls) + Simulation.FloatPower(baked, b, rules);
            }
            if (s.Energy == 0) s.Lacks("a fortress needs an energy facility");
            if (s.Commands == 0) s.Lacks(NeedsCommandRoom);   // ARC-R352 堡垒必须有指挥室；旧的没有指挥室的堡垒补建以后才能开局（ARC-R360）
            if (s.Demand > s.Supply + 1e-3f) s.Lacks("needs " + s.Demand.ToString("0") + " power but makes " + s.Supply.ToString("0"));
            s.Valid = s.Problems.Count == 0;
            return s;
        }
    }

    /// <summary>登记过的玩家堡垒（ARC-R303）：房间开局前，服务器和客户端各登记同一份，规则集用 Pve.Fort.Layout = fort:编号 选它。</summary>
    public static class Forts
    {
        public const string RegisteredPrefix = "fort:";
        static readonly Registry<Blueprint> registered = new Registry<Blueprint>();

        /// <summary>登记一座，返回规则集里选它用的名字（fort:编号，编号由内容算出）。不合规矩的报错。</summary>
        public static string Register(Blueprint bp, MatchRuleSet rules)
        {
            var spec = FortSpec.Of(bp, rules);
            if (!spec.Valid) throw new ArgumentException("fortress '" + bp.Name + "' is not valid: " + string.Join("; ", spec.Problems.ToArray()));
            return Put(RegisteredPrefix + bp.ContentId(), bp);
        }

        /// <summary>落在产区里的那一份（ZoneFort，坐标是产区里的位置）：登记的名字是 zone:编号，对局按原样放、不整平（R316）。查的是产区的规矩（FortSpec zone）。</summary>
        public const string ZonePrefix = "zone:";
        public static string RegisterZone(Blueprint bp, MatchRuleSet rules, bool unfinished = false)
        {
            CheckZone(bp, rules, unfinished);
            return Put(ZonePrefix + bp.ContentId(), bp);
        }

        /// <summary>
        /// 对局里当场建的那一座（每放、拆一栋换一座，BuiltFort.Apply）：按这一局的规则集名字登记在一个固定的名字下，换一座就顶掉上一座——登记表里一局只占一份。
        /// 原来按内容编号登记，每放一栋多一份整座的布局，最多 4096 份，长时间运行内存会涨（代码审查 12-17 第三节）。服务器和客户端算出来是同一个名字。
        /// 当场建造只在占领那一局（TPL-R16），一号产区同时只有一局占领，名字不会撞。
        /// </summary>
        public static string RegisterBuilt(Blueprint bp, MatchRuleSet rules, MatchRuleSet zoneRules)
        {
            CheckZone(bp, zoneRules, true);
            // 名字里带上地貌和地形种子：守自己产区的 PvE 也能当场建造（STN-R72），几个产区同时在打的都叫 pve-zone，不带就撞了
            return Put(ZonePrefix + "built:" + rules.Name + ":" + rules.Landform.ToString().ToLowerInvariant() + ":" + rules.TerrainSeed.ToString(System.Globalization.CultureInfo.InvariantCulture), bp);
        }

        /// <summary>产区的规矩（FortSpec zone）。unfinished：对局里一栋一栋当场建到一半的（FortBuild.cs）——只差“还缺东西”的那几条时照样过。</summary>
        static void CheckZone(Blueprint bp, MatchRuleSet rules, bool unfinished)
        {
            var spec = FortSpec.Of(bp, rules, null, true);
            if (unfinished ? spec.Problems.Count > spec.Missing.Count : !spec.Valid) throw new ArgumentException("the fortress standing in this zone is not valid: " + string.Join("; ", spec.Problems.ToArray()));
        }

        static string Put(string name, Blueprint bp)
        {
            registered.Put(name, Sim.Blueprint.Parse(bp.ToText()));   // 存一份自己的：登记以后调用方再改它的那份不影响这里
            return name;
        }
        /// <summary>产区里还没有堡垒（ARC-R320 新产区没有初始堡垒）：规则集用 Pve.Fort.Layout = none。</summary>
        public const string None = "none";
        public static bool IsNone(string layout) { return layout == None; }
        public static bool IsZone(string layout) { return layout != null && layout.StartsWith(ZonePrefix, StringComparison.Ordinal); }

        public static Blueprint Blueprint(string name)
        {
            var found = registered.Find(name);
            if (found != null) return found;
            throw new ArgumentException("fortress '" + name + "' is not registered here (fetch it from the server and register it before joining the room)");
        }
    }
}
