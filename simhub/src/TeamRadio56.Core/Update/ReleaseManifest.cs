using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using TeamRadio56.Core.Logic;

namespace TeamRadio56.Core.Update
{
    public sealed class AudioAsset
    {
        public string Name { get; }
        public string Sha256 { get; }
        /// <summary>바이트 수 — 매니페스트에 audio_size가 없으면 -1.</summary>
        public long Size { get; }

        public AudioAsset(string name, string sha256, long size)
        {
            Name = name;
            Sha256 = sha256;
            Size = size;
        }
    }

    /// <summary>
    /// 변경분 음성 팩 — 이전 팩(From)이 설치된 사용자는 이 zip 하나만 받는다 (새 팩에만 있는 클립).
    /// 매니페스트 키 audio_delta_from · audio_delta_asset · audio_delta_sha256 · audio_delta_size.
    /// </summary>
    public sealed class AudioDelta
    {
        public string From { get; }
        public AudioAsset Asset { get; }

        public AudioDelta(string from, AudioAsset asset)
        {
            From = from;
            Asset = asset;
        }
    }

    /// <summary>한 목소리의 음성 팩 (매니페스트 audio_* / audio_ko_m1_* 키).</summary>
    public sealed class AudioPackEntry
    {
        public static readonly AudioPackEntry None =
            new AudioPackEntry("", "", new AudioAsset[0], null, null);

        public string Pack { get; }
        public string Tag { get; }
        public IReadOnlyList<AudioAsset> Assets { get; }
        public AudioDelta Delta { get; }
        public string DeltaError { get; }

        public AudioPackEntry(string pack, string tag, IReadOnlyList<AudioAsset> assets,
                              AudioDelta delta, string deltaError)
        {
            Pack = pack;
            Tag = tag;
            Assets = assets;
            Delta = delta;
            DeltaError = deltaError;
        }
    }

    /// <summary>
    /// 릴리스 매니페스트 (teamradio56-release.txt) — UTF-8 key=value 줄, '#' 주석,
    /// 모르는 키는 무시. GitHub API/JSON 없이 releases/latest/download 로 받는다.
    /// </summary>
    public sealed class ReleaseManifest
    {
        public const int SupportedFormat = 1;
        public const string FileName = "teamradio56-release.txt";

        public int Format { get; private set; }
        public string Version { get; private set; }
        public string Tag { get; private set; }
        public string PluginAsset { get; private set; }
        public string PluginSha256 { get; private set; }
        public string Notes { get; private set; } = "";

        // 목소리별 음성 팩 — 영어(en-george)는 audio_* 키(예전 플러그인도 읽는다), 다른 목소리는
        // audio_<꼬리>_* 키 (ko-m1 → audio_ko_m1_pack …, 꼬리 = RadioVoiceInfo.FolderSuffix).
        // 예전 플러그인은 모르는 키를 무시한다.
        private Dictionary<string, AudioPackEntry> _packs =
            new Dictionary<string, AudioPackEntry>(StringComparer.Ordinal);
        private AudioPackEntry _audio = AudioPackEntry.None;

        /// <summary>아래 Audio* 값이 가리키는 목소리 (ForVoice로 고른다, 기본 en-george).</summary>
        public string Voice { get; private set; } = RadioVoices.DefaultId;

        public string AudioPack => _audio.Pack;
        public string AudioTag => _audio.Tag;
        public IReadOnlyList<AudioAsset> AudioAssets => _audio.Assets;

        /// <summary>변경분 음성 팩 (없거나 형식이 틀리면 null — 그때는 전체 팩을 받는다).</summary>
        public AudioDelta AudioDelta => _audio.Delta;

        /// <summary>
        /// audio_delta_* 키가 있는데 쓸 수 없는 이유 (없으면 null). 사용자 PC는 전체 팩으로 넘어가면 되니
        /// 매니페스트 전체를 거부하지 않는다 — 릴리스 검사(ReleaseCheck)가 이것으로 막는다.
        /// </summary>
        public string AudioDeltaError => _audio.DeltaError;

        /// <summary>
        /// 같은 릴리스를 목소리 voiceId의 음성 팩으로 본다 — Audio* 값이 그 목소리 것이 된다
        /// (매니페스트에 그 목소리 팩이 없으면 HasAudioPack false). 플러그인 값은 그대로.
        /// </summary>
        public ReleaseManifest ForVoice(string voiceId)
        {
            RadioVoiceInfo v = RadioVoices.Get(voiceId);
            var copy = (ReleaseManifest)MemberwiseClone();
            copy.Voice = v.Id;
            AudioPackEntry entry;
            copy._audio = _packs.TryGetValue(v.Id, out entry) ? entry : AudioPackEntry.None;
            return copy;
        }

