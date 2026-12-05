using System;
using System.Collections.Generic;
using System.Text;

namespace TeamRadio56.Core.Telemetry
{
    /// <summary>irsdk_VarType — 값 줄 안 변수 하나의 형식.</summary>
    public enum IRVarType
    {
        Char = 0,
        Bool = 1,
        Int = 2,
        BitField = 3,
        Float = 4,
        Double = 5,
    }

    /// <summary>변수 표 한 줄 (irsdk_varHeader에서 쓰는 칸만).</summary>
    public sealed class IRVar
    {
        public string Name;
        public IRVarType Type;
        public int Offset;              // 값 줄 시작부터
        public int Count;               // 배열 길이 (스칼라는 1)
    }

    /// <summary>
    /// iRacing SDK 공유 메모리 형식 (irsdk_defines.h, IRSDK_VER 2) — 고정 상수와 헤더 해석.
    ///
    /// 매핑 하나에 헤더 · 변수 표 · 세션 정보(YAML 문자열) · 값 줄 버퍼 3~4개가 있다. 게임은
    /// tickRate(60Hz)마다 버퍼를 돌려 가며 새 줄을 쓰고 tickCount를 올린다. 읽는 쪽은 tickCount가
    /// 가장 큰 버퍼를 복사한 뒤 tickCount가 그대로인지 다시 보고(찢긴 읽기 방지), 변수는 이름으로
    /// 찾는다 — 버전마다 변수가 늘거나 빠져도 이름으로 찾으니 없는 값만 "모름"이 된다.
    /// 세션 정보는 sessionInfoUpdate가 바뀔 때만 다시 읽는다.
    ///
    /// 모든 정수는 리틀 엔디언 int32, 문자열은 NUL로 끝나는 고정 char[N].
    /// </summary>
    public static class IRacingLayout
    {
        public const string MappingName = "Local\\IRSDKMemMapFileName";

        public const int Version = 2;
        public const int StatusConnected = 1;       // irsdk_stConnected
        public const int MaxBufs = 4;               // IRSDK_MAX_BUFS

        // irsdk_header
        public const int OffVer = 0;
        public const int OffStatus = 4;
        public const int OffTickRate = 8;
        public const int OffSessionInfoUpdate = 12;
        public const int OffSessionInfoLen = 16;
        public const int OffSessionInfoOffset = 20;
        public const int OffNumVars = 24;
        public const int OffVarHeaderOffset = 28;
        public const int OffNumBuf = 32;
        public const int OffBufLen = 36;
        public const int OffVarBuf = 48;            // 10 int + pad1[2]
        public const int VarBufSize = 16;           // tickCount, bufOffset, pad[2]
        public const int HeaderSize = OffVarBuf + MaxBufs * VarBufSize;   // 112

        // irsdk_varHeader
        public const int VarHeaderSize = 144;
        public const int VarOffType = 0;
        public const int VarOffOffset = 4;
        public const int VarOffCount = 8;
        public const int VarOffName = 16;
        public const int VarNameLen = 32;           // IRSDK_MAX_STRING

        // 값이 말이 되는지 — 이 밖이면 형식이 다르거나 쓰는 중이다
        public const int MaxVars = 4096;
        public const int MaxBufLen = 1 << 20;
        public const int MaxSessionInfoLen = 4 << 20;

        public static int TypeSize(IRVarType type)
        {
            switch (type)
            {
                case IRVarType.Char:
                case IRVarType.Bool:
                    return 1;
                case IRVarType.Int:
                case IRVarType.BitField:
                case IRVarType.Float:
                    return 4;
                case IRVarType.Double:
                    return 8;
                default:
                    return 0;
            }
        }

        public static int I32(byte[] b, int off)
        {
            return BitConverter.ToInt32(b, off);
        }

        /// <summary>NUL까지의 Latin-1 문자열 (세션 정보는 윈도우 코드 페이지 — 이름의 악센트만 깨진다).</summary>
        public static string CStr(byte[] b, int off, int max)
        {
            int len = 0;
            while (len < max && off + len < b.Length && b[off + len] != 0)
                len++;
            return Encoding.GetEncoding("ISO-8859-1").GetString(b, off, len);
        }
    }

