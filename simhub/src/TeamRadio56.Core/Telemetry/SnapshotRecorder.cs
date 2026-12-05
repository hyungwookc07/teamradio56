using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace TeamRadio56.Core.Telemetry
{
    /// <summary>
    /// 스냅샷 녹화 — 한 틱에 한 줄 JSON(.jsonl.gz). 리플레이 러너(tests/TeamRadio56.Replay
    /// ReplayLoader)와 파이썬 --record가 쓰는 키 그대로라, 실제 주행을 그대로 다시 돌려 콜을
    /// 확인·고칠 수 있다. 게임 고유 원시 값(iRacing 세션 상태·깃발 등)은 "raw"에 덧붙인다.
    /// 쓰기 실패는 녹화만 멈추고 예외를 내지 않는다.
    /// </summary>
    public sealed class SnapshotRecorder : IDisposable
    {
        private readonly StreamWriter _writer;
        private int _lines;

        public string Path { get; private set; }

        public int Lines { get { return _lines; } }

        private SnapshotRecorder(string path, StreamWriter writer)
        {
            Path = path;
            _writer = writer;
        }

        /// <summary>폴더에 새 녹화 파일을 연다 (이름 = 시각 + 트랙). 실패하면 null.</summary>
        public static SnapshotRecorder Open(string dir, string label)
        {
            try
            {
                Directory.CreateDirectory(dir);
                string name = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)
                              + "_" + SafeName(label) + ".jsonl.gz";
                string path = System.IO.Path.Combine(dir, name);
                var gz = new GZipStream(File.Create(path), CompressionMode.Compress);
                var writer = new StreamWriter(gz, new UTF8Encoding(false));
                return new SnapshotRecorder(path, writer);
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static string SafeName(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s ?? "")
            {
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                    sb.Append(c);
                else if (sb.Length > 0 && sb[sb.Length - 1] != '-')
                    sb.Append('-');
                if (sb.Length >= 40)
                    break;
            }
            string r = sb.ToString().Trim('-');
            return r.Length > 0 ? r : "session";
        }

        /// <summary>한 틱 기록. 실패하면 false (녹화를 닫아야 한다).</summary>
        public bool Write(Snapshot snap, bool connected, Dictionary<string, object> raw = null)
        {
            try
            {
                _writer.WriteLine(ToJson(snap, connected, raw));
                _lines++;
                if (_lines % 50 == 0)
                    _writer.Flush();
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public void Dispose()
        {
            try
            {
                _writer.Dispose();
            }
            catch (Exception)
            {
            }
        }

        // -- JSON ----------------------------------------------------------

        public static string ToJson(Snapshot snap, bool connected, Dictionary<string, object> raw = null)
        {
            var j = new Json();
            j.Open();
            j.Num("t", snap != null ? snap.T : 0.0);
            j.Bool("connected", connected);
            j.Bool("in_session", snap != null && snap.InSession);
            SessionInfo s = snap != null ? snap.Session : null;
            j.Key("session");
            j.Open();
            if (s != null)
            {
                j.Str("track", s.Track);
                j.Num("session_type", s.SessionType);
                j.Num("current_et", s.CurrentEt);
                j.Num("end_et", s.EndEt);
                j.Num("max_laps", s.MaxLaps);
                j.Num("track_len", s.TrackLength);
                j.Num("game_phase", s.GamePhase);
                j.Num("yellow_state", s.YellowState);
                j.Bytes("sector_flags", s.SectorFlags);
                j.Num("pit_speed_limit", s.PitSpeedLimitKmh);
                j.Bool("in_realtime", s.InRealtime);
                j.Num("raining", s.Raining);
                j.Num("dark_cloud", s.DarkCloud);
                j.Num("ambient_temp", s.AmbientTemp);
                j.Num("track_temp", s.TrackTemp);
                j.Num("avg_wetness", s.AvgWetness);
                j.Num("num_vehicles", s.NumVehicles);
                j.Str("status_message", s.StatusMessage);
                j.Str("history_message", s.HistoryMessage);
                j.Str("sim", s.Sim);
                j.Bool("local_yellow", s.LocalYellow);
                j.Bool("one_to_green", s.OneLapToGreen);
            }
            j.Close();
            j.Key("player");
            j.Open();
            PlayerInfo p = snap != null ? snap.Player : null;
            if (p != null)
            {
                j.Num("id", p.Id);
                j.Num("lap_number", p.LapNumber);
                j.Num("speed_kmh", p.SpeedKmh);
                j.Num("rpm", p.Rpm);
                j.Num("max_rpm", p.MaxRpm);
                j.Num("gear", p.Gear);
                j.Num("fuel", p.Fuel);
                j.Num("fuel_capacity", p.FuelCapacity);
                j.Num("water_temp", p.WaterTemp);
                j.Num("oil_temp", p.OilTemp);
                j.Bool("overheating", p.Overheating);
                j.Bool("detached", p.Detached);
                j.Num("front_wing_height", p.FrontWingHeight);
                j.Bytes("dent_severity", p.DentSeverity);
                j.Num("last_impact_et", p.LastImpactEt);
                j.Num("last_impact_mag", p.LastImpactMag);
                j.Bool("in_pitlane", p.InPitLane);
                j.Bool("speed_limiter", p.SpeedLimiter);
                // 조향 값이 없는 원천(iRacing)은 null — 리플레이가 얼라인 판정을 쉬게 (HasSteerData)
                j.NumOrNull("steering", p.HasSteerData ? p.Steering : (double?)null);
                j.NumOrNull("yaw_rate", p.HasSteerData ? p.YawRate : (double?)null);
                j.NumOrNull("lat_vel", p.HasSteerData ? p.LatVel : (double?)null);
                j.Key("wheels");
                j.OpenArray();
                foreach (WheelInfo w in p.Wheels ?? new WheelInfo[0])
                {
                    j.Open();
                    j.Num("brake_temp", w.BrakeTemp);
                    j.Num("pressure", w.Pressure);
                    j.Doubles("temps", w.Temps);
                    j.Num("carcass_temp", w.CarcassTemp);
                    j.Num("wear", w.Wear);
                    j.Bool("flat", w.Flat);
                    j.Bool("detached", w.Detached);
                    j.Close();
                }
                j.CloseArray();
                j.Bool("has_spotter", p.HasSpotter);
                j.Num("cars_left", p.CarsLeft);
                j.Num("cars_right", p.CarsRight);
                j.Bool("water_warning", p.WaterWarning);
                j.Bool("oil_warning", p.OilWarning);
                j.Bool("repair_flag", p.RepairFlag);
            }
            j.Close();
            j.Key("vehicles");
            j.OpenArray();
            if (snap != null && snap.Vehicles != null)
            {
                foreach (VehicleInfo v in snap.Vehicles)
                {
                    j.Open();
                    j.Num("id", v.Id);
                    j.Str("driver", v.Driver);
                    j.Str("vehicle", v.VehicleName);
                    j.Str("cls", v.Class);
                    j.Bool("is_player", v.IsPlayer);
                    j.Num("place", v.Place);
                    j.Num("total_laps", v.TotalLaps);
                    j.Num("lap_dist", v.LapDist);
                    j.Num("path_lat", v.PathLateral);
                    j.Num("sector", v.Sector);
                    j.Num("last_lap", v.LastLap);
                    j.Num("best_lap", v.BestLap);
                    j.Num("last_s1", v.LastS1);
                    j.Num("last_s2", v.LastS2);
                    j.Num("time_behind_next", v.TimeBehindNext);
                    j.Num("laps_behind_next", v.LapsBehindNext);
                    j.Num("time_behind_leader", v.TimeBehindLeader);
                    j.Bool("in_pits", v.InPits);
                    j.Num("pit_state", v.PitState);
                    j.Num("num_pitstops", v.NumPitstops);
                    j.Num("num_penalties", v.NumPenalties);
                    j.Num("finish_status", v.FinishStatus);
                    j.Bool("flag_blue", v.FlagBlue);
                    j.Num("estimated_lap", v.EstimatedLap);
                    j.Num("time_into_lap", v.TimeIntoLap);
                    j.Num("lap_start_et", v.LapStartEt);
                    j.Bool("in_garage", v.InGarage);
                    j.Doubles("pos", v.Pos);
                    j.Close();
                }
            }
            j.CloseArray();
            if (raw != null && raw.Count > 0)
            {
                j.Key("raw");
                j.Open();
                foreach (KeyValuePair<string, object> kv in raw)
                    j.Any(kv.Key, kv.Value);
                j.Close();
            }
            j.Close();
            return j.ToString();
        }

        /// <summary>쉼표만 챙기는 아주 작은 JSON 작성기 (외부 라이브러리 없이 net48에서).</summary>
        private sealed class Json
        {
            private readonly StringBuilder _sb = new StringBuilder(4096);
            private bool _needComma;

            private void Sep()
            {
                if (_needComma)
                    _sb.Append(',');
                _needComma = true;
            }

            public void Open()
            {
                if (_sb.Length > 0 && _sb[_sb.Length - 1] != ':')
                    Sep();
                _sb.Append('{');
                _needComma = false;
            }

            public void Close()
            {
                _sb.Append('}');
                _needComma = true;
            }

            public void OpenArray()
            {
                _sb.Append('[');
                _needComma = false;
            }

            public void CloseArray()
            {
                _sb.Append(']');
                _needComma = true;
            }

            public void Key(string k)
            {
                Sep();
                Quote(k);
                _sb.Append(':');
                _needComma = false;
            }

            public void Num(string k, double v)
            {
                Key(k);
                Number(v);
            }

            public void NumOrNull(string k, double? v)
            {
                Key(k);
                if (v.HasValue)
                    Number(v.Value);
                else
                    _sb.Append("null");
                _needComma = true;
            }

            public void Bool(string k, bool v)
            {
                Key(k);
                _sb.Append(v ? "true" : "false");
                _needComma = true;
            }

            public void Str(string k, string v)
            {
                Key(k);
                Quote(v ?? "");
                _needComma = true;
            }

            public void Bytes(string k, byte[] v)
            {
                Key(k);
                _sb.Append('[');
                if (v != null)
                {
                    for (int i = 0; i < v.Length; i++)
                    {
                        if (i > 0)
                            _sb.Append(',');
                        _sb.Append(v[i].ToString(CultureInfo.InvariantCulture));
                    }
                }
                _sb.Append(']');
                _needComma = true;
            }

            public void Doubles(string k, double[] v)
            {
                Key(k);
                _sb.Append('[');
                if (v != null)
                {
                    for (int i = 0; i < v.Length; i++)
                    {
                        if (i > 0)
                            _sb.Append(',');
                        Number(v[i]);
                    }
                }
                _sb.Append(']');
                _needComma = true;
            }

            public void Any(string k, object v)
            {
                if (v == null)
                {
                    Key(k);
                    _sb.Append("null");
                    _needComma = true;
                }
                else if (v is bool)
                    Bool(k, (bool)v);
                else if (v is string)
                    Str(k, (string)v);
                else
                    Num(k, Convert.ToDouble(v, CultureInfo.InvariantCulture));
            }

            private void Number(double v)
            {
                if (double.IsNaN(v) || double.IsInfinity(v))
                    v = 0.0;
                _sb.Append(v.ToString("R", CultureInfo.InvariantCulture));
                _needComma = true;
            }

            private void Quote(string s)
            {
                _sb.Append('"');
                foreach (char c in s)
                {
                    switch (c)
                    {
                        case '"': _sb.Append("\\\""); break;
                        case '\\': _sb.Append("\\\\"); break;
                        case '\n': _sb.Append("\\n"); break;
                        case '\r': _sb.Append("\\r"); break;
                        case '\t': _sb.Append("\\t"); break;
                        default:
                            if (c < 0x20)
                                _sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                            else
                                _sb.Append(c);
                            break;
                    }
                }
                _sb.Append('"');
            }

            public override string ToString()
            {
                return _sb.ToString();
            }
        }
    }
}
