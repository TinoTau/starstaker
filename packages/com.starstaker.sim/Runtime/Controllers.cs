// AI 作为“虚拟玩家”（TDD-05 A6）：只通过 WorldView 感知（受视野限制），只通过 ICommandSink 行动。
// 三层：指挥（BotCommander）、小队（预留接口）、个体（BotIndividual）。难度参数是数据。
using System;

namespace StarStaker.Sim
{
    /// <summary>某个阵营眼中的世界。看不见的敌人取不到（GDD-01-R013.1）。</summary>
    public sealed class WorldView
    {
        readonly Simulation s;
        public readonly int Faction;
        public WorldView(Simulation sim, int faction) { s = sim; Faction = faction; }
        public int Tick { get { return s.Tick; } }
        public int TickHz { get { return s.Rules.TickHz; } }
        public int EntityCount { get { return s.Count; } }
        public Terrain Terrain { get { return s.Terrain; } }
        public MatchRuleSet Rules { get { return s.Rules; } }
        public bool CanSee(int e) { return (uint)e < (uint)s.Count && s.Vis[Faction][e]; }
        public bool TryGet(int e, out Entity copy)
        {
            if (!CanSee(e)) { copy = default(Entity); return false; }
            copy = s.E[e]; return true;
        }
        public int NearestVisibleHostile(Vec2 p, float range) { return s.NearestHostile(p, range, Faction, Faction); }
        public int PodCharges { get { return Faction < s.Pods.Length ? s.Pods[Faction].Charges : 0; } }
        public int PodUnitsRemaining { get { return Faction < s.Pods.Length ? s.Pods[Faction].Remaining : 0; } }
        public Vec2 SpawnOf(int faction) { return s.Rules.Factions[faction].Spawn; }
        public Vec2 Rally { get { return s.Rally[Faction]; } }
        /// <summary>没有目标时去哪里找：有运兵舱的玩法是集合点，否则是场地中心。</summary>
        public Vec2 Roam { get { return s.Rules.Factions[Faction].HasPods ? s.Rally[Faction] : new Vec2(s.Rules.ArenaSize * 0.5f, s.Rules.ArenaSize * 0.5f); } }
    }

    public interface IController { void Think(WorldView view, ICommandSink sink); }

    /// <summary>小队层预留：把若干个体编组并分配目标。P0b 不实现。</summary>
    public interface ISquadPlanner { void Plan(WorldView view, ICommandSink sink); }

    public sealed class BotDifficulty
    {
        public int ReactionTicks = 6;       // 占位：反应时间
        public float DodgeBelowShield = 0.4f; // 占位
        public float AimErrorRad = 0.05f;   // 占位
    }

    /// <summary>个体层：操作一个玩家角色。</summary>
    public sealed class BotIndividual : IController
    {
        readonly int entity;
        readonly BotDifficulty diff;
        readonly Rng rng;
        int target = -1;
        uint seq = 1;
        Vec2 roam;

        public BotIndividual(int entity, BotDifficulty diff, int seed) { this.entity = entity; this.diff = diff; rng = new Rng(seed); }

        public void Think(WorldView v, ICommandSink sink)
        {
            Entity me;
            if (!v.TryGet(entity, out me) || !me.Alive) return;
            var def = v.Rules.Units[me.Unit];
            var w = v.Rules.Weapons[def.Weapon];
            if ((v.Tick + entity) % diff.ReactionTicks == 0) target = v.NearestVisibleHostile(me.Pos, def.SightRange);

            Vec2 move = new Vec2(0, 0);
            float aim = me.Facing;
            byte buttons = 0;
            float lunge = 0f;
            Entity t;
            if (target >= 0 && v.TryGet(target, out t) && t.Alive)
            {
                Vec2 to = t.Pos - me.Pos;
                float d = to.Len;
                aim = (float)Math.Atan2(to.Z, to.X) + rng.Range(-diff.AimErrorRad, diff.AimErrorRad);
                bool los = v.Terrain.Los(me.Pos, t.Pos);
                if (d > w.Range * 0.8f || !los) move = to.Normalized;
                else if (w.ProjectileSpeed > 0f && d < w.Range * 0.4f) move = to.Normalized * -1f;
                bool canLunge = w.LungeMax > 0f && me.LungeCd == 0;
                if (d <= w.Range + (canLunge ? w.LungeMax : 0.5f) && los)
                {
                    buttons |= (w.HeatMax > 0 && me.Heat >= w.HeatMax) || (w.HeatMax == 0 && rng.Next01() < 0.25f) ? InputCmd.Heavy : InputCmd.Light;
                    if (canLunge) { lunge = Math.Min(w.LungeMax, d - w.Range * 0.6f); if (lunge < 0.05f) lunge = 0f; }
                }
                if (me.Shield < def.MaxShield * diff.DodgeBelowShield && me.DodgeCd == 0) buttons |= InputCmd.Dodge;
            }
            else
            {
                target = -1;
                if (roam.LenSq == 0 || Vec2.DistSq(me.Pos, roam) < 16f || v.Tick % (v.TickHz * 8) == 0)
                {
                    // 没有目标时朝集合点附近游走
                    Vec2 c = v.Roam;
                    roam = new Vec2(c.X + rng.Range(-12f, 12f), c.Z + rng.Range(-12f, 12f));
                }
                move = (roam - me.Pos).Normalized;
                aim = (float)Math.Atan2(move.Z, move.X);
            }
            sink.SubmitInput(entity, InputCmd.From(move, aim, buttons, lunge), seq++, 0, -1f);
        }
    }

    /// <summary>指挥层：投放运兵舱并给全体机器人下达集合点。</summary>
    public sealed class BotCommander : IController
    {
        readonly int anchorEntity; // 以哪个己方角色为投放参照
        readonly Vec2 objective;
        public BotCommander(int anchorEntity, Vec2 objective) { this.anchorEntity = anchorEntity; this.objective = objective; }

        public void Think(WorldView v, ICommandSink sink)
        {
            if (v.Tick % v.TickHz != 0) return; // 每秒决策一次
            Entity a;
            if (v.PodCharges > 0 && v.PodUnitsRemaining > 0 && v.TryGet(anchorEntity, out a) && a.Alive)
                sink.SubmitDeployPod(v.Faction, a.Pos, objective);
            if (v.Tick % (v.TickHz * 15) == 0)
                sink.SubmitRobotOrder(v.Faction, -1, RobotOrderKind.Move, objective, objective, -1);
        }
    }
}
