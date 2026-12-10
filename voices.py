"""
무전 목소리 (음성 팩) 목록 — C# RadioVoices와 같은 표.

목소리마다 음성 팩이 하나씩 있다. 팩 클립 파일명은 md5("{엔진}|{이름}|{톤}|{문장}")의
앞 20자 (+ "_rfx3.wav" / "_seg1.wav") — 엔진·이름이 다르면 파일명도 다르다.

  en-george  영어   kokoro      bm_george  (Apache 2.0)
  ko-m1      한국어 supertonic3  M1 남성    (OpenRAIL-M — AI 합성 음성임을 밝힌다)
  ko-f4      한국어 supertonic3  F4 여성

"supertonic3"은 모델(Supertone/supertonic-3)과 렌더 설정을 함께 가리킨다 — 품질 16단계,
문장마다 시드 1234 고정, 노이즈 온도 0.7, 톤별 속도(urgent 1.15 · casual 1.0). 렌더 설정을
바꾸면 엔진 이름을 바꿔(예 supertonic3b) 옛 클립과 섞이지 않게 한다.

kokoro 목소리는 옛 규약 그대로 voice 인자에 이름만 ("bm_george") 넘겨도 된다 —
clip_prefix가 "kokoro|"를 붙인다. 다른 엔진은 "엔진|이름" ("supertonic3|M1").
"""

from __future__ import annotations

from dataclasses import dataclass


@dataclass(frozen=True)
class RadioVoice:
    id: str             # 설정 값 (C# PluginSettings.RadioVoice)
    lang: str           # 무전 언어 (messages.set_language)
    engine: str         # 클립 키의 엔진 — kokoro | supertonic3
    name: str           # 엔진 안의 목소리 이름
    descriptor: str     # 음성 팩 기술자 (저장소 루트 기준)
    pack_prefix: str    # 팩 ID 앞부분 (숫자 꼬리를 붙인다 — kokoro-v017, supertonic3-ko-m1-v001)
    requirements: str   # 렌더 잡 pip 요구 파일

    @property
    def key_voice(self) -> str:
        """클립 키·파일명 함수의 voice 인자 — kokoro는 이름만, 그 밖은 "엔진|이름"."""
        return self.name if self.engine == "kokoro" else f"{self.engine}|{self.name}"


VOICES = (
    RadioVoice("en-george", "en", "kokoro", "bm_george", "voice_lines/audio_pack.txt",
               "kokoro-v", "tools/requirements-pack.txt"),
    RadioVoice("ko-m1", "ko", "supertonic3", "M1", "voice_lines/audio_pack_ko_m1.txt",
               "supertonic3-ko-m1-v", "tools/requirements-pack-ko.txt"),
    RadioVoice("ko-f4", "ko", "supertonic3", "F4", "voice_lines/audio_pack_ko_f4.txt",
               "supertonic3-ko-f4-v", "tools/requirements-pack-ko.txt"),
)
BY_ID = {v.id: v for v in VOICES}
DEFAULT = VOICES[0]


def get(voice_id: str) -> RadioVoice:
    try:
        return BY_ID[voice_id]
    except KeyError:
        raise ValueError(f"모르는 무전 목소리: {voice_id!r} (가능: {', '.join(BY_ID)})") from None


def lang_of(key_voice: str) -> str:
    """클립 키 voice 인자("bm_george", "supertonic3|M1")의 언어 — 모르는 목소리는 en."""
    for v in VOICES:
        if v.key_voice == key_voice:
            return v.lang
    return "en"


def clip_prefix(voice: str) -> str:
    """클립 키 앞부분 — "bm_george" → "kokoro|bm_george", "supertonic3|M1" → 그대로."""
    return voice if "|" in voice else f"kokoro|{voice}"


def clip_key(voice: str, tone: str, text: str) -> str:
    return f"{clip_prefix(voice)}|{tone}|{text}"


def pack_id_ok(voice: RadioVoice, pack: str) -> bool:
    """팩 ID가 이 목소리 것인가 — 앞부분 + 숫자 꼬리 (한국어 팩을 영어 ID로 내지 않게)."""
    rest = pack[len(voice.pack_prefix):] if pack.startswith(voice.pack_prefix) else ""
    return rest.isdigit() and rest.isascii()


def _main(argv) -> int:
    """워크플로용 — 표준 라이브러리만 (python3 -I voices.py …).

      env <id> [pack]   GITHUB_ENV 줄 (VOICE_LANG, VOICE_ENGINE, VOICE_NAME, DESC, PACK_PREFIX, REQ) —
                        pack을 주면 이 목소리 ID 규칙(앞부분 + 숫자)인지도 본다
      list              목소리 ID (한 줄에 하나)
    """
    if argv[:1] == ["list"]:
        for v in VOICES:
            print(v.id)
        return 0
    if len(argv) in (2, 3) and argv[0] == "env":
        try:
            v = get(argv[1])
        except ValueError as e:
            print(f"::error::{e}", file=sys.stderr)
            return 1
        if len(argv) == 3 and not pack_id_ok(v, argv[2]):
            print(f"::error::팩 ID {argv[2]!r}는 목소리 {v.id} 것이 아닙니다 — {v.pack_prefix}<숫자> "
                  f"(예 {v.pack_prefix}001)", file=sys.stderr)
            return 1
        print(f"VOICE_LANG={v.lang}")
        print(f"VOICE_ENGINE={v.engine}")
        print(f"VOICE_NAME={v.name}")
        print(f"DESC={v.descriptor}")
        print(f"PACK_PREFIX={v.pack_prefix}")
        print(f"REQ={v.requirements}")
        return 0
    print("사용법: voices.py env <id> [pack] | list", file=sys.stderr)
    return 2


if __name__ == "__main__":
    import sys
    raise SystemExit(_main(sys.argv[1:]))
