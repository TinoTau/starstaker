// 产区里现场拼、还没粘在地上的建筑（STN-R126.2“在建筑完工之前并不粘在地上，允许玩家抬起整体进行调整角度和位置……作为一个占位物体存在，
// 所有玩家离开产区时消失，材料返还归地主”、R126.3 第 10、11 条）。它不在模拟里：不挡人、不供电、不能进，只是房间记着的一份零件、摆在哪、每一件是谁付的素材。
// 拼的规矩是拼装台那一份草稿（AssemblyDraft），这里管的是：抬起来（中心挪到正中、跟着抬的人走、转）、放下（转角并进零件里）、一步拼装该向谁收、退给谁。
// 房间怎么用它（谁能拼、一座一个人、发给在场的人、粘到地上）在 Net/ArenaHost.Loose.cs；粘的时候冲不冲突、合不合规是 ZoneFort.Place，和摆存好的蓝图同一段。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed class LooseFort
    {
        public const float CarryReach = 16f;   // 抬着的时候，它的边最远离人多少米（占位；和拼的时候手最远伸多远一样）
        public const int MaxInZone = 16;       // 一个产区里同时最多几座没粘地的（占位：只是不让房间发太多东西，不是玩法限制）

        public readonly int Id;
        public readonly AssemblyDraft Draft = new AssemblyDraft(AssemblyKind.Fort);
        /// <summary>每一件是谁付的素材（玩家的身份；和 Draft.Parts 一一对应）：拿下来退给他（STN-R126.3 第 10 条）。</summary>
        public readonly List<string> Payers = new List<string>();
        /// <summary>拼的东西的原点在产区的哪里：总在 1 米的格子上（FortRules.PlaceSnap），所以粘下去时 ZoneFort.Moved 不会再挪它。Top：那里的地面多高。</summary>
        public Vec2 Centre; public float Top;
        /// <summary>抬着的时候转了多少度（5 度一档，ARC-R412）；放下时并进零件里，平时是 0。</summary>
        public float Yaw;
        /// <summary>谁在拼它、抬它（连接编号；-1 没人）：一座同时只能一个人用。Carried：是抬着。</summary>
        public int User = -1; public bool Carried;
        Vec2 offset, home;   // 抬着的时候：原点离人多远；抬起来以前在哪（抬的人走了就放回这里）

        public LooseFort(int id) { Id = id; }

        /// <summary>这一回拼的时候它最大到过多大：拆小了、清空了，站在外圈的人也不算走开（不然撤销都来不及）。没人用时是 0。</summary>
        public float Room;
        /// <summary>拼它的那一块地：半边长跟着它的大小走，绕着大房子走不算走开。</summary>
        public AssemblySpot Spot { get { return SpotAt(Centre, Top, Draft.Parts, Room); } }
        /// <summary>一座占的那一块地（客户端也用它：谁在旁边、最远抬到哪）：至少随地拼那么大，跟着零件伸到多远走。</summary>
        public static AssemblySpot SpotAt(Vec2 centre, float top, List<BlueprintPart> parts, float room = 0f) { return new AssemblySpot { Centre = centre, Top = top, Half = Math.Max(Math.Max(AssemblyPad.FieldHalf, room), ZoneFort.Reach(parts)), Lab = false }; }
        /// <summary>抬着的时候想让它离人 off：半边长 half 的一座，太远就停在够得着的最远处。</summary>
        public static Vec2 Within(Vec2 off, float half) { float most = half + CarryReach, len = off.Len; return len > most ? off * (most / len) : off; }

        public static float Snap(float v, MatchRuleSet rules) { float g = rules.Pve.Fort.PlaceSnap; return g > 0f ? (float)Math.Round(v / g) * g : v; }

        /// <summary>原点放到 (x, z)：吸到格子上、不出产区。挪了返回 true。</summary>
        public bool MoveTo(float x, float z, MatchRuleSet rules, Terrain t)
        {
            float a = rules.ArenaSize;
            var c = new Vec2(Snap(Math.Max(0f, Math.Min(a, x)), rules), Snap(Math.Max(0f, Math.Min(a, z)), rules));
            if (c.X == Centre.X && c.Z == Centre.Z) return false;
            Centre = c; Top = t.FieldHeight(c.X, c.Z);
            return true;
        }

        /// <summary>抬起来：原点先挪到它的正中（零件在产区里的位置不变），转的时候才绕着自己转；之后跟着站在 person 的人走。</summary>
        public void Lift(Vec2 person, MatchRuleSet rules, Terrain t)
        {
            var shift = Draft.Recentre(rules.Pve.Fort.PlaceSnap);
            MoveTo(Centre.X + shift.X, Centre.Z + shift.Z, rules, t);
            Carried = true; Yaw = 0f; home = Centre; offset = Centre - person;
        }

        /// <summary>抬着的人把它挪到离自己 off 的地方、转成 yaw 度（吸到 5 度一档）。太远就停在够得着的最远处。</summary>
        public void Aim(Vec2 off, float yaw)
        {
            offset = Within(off, Spot.Half);
            Yaw = Angles.WrapDeg((float)Math.Round(yaw / VehicleEditor.FineStep) * VehicleEditor.FineStep);
        }

        /// <summary>抬着的人走到了 person：它跟着走。挪了返回 true。</summary>
        public bool Follow(Vec2 person, MatchRuleSet rules, Terrain t) { return MoveTo(person.X + offset.X, person.Z + offset.Z, rules, t); }

        /// <summary>放下：转的角度并进零件里。back：放回抬起来以前的位置和角度（抬的人走了、倒下了）。</summary>
        public void Down(bool back, MatchRuleSet rules, Terrain t)
        {
            if (!Carried) return;
            if (back) MoveTo(home.X, home.Z, rules, t); else Draft.Turn(Yaw);
            Carried = false; Yaw = 0f;
        }

        /// <summary>它此刻的样子（抬着的连转的角度一起算上），原点在 Centre：交给 ZoneFort.Place。</summary>
        public Blueprint ToBlueprint()
        {
            var bp = Draft.Editor("zone").ToBlueprint();
            for (int i = 0; i < bp.Parts.Length; i++) bp.Parts[i] = ZoneFort.Turned(bp.Parts[i], Yaw);
            return bp;
        }

        /// <summary>拼它一共付了多少素材（按素材的序号）。</summary>
        public int[] Paid(MatchRuleSet rules) { return PartCost.Sum(Draft.Parts, rules); }

        /// <summary>
        /// 这一步拼装以后每一件算谁付的：was、by 是这一步以前的零件和付的人，now 是以后的，actor 是动手的人。
        /// 原地没动的还算原来那个人的；挪了、改了行程的（同一种零件）也跟着原来的人；多出来的是 actor 付，cost 是他要付多少；
        /// 少了的退给当初付的人（back：谁、多少）。拼上、拿下来、清空、整份换、撤销都走这一段。
        /// </summary>
        public static List<string> Settle(List<BlueprintPart> was, List<string> by, List<BlueprintPart> now, string actor, MatchRuleSet rules, out int[] cost, out Dictionary<string, int[]> back)
        {
            var who = new string[now.Count]; var used = new bool[was.Count];
            for (int pass = 0; pass < 2; pass++)   // 先认原地没动的，再认同一种的
                for (int i = 0; i < now.Count; i++)
                    for (int j = 0; j < was.Count && who[i] == null; j++)
                        if (!used[j] && SameKind(now[i], was[j]) && (pass == 1 || SamePlace(now[i], was[j]))) { used[j] = true; who[i] = by[j]; }
            var extra = new List<BlueprintPart>();
            for (int i = 0; i < now.Count; i++) if (who[i] == null) { who[i] = actor; extra.Add(now[i]); }
            cost = PartCost.Sum(extra, rules);
            var gone = new Dictionary<string, List<BlueprintPart>>();
            for (int j = 0; j < was.Count; j++)
            {
                if (used[j]) continue;
                List<BlueprintPart> l; if (!gone.TryGetValue(by[j], out l)) gone[by[j]] = l = new List<BlueprintPart>();
                l.Add(was[j]);
            }
            back = new Dictionary<string, int[]>();
            foreach (var kv in gone) back[kv.Key] = PartCost.Sum(kv.Value, rules);
            return new List<string>(who);
        }
        static bool SameKind(BlueprintPart a, BlueprintPart b) { return a.Class == b.Class && a.Kind == b.Kind && a.Vehicle == b.Vehicle; }
        static bool SamePlace(BlueprintPart a, BlueprintPart b) { return a.Pos.X == b.Pos.X && a.Pos.Y == b.Pos.Y && a.Pos.Z == b.Pos.Z && a.Yaw == b.Yaw && a.Pitch == b.Pitch && a.Roll == b.Roll; }
    }
}
