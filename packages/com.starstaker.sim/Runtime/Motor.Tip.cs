// 车会翻：什么时候翻（STN-R96.2、R103、R104；细节设计第二节第 3、4 条）。规则判断，不上真物理（BLD-08）；服务器和客户端预测同一段。
// 没变形的车：坡太陡、台阶太高（这里，走完一步以后查）；被炸、被重击、被撞（Simulation.Tip.cs）。
// 变形以后的车：只在被巨大化的首领的技能击中、被别的载具撞时翻（STN-R103），坡、台阶都不翻；变形本身也不翻（STN-R104）。浮空的车浮着，坡、台阶不管。
using System;

namespace StarStaker.Sim
{
    public static partial class PlayerMotor
    {
        /// <summary>
        /// 往 dir（车头坐标：0 前、1 左、2 后、3 右）翻一次：倒向转 90 度，接着 FlipSec 秒的翻倒（这期间开不了），车速没了。坡、台阶、冲击、撞车都走这里。
        /// 返回这一下是不是“倒地”——从正着翻倒才算；已经倒着又接着翻（站不住连着翻、倒着又被撞）是同一次倒地，不再扣耐久（STN-R107.3“一次完整倒地扣5%”）。
        /// </summary>
        public static bool Tip(ref MotorState s, int dir, MatchRuleSet rules)
        {
            bool fell = s.Lay == Lay.Upright;
            s.Lay = VehicleLays.Next(s.Lay, dir);
            Flip(ref s, rules);
            return fell;
        }

        /// <summary>直接翻正（爬起来、推一把：STN-R107.2“按3下就站起了，不需要重复多次”）：四脚朝天也一下就正，照样有 FlipSec 秒的翻倒补间。</summary>
        public static void Right(ref MotorState s, MatchRuleSet rules) { s.Lay = Lay.Upright; Flip(ref s, rules); }

        static void Flip(ref MotorState s, MatchRuleSet rules)
        {
            s.FlipLeft = (byte)Math.Min(255, Math.Max(1, Ticks(rules.Vehicles.FlipSec, rules.TickHz)));
            s.Speed = 0f;
        }

        /// <summary>这一刻按哪个倒向开（STN-R96.3“翻了以后照样能开”）：正着的、不是蓝图搭的载具就是单位自己的。</summary>
        public static VehicleLay LayNow(UnitDef def, in MotorState s) { return def.Lays != null ? def.Lays[(int)s.Lay] : null; }
        /// <summary>这一刻对地形的走法：翻倒的车按这个倒向的那一份；正着的就是单位自己的（逐项相同）。</summary>
        public static Terrain.Mobility MobilityNow(UnitDef def, in MotorState s) { return def.Lays != null && s.Lay != Lay.Upright ? def.Lays[(int)s.Lay].Mobility : def.Mobility; }
        /// <summary>离正着差几次翻：正着 0，侧着、车头车尾着地 1，四脚朝天 2。爬起来、推一把、靠变形撑起来都只往差得少的那边翻。</summary>
        public static int Rank(Lay l) { return l == Lay.Upright ? 0 : l == Lay.Upside ? 2 : 1; }

