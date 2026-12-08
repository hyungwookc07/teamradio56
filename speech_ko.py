"""
한국어 합성 전용 읽기 변환 — Supertonic은 숫자·영문을 제대로 읽지 못한다 ("P3", "2.4초", "GT3").

음성 팩의 클립 이름(캐시 키)과 자막은 원문을 쓰고, 합성 입력만 이 변환을 거친다
(messages.speech_text가 영어 kokoro에 하는 일과 같다). 그래서 C# 대응은 없다 —
플러그인은 합성하지 않고 원문 키로 클립을 찾는다.

규칙:
  - P{n} (순위)            → "피 " + 영어 숫자 한글 표기 (P3 "피 쓰리", P24 "피 트웬티포") — 무전 관례
  - GT3 / GTE / FCY        → "지티 쓰리" / "지티이" / "에프씨와이"
  - 소수                    → 한자어 + "점" + 한 자리씩 (1.3초 "일 점 삼 초", 21.0초 "이십일 점 영 초")
  - 고유어로 세는 단위       → 대·계단·시간·번·랩은 20까지 고유어 (2대 "두 대", 3계단 "세 계단",
                              1시간 "한 시간", 2랩 "두 랩"), 그 위는 한자어 ("이십사 시간", "삼십육 랩")
  - 그 밖의 정수            → 한자어 (2초 "이 초", 35도 "삼십오 도", 섹터 2 "섹터 이", 3위 "삼 위")
  - "/" (목록), "—" (페널티 머리) → 쉼표
변환 뒤 숫자·라틴 문자가 남으면 ValueError (렌더가 이상한 소리를 내지 않게 — 셀프테스트가 팩 전체를 돌린다).
"""

from __future__ import annotations

import re

_SINO_DIGITS = ("영", "일", "이", "삼", "사", "오", "육", "칠", "팔", "구")
_SINO_UNITS = ((10000, "만"), (1000, "천"), (100, "백"), (10, "십"))

# 고유어 수 관형형 (단위 앞) — 1~9, 10·20의 자리
_NATIVE_ONES = ("", "한", "두", "세", "네", "다섯", "여섯", "일곱", "여덟", "아홉")
_NATIVE_TENS = {10: "열", 20: "스무"}
NATIVE_MAX = 20
# 고유어로 세는 단위 (숫자 바로 뒤에 붙는다)
_NATIVE_COUNTERS = ("대", "계단", "시간", "번", "랩")

# 영어 숫자의 한글 표기 — 순위(P{n}) 읽기
_EN_ONES = ("", "원", "투", "쓰리", "포", "파이브", "식스", "세븐", "에잇", "나인")
_EN_TEENS = ("텐", "일레븐", "투엘브", "써틴", "포틴", "피프틴", "식스틴", "세븐틴", "에잇틴", "나인틴")
_EN_TENS = ("", "", "트웬티", "써티", "포티", "피프티", "식스티", "세븐티", "에잇티", "나인티")

_WORDS = (("GT3", "지티 쓰리"), ("GTE", "지티이"), ("FCY", "에프씨와이"))

_POS = re.compile(r"\bP(\d{1,3})\b")
_DECIMAL = re.compile(r"(\d+)\.(\d+)")
_NATIVE = re.compile(r"(\d+)(?=\s?(?:" + "|".join(_NATIVE_COUNTERS) + "))")
_INT = re.compile(r"\d+")
_LEFTOVER = re.compile(r"[0-9A-Za-z]")


def sino(n: int) -> str:
    """한자어 수 — 0 "영", 11 "십일", 105 "백오", 2024 "이천이십사"."""
    if n < 0:
        return "마이너스 " + sino(-n)
    if n == 0:
        return "영"
    out = []
    for unit, name in _SINO_UNITS:
        q, n = divmod(n, unit)
        if q:
            # "일십"·"일백"·"일천"은 "십"·"백"·"천" (만은 "일만"도 쓰지만 여기선 "만")
            out.append(("" if q == 1 else sino(q)) + name)
    if n:
        out.append(_SINO_DIGITS[n])
    return "".join(out)


def native(n: int) -> str:
    """고유어 관형형 (단위 앞) — 1 "한", 2 "두", 13 "열세", 20 "스무". NATIVE_MAX 위는 한자어."""
    if not 1 <= n <= NATIVE_MAX:
        return sino(n)
    if n == 20:
        return _NATIVE_TENS[20]
    tens, ones = divmod(n, 10)
    head = _NATIVE_TENS.get(tens * 10, "") if tens else ""
    if tens and ones == 0:
        return head
    return head + _NATIVE_ONES[ones]


def english(n: int) -> str:
    """영어 숫자의 한글 표기 (1~99) — 3 "쓰리", 24 "트웬티포", 60 "식스티". 그 밖은 한자어."""
    if not 1 <= n <= 99:
        return sino(n)
    if n < 10:
        return _EN_ONES[n]
    if n < 20:
        return _EN_TEENS[n - 10]
    tens, ones = divmod(n, 10)
    return _EN_TENS[tens] + _EN_ONES[ones]