    /// <summary>헤더 한 번 읽은 값.</summary>
    public sealed class IRHeader
    {
        public int Ver;
        public int Status;
        public int TickRate;
        public int SessionInfoUpdate;
        public int SessionInfoLen;
        public int SessionInfoOffset;
        public int NumVars;
        public int VarHeaderOffset;
        public int NumBuf;
        public int BufLen;
        public int[] TickCount = new int[IRacingLayout.MaxBufs];
        public int[] BufOffset = new int[IRacingLayout.MaxBufs];

        public bool Connected
        {
            get { return (Status & IRacingLayout.StatusConnected) != 0; }
        }

        public static IRHeader Parse(byte[] b)
        {
            var h = new IRHeader
            {
                Ver = IRacingLayout.I32(b, IRacingLayout.OffVer),
                Status = IRacingLayout.I32(b, IRacingLayout.OffStatus),
                TickRate = IRacingLayout.I32(b, IRacingLayout.OffTickRate),
                SessionInfoUpdate = IRacingLayout.I32(b, IRacingLayout.OffSessionInfoUpdate),
                SessionInfoLen = IRacingLayout.I32(b, IRacingLayout.OffSessionInfoLen),
                SessionInfoOffset = IRacingLayout.I32(b, IRacingLayout.OffSessionInfoOffset),
                NumVars = IRacingLayout.I32(b, IRacingLayout.OffNumVars),
                VarHeaderOffset = IRacingLayout.I32(b, IRacingLayout.OffVarHeaderOffset),
                NumBuf = IRacingLayout.I32(b, IRacingLayout.OffNumBuf),
                BufLen = IRacingLayout.I32(b, IRacingLayout.OffBufLen),
            };
            for (int i = 0; i < IRacingLayout.MaxBufs; i++)
            {
                int o = IRacingLayout.OffVarBuf + i * IRacingLayout.VarBufSize;
                h.TickCount[i] = IRacingLayout.I32(b, o);
                h.BufOffset[i] = IRacingLayout.I32(b, o + 4);
            }
            return h;
        }

        /// <summary>형식 검사 — 틀리면 사유, 맞으면 null. capacity는 매핑 크기.</summary>
        public string Invalid(long capacity)
        {
            if (Ver < 1 || Ver > 8)
                return "버전 " + Ver;
            if (NumVars < 1 || NumVars > IRacingLayout.MaxVars)
                return "변수 수 " + NumVars;
            if (NumBuf < 1 || NumBuf > IRacingLayout.MaxBufs)
                return "버퍼 수 " + NumBuf;
            if (BufLen < 1 || BufLen > IRacingLayout.MaxBufLen)
                return "줄 길이 " + BufLen;
            if (VarHeaderOffset < IRacingLayout.HeaderSize
                || VarHeaderOffset + (long)NumVars * IRacingLayout.VarHeaderSize > capacity)
                return "변수 표 위치 " + VarHeaderOffset;
            for (int i = 0; i < NumBuf; i++)
            {
                if (BufOffset[i] < IRacingLayout.HeaderSize || BufOffset[i] + (long)BufLen > capacity)
                    return "버퍼 " + i + " 위치 " + BufOffset[i];
            }
            if (SessionInfoLen < 0 || SessionInfoLen > IRacingLayout.MaxSessionInfoLen
                || (SessionInfoLen > 0 && (SessionInfoOffset < IRacingLayout.HeaderSize
                                           || SessionInfoOffset + (long)SessionInfoLen > capacity)))
                return "세션 정보 위치 " + SessionInfoOffset + "+" + SessionInfoLen;
            return null;
        }

        /// <summary>tickCount가 가장 큰 버퍼 번호 (가장 최근에 다 쓴 줄).</summary>
        public int Latest()
        {
            int best = 0;
            for (int i = 1; i < NumBuf; i++)
            {
                if (TickCount[i] > TickCount[best])
                    best = i;
            }
            return best;
        }
    }

