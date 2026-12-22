// 载具搭建（ARC-R227，用户 2026-12-13 17:40：“开始实现载具搭建吧”）第一段 V1a：载具的蓝图、验证、由零件算出的性能。
//
// 依据：
//   BLD-01 四种移动方式（轮子、步足、履带、浮空）就是移动组件；BLD-03 自由拼贴；BLD-05 堡垒、机器人、载具同一套搭建；
//   BLD-08 搭建时自由、运行时定型——战斗里载具按验证算出来的性能整体行动；
//   P6（提案，随 BLD-08 成立）：零件要连成一体；必须有驾驶座和至少一种移动组件；重量与移动组件的承载相符；载具按尺寸分大中小；
//   ARC-R27、R34：载具用方块体（定型出来的一组长方体跟着载具一起动）；对地形用简化的底盘外形；
//   WLD-59：载具不能直接通行水面与落差，装什么移动组件由玩家自己决定（“移动组件”的规则待设计——这里的能力都是占位）。
//
// 所有数值都是占位（ARC-R183 第 6 条：Claude 先定占位），写在规则集的 VehicleRules 里，可以用 --set 改。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>载具的占位数值（规则集里一份）。下标按 VehicleKind：Body、Seat、Wheel、Leg、Track、Hover、Hinge、Slider、Cannon、Laser、Saw、Cage、Rocket、Fan、Swing、Core。</summary>
    public sealed class VehicleRules
    {
        /// <summary>每立方米多重（吨，占位）：车身、驾驶座、四种移动组件。</summary>
        public float[] Density = { 0.6f, 0.5f, 0.8f, 1.0f, 1.2f, 0.7f, 0.8f, 0.8f, 1.0f, 0.8f, 1.0f, 0.5f, 0.7f, 0.6f, 0.8f, 0.8f };
        /// <summary>每个移动组件能托多重（吨，占位）。车身、驾驶座不托。</summary>
        public float[] Capacity = { 0f, 0f, 1.5f, 2.5f, 6f, 2f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f };
        /// <summary>空载的速度（米每秒，占位）：轮子快、履带慢、步足最慢、浮空器中等。按载重往下降，满载时只剩 1 - LoadSlowdown。</summary>
        public float[] Speed = { 0f, 0f, 12f, 4f, 7f, 9f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f };
        public float LoadSlowdown = 0.4f;
        /// <summary>
        /// 每件零件开着车时耗多少电（占位，和堡垒建筑的耗电同一个单位：外墙炮台 15、车间 40、一座能源设施发 100）。
        /// ARC-R275（用户 2026-12-13 21:23）：“只有不会动的零件不耗电，所有会动的机关，移动组件都耗电”；只在有人开着时耗（ARC-R276）——车身、驾驶座不耗；攻击组件会转着瞄准、锯齿会转，算会动的。
        /// </summary>
        public float[] Power = { 0f, 0f, 2f, 4f, 3f, 5f, 2f, 2f, 3f, 4f, 2f, 2f, 3f, 3f, 2f, 1f };
        /// <summary>爬得上去的最大坡度（高差 ÷ 水平距离，占位）：轮子最差、履带好、步足最好。浮空器贴着地面浮着，坡度、水都不管（照飞行单位的规则，FlyHeight）。</summary>
        public float[] MaxSlope = { 0f, 0f, 0.6f, 1.4f, 1.0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f };
        /// <summary>迈得上去的台阶有多高（米，占位）。</summary>
        public float[] StepHeight = { 0f, 0f, 0.3f, 1.2f, 0.6f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f };
        /// <summary>
        /// 浮空的载具离地（或水面）多高（米，占位）：越大飞得越高（ARC-R244，用户 2026-12-13 18:45：“载具越大飞得越高，小的是贴地飞行，大的是空中堡垒的感觉”）。
        /// 最长的一边不超过 SmallSize 的贴地飞，离地 HoverHeight；再长每多一米升高 HoverRisePerMeter（最长 16 米的离地约 18.6 米）。
        /// </summary>
        public float HoverHeight = 0.6f, HoverRisePerMeter = 1.5f;
        /// <summary>
        /// 车头会转（STN-R96.1“先做车头会转”、STN-R100 确认的数值，都是占位）：下标按 VehicleKind，只有四种移动组件有数。
        /// TurnDegPerSec 最快每秒转多少度；Accel 加速（米每秒²）；Coast 松手（或反着推）时减速多快；TurnInPlace 车速为 0 时能不能原地转（轮子不能，像汽车）。
        /// 轮子的转向随车速变：车速到最高车速的 WheelFullTurnAt 倍时转得最快，越慢转得越慢，停着转不动。倒车最高是前进的 ReverseMul 倍。
        /// </summary>
        public float[] TurnDegPerSec = { 0f, 0f, 90f, 120f, 100f, 140f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f };
        public float[] Accel = { 0f, 0f, 6f, 8f, 4f, 5f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f };
        public float[] Coast = { 0f, 0f, 8f, 12f, 10f, 3f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f };
        public bool[] TurnInPlace = { false, false, false, true, true, true, false, false, false, false, false, false, false, false, false, false };
        public float WheelFullTurnAt = 0.5f, ReverseMul = 0.5f;
        /// <summary>变形以后翻倒了：同一个方向按几下方向键爬起来一次（STN-R102.3，占位）；推一把：车旁多远以内（米，从车身外沿算）、推多久（秒）推动一次（STN-R96 细节设计、STN-R99.2）。</summary>
        public int GetUpTaps = 3; public float PushReach = 2f, PushSec = 1f;
        /// <summary>装了核心、没人开的车翻倒了：等这么多秒自己起身（STN-R110.5“车形机器人和土著司机翻了以后需要等1.5秒起身”；CarBots.cs）。</summary>
        public float SelfRightSec = 1.5f;
        /// <summary>
        /// 车会翻（STN-R96、R103、R104，都是占位）：翻倒那一下几秒（FlipSec，这期间开不了）、掉最大耐久的几成（FlipDamage）；
        /// 冲击：挨的那一下的硬直秒数（重击、爆炸的冲击，CMB-16）× ImpactPerStaggerSec ÷ 车重（吨），大过那个方向的倾翻余量就往被推的那边倒；
        /// 撞车：两辆敌对的车碰上时迎面的相对车速（米每秒）× 对方车重 × RamPerSpeed ÷ 自己车重，同样比倾翻余量；相对车速不到 RamMinSpeed 不算撞。
        /// 坡度按车头坐标的四个方向各量 TipProbe 米远的高差。
        /// </summary>
        public float FlipSec = 0.6f, FlipDamage = 0.05f, ImpactPerStaggerSec = 8f, RamPerSpeed = 0.3f, RamMinSpeed = 3f, TipProbe = 1f;
        /// <summary>运动机构多快（ARC-R270 变形靠机构自己动过去）：转动关节每秒转多少度、伸缩每秒伸多少米（占位）。</summary>
        public float HingeDegPerSec = 90f, SliderPerSec = 1f;
        /// <summary>
        /// 来回摆的机构（ARC-R260“纵向和横向摆动”，ARC-R287 照建议先做它：锯齿可以一直来回挥）：开着车、有电时一直摆，绕它自己的 z 轴从 -Travel 到 +Travel 来回，
        /// 一个来回 SwingPeriodSec 秒（正弦）。停着的车、断了电的不摆（停在中间）。不参与变形：两种形态都按摆在中间时定型。
        /// </summary>
        public float SwingPeriodSec = 1.2f;
        /// <summary>载具的尺寸分大中小（旧档 GDD-08）：车身最长的一边不超过这么长算小、中；超过 MaxSize 不允许（米，占位）。</summary>
        public float SmallSize = 4f, MediumSize = 8f, MaxSize = 16f;
        /// <summary>载具的耐久（护盾）按重量算：每吨多少（占位）。</summary>
        public float ShieldPerTon = 120f;
        // ---- 对局里造载具（ARC-R250 至 R258） ----
        /// <summary>组装要几秒（TPL-R32“载具和机器人的摆放时间都是固定5秒”；原来是 ARC-R258 的 10 秒）。</summary>
        public float BuildSec = 5f;
        /// <summary>一局里最多同时有几辆造出来的载具（实体的位置是开局时留好的；ARC-R254 说不限数量、只受代价约束，这是实现的上限，占位）。</summary>
        public int BuildSlots = 16;
        /// <summary>一局里最多有多少种不同的载具蓝图（每种在这一局的单位表里占一两格，还要发给每个人；占位）。</summary>
        public int MaxDesigns = 32;
        /// <summary>
        /// 每个零件花哪种素材、花几份（PvE，ARC-R251、R256“PVE里消耗的素材都用占位数字”；下标按 VehicleKind，素材是 MatchRuleSet.Materials 的序号）。
        /// PvP 不花（ARC-R257）。BuildCostScale 乘在份数上（0：不花，给测试用）。
        /// </summary>
        /// 造车不看 CostMaterial（TPL-R32：载具收普通素材，外加一根稀有素材做的操纵杆——CostPartMaterial、CostStick*）；CostMaterial 只剩堡垒上的浮空组件等在用（PartCost.Of）。
        public int[] CostMaterial = { 1, 6, 2, 3, 4, 7, 2, 2, 3, 7, 2, 1, 7, 2, 2, MatchRuleSet.MatCore };
        public int[] CostCount = { 1, 1, 1, 1, 2, 1, 1, 1, 2, 2, 1, 1, 1, 1, 1, 1 };
        public float BuildCostScale = 1f;
        /// <summary>TPL-R32“兑换载具和机器人都是普通素材加稀有素材制造的操纵杆和机器人核心”：载具的每个零件收普通素材（份数照 CostCount），每辆另收一根操纵杆——稀有素材 CostStickCount 份（占位）。</summary>
        public int CostPartMaterial = MatchRuleSet.MatHide, CostStickMaterial = MatchRuleSet.MatHeart, CostStickCount = 1;
        /// <summary>零件有几种（VehicleKind）：上面按种类的数组都这么长。</summary>
        public const int KindCount = 16;
        // ---- 攻击组件（ARC-R264、R268、R269、R271；数值都是占位，伤害不高：用户 2026-12-13 20:31“伤害不用很高，让用户体验到边开边打就可以了”） ----
        /// <summary>
        /// 按住攻击键时，火炮、激光炮、铁笼各自瞄准、轮流开火（ARC-R269“开火时所有组件各自瞄准轮流开火”）：每隔 ArmTurnSec 轮到下一件；
        /// 轮到的那件还在装弹、冷却（ARC-R271，冷却时间是它武器的 CooldownSec）或者射程里没有目标，就让给再下一件。
        /// </summary>
        public float ArmTurnSec = 0.25f;
        /// <summary>锯齿（ARC-R269“锯齿可以随着运动机构摆动，碰到就伤害”）：碰着的敌人每隔它武器的 CooldownSec 扣一次；碰得着是锯齿的外包盒往外再算 SawReach 米。</summary>
        public float SawReach = 0.2f;
        /// <summary>
        /// 锯齿是变形以后打首领小队的手段（ARC-R285，用户 2026-12-13 22:38：“把变形后的载具作为对抗boss小队的手段，达到环太平洋式的战斗效果……近战的锯齿攻击力应该被大幅强化，鼓励玩家开载具，变形以后应战boss”）：
        /// 变形以后（形态 1）每下乘 SawTransformedMul（选了“只在变形以后”“10 倍”）；不管变没变形都按载具大小再乘 SawSizeMul（小、中、大，选了 1、1.5、2.5）。
        /// </summary>
        public float SawTransformedMul = 10f;
        public float[] SawSizeMul = { 1f, 1.5f, 2.5f };
        /// <summary>变形以后火炮、激光炮打首领乘这么多（ARC-R293，用户 2026-12-13 23:33：“载具变形后的远程攻击也可以适当提高对boss的伤害”；“适当”取 3 倍，占位）。只对首领，不对别的。</summary>
        public float RangedBossMul = 3f;
        /// <summary>
        /// 铁笼（ARC-R268“需要一个前摇，有判定范围，套住了才算抓住”）：CageReach 米以内的能源动物才会扔；扔出去要 CageWindupSec 秒才落地，
        /// 落点按动物此刻跑的方向往前算这么久；落下来时动物的中心在落点 CageCatchRadius 米以内才算套住。扔完一次冷却 CageCooldownSec 秒。
        /// </summary>
        public float CageReach = 8f, CageWindupSec = 0.8f, CageCatchRadius = 1.5f, CageCooldownSec = 4f;
        /// <summary>
        /// 火箭（ARC-R266；ARC-R282 用户 2026-12-13 22:22：“火箭应该是一个能转向的推进装置……把火箭作为一个冲刺道具来使用，而不看具体安装位置和方向”）：
        /// 地面载具：没变形时（形态 0）按跳跃键是火箭跳（ARC-R283），变形以后（形态 1）按闪避键是火箭冲刺（R266）。浮空载具（这一种形态浮空）：按闪避键是空中冲刺（ARC-R284）。
        /// 冲刺朝玩家推的方向（没推就朝车头）。两样共用一个冷却 RocketCooldownSec。火箭跳、空中冲刺撞到空中的单位扣一下（ARC-R284，伤害同 StompDamage）。
        /// 起跳速度要够撞到天上飞的（土著飞行单位离地 10 米）：三支跳到约 8 米高，加上车身够得着（占位）。
        /// 冲多快、冲多久、跳多高随火箭的支数变，不是线性的，三支到顶（ARC-R281）：下标是支数减一。
        /// </summary>
        public float[] RocketDashSpeed = { 12f, 15f, 17f }, RocketDashSec = { 0.25f, 0.32f, 0.38f }, RocketJumpSpeed = { 14f, 17.5f, 20f };
        public float RocketCooldownSec = 4f;
        /// <summary>火箭跳落下来砸到的、火箭跳和空中冲刺撞到的空中敌人扣多少（ARC-R283“具体伤害需要参考载具尺寸”、R284）：按载具的大小 Small、Medium、Large（占位）。</summary>
        public float[] StompDamage = { 20f, 40f, 80f };
        /// <summary>砸得到的范围：车的半径加上对方的半径，再往外算这么多米（身体互相挤开后正好隔着两个半径，同碾压的 CarCrushReach 一个道理）。</summary>
        public float StompReach = 0.5f;
        /// <summary>离地面超过这么高的单位算“空中的单位”（ARC-R284）；会飞的单位（UnitDef.FlyHeight 大于 0）总算。</summary>
        public float AirborneAbove = 1.5f;
        /// <summary>
        /// 风扇（ARC-R267“可以吹开附近的东西，避免小怪阻挡通行，也可以吹开远程弹丸，避免载具受到远程伤害”）：开着车时一直吹，朝它自己的 +x 吹；
        /// 前面 FanReach 米、和吹的方向夹角不超过 FanHalfAngleDeg 度以内的小怪每秒被推开 FanPushSpeed 米，敌方的弹丸被吹得改朝吹的方向飞。
        /// </summary>
        public float FanReach = 6f, FanHalfAngleDeg = 45f, FanPushSpeed = 5f;
        /// <summary>移动组件的底面离最低的那个底面不超过这么多就算贴地（米，占位；ARC-R232）。</summary>
        public float GroundContact = 0.05f;
    }

    public enum VehicleSize : byte { Small = 0, Medium = 1, Large = 2 }

    /// <summary>
    /// 一辆载具的蓝图定型以后的样子与性能（BLD-08）。由蓝图和规则集的 VehicleRules 算出来，服务器与客户端逐位相同。
    /// 零件的位置都是相对蓝图原点的；原点在车底的地面上（零件的 Y 从 0 往上）。
    /// </summary>
    public sealed class VehicleSpec
    {
        public Blueprint Blueprint; public Baked Baked;
        public float Mass, Load;            // 总重（吨）、载重比（重量 ÷ 承载，0 到 1）
        public VehicleKind Move;            // 走法（ARC-R232、R236）：有浮空器就浮空；否则按贴地的那一种移动组件走，几种一样低时按慢的
        public int[] MoveCount = new int[VehicleRules.KindCount];
        public bool[] Contact;              // 每个零件（按 Blueprint.Parts 的下标）是不是在干活的移动组件：客户端让它动起来（R232：“至少从外部能看到这个贴地组件在动”）
        public readonly List<VehicleKind> Dash = new List<VehicleKind>();   // 驾驶舱里摆哪几种仪表盘（ARC-R234：装了几种移动组件就组合几种），按 Wheel、Leg、Track、Hover 的先后
        public float Speed, MaxSlope, StepHeight, HoverHeight;
        public bool Hover;                  // 浮空：坡度、水面都不管
        public VehicleSize Size;
        /// <summary>
        /// 装了驾驶座（有人开）、装了机器人核心（没人开时听 RTS 指令，STN-R97.1、R99.3；TPL-R15“几何体+移动组件+机器人核心＝机器人”）。
        /// 都是载具（停车场、占车位、不占机器人名额，STN-R111）；只装核心的是没人能开、只听指令的无人车（Unmanned）。
        /// </summary>
        public bool HasSeat, HasCore;
        public bool Unmanned { get { return HasCore && !HasSeat; } }
        public float Length;                // 车身最长的一边（米）
        public float Radius, Height;        // 对地形的简化底盘外形（ARC-R34）：一个竖直的圆柱，半径是外包范围的长边的一半，高是外包范围的高
        public Vec3 Seat;                   // 驾驶座的位置（相对原点）
        public float MaxShield;
        public VehicleLay[] Lays;          // 六种倒向下的支撑范围、重心、倾翻余量（按 Lay 的先后，STN-R96；VehicleLay.cs）
        public float Power;                 // 开着时耗多少电（ARC-R274）：每件零件按种类加起来（两种形态零件一样，所以一样多）
        public readonly List<string> Problems = new List<string>();
        public bool Valid { get { return Problems.Count == 0; } }

        /// <summary>
        /// 有运动机构的车有两种形态（ARC-R270：全关、全开）：两种都要合规矩；FormB 是全开时的验证与性能（没有机构为 null）。
        /// Rig 是这辆车的机构（画面、变形都用它算零件位置）。
        /// </summary>
        public VehicleSpec FormB; public VehicleRig Rig; public float TransformSec;

        /// <summary>
        /// 验证并算出性能（P6）。不合规矩的不报错，把原因都列在 Problems 里（编辑器要显示给玩家）；Valid 为假时性能没有意义。
        /// </summary>
        public static VehicleSpec Of(Blueprint bp, VehicleRules r)
        {
            var v = OneForm(bp, r);
            if (bp == null || bp.Parts.Length == 0) return v;
            v.Rig = new VehicleRig(bp);
            if (!v.Rig.HasForms) return v;   // 只有来回摆的机构：一种形态
            v.FormB = OneForm(v.Rig.Pose(1f), r, true);
            v.TransformSec = v.Rig.TransformSec(r);
            foreach (var why in v.FormB.Problems) v.Problems.Add("when transformed: " + why);
            return v;
        }

        /// <summary>一种形态的验证与性能（机构零件只算重量，不托重、不走）。</summary>
        /// <param name="moved">全开的那种形态：伸缩杆伸出去、关节转开以后零件不一定还挨着（伸缩杆自己不变长），连不连成一体按全关时的样子算（机构两头一直算粘着，ARC-R270），这里不再查。</param>
        static VehicleSpec OneForm(Blueprint bp, VehicleRules r, bool moved = false)
        {
            var v = new VehicleSpec { Blueprint = bp };
            if (bp == null || bp.Parts.Length == 0) { v.Problems.Add("a vehicle needs parts"); return v; }
            int seats = 0, cores = 0;
            foreach (var p in bp.Parts)
            {
                if (p.Class != PartClass.Vehicle) { v.Problems.Add("a vehicle is built from vehicle parts only, not " + p.Class + " parts"); return v; }
                if (p.Half.X <= 0f || p.Half.Y <= 0f || p.Half.Z <= 0f) { v.Problems.Add("every part needs a size"); return v; }
                if (p.Vehicle == VehicleKind.Seat) { seats++; v.Seat = p.Pos; }
                if (p.Vehicle == VehicleKind.Core) { cores++; if (seats == 0) v.Seat = p.Pos; }   // 没有驾驶座的：“坐的位置”（机构的根、眼睛）是核心
            }
            v.HasSeat = seats > 0; v.HasCore = cores > 0;
            v.Baked = Bake.Run(bp, new Vec3(0f, 0f, 0f));
            v.Lays = VehicleLays.Of(bp, r);   // 六种倒向各一份（STN-R96，VehicleLay.cs）
            if (v.Baked.Units.Length != 1 && !moved) v.Problems.Add("the parts are not all attached to each other (" + v.Baked.Units.Length + " separate pieces)");
            if (seats == 0 && cores == 0) v.Problems.Add("needs a driver seat or a robot core");
            if (seats > 1) v.Problems.Add("one driver seat only (" + seats + ")");
            if (cores > 1) v.Problems.Add("one robot core only (" + cores + ")");
            v.Contact = new bool[bp.Parts.Length];
            foreach (var p in bp.Parts)
            {
                int k = (int)p.Vehicle;
                v.Mass += 8f * p.Half.X * p.Half.Y * p.Half.Z * r.Density[k];
                v.MoveCount[k]++;
            }
            int moving = v.MoveCount[(int)VehicleKind.Wheel] + v.MoveCount[(int)VehicleKind.Leg] + v.MoveCount[(int)VehicleKind.Track] + v.MoveCount[(int)VehicleKind.Hover];
            if (moving == 0) v.Problems.Add("needs at least one wheel, leg, track or hover pad");
            float cap = 0f;
            if (moving > 0)
            {
                // 走法（ARC-R232，用户 2026-12-13：“哪个移动组件接触到地面就按哪一种方式走……悬浮优先级最高”）：
                // 有浮空器就浮空（浮空器把车托起来，别的移动组件都不贴地）；否则底面最低的那些移动组件贴地，按那一种走；
                // 几种一样低时按速度慢的那一种走（ARC-R236，用户 2026-12-13：“按速度慢的走”；速度也一样时按 Wheel、Track、Leg 的先后）。
                // 只有在干活的移动组件托重（ARC-R237）。贴地在定型时算一次，开动中不切换（ARC-R235）。
                bool hover = v.MoveCount[(int)VehicleKind.Hover] > 0;
                float low = float.MaxValue;
                if (!hover) foreach (var p in bp.Parts) if (IsMover(p.Vehicle)) low = Math.Min(low, p.Pos.Y - p.Half.Y);
                var touch = new int[VehicleRules.KindCount];
                for (int i = 0; i < bp.Parts.Length; i++)
                {
                    var p = bp.Parts[i];
                    bool on = hover ? p.Vehicle == VehicleKind.Hover : IsMover(p.Vehicle) && p.Pos.Y - p.Half.Y <= low + r.GroundContact;
                    if (on) touch[(int)p.Vehicle]++;
                    v.Contact[i] = on;
                }
                v.Move = VehicleKind.Hover; float slowest = float.MaxValue;
                if (!hover)
                    foreach (var k in new[] { VehicleKind.Wheel, VehicleKind.Track, VehicleKind.Leg })
                        if (touch[(int)k] > 0 && r.Speed[(int)k] < slowest) { slowest = r.Speed[(int)k]; v.Move = k; }
                for (int i = 0; i < bp.Parts.Length; i++)
                {
                    if (v.Contact[i] && bp.Parts[i].Vehicle != v.Move) v.Contact[i] = false;   // 一样低的另一种不算在干活
                    if (v.Contact[i]) cap += r.Capacity[(int)bp.Parts[i].Vehicle];
                }
                foreach (var k in new[] { VehicleKind.Wheel, VehicleKind.Leg, VehicleKind.Track, VehicleKind.Hover })
                    if (v.MoveCount[(int)k] > 0) v.Dash.Add(k);
                if (v.Mass > cap) v.Problems.Add("too heavy: " + v.Mass.ToString("0.0") + " t on " + cap.ToString("0.0") + " t of carrying");
            }
            // 外包范围：尺寸分级、底盘外形
            Vec3 lo = v.Baked.Solids.Items[0].Min, hi = v.Baked.Solids.Items[0].Max;
            foreach (var s in v.Baked.Solids.Items)
            {
                lo = new Vec3(Math.Min(lo.X, s.Min.X), Math.Min(lo.Y, s.Min.Y), Math.Min(lo.Z, s.Min.Z));
                hi = new Vec3(Math.Max(hi.X, s.Max.X), Math.Max(hi.Y, s.Max.Y), Math.Max(hi.Z, s.Max.Z));
            }
            v.Length = Math.Max(hi.X - lo.X, hi.Z - lo.Z);
            if (v.Length > r.MaxSize) v.Problems.Add("too big: " + v.Length.ToString("0.0") + " m long, at most " + r.MaxSize.ToString("0") + " m");
            v.Size = v.Length <= r.SmallSize ? VehicleSize.Small : v.Length <= r.MediumSize ? VehicleSize.Medium : VehicleSize.Large;
            v.Radius = Math.Max(0.5f, v.Length * 0.5f);
            v.Height = Math.Max(0.5f, hi.Y - Math.Min(0f, lo.Y));
            if (moving == 0) return v;
            int m = (int)v.Move;
            v.Load = cap > 0f ? Math.Min(1f, v.Mass / cap) : 1f;
            v.Speed = r.Speed[m] * (1f - r.LoadSlowdown * v.Load);
            v.Hover = v.Move == VehicleKind.Hover;
            v.MaxSlope = r.MaxSlope[m]; v.StepHeight = r.StepHeight[m]; v.HoverHeight = v.Hover ? v.HoverHeightFor(r) : 0f;
            v.MaxShield = Math.Max(1f, (float)Math.Round(v.Mass * r.ShieldPerTon));
            foreach (var p in bp.Parts) v.Power += r.Power[(int)p.Vehicle];
            VehicleLays.Drive(v, r);   // 翻了以后各倒向能不能开、怎么开（STN-R96.3）
            return v;
        }

        /// <summary>
        /// 开这辆车时玩家换成的单位（V1b，ARC-R229“搭好能在试验场里开”）：速度、底盘外形、耐久、走法都来自这份性能。
        /// 打人用车上的攻击组件（ARC-R269，Simulation.StepArms；单位的 Weapon 不出手：PlayerMotor 把攻击键拿掉了，只是占着位置）；视野照内部世界的车。不合规矩的蓝图报错。
        /// 浮空的：坡度、水都不管，离地 HoverHeight（越大越高，ARC-R244；迈得上去的台阶就是离地的那一截，所以大的从堡垒头顶飞过去）。地面的：水一点也进不去（WLD-59、ARC-R233 的表“过水 不能”）。
        /// </summary>
        public UnitDef Unit()
        {
            if (!Valid) throw new InvalidOperationException("vehicle '" + Blueprint.Name + "' is not valid: " + string.Join("; ", Problems.ToArray()));
            var u = FormUnit(Blueprint);
            u.Rig = Rig;
            return u;
        }

        /// <summary>全开那一种形态的单位（ARC-R270）：同一份蓝图（画面按 Form 摆零件），性能取 FormB。没有机构返回 null。</summary>
        public UnitDef UnitB()
        {
            if (FormB == null) return null;
            if (!Valid) throw new InvalidOperationException("vehicle '" + Blueprint.Name + "' is not valid: " + string.Join("; ", Problems.ToArray()));
            var u = FormB.FormUnit(Blueprint);
            u.Form = 1; u.Name = "vehicle:" + Blueprint.Name + ":transformed"; u.Rig = Rig;
            return u;
        }

        /// <summary>对地形的走法（BLD-08 由零件算出来的坡度、水、台阶、浮空）：车本来的那一份；翻倒以后各倒向的那一份也用 MobilityOf（VehicleLays.Drive）。</summary>
        public Terrain.Mobility Mobility() { return MobilityOf(Hover, MaxSlope, Hover ? HoverHeight : StepHeight, Height); }
        public static Terrain.Mobility MobilityOf(bool hover, float maxSlope, float step, float height)
        {
            return hover ? new Terrain.Mobility { MaxSlope = HoverSlope, DeepWater = HoverSlope, StepUp = step, BodyHeight = height, Hover = true, Rounded = true }
                         : new Terrain.Mobility { MaxSlope = maxSlope, DeepWater = 0f, StepUp = step, BodyHeight = height, Rounded = true };
        }
        /// <summary>浮空的离地多高（ARC-R244：越长越高）。</summary>
        public float HoverHeightFor(VehicleRules r) { return r.HoverHeight + r.HoverRisePerMeter * Math.Max(0f, Length - r.SmallSize); }

        UnitDef FormUnit(Blueprint shown)
        {
            return new UnitDef
            {
                Name = "vehicle:" + Blueprint.Name, MaxShield = MaxShield, Speed = Speed, Radius = Radius, Height = Height,
                SightRange = 40f, AggroRange = 40f, Weapon = MatchRuleSet.WeaponBolter, Brain = UnitBrain.Inert,
                Drivable = HasSeat, RobotCore = HasCore, Vehicle = shown, Gait = Move, Lays = Lays, Mass = Mass, Posed = Blueprint, Power = Power, RocketCount = Count(Blueprint, VehicleKind.Rocket), VehicleSize = Size, OwnMobility = true, HoverHeight = HoverHeight,
                Mobility = Mobility(),
            };
        }

        // 对地形的身体：高就是车身的高、半径是车的半径的倒圆圆柱（ARC-R247，Terrain.RoundedBlocks）

        const float HoverSlope = 1000f;   // 浮空的“坡度上限”“水深上限”：大到不起作用（不用无穷大：地形里拿它乘距离、开方）

        /// <summary>零件自己的 +x 轴此刻朝哪（车自己的坐标）：火箭往这边推、风扇往这边吹（与定型、画面同一个 Solid.Turned）。</summary>
        public static Vec3 Facing(BlueprintPart p) { return Solid.Of(p).AxisX; }

        /// <summary>种类为 k 的零件有几件。</summary>
        public static int Count(Blueprint bp, VehicleKind k) { int n = 0; foreach (var p in bp.Parts) if (p.Vehicle == k) n++; return n; }

        /// <summary>攻击组件（ARC-R264）：火炮、激光炮、锯齿、铁笼。</summary>
        public static bool IsArm(VehicleKind k) { return k == VehicleKind.Cannon || k == VehicleKind.Laser || k == VehicleKind.Saw || k == VehicleKind.Cage; }

        /// <summary>移动组件（BLD-01）：轮子、步足、履带、浮空器。</summary>
        public static bool IsMover(VehicleKind k) { return k == VehicleKind.Wheel || k == VehicleKind.Leg || k == VehicleKind.Track || k == VehicleKind.Hover; }
    }

    /// <summary>内置的测试载具（试验场用；占位的造型）。原点在车底的地面上。</summary>
    public static class Vehicles
    {
        static BlueprintPart P(VehicleKind k, float x, float y, float z, float hx, float hy, float hz)
        {
            return new BlueprintPart { Class = PartClass.Vehicle, Vehicle = k, Group = -1, Pos = new Vec3(x, y, z), Half = new Vec3(hx, hy, hz) };
        }

        /// <summary>按名字取一辆内置的载具：buggy（四个轮子）、crawler（两条履带）、walker（四条腿）、skimmer（两个浮空器）。玩家搭的由宿主登记进来（以后）。</summary>
        public static Blueprint Blueprint(string name)
        {
            switch (name)
            {
                case "buggy": return Buggy();
                case "crawler": return Crawler();
                case "walker": return Walker();
                case "skimmer": return Skimmer();
                case "strider": return Strider();
                case "warbuggy": return WarBuggy();
            }
            var found = registered.Find(name);
            if (found != null) return found;
            throw new ArgumentException("vehicle '" + name + "' is not known; built in: buggy, crawler, walker, skimmer, strider, warbuggy; and whatever was registered");
        }

        static readonly Registry<Blueprint> registered = new Registry<Blueprint>();

        /// <summary>登记一辆玩家搭的载具，返回取它用的名字（由内容算出：同一份内容同一个名字）。不合规矩的报错。</summary>
        public static string Register(Blueprint bp, VehicleRules r)
        {
            var v = VehicleSpec.Of(bp, r);
            if (!v.Valid) throw new ArgumentException("vehicle '" + bp.Name + "' is not valid: " + string.Join("; ", v.Problems.ToArray()));
            string text = bp.ToText();
            string name = RegisteredPrefix + bp.ContentId();
            registered.Put(name, Sim.Blueprint.Parse(text));
            return name;
        }

        /// <summary>登记的名字前面的那一截；后面是 ContentId。</summary>
        public const string RegisteredPrefix = "vehicle:";

        /// <summary>四个轮子的小车：车身 3 × 0.6 × 2 米，上面一个驾驶座，四角各一个轮子。</summary>
        public static Blueprint Buggy()
        {
            return new Blueprint { Name = "buggy", Version = 1, Parts = new[]
            {
                P(VehicleKind.Body, 0f, 0.9f, 0f, 1.5f, 0.3f, 1f),
                P(VehicleKind.Seat, 0f, 1.6f, 0f, 0.4f, 0.4f, 0.4f),
                P(VehicleKind.Wheel, -1.1f, 0.4f, -1.2f, 0.4f, 0.4f, 0.2f), P(VehicleKind.Wheel, 1.1f, 0.4f, -1.2f, 0.4f, 0.4f, 0.2f),
                P(VehicleKind.Wheel, -1.1f, 0.4f, 1.2f, 0.4f, 0.4f, 0.2f), P(VehicleKind.Wheel, 1.1f, 0.4f, 1.2f, 0.4f, 0.4f, 0.2f),
            } };
        }

        /// <summary>
        /// 带攻击组件的四轮车（V2b 试验用，ARC-R264、R268、R269）：车头一门火炮、车尾一门激光炮、后面挂一个铁笼；车头前面一个转动关节挑着一片锯齿。
        /// 变形时关节往上转 60 度，锯齿从车头前面举起来（跟着机构摆）。车身后面两支火箭（没变形时跳、变形后冲刺），车头右边一台朝前吹的风扇（V2c）。
        /// </summary>
        public static Blueprint WarBuggy()
        {
            var hinge = P(VehicleKind.Hinge, 1.6f, 0.9f, 0f, 0.1f, 0.1f, 0.1f); hinge.Travel = 60f;
            return new Blueprint { Name = "warbuggy", Version = 1, Parts = new[]
            {
                P(VehicleKind.Body, 0f, 0.9f, 0f, 1.5f, 0.3f, 1f),
                P(VehicleKind.Seat, 0f, 1.6f, 0f, 0.4f, 0.4f, 0.4f),
                P(VehicleKind.Wheel, -1.1f, 0.4f, -1.2f, 0.4f, 0.4f, 0.2f), P(VehicleKind.Wheel, 1.1f, 0.4f, -1.2f, 0.4f, 0.4f, 0.2f),
                P(VehicleKind.Wheel, -1.1f, 0.4f, 1.2f, 0.4f, 0.4f, 0.2f), P(VehicleKind.Wheel, 1.1f, 0.4f, 1.2f, 0.4f, 0.4f, 0.2f),
                P(VehicleKind.Cannon, 0.9f, 1.45f, 0f, 0.5f, 0.25f, 0.2f),
                P(VehicleKind.Laser, -0.9f, 1.4f, 0f, 0.3f, 0.2f, 0.2f),
                P(VehicleKind.Cage, -1.85f, 0.9f, 0f, 0.35f, 0.35f, 0.35f),
                hinge,
                P(VehicleKind.Saw, 2.2f, 0.9f, 0f, 0.5f, 0.5f, 0.06f),
                P(VehicleKind.Rocket, -1.0f, 1.35f, 0.7f, 0.4f, 0.15f, 0.15f), P(VehicleKind.Rocket, -1.0f, 1.35f, -0.7f, 0.4f, 0.15f, 0.15f),
                P(VehicleKind.Fan, 1.6f, 0.9f, 0.6f, 0.1f, 0.3f, 0.3f),
            } };
        }

        /// <summary>两条履带的车：车身 3.6 × 0.8 × 2.4 米，两边各一条履带。</summary>
        public static Blueprint Crawler()
        {
            return new Blueprint { Name = "crawler", Version = 1, Parts = new[]
            {
                P(VehicleKind.Body, 0f, 1.1f, 0f, 1.8f, 0.4f, 1.2f),
                P(VehicleKind.Seat, 0f, 1.9f, 0f, 0.4f, 0.4f, 0.4f),
                P(VehicleKind.Track, 0f, 0.4f, -1.5f, 1.8f, 0.4f, 0.3f), P(VehicleKind.Track, 0f, 0.4f, 1.5f, 1.8f, 0.4f, 0.3f),
            } };
        }

        /// <summary>四条腿的步行机：车身 2 × 0.6 × 2 米架在四条 1.4 米高的腿上。</summary>
        public static Blueprint Walker()
        {
            return new Blueprint { Name = "walker", Version = 1, Parts = new[]
            {
                P(VehicleKind.Body, 0f, 1.7f, 0f, 1f, 0.3f, 1f),
                P(VehicleKind.Seat, 0f, 2.4f, 0f, 0.4f, 0.4f, 0.4f),
                P(VehicleKind.Leg, -0.8f, 0.7f, -0.8f, 0.2f, 0.7f, 0.2f), P(VehicleKind.Leg, 0.8f, 0.7f, -0.8f, 0.2f, 0.7f, 0.2f),
                P(VehicleKind.Leg, -0.8f, 0.7f, 0.8f, 0.2f, 0.7f, 0.2f), P(VehicleKind.Leg, 0.8f, 0.7f, 0.8f, 0.2f, 0.7f, 0.2f),
            } };
        }

        /// <summary>
        /// 会变形的测试车（ARC-R270）：四个轮子开着走；车身左右两边各一个转动关节，上面横着一条腿。全车机构一开，两条腿各转 90 度朝下，
        /// 比轮子低，就成了贴地的移动组件——车被撑高，按步足走（ARC-R232）。再按一下转回来，又是轮子。
        /// </summary>
        public static Blueprint Strider()
        {
            var right = P(VehicleKind.Hinge, 1.1f, 0.9f, 0f, 0.1f, 0.1f, 0.1f); right.Travel = -90f;   // 右边：顺时针转（从 +z 看），腿从朝 +x 转到朝下
            var left = P(VehicleKind.Hinge, -1.1f, 0.9f, 0f, 0.1f, 0.1f, 0.1f); left.Travel = 90f;
            var legR = P(VehicleKind.Leg, 1.9f, 0.9f, 0f, 0.2f, 0.7f, 0.2f); legR.Roll = 90f;          // 横着躺：长边沿 x
            var legL = P(VehicleKind.Leg, -1.9f, 0.9f, 0f, 0.2f, 0.7f, 0.2f); legL.Roll = 90f;
            return new Blueprint { Name = "strider", Version = 1, Parts = new[]
            {
                P(VehicleKind.Body, 0f, 0.9f, 0f, 1f, 0.25f, 1f),
                P(VehicleKind.Seat, 0f, 1.55f, 0f, 0.4f, 0.4f, 0.4f),
                P(VehicleKind.Wheel, -0.7f, 0.4f, -1.2f, 0.4f, 0.4f, 0.2f), P(VehicleKind.Wheel, 0.7f, 0.4f, -1.2f, 0.4f, 0.4f, 0.2f),
                P(VehicleKind.Wheel, -0.7f, 0.4f, 1.2f, 0.4f, 0.4f, 0.2f), P(VehicleKind.Wheel, 0.7f, 0.4f, 1.2f, 0.4f, 0.4f, 0.2f),
                right, left, legR, legL,
            } };
        }

        /// <summary>两个浮空器的飞艇：车身 3 × 0.5 × 1.6 米，下面两个扁的浮空器。</summary>
        public static Blueprint Skimmer()
        {
            return new Blueprint { Name = "skimmer", Version = 1, Parts = new[]
            {
                P(VehicleKind.Body, 0f, 0.75f, 0f, 1.5f, 0.25f, 0.8f),
                P(VehicleKind.Seat, 0f, 1.4f, 0f, 0.4f, 0.4f, 0.4f),
                P(VehicleKind.Hover, -0.9f, 0.25f, 0f, 0.5f, 0.25f, 0.7f), P(VehicleKind.Hover, 0.9f, 0.25f, 0f, 0.5f, 0.25f, 0.7f),
            } };
        }
    }
}