        /// <summary>
        /// 走完一步：该翻就往那边翻（正在翻的、在空中的不查）。这一下是倒地（从正着翻倒，要扣耐久）返回真；倒着接着翻返回假（Tip）。
        /// 坡（没变形的车）：站在地面（高度场）上时，车头坐标的四个方向各量 TipProbe 米远的地面高差，往下坡的正切比那个方向的倾翻余量大就往那边倒
        /// （宽、矮的难翻，窄、高的容易翻）。重心在支撑范围外面（余量小于 0，比如车头着地站不稳）：平地上也往那边倒，连着翻到站得住为止。
        /// 变形以后的车（STN-R103）：坡、台阶都不翻；只有重心出了支撑范围、而且往那边翻是离正着更近（靠变形把自己撑起来，STN-R96.3）才翻。
        /// 台阶（没变形的车）：前后、左右两对支撑边上各量地面，连成一条线；重心下面的地面比这条线低出“迈得上去的台阶 + 两边距离 × 爬得上的坡度 ÷ 4”以上
        /// （开出台阶边、一侧悬空；平整的坡、坡顶坡底的转折都在这条线附近，不算）：往那一对里低的那一边倒。迎面撞上太高的台阶只是停住（地形挡着），不翻。
        /// （不能拿车底的高度比：车底取的是车身圆柱下面最高的那一点，在坡上重心下面总是“悬空”的。）浮空的车浮着，坡、台阶都不管。
        /// </summary>
        static bool TipCheck(ref MotorState s, Terrain terrain, UnitDef def, MatchRuleSet rules)
        {
            var mob = MobilityNow(def, s);
            if (def.Lays == null || mob.Hover || s.FlipLeft > 0 || s.VelY != 0f) return false;
            var lay = def.Lays[(int)s.Lay]; var vr = rules.Vehicles;
            bool plain = def.Form == 0;
            int worst = -1; float most = 0f;
            float here = terrain.FieldHeight(s.Pos.X, s.Pos.Z);
            bool field = plain && terrain.Ground(s.Room, s.Pos.X, s.Pos.Z, TipFoot, s.Y) <= here + GroundEps;   // 脚下是地面（高度场），不是方块、掩体：才量坡
            for (int d = 0; d < 4; d++)
            {
                if (!plain && Rank(VehicleLays.Next(s.Lay, d)) >= Rank(s.Lay)) continue;
                Vec2 p = s.Pos + VehicleLays.World(s.Facing, d) * vr.TipProbe;
                float tan = field ? (here - terrain.FieldHeight(p.X, p.Z)) / vr.TipProbe : 0f;
                float over = tan - lay.Margin[d];
                if (over > most) { most = over; worst = d; }
            }
            if (worst < 0 && plain)
            {
                Vec2 com = s.Pos + new Vec2(lay.Com.X, lay.Com.Z).Turned(s.Facing);
                float under = terrain.Ground(s.Room, com.X, com.Z, TipFoot, s.Y), sag = 0f;
                for (int a = 0; a < 2; a++)
                {
                    int b = a + 2;
                    float ra = Math.Max(0f, lay.Reach[a]), rb = Math.Max(0f, lay.Reach[b]), span = ra + rb;
                    if (span < 1e-3f) continue;
                    Vec2 ea = s.Pos + VehicleLays.World(s.Facing, a) * ra, eb = s.Pos + VehicleLays.World(s.Facing, b) * rb;
                    float ga = terrain.Ground(s.Room, ea.X, ea.Z, TipFoot, s.Y), gb = terrain.Ground(s.Room, eb.X, eb.Z, TipFoot, s.Y);
                    float along = Vec3.Dot(lay.Com, VehicleLays.Dirs[a]);
                    float line = gb + (ga - gb) * Math.Max(0f, Math.Min(1f, (along + rb) / span));
                    float allow = mob.StepUp + span * mob.MaxSlope * 0.25f;
                    if (line - under - allow > sag) { sag = line - under - allow; worst = ga < gb ? a : b; }
                }
            }
            if (worst < 0) return false;
            return Tip(ref s, worst, rules);
        }

        /// <summary>
        /// 变形以后翻倒了（这时不开，方向键只管爬起来）：按几下方向键往那边爬起来（STN-R102.3“摔倒之后再爬起需要用户按几下方向键，往对应方向爬起来”）。
        /// 同一个方向按下 GetUpTaps 次（松开再按算一下；换了方向从头数）就站正——四脚朝天也一次站正（STN-R107.2“按3下就站起了”）；
        /// 按的方向要是往正着那边（往那边翻离正着更近），越爬越倒的方向不算。不扣耐久。
        /// 方向相对车头：前后左右。返回爬了没有。
        /// </summary>
        static bool GetUp(ref MotorState s, InputCmd c, UnitDef def, MatchRuleSet rules)
        {
            if (def.Lays == null || def.Form == 0 || s.Lay == Lay.Upright || s.FlipLeft > 0) { s.UpTaps = 0; s.UpStick = NoStick; return false; }
            float x = c.MoveX / 127f, z = c.MoveZ / 127f;
            byte now = Math.Max(Math.Abs(x), Math.Abs(z)) < 0.5f ? NoStick : Math.Abs(z) >= Math.Abs(x) ? (byte)(z > 0f ? 0 : 2) : (byte)(x < 0f ? 1 : 3);
            bool pressed = now != NoStick && now != s.UpStick;
            s.UpStick = now;
            if (!pressed) return false;
            if (now != s.UpDir) { s.UpDir = now; s.UpTaps = 0; }
            if (Rank(VehicleLays.Next(s.Lay, now)) >= Rank(s.Lay)) { s.UpTaps = 0; return false; }
            if (++s.UpTaps < rules.Vehicles.GetUpTaps) return false;
            s.UpTaps = 0;
            Right(ref s, rules);
            return true;
        }
        const byte NoStick = 255;

        const float TipFoot = 0.1f;   // 量一点的地面时用多大的脚（米）
    }
}