    /// <summary>변수 표 해석 — 이름 → 변수. 값 줄 밖을 가리키는 변수는 버린다.</summary>
    public static class IRVarTable
    {
        public static Dictionary<string, IRVar> Parse(byte[] raw, int numVars, int bufLen)
        {
            var vars = new Dictionary<string, IRVar>(StringComparer.Ordinal);
            for (int i = 0; i < numVars; i++)
            {
                int o = i * IRacingLayout.VarHeaderSize;
                if (o + IRacingLayout.VarHeaderSize > raw.Length)
                    break;
                int type = IRacingLayout.I32(raw, o + IRacingLayout.VarOffType);
                int offset = IRacingLayout.I32(raw, o + IRacingLayout.VarOffOffset);
                int count = IRacingLayout.I32(raw, o + IRacingLayout.VarOffCount);
                string name = IRacingLayout.CStr(raw, o + IRacingLayout.VarOffName, IRacingLayout.VarNameLen);
                if (name.Length == 0 || type < 0 || type > (int)IRVarType.Double || count < 1)
                    continue;
                int size = IRacingLayout.TypeSize((IRVarType)type);
                if (offset < 0 || offset + (long)size * count > bufLen)
                    continue;
                vars[name] = new IRVar { Name = name, Type = (IRVarType)type, Offset = offset, Count = count };
            }
            return vars;
        }
    }

    /// <summary>
    /// 한 틱의 값 줄 — 이름으로 읽는다. 없는 변수(이 게임 버전에 없음)나 범위 밖 인덱스는 null.
    /// </summary>
    public sealed class IRacingFrame
    {
        private readonly Dictionary<string, IRVar> _vars;
        private readonly byte[] _row;

        public IRacingFrame(Dictionary<string, IRVar> vars, byte[] row)
        {
            _vars = vars ?? new Dictionary<string, IRVar>();
            _row = row ?? new byte[0];
        }

        public int TickCount;

        public bool Has(string name)
        {
            return _vars.ContainsKey(name);
        }

        private bool Locate(string name, int index, out IRVar v, out int off)
        {
            off = 0;
            if (!_vars.TryGetValue(name, out v) || index < 0 || index >= v.Count)
                return false;
            off = v.Offset + index * IRacingLayout.TypeSize(v.Type);
            return off + IRacingLayout.TypeSize(v.Type) <= _row.Length;
        }

        /// <summary>정수로 (bool → 0/1, 실수는 절사).</summary>
        public int? Int(string name, int index = 0)
        {
            IRVar v;
            int off;
            if (!Locate(name, index, out v, out off))
                return null;
            switch (v.Type)
            {
                case IRVarType.Char:
                case IRVarType.Bool:
                    return _row[off];
                case IRVarType.Int:
                case IRVarType.BitField:
                    return BitConverter.ToInt32(_row, off);
                case IRVarType.Float:
                {
                    float f = BitConverter.ToSingle(_row, off);
                    return float.IsNaN(f) || float.IsInfinity(f) ? (int?)null : (int)f;
                }
                case IRVarType.Double:
                {
                    double d = BitConverter.ToDouble(_row, off);
                    return double.IsNaN(d) || double.IsInfinity(d) ? (int?)null : (int)d;
                }
                default:
                    return null;
            }
        }

        /// <summary>실수로. NaN·무한대는 null.</summary>
        public double? Double(string name, int index = 0)
        {
            IRVar v;
            int off;
            if (!Locate(name, index, out v, out off))
                return null;
            double d;
            switch (v.Type)
            {
                case IRVarType.Char:
                case IRVarType.Bool:
                    d = _row[off];
                    break;
                case IRVarType.Int:
                case IRVarType.BitField:
                    d = BitConverter.ToInt32(_row, off);
                    break;
                case IRVarType.Float:
                    d = BitConverter.ToSingle(_row, off);
                    break;
                case IRVarType.Double:
                    d = BitConverter.ToDouble(_row, off);
                    break;
                default:
                    return null;
            }
            return double.IsNaN(d) || double.IsInfinity(d) ? (double?)null : d;
        }