        /// <summary>이 매니페스트에 음성 팩이 있는 목소리 ID (RadioVoices 순서).</summary>
        public IReadOnlyList<string> VoicesWithPack
        {
            get
            {
                var ids = new List<string>();
                foreach (RadioVoiceInfo v in RadioVoices.All)
                {
                    if (_packs.ContainsKey(v.Id))
                        ids.Add(v.Id);
                }
                return ids;
            }
        }

        public bool HasAudioPack => AudioPack.Length > 0;

        /// <summary>설치된 팩이 installedPack일 때 받을 크기 — 변경분이 맞으면 그 zip, 아니면 전체 (모르면 -1).</summary>
        public long AudioDownloadSize(string installedPack)
        {
            if (AudioDeltaApplies(installedPack))
                return AudioDelta.Asset.Size;
            return AudioTotalSize;
        }

        /// <summary>설치된 팩(표식, incomplete:… 아님)이 변경분의 이전 팩인가.</summary>
        public bool AudioDeltaApplies(string installedPack)
        {
            return AudioDelta != null && !string.IsNullOrEmpty(installedPack)
                && string.Equals(installedPack, AudioDelta.From, StringComparison.Ordinal);
        }

        /// <summary>음성 팩 전체 크기 — 하나라도 모르면 -1.</summary>
        public long AudioTotalSize
        {
            get
            {
                long sum = 0;
                foreach (AudioAsset a in AudioAssets)
                {
                    if (a.Size < 0)
                        return -1;
                    sum += a.Size;
                }
                return AudioAssets.Count > 0 ? sum : -1;
            }
        }

        // 태그·자산 이름·팩 ID는 URL 경로와 로컬 파일명이 되므로 안전 문자만 허용
        private static readonly Regex SafeName = new Regex(
            @"^[A-Za-z0-9][A-Za-z0-9._-]{0,127}$", RegexOptions.CultureInvariant);

        public static bool IsSafeName(string s) =>
            s != null && SafeName.IsMatch(s) && !s.Contains("..");

        public static ReleaseManifest Parse(string text)
        {
            if (text == null)
                throw Bad("빈 매니페스트");
            var kv = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string raw in text.TrimStart('﻿').Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#')
                    continue;
                int eq = line.IndexOf('=');
                if (eq <= 0)
                    continue;
                kv[line.Substring(0, eq).Trim().ToLowerInvariant()] = line.Substring(eq + 1).Trim();
            }

            var m = new ReleaseManifest();
            string fmt = Required(kv, "format");
            if (!int.TryParse(fmt, NumberStyles.None, CultureInfo.InvariantCulture, out int format)
                || format < 1)
                throw Bad("format 값이 잘못됨: " + fmt);
            if (format > SupportedFormat)
                throw new UpdateException(UpdateErrorKind.UnsupportedFormat,
                    "매니페스트 format=" + format + " — 이 플러그인은 " + SupportedFormat
                    + "까지만 안다. 수동으로 업데이트해야 한다");
            m.Format = format;

            m.Version = Required(kv, "version");
            if (!PluginVersion.IsStrict(m.Version))
                throw Bad("version은 x.y.z 숫자여야 한다: " + m.Version);
            m.Tag = SafeValue(kv, "tag");
            m.PluginAsset = SafeValue(kv, "plugin_asset");
            if (!m.PluginAsset.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                throw Bad("plugin_asset은 .zip이어야 한다: " + m.PluginAsset);
            m.PluginSha256 = Hash(Required(kv, "plugin_sha256"), "plugin_sha256");

            kv.TryGetValue("notes", out string notes);
            m.Notes = notes ?? "";

            foreach (RadioVoiceInfo v in RadioVoices.All)
            {
                AudioPackEntry entry = ParseAudio(kv, KeyPrefix(v));
                if (entry != null)
                    m._packs[v.Id] = entry;
            }
            m._audio = m._packs.TryGetValue(m.Voice, out AudioPackEntry en) ? en : AudioPackEntry.None;
            return m;
        }

        /// <summary>목소리의 매니페스트 키 앞부분 — en-george "audio_", ko-m1 "audio_ko_m1_".</summary>
        public static string KeyPrefix(RadioVoiceInfo voice)
        {
            return "audio" + voice.FolderSuffix + "_";
        }

