// 线上协议（二进制，小端）。服务器与客户端共用这一份编解码。
using System;
using System.Text;

namespace StarStaker.Sim.Net
{
    public static class Proto
    {
        public const byte Version = 15;
        // 客户端 -> 服务器
        public const byte CHello = 1, CInput = 2, CPing = 3, CLeave = 4, CJoin = 5;
        // 建立不可靠通道的信令（由传输层处理，不进入对局逻辑）：消息体是 u16 长度 + SDP 文本
        public const byte CRtcOffer = 6, SRtcAnswer = 8;
        // 服务器 -> 客户端
        public const byte SWelcome = 1, SSnapshot = 2, STerrain = 3, SPong = 4, SRemoved = 5, SFull = 6, SEvents = 7;
        public const byte SideAuto = 255, SideSpectator = 254;
        public const byte TierNone = 255;
        public const int NoEntity = 0xFFFF;
        // 实体标志位
        public const byte FAlive = 1, FGolden = 2, FSafe = 4, FDodge = 8, FHidden = 16, FBeam = 32, FStagger = 64, FWindup = 128; // FBeam：正在发射激光，后面多一个字节是照着的目标（255 为没照到人）
    }

    public struct W
    {
        public byte[] B; public int N;
        public W(byte[] buf) { B = buf; N = 0; }
        public void U8(int v) { B[N++] = (byte)v; }
        public void U16(int v) { B[N++] = (byte)v; B[N++] = (byte)(v >> 8); }
        public void U32(uint v) { B[N++] = (byte)v; B[N++] = (byte)(v >> 8); B[N++] = (byte)(v >> 16); B[N++] = (byte)(v >> 24); }
        public void F32(float v) { U32((uint)BitConverter.SingleToInt32Bits(v)); }
        public void Bytes(byte[] src) { Buffer.BlockCopy(src, 0, B, N, src.Length); N += src.Length; }
        public void Str(string s)
        {
            var b = Encoding.UTF8.GetBytes(s ?? "");
            int n = Math.Min(b.Length, 32);
            U8(n); Buffer.BlockCopy(b, 0, B, N, n); N += n;
        }
    }

    public struct R
    {
        public byte[] B; public int N, End;
        public R(byte[] buf, int offset, int len) { B = buf; N = offset; End = offset + len; }
        public bool Ok(int need) { return N + need <= End; }
        public int U8() { return B[N++]; }
        public int U16() { int v = B[N] | (B[N + 1] << 8); N += 2; return v; }
        public uint U32() { uint v = (uint)(B[N] | (B[N + 1] << 8) | (B[N + 2] << 16) | (B[N + 3] << 24)); N += 4; return v; }
        public float F32() { return BitConverter.Int32BitsToSingle((int)U32()); }
        public string Str() { int n = U8(); var s = Encoding.UTF8.GetString(B, N, n); N += n; return s; }
    }

    /// <summary>P0-PLAN G-P0c 的五档网络条件。延迟按“往返”理解（假设，待用户确认）。</summary>
    public struct NetTier
    {
        public string Name; public float RttMs; public float Loss;
        public static readonly NetTier[] All =
        {
            new NetTier { Name = "T1-20ms-0%",    RttMs = 20f,  Loss = 0f },
            new NetTier { Name = "T2-80ms-0.5%",  RttMs = 80f,  Loss = 0.005f },
            new NetTier { Name = "T3-150ms-1%",   RttMs = 150f, Loss = 0.01f },
            new NetTier { Name = "T4-250ms-3%",   RttMs = 250f, Loss = 0.03f },
            new NetTier { Name = "T5-400ms-5%",   RttMs = 400f, Loss = 0.05f },
        };
    }
}
