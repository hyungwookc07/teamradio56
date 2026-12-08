"""
사전 캐시 대상 (톤, 텍스트) 전체를 "톤\t텍스트" 정렬·중복 제거로 출력.

C# 러너의 --dump-pregen 출력과 diff해 멘트 데이터/슬롯 포매팅 포팅을
검증한다 (simhub/verify/replay-check.sh가 사용).

--sentences는 문장 단위 사전 생성 대상(C# --dump-sentences와 diff),
--seg-names는 그 세그먼트 파일명(C# --dump-seg-names와 diff).

--voice는 무전 목소리 (voices.py) — 그 목소리의 언어로 열거하고, 파일명은 그 목소리의
클립 키로 (C# --voice와 diff). 없으면 --lang (기본 en)과 kokoro bm_george.

사용법: python tools/dump_pregen.py [--out f] [--voice ko-m1 | --lang ko]
        python tools/dump_pregen.py --sentences|--seg-names [--tiers 1,2,3] [--voice ko-f4]
"""

from __future__ import annotations

import argparse
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

from messages import set_language                            # noqa: E402
from radio_assemble import segment_file_name                  # noqa: E402
from voice import (PhrasePool, iter_pregen_sentences,         # noqa: E402
                   iter_pregen_texts, lines_file)


def _cache_name_line(tone: str, text: str, voice: str = "bm_george") -> str:
    """톤, 팩 파일명, edge 파일명, 텍스트 — replay-check가 팩 열만 C#
    VoiceCache.WholeFileName(--dump-cache-names)과 대조한다 (edge는 단독 앱 전용)."""
    from tts import EdgeTTSEngine, _cache_path
    from voices import clip_key

    kokoro = os.path.basename(_cache_path("", clip_key(voice, tone, text), ext="wav"))
    extra, pitch = EdgeTTSEngine.TONE_DELIVERY.get(
        tone, EdgeTTSEngine.TONE_DELIVERY["casual"])
    rate = f"{10 + extra:+d}%"
    edge = os.path.basename(
        _cache_path("", f"edge|en-GB-RyanNeural|{rate}|{pitch}|{text}"))
    return f"{tone}\t{kokoro}\t{edge}\t{text}"


def _seg_name_line(tone: str, sentence: str, voice: str = "bm_george") -> str:
    """C# VoiceCache.SegmentFileName과 대조 — 런타임 조립이 찾는 그 이름."""
    return f"{tone}\t{segment_file_name(sentence, tone, voice)}\t{sentence}"


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default=None)
    parser.add_argument("--lang", default="en", choices=("en", "ko"))
    parser.add_argument("--voice", default=None,
                        help="무전 목소리 ID (voices.py) — 언어와 파일명 키를 정한다")
    parser.add_argument("--cache-names", action="store_true",
                        help="캐시 파일명 규약 대조용 덤프 (C# --dump-cache-names와 diff)")
    parser.add_argument("--sentences", action="store_true",
                        help="문장 단위 사전 생성 대상 (C# --dump-sentences와 diff)")
    parser.add_argument("--seg-names", action="store_true",
                        help="세그먼트 파일명 (C# --dump-seg-names와 diff)")
    parser.add_argument("--tiers", default="1,2,3",
                        help="문장 단계 목록 (예: 1 또는 1,2)")
    args = parser.parse_args()

    import voices
    voice = "bm_george"
    lang = args.lang
    if args.voice:
        v = voices.get(args.voice)
        voice, lang = v.key_voice, v.lang
    set_language(lang)
    if args.sentences or args.seg_names:
        tiers = tuple(int(t) for t in args.tiers.split(",") if t.strip())
        pairs = set(iter_pregen_sentences(tiers))
        if args.seg_names:
            items = sorted(_seg_name_line(tone, s, voice) for tone, s in pairs)
        else:
            items = sorted(f"{tone}\t{s}" for tone, s in pairs)
    else:
        pool = PhrasePool(lines_file(lang))
        pairs = set(iter_pregen_texts(pool))
        if args.cache_names:
            items = sorted(_cache_name_line(tone, text, voice) for tone, text in pairs)
        else:
            items = sorted(f"{tone}\t{text}" for tone, text in pairs)

    out = open(args.out, "w", encoding="utf-8") if args.out else sys.stdout
    for line in items:
        out.write(line + "\n")
    if args.out:
        out.close()
        what = "사전 생성 문장" if (args.sentences or args.seg_names) else "사전 캐시 텍스트"
        print(f"{what} {len(items)}개 → {args.out}", file=sys.stderr)
    return 0


if __name__ == "__main__":
    sys.exit(main())
