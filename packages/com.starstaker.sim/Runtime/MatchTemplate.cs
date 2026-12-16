// 对局模版（TPL-R01、R03、R06；设计文档 V0.27.6）：一局对局由一张表说清楚——
// 一 地形，二 对抗，三 双方，四 产区数据，再加附加项和这一局自己的细项。搭战场的流程（Battlefield.cs）照这张表一步一步造出规则集。
// 每一栏以后都可能再加取值（TPL-R03：“不排除以后某一项里会有更多玩法”）：加一个取值只动那一栏对应的那一步。
using System;

namespace StarStaker.Sim
{
    /// <summary>一 地形：战场是什么形状、地面从哪来。</summary>
    public enum GroundKind
    {
        /// <summary>产区：平地上的地貌，768 米。</summary>
        Zone,
        /// <summary>平地上的地貌，生成半张、另一半对称（小队、双船）。</summary>
        Mirrored,
        /// <summary>平地，随机墙段。</summary>
        Walls,
        /// <summary>壳中斗：球的内壁。</summary>
        ShellInside,
        /// <summary>迷你星球：球的外面。</summary>
        MiniPlanet,
        /// <summary>圆筒内壁。</summary>
        Cylinder,
        /// <summary>八角笼（单独的一种战场，TPL-R03；InStation：放在空间站公共大厅里的那只）。</summary>
        Cage,
        /// <summary>关卡蓝图搭的房间（内部世界）。</summary>
        Level,
        /// <summary>试验场（方块体的、载具的）。</summary>
        Yard,
    }

    /// <summary>二 对抗：这一局比什么。</summary>
    public enum ContestKind { None, Pvp, Pve }
    /// <summary>怎么算赢、时间怎么走的那一套。</summary>
    public enum WinKind
    {
        /// <summary>规则集默认的（击杀数；PvE 是守堡垒、打首领）。</summary>
        Default,
        /// <summary>八角笼那一套：分回合，几回合换一次掩体。</summary>
        CageRounds,
        /// <summary>战术小队那一套：一局定胜负（占旗、全灭；双船是摧毁运输船、决战）。</summary>
        Squad,
        /// <summary>没有输赢（闯关：到终点不结束）。</summary>
        None,
    }

    /// <summary>三 双方：这一方是谁、干什么。</summary>
    public enum SideWho { Players, Natives, Visitors }
    public enum SideRole { Symmetric, Attack, Defend, Visit }

    /// <summary>三 双方里的一方。</summary>
    public sealed class TemplateSide
    {
        public SideWho Who; public SideRole Role;
        /// <summary>玩家席位。</summary>
        public int Seats;
        /// <summary>带临时机器人与运兵舱。</summary>
        public bool Pods;
        /// <summary>带运输船。</summary>
        public bool Ship;
        /// <summary>堡垒归这一方。</summary>
        public bool OwnsFort;
        /// <summary>对局里能不能建堡垒（TPL-R06：占领有土著堡垒的无主产区能，远征不能）。现在还没有哪一局用到。</summary>
        public bool CanBuild;
        /// <summary>出生点（场地的坐标）；由地形定的（产区、对称地貌、弯曲的场地）不用给。</summary>
        public Vec2 Spawn;
    }

    /// <summary>四 产区数据：这块地从哪来。</summary>
    public enum ZoneSource
    {
        /// <summary>没有：地貌和种子随对局定。</summary>
        None,
        /// <summary>内置的那一座堡垒（开房间的人可以换成自己存的一座、自己的产区，走调参）。</summary>
        BuiltIn,
        /// <summary>降落测试场景自带的（STN-R44）。</summary>
        LandingScene,
        /// <summary>空中堡垒演示场景自带的。</summary>
        AirFortScene,
        /// <summary>星球上的某个产区（星球 + 编号，TPL-R06）。</summary>
        Planet,
    }

    /// <summary>附加项：局内成长。</summary>
    public enum GrowthKind { Off, On, NoDrops }

    /// <summary>一局对局的模版。</summary>
    public sealed class MatchTemplate
    {
        public string Name;

        // 一 地形
        public GroundKind Ground; public float Size;
        /// <summary>Walls：墙段的密度；负数用规则集默认的。</summary>
        public float WallDensity = -1f;
        /// <summary>Level：关卡蓝图的名字。</summary>
        public string Level;
        /// <summary>Yard：是不是载具试验场；Vehicle：多停的那一辆登记过的载具（没有是 null）。</summary>
        public bool Vehicles; public string Vehicle;
        /// <summary>Cage：是不是空间站公共大厅里的那只。</summary>
        public bool InStation;
        /// <summary>ShellInside、MiniPlanet：各队安全区的半径。</summary>
        public float SafeRadius;

        // 二 对抗
        public ContestKind Contest; public WinKind Win;
        /// <summary>Squad：怎么算赢（null 用小队默认的）。</summary>
        public string WinConditions;
        /// <summary>随时进出（联网的玩法：座位开局是空的，玩家握手后入场）。</summary>
        public bool OpenJoin;

        // 三 双方
        public TemplateSide[] Sides = new TemplateSide[0];

        // 四 产区数据
        public ZoneSource Zone; public ZoneId ZoneId;
        /// <summary>LandingScene：是不是“堡垒把产区占满”的那一个（否则是“港口成了废墟”）。</summary>
        public bool SceneFull;

        // 附加项
        public GrowthKind Growth;
        public InfiltrationMode? Infiltration;
        public bool ArriveByShip;
        /// <summary>游历：看得到这一号产区的停车场和展示位上的模特（TPL-R43、R44、R50）。</summary>
        public bool ShowsZoneKeeps;

        /// <summary>这一局自己的细项（只有这一局才有的数值）。</summary>
        public Action<MatchRuleSet> Detail;
    }
}