        /// <summary>
        /// 한 목소리의 음성 팩 키 (p = "audio_" / "audio_ko_m1_") — 팩 키가 없으면 null.
        /// 팩·자산 키가 틀리면 매니페스트 전체를 거부한다 (릴리스 게이트가 미리 막는다).
        /// </summary>
        private static AudioPackEntry ParseAudio(Dictionary<string, string> kv, string p)
        {
            kv.TryGetValue(p + "pack", out string pack);
            if (string.IsNullOrEmpty(pack))
                return null;
            if (!IsSafeName(pack))
                throw Bad(p + "pack 이름이 잘못됨: " + pack);
            string tag = SafeValue(kv, p + "tag");
            string[] names = SplitList(Required(kv, p + "assets"));
            string[] hashes = SplitList(Required(kv, p + "sha256"));
            if (names.Length == 0)
                throw Bad(p + "assets가 비었음");
            if (hashes.Length != names.Length)
                throw Bad(p + "assets(" + names.Length + ")와 " + p + "sha256("
                          + hashes.Length + ") 개수가 다름");
            string[] sizes = null;
            if (kv.TryGetValue(p + "size", out string sizeList) && sizeList.Length > 0)
            {
                sizes = SplitList(sizeList);
                if (sizes.Length != names.Length)
                    throw Bad(p + "size 개수가 " + p + "assets와 다름");
            }
            var assets = new List<AudioAsset>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < names.Length; i++)
            {
                if (!IsSafeName(names[i])
                    || !names[i].EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    throw Bad(p + "assets 이름이 잘못됨: " + names[i]);
                if (!seen.Add(names[i]))
                    throw Bad(p + "assets 중복: " + names[i]);
                long size = -1;
                if (sizes != null
                    && (!long.TryParse(sizes[i], NumberStyles.None,
                                       CultureInfo.InvariantCulture, out size) || size <= 0))
                    throw Bad(p + "size 값이 잘못됨: " + sizes[i]);
                assets.Add(new AudioAsset(names[i], Hash(hashes[i], p + "sha256"), size));
            }
            string deltaError;
            AudioDelta delta = ParseDelta(kv, p, pack, seen, out deltaError);
            return new AudioPackEntry(pack, tag, assets, delta, deltaError);
        }

        /// <summary>변경분 키 — 틀리면 null, 사유는 deltaError (매니페스트는 그대로 쓴다).</summary>
        private static AudioDelta ParseDelta(Dictionary<string, string> kv, string p, string pack,
                                             HashSet<string> assetNames, out string deltaError)
        {
            deltaError = null;
            kv.TryGetValue(p + "delta_from", out string from);
            kv.TryGetValue(p + "delta_asset", out string name);
            kv.TryGetValue(p + "delta_sha256", out string sha);
            kv.TryGetValue(p + "delta_size", out string sizeText);
            if (string.IsNullOrEmpty(from) && string.IsNullOrEmpty(name)
                && string.IsNullOrEmpty(sha) && string.IsNullOrEmpty(sizeText))
                return null;
            string why = null;
            long size = 0;
            if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(name)
                || string.IsNullOrEmpty(sha) || string.IsNullOrEmpty(sizeText))
                why = p + "delta_from·asset·sha256·size 중 일부만 있음";
            else if (!IsSafeName(from) || from == pack)
                why = p + "delta_from 값이 잘못됨: " + from;
            else if (!IsSafeName(name) || !name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                     || assetNames.Contains(name))
                why = p + "delta_asset 이름이 잘못됨: " + name;
            else if (!Sha256Util.IsHex64(sha))
                why = p + "delta_sha256는 64자리 16진수여야 한다: " + sha;
            else if (!long.TryParse(sizeText, NumberStyles.None, CultureInfo.InvariantCulture, out size) || size <= 0)
                why = p + "delta_size 값이 잘못됨: " + sizeText;
            if (why != null)
            {
                deltaError = why;
                return null;
            }
            return new AudioDelta(from, new AudioAsset(name, sha.ToLowerInvariant(), size));
        }

        private static string Required(Dictionary<string, string> kv, string key)
        {
            if (!kv.TryGetValue(key, out string v) || v.Length == 0)
                throw Bad("필수 키 없음: " + key);
            return v;
        }

        private static string SafeValue(Dictionary<string, string> kv, string key)
        {
            string v = Required(kv, key);
            if (!IsSafeName(v))
                throw Bad(key + " 값에 허용되지 않는 문자: " + v);
            return v;
        }

        private static string Hash(string v, string key)
        {
            if (!Sha256Util.IsHex64(v))
                throw Bad(key + "는 64자리 16진수여야 한다: " + v);
            return v.ToLowerInvariant();
        }

        private static string[] SplitList(string v)
        {
            var list = new List<string>();
            foreach (string part in v.Split(','))
            {
                string t = part.Trim();
                if (t.Length > 0)
                    list.Add(t);
            }
            return list.ToArray();
        }

        private static UpdateException Bad(string message) =>
            new UpdateException(UpdateErrorKind.BadManifest, message);
    }
}
