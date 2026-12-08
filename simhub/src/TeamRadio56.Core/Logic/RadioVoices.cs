using System;

namespace TeamRadio56.Core.Logic
{
    /// <summary>무전 목소리 하나 — 음성 팩 하나와 짝 (voices.py RadioVoice).</summary>
    public sealed class RadioVoiceInfo
    {
        public RadioVoiceInfo(string id, string lang, string engine, string name, string folderSuffix)
        {
            Id = id;
            Lang = lang;
            Engine = engine;
            Name = name;
            FolderSuffix = folderSuffix;
        }

        /// <summary>설정 값 (PluginSettings.RadioVoice) · 매니페스트 키의 목소리 이름.</summary>
        public string Id { get; private set; }

        /// <summary>무전 언어 — Messages.SetLanguage.</summary>
        public string Lang { get; private set; }

        /// <summary>클립 키의 엔진 — kokoro | supertonic3.</summary>
        public string Engine { get; private set; }

        /// <summary>엔진 안의 목소리 이름 (bm_george, M1, F4).</summary>
        public string Name { get; private set; }

        /// <summary>
        /// 음성 팩 폴더 이름 꼬리 — 영어 팩은 audio_cache 그대로(""), 다른 목소리는
        /// audio_cache_ko_m1처럼 옆 폴더. 목소리를 바꿔도 받아 둔 팩은 그대로 남는다.
        /// </summary>
        public string FolderSuffix { get; private set; }

        public bool IsKo
        {
            get { return Lang == "ko"; }
        }

        /// <summary>클립 키·파일명 함수의 voice 인자 — kokoro는 이름만, 그 밖은 "엔진|이름".</summary>
        public string KeyVoice
        {
            get { return Engine == "kokoro" ? Name : Engine + "|" + Name; }
        }
    }

    /// <summary>
    /// 무전 목소리 목록 — voices.py VOICES와 같은 표 (replay-check가 파일명 규약으로 대조).
    ///
    ///   en-george  영어   kokoro      bm_george  (Apache 2.0)
    ///   ko-m1      한국어 supertonic3  M1 남성    (OpenRAIL-M — AI 합성 음성임을 밝힌다)
    ///   ko-f4      한국어 supertonic3  F4 여성
    ///
    /// 목소리마다 음성 팩이 따로 있고, 팩 클립 파일명은 md5("{엔진}|{이름}|{톤}|{문장}") 앞 20자.
    /// "supertonic3"은 모델과 렌더 설정(품질 16, 시드 고정, 노이즈 온도 0.7, 톤별 속도)을 함께 가리킨다.
    /// </summary>
    public static class RadioVoices
    {
        public const string DefaultId = "en-george";

        public static readonly RadioVoiceInfo[] All =
        {
            new RadioVoiceInfo("en-george", "en", "kokoro", "bm_george", ""),
            new RadioVoiceInfo("ko-m1", "ko", "supertonic3", "M1", "_ko_m1"),
            new RadioVoiceInfo("ko-f4", "ko", "supertonic3", "F4", "_ko_f4"),
        };

        public static RadioVoiceInfo Default
        {
            get { return All[0]; }
        }

        /// <summary>ID로 찾기 — 없으면 null.</summary>
        public static RadioVoiceInfo Find(string id)
        {
            foreach (RadioVoiceInfo v in All)
            {
                if (string.Equals(v.Id, id, StringComparison.Ordinal))
                    return v;
            }
            return null;
        }

        /// <summary>ID로 찾기 — 모르는 값(옛 설정·오타)은 영어 기본 목소리.</summary>
        public static RadioVoiceInfo Get(string id)
        {
            return Find(id) ?? Default;
        }

        /// <summary>클립 키 voice 인자의 목소리 — 모르는 값은 null (voices.lang_of는 en).</summary>
        public static RadioVoiceInfo FindByKeyVoice(string keyVoice)
        {
            foreach (RadioVoiceInfo v in All)
            {
                if (string.Equals(v.KeyVoice, keyVoice, StringComparison.Ordinal))
                    return v;
            }
            return null;
        }

        /// <summary>클립 키 앞부분 — "bm_george" → "kokoro|bm_george", "supertonic3|M1" → 그대로.</summary>
        public static string ClipPrefix(string voice)
        {
            string v = voice ?? VoiceCache.DefaultVoice;
            return v.IndexOf('|') >= 0 ? v : "kokoro|" + v;
        }
    }
}