def speech_text_ko(text: str) -> str:
    """합성 입력 — 원문(키·자막)은 그대로 두고 읽을 글자로만 바꾼다."""
    t = text
    for word, read in _WORDS:
        t = t.replace(word, read)
    t = _POS.sub(lambda m: "피 " + english(int(m.group(1))), t)
    t = _DECIMAL.sub(lambda m: sino(int(m.group(1))) + " 점 "
                     + " ".join(_SINO_DIGITS[int(d)] for d in m.group(2)) + " ", t)
    t = _NATIVE.sub(lambda m: native(int(m.group(1))) + " ", t)
    t = _INT.sub(lambda m: sino(int(m.group(0))) + " ", t)
    t = t.replace("/", ", ").replace(" — ", ", ").replace("—", ", ")
    t = re.sub(r" +([.,!?])", r"\1", t)          # "이 초 ." → "이 초."
    t = re.sub(r" {2,}", " ", t).strip()
    if _LEFTOVER.search(t):
        raise ValueError(f"한국어 읽기 변환 뒤 숫자·영문이 남음: {text!r} → {t!r}")
    return t


def _selftest() -> int:
    cases = {
        "P3 스타트.": "피 쓰리 스타트.",
        "P24.": "피 트웬티포.",
        "P60. 한 랩씩.": "피 식스티. 한 랩씩.",
        "앞차 2.4초. 뒤차 21초.": "앞차 이 점 사 초. 뒤차 이십일 초.",
        "이번 랩 1분 21.0초.": "이번 랩 일 분 이십일 점 영 초.",
        "노면 35도.": "노면 삼십오 도.",
        "연료 3랩.": "연료 세 랩.",
        "36랩짜리.": "삼십육 랩짜리.",
        "피트 윈도우 오픈. 늦어도 12랩 안에 박스.": "피트 윈도우 오픈. 늦어도 열두 랩 안에 박스.",
        "뒤에 GT3 두 대 줄지어, 엘엠피 투 하나 붙는다.": "뒤에 지티 쓰리 두 대 줄지어, 엘엠피 투 하나 붙는다.",
        "하이퍼카 3대 접근 중.": "하이퍼카 세 대 접근 중.",
        "12계단 올라왔어.": "열두 계단 올라왔어.",
        "56계단 올라왔어.": "오십육 계단 올라왔어.",
        "1시간짜리.": "한 시간짜리.",
        "남은 시간 24시간.": "남은 시간 이십사 시간.",
        "섹터 2, 1.9초 빠름, 세션 베스트.": "섹터 이, 일 점 구 초 빠름, 세션 베스트.",
        "FCY. 추월 금지.": "에프씨와이. 추월 금지.",
        "페널티 — 드라이브 스루, 피트레인 과속.": "페널티, 드라이브 스루, 피트레인 과속.",
        "왼쪽 앞/오른쪽 앞 휠 손상.": "왼쪽 앞, 오른쪽 앞 휠 손상.",
        "갭 408초.": "갭 사백팔 초.",
        "105분짜리.": "백오 분짜리.",
        "GTE 하나.": "지티이 하나.",
    }
    bad = 0
    for src, want in cases.items():
        got = speech_text_ko(src)
        if got != want:
            print(f"❌ {src!r} → {got!r} (기대 {want!r})")
            bad += 1
    for n, want in ((0, "영"), (10, "십"), (11, "십일"), (100, "백"), (1000, "천"), (10000, "만"),
                    (2024, "이천이십사")):
        if sino(n) != want:
            print(f"❌ sino({n}) = {sino(n)!r} (기대 {want!r})")
            bad += 1
    for n, want in ((1, "한"), (4, "네"), (10, "열"), (13, "열세"), (20, "스무"), (21, "이십일")):
        if native(n) != want:
            print(f"❌ native({n}) = {native(n)!r} (기대 {want!r})")
            bad += 1
    try:
        speech_text_ko("LMP2 접근")
        print("❌ 변환 못 하는 영문이 남았는데 통과")
        bad += 1
    except ValueError:
        pass
    if bad == 0:
        print(f"✅ 한국어 읽기 변환 셀프테스트 {len(cases)}건 통과")
    return 1 if bad else 0


def _check_pack() -> int:
    """한국어 음성 팩에 들어가는 문장(통문장 + 세그먼트) 전부가 변환되는지."""
    import os
    import sys
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    from messages import set_language
    from voice import PhrasePool, iter_pregen_sentences, iter_pregen_texts, lines_file
    set_language("ko")
    texts = {t for _, t in iter_pregen_texts(PhrasePool(lines_file("ko")))}
    texts |= {s for _, s in iter_pregen_sentences((1, 2, 3))}
    bad = []
    for t in sorted(texts):
        try:
            speech_text_ko(t)
        except ValueError as e:
            bad.append(str(e))
    for b in bad[:10]:
        print("❌", b)
    if not bad:
        print(f"✅ 한국어 팩 문장 {len(texts)}개 전부 읽기 변환됨 (숫자·영문 남지 않음)")
    return 1 if bad else 0


if __name__ == "__main__":
    import sys
    raise SystemExit(_selftest() or (_check_pack() if "--pack" in sys.argv[1:] else 0))