        public bool? Bool(string name, int index = 0)
        {
            int? i = Int(name, index);
            return i.HasValue ? i.Value != 0 : (bool?)null;
        }

        /// <summary>배열 길이 (없는 변수 0).</summary>
        public int Count(string name)
        {
            IRVar v;
            return _vars.TryGetValue(name, out v) ? v.Count : 0;
        }
    }

    /// <summary>iRacing 열거값·비트 (irsdk_defines.h).</summary>
    public static class IRacingEnums
    {
        // irsdk_SessionState
        public const int StateInvalid = 0;
        public const int StateGetInCar = 1;
        public const int StateWarmup = 2;
        public const int StateParadeLaps = 3;
        public const int StateRacing = 4;
        public const int StateCheckered = 5;
        public const int StateCoolDown = 6;

        // irsdk_Flags (SessionFlags, CarIdxSessionFlags)
        public const uint FlagCheckered = 0x00000001;
        public const uint FlagWhite = 0x00000002;
        public const uint FlagGreen = 0x00000004;
        public const uint FlagYellow = 0x00000008;
        public const uint FlagRed = 0x00000010;
        public const uint FlagBlue = 0x00000020;
        public const uint FlagDebris = 0x00000040;
        public const uint FlagCrossed = 0x00000080;
        public const uint FlagYellowWaving = 0x00000100;
        public const uint FlagOneLapToGreen = 0x00000200;
        public const uint FlagGreenHeld = 0x00000400;
        public const uint FlagTenToGo = 0x00000800;
        public const uint FlagFiveToGo = 0x00001000;
        public const uint FlagRandomWaving = 0x00002000;
        public const uint FlagCaution = 0x00004000;
        public const uint FlagCautionWaving = 0x00008000;
        public const uint FlagBlack = 0x00010000;
        public const uint FlagDisqualify = 0x00020000;
        public const uint FlagServicible = 0x00040000;
        public const uint FlagFurled = 0x00080000;
        public const uint FlagRepair = 0x00100000;
        public const uint FlagStartHidden = 0x10000000;
        public const uint FlagStartReady = 0x20000000;
        public const uint FlagStartSet = 0x40000000;
        public const uint FlagStartGo = 0x80000000;

        // irsdk_TrkLoc (CarIdxTrackSurface, PlayerTrackSurface)
        public const int TrkNotInWorld = -1;
        public const int TrkOffTrack = 0;
        public const int TrkInPitStall = 1;
        public const int TrkApproachingPits = 2;
        public const int TrkOnTrack = 3;

        // irsdk_CarLeftRight
        public const int LROff = 0;
        public const int LRClear = 1;
        public const int LRCarLeft = 2;
        public const int LRCarRight = 3;
        public const int LRCarLeftRight = 4;
        public const int LR2CarsLeft = 5;
        public const int LR2CarsRight = 6;

        // irsdk_EngineWarnings
        public const int EngWaterTemp = 0x01;
        public const int EngFuelPressure = 0x02;
        public const int EngOilPressure = 0x04;
        public const int EngStalled = 0x08;
        public const int EngPitSpeedLimiter = 0x10;
        public const int EngRevLimiter = 0x20;
        public const int EngOilTemp = 0x40;

        /// <summary>CarLeftRight → (왼쪽 대수, 오른쪽 대수). 꺼짐·모르는 값은 0/0.</summary>
        public static void Sides(int lr, out int left, out int right)
        {
            left = 0;
            right = 0;
            switch (lr)
            {
                case LRCarLeft: left = 1; break;
                case LRCarRight: right = 1; break;
                case LRCarLeftRight: left = 1; right = 1; break;
                case LR2CarsLeft: left = 2; break;
                case LR2CarsRight: right = 2; break;
            }
        }
    }
}
