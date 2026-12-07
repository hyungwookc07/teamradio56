"""
en 코코로 음성 팩 도구 — audio_cache → 독립 zip 여러 개 → voice_lines/audio_pack.txt.

설정 화면 [음성 팩 업데이트]가 받는 zip을 만들고 검증한다 (audio-pack 워크플로,
릴리스 게이트, replay-check 셀프테스트가 쓴다).

  build      캐시에서 팩에 들어갈 파일만 골라 크기 한도로 나눠 zip, 기술자 갱신.
             --prev-dir(이전 팩 zip 폴더)를 주면 변경분 zip도 — 이전 팩에 없던 이름의 클립만
             (클립 이름 = 목소리·톤·문장·효과 버전의 해시라 이름이 같으면 같은 소리다)
  verify     zip 폴더를 기술자(이름·sha256·크기)와 대조, 루트 *.wav만인지 확인 (변경분 zip 포함)
  expected   팩에 들어가야 할 파일 이름 집합 (게이트와 같은 열거기)
  descriptor 기술자 해석 결과를 셸에서 읽기 좋게 출력
  next-id    다음 팩 ID (숫자 꼬리 +1, 자릿수 유지, 다른 집합으로 배포된 ID 건너뜀)
  selftest   합성 wav로 분할·이름·기술자 갱신·verify 거부 규칙 확인

verify / descriptor / next-id / selftest는 표준 라이브러리만 쓴다 (python3 -I로 돌릴 수
있게 저장소 모듈은 expected/build에서만 불러온다).

사용법: python tools/pack_audio.py build --cache audio_cache --pack kokoro-v016 --out dist/audio/kokoro-v016
                                       [--descriptor voice_lines/audio_pack.txt --tag audio-kokoro-v016
                                        [--prev-dir 이전팩zip폴더]]
        python tools/pack_audio.py verify --dir DIR --descriptor FILE [--expect-names FILE] [--no-delta]
        python tools/pack_audio.py expected --out FILE
        python tools/pack_audio.py descriptor --print FILE
        python tools/pack_audio.py next-id kokoro-v015 [--expect-names FILE]
        python tools/pack_audio.py selftest
"""

from __future__ import annotations

import argparse
import hashlib
import os
import re
import sys
import tempfile
import zipfile

# zip 하나의 비압축 합계 한도 — 수동 배포본(v015)과 같은 분할을 재현한다
MAX_BYTES = 24 * 1024 * 1024
# Core ReleaseManifest.IsSafeName과 같은 규칙
SAFE_NAME = re.compile(r"^[A-Za-z0-9][A-Za-z0-9._-]{0,127}$")
# 이미 배포된 팩 ID → 그 팩의 파일 이름 집합 sha256 (정렬, LF 연결, 끝 LF).
# 같은 ID로 다른 집합을 내면 표식이 같은 사용자는 새 파일을 영영 못 받는다.
# audio-<pack> 릴리스가 공개된 뒤 여기에 등록한다 (셀프테스트·release-flow-check는 이 표 내용에
# 기대지 않으니 등록해도 게이트가 그대로 돈다).
KNOWN_NAME_SETS = {
    "kokoro-v015": "2062e3431c563f16b10425be7d3473401a1628096d97057e3ed9dbf24ebd5fda",
    "kokoro-v016": "fb489f503c0a27b88927daddf68c06849d00c62b2a7db06399dc8cc73339c56c",
    "kokoro-v017": "efd4f7c51830ecc2d726edf5b5679b180243170adac5eb56cb2f26b71d294855",
}
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


class PackError(Exception):
    pass


def is_safe_name(s: str) -> bool:
    return bool(s) and SAFE_NAME.match(s) is not None and ".." not in s


def sha256_file(path: str) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def name_set_sha(names) -> str:
    return hashlib.sha256(("\n".join(sorted(names)) + "\n").encode("utf-8")).hexdigest()


def zip_names(pack: str, n: int) -> list:
    stem = pack.replace("-", "_").replace(".", "_")
    return [f"teamradio56_{stem}_{i}of{n}.zip" for i in range(1, n + 1)]


def delta_zip_name(pack: str, base: str) -> str:
    """변경분 zip 이름 — teamradio56_<새 팩>_from_<이전 팩>.zip (zip_names와 같은 줄기 규칙)."""
    def stem(x):
        return x.replace("-", "_").replace(".", "_")
    return f"teamradio56_{stem(pack)}_from_{stem(base)}.zip"


def next_pack_id(pack: str, expected=None, known=None) -> str:
    """release 워크플로가 새 팩을 렌더할 때의 ID — 숫자 꼬리 +1, 자릿수 유지
    (kokoro-v015 → kokoro-v016). 다른 멘트 집합으로 배포된 ID(KNOWN_NAME_SETS)는 건너뛴다.
    공개된 audio-<id> 릴리스 건너뛰기는 호출하는 셸(check-audio-release.sh)이 한다."""
    known = KNOWN_NAME_SETS if known is None else known
    m = re.fullmatch(r"(.*?)([0-9]+)", pack)
    if not m or not is_safe_name(pack):
        raise PackError(f"팩 ID에 숫자 꼬리가 없어 다음 ID를 정할 수 없음: {pack!r}")
    prefix, digits = m.groups()
    n = int(digits)
    want = name_set_sha(expected) if expected is not None else None
    for _ in range(1000):
        n += 1
        cand = prefix + str(n).zfill(len(digits))
        # 태그 audio-<id>도 IsSafeName(128자) 안에 들어야 한다
        if not is_safe_name(cand) or len("audio-" + cand) > 128:
            raise PackError(f"다음 팩 ID가 규칙을 벗어남: {cand!r}")
        if cand in known and known[cand] != want:
            continue
        return cand
    raise PackError(f"다음 팩 ID를 찾지 못함: {pack!r}")


# ── 기대 집합 ────────────────────────────────────────────────────────────

def _repo_imports():
    if ROOT not in sys.path:
        sys.path.insert(0, ROOT)


def asset_names() -> tuple:
    _repo_imports()
    from radio_assemble import ASSET_NAMES
    return tuple(ASSET_NAMES)


def expected_names(tiers=(1, 2, 3), voice_id: str = "en-george") -> set:
    """런타임이 팩에서 찾는 파일 전체 — 통문장 _rfx + 문장 세그먼트 + 조립 자산.
    voice_id는 무전 목소리 (voices.py) — 그 언어의 멘트를 그 목소리의 클립 키로."""
    _repo_imports()
    import radiofx
    import voices
    from messages import set_language
    from radio_assemble import ASSET_NAMES, segment_file_name
    from tts import _cache_path
    from voice import PhrasePool, iter_pregen_sentences, iter_pregen_texts, lines_file

    v = voices.get(voice_id)
    set_language(v.lang)
    try:
        names = set()
        for tone, text in set(iter_pregen_texts(PhrasePool(lines_file(v.lang)))):
            raw = os.path.basename(_cache_path("", voices.clip_key(v.key_voice, tone, text),
                                               ext="wav"))
            names.add(os.path.splitext(raw)[0] + f"_rfx{radiofx.VERSION}.wav")
        for tone, s in set(iter_pregen_sentences(tuple(tiers))):
            names.add(segment_file_name(s, tone, v.key_voice))
    finally:
        set_language("en")
    names.update(ASSET_NAMES)
    return names


# ── 분할 ─────────────────────────────────────────────────────────────────

def order_names(names, first) -> list:
    """조립 자산을 맨 앞(정렬), 나머지는 서수 정렬 — 수동 배포본과 같은 순서."""
    head = sorted(n for n in names if n in first)
    return head + sorted(n for n in names if n not in first)


def split_sizes(items, max_bytes: int) -> list:
    """(이름, 크기) 순서대로 탐욕 분할 — 다음 파일이 한도를 넘기면 새 zip."""
    parts, cur, total = [], [], 0
    for name, size in items:
        if size > max_bytes:
            raise PackError(f"파일 하나가 한도({max_bytes}B)보다 큼: {name} ({size}B)")
        if cur and total + size > max_bytes:
            parts.append(cur)
            cur, total = [], 0
        cur.append(name)
        total += size
    if cur:
        parts.append(cur)
    return parts


def _check_zip_entries(path: str, label: str) -> list:
    """루트 *.wav만 있는지 — 플러그인은 zip 루트의 *.wav만 푼다."""
    out = []
    with zipfile.ZipFile(path) as zf:
        bad = zf.testzip()
        if bad is not None:
            raise PackError(f"{label}: CRC 오류 {bad}")
        for info in zf.infolist():
            n = info.filename
            if info.is_dir() or "/" in n or "\\" in n or not n.lower().endswith(".wav"):
                raise PackError(f"{label}: 루트 *.wav가 아닌 항목 {n}")
            out.append(n)
    return out


def build_pack(cache: str, pack: str, out: str, expected, max_bytes: int = MAX_BYTES,
               first=()) -> list:
    """zip을 쓰고 [(zip 이름, sha256, 크기)]를 돌려준다."""
    if not is_safe_name(pack):
        raise PackError(f"팩 ID 형식이 잘못됨: {pack!r}")
    expected = set(expected)
    if not expected:
        raise PackError("팩에 넣을 파일이 없음")
    known = KNOWN_NAME_SETS.get(pack)
    if known is not None and name_set_sha(expected) != known:
        raise PackError(f"이 팩 ID({pack})는 다른 멘트 집합으로 이미 배포됨 — 새 팩 ID를 쓰세요")
    if os.path.isdir(out) and os.listdir(out):
        raise PackError(f"출력 폴더가 비어 있지 않음: {out}")

    missing = sorted(n for n in expected if not os.path.isfile(os.path.join(cache, n)))
    if missing:
        shown = "\n".join("  " + n for n in missing[:20])
        raise PackError(f"캐시에 없는 팩 파일 {len(missing)}개 (렌더를 먼저):\n{shown}")
    try:
        others = sum(1 for n in os.listdir(cache) if n not in expected)
    except OSError:
        others = 0

    ordered = order_names(expected, set(first))
    sizes = [(n, os.path.getsize(os.path.join(cache, n))) for n in ordered]
    parts = split_sizes(sizes, max_bytes)
    names = zip_names(pack, len(parts))
    os.makedirs(out, exist_ok=True)

    assets = []
    seen = set()
    for zname, members in zip(names, parts):
        zpath = os.path.join(out, zname)
        with zipfile.ZipFile(zpath, "w", zipfile.ZIP_DEFLATED) as zf:
            for n in members:
                # 항목 시각 = 원본 mtime — 손으로 푼 파이썬 사용자의 조립 캐시 갱신 판정에 쓰인다
                zf.write(os.path.join(cache, n), n)
        entries = _check_zip_entries(zpath, zname)
        if entries != members:
            raise PackError(f"{zname}: 항목이 기대와 다름")
        dup = seen.intersection(entries)
        if dup:
            raise PackError(f"zip 사이 중복 이름: {sorted(dup)[:5]}")
        seen.update(entries)
        size = os.path.getsize(zpath)
        if size > max_bytes:
            raise PackError(f"{zname}: zip 크기 {size}B가 한도 {max_bytes}B를 넘음")
        assets.append((zname, sha256_file(zpath), size))
    if seen != expected:
        raise PackError("zip 합집합이 기대 집합과 다름")
    print(f"팩 {pack}: 파일 {len(expected)}개 → zip {len(assets)}개 "
          f"({sum(a[2] for a in assets) / 1048576:.1f} MB), 팩 밖 캐시 파일 {others}개 무시",
          file=sys.stderr)
    return assets


def zip_entries(folder: str, assets) -> set:
    """기술자 asset 줄의 zip들을 확인하고(크기·sha256·루트 *.wav) 항목 이름 합집합."""
    names = set()
    for name, sha, size in assets:
        p = os.path.join(folder, name)
        if not os.path.isfile(p):
            raise PackError(f"zip이 없음: {name}")
        if os.path.getsize(p) != size or sha256_file(p) != sha:
            raise PackError(f"크기·sha256이 기술자와 다름: {name}")
        names.update(_check_zip_entries(p, name))
    return names


def build_delta(cache: str, pack: str, base: str, prev_names, expected, out: str,
                max_bytes: int = MAX_BYTES):
    """이전 팩(base)을 가진 사용자가 받을 변경분 zip — 새 팩에만 있는 이름의 클립.

    (이전 팩, zip 이름, sha256, 크기)를 돌려준다. 변경분이 zip 하나 한도(max_bytes, 비압축)를 넘으면(무전 효과 버전이 바뀌어 전부 새 이름 등)
    받을 이득이 없어 None — 그 사용자도 전체 팩을 받는다. 이름만 빠진 경우(새 클립 0개)도 빈 zip을
    낸다: 받으면 표식만 바뀐다."""
    if not is_safe_name(base) or base == pack:
        return None
    new = sorted(set(expected) - set(prev_names))
    total = sum(os.path.getsize(os.path.join(cache, n)) for n in new)
    if total > max_bytes:
        print(f"변경분 {len(new)}개 ({total / 1048576:.1f} MB)가 zip 하나 한도를 넘음 — 변경분 zip 없이 전체 팩만",
              file=sys.stderr)
        return None
    name = delta_zip_name(pack, base)
    zpath = os.path.join(out, name)
    with zipfile.ZipFile(zpath, "w", zipfile.ZIP_DEFLATED) as zf:
        for n in new:
            zf.write(os.path.join(cache, n), n)
    if _check_zip_entries(zpath, name) != new:
        raise PackError(f"{name}: 항목이 기대와 다름")
    size = os.path.getsize(zpath)
    print(f"변경분 {base} → {pack}: 클립 {len(new)}개 → {name} ({size / 1048576:.2f} MB)", file=sys.stderr)
    return (base, name, sha256_file(zpath), size)


# ── 기술자 ───────────────────────────────────────────────────────────────

def _read_text(path: str) -> str:
    with open(path, "rb") as f:
        data = f.read()
    text = data.decode("utf-8")
    return text[1:] if text.startswith("﻿") else text


def parse_descriptor(text: str, allow_empty: bool = False) -> dict:
    """release.ps1·ReleaseCheck와 같은 규칙. allow_empty면 줄이 하나도 없는 기술자(아직 팩을 낸 적
    없는 목소리 — 주석만)를 pack=""로 받는다 (pack/tag/asset 중 일부만 있으면 그래도 거부)."""
    d = {"pack": "", "tag": "", "assets": [], "delta": None}
    seen = set()
    for raw in text.lstrip("﻿").split("\n"):
        line = raw.strip()
        if not line or line.startswith("#"):
            continue
        eq = line.find("=")
        if eq <= 0:
            raise PackError(f"audio_pack.txt 줄 형식이 잘못됨: {line}")
        key, val = line[:eq].strip(), line[eq + 1:].strip()
        if key == "pack":
            d["pack"] = val
        elif key == "tag":
            d["tag"] = val
        elif key == "asset":
            parts = val.split(",")
            if len(parts) != 3:
                raise PackError(f"asset 줄은 이름,sha256,크기: {line}")
            name, sha, size = parts[0].strip(), parts[1].strip().lower(), parts[2].strip()
            if not is_safe_name(name) or not name.lower().endswith(".zip"):
                raise PackError(f"asset 이름이 잘못됨: {name}")
            if not re.fullmatch(r"[0-9a-f]{64}", sha):
                raise PackError(f"asset sha256이 잘못됨: {name}")
            if not re.fullmatch(r"[0-9]+", size) or int(size) <= 0:
                raise PackError(f"asset 크기가 잘못됨: {name}")
            if name in seen:
                raise PackError(f"asset 이름 중복: {name}")
            seen.add(name)
            d["assets"].append((name, sha, int(size)))
        elif key == "delta":
            # 변경분 zip — 이전 팩,이름,sha256,크기 (선택, 하나만)
            parts = val.split(",")
            if len(parts) != 4:
                raise PackError(f"delta 줄은 이전팩,이름,sha256,크기: {line}")
            base, name, sha, size = (x.strip() for x in parts)
            sha = sha.lower()
            if d["delta"] is not None:
                raise PackError("delta 줄이 두 개")
            if not is_safe_name(base):
                raise PackError(f"delta 이전 팩 이름이 잘못됨: {base}")
            if not is_safe_name(name) or not name.lower().endswith(".zip"):
                raise PackError(f"delta 이름이 잘못됨: {name}")
            if not re.fullmatch(r"[0-9a-f]{64}", sha):
                raise PackError(f"delta sha256이 잘못됨: {name}")
            if not re.fullmatch(r"[0-9]+", size) or int(size) <= 0:
                raise PackError(f"delta 크기가 잘못됨: {name}")
            d["delta"] = (base, name, sha, int(size))
        else:
            raise PackError(f"audio_pack.txt에 모르는 키: {key}")
    if allow_empty and not d["pack"] and not d["tag"] and not d["assets"] and d["delta"] is None:
        return d
    if not is_safe_name(d["pack"]):
        raise PackError(f"pack이 비었거나 잘못됨: {d['pack']!r}")
    if not is_safe_name(d["tag"]):
        raise PackError(f"tag가 비었거나 잘못됨: {d['tag']!r}")
    if not d["assets"]:
        raise PackError("asset 줄이 없음")
    if d["delta"] is not None:
        if d["delta"][1] in seen:
            raise PackError(f"delta 이름이 asset과 같음: {d['delta'][1]}")
        if d["delta"][0] == d["pack"]:
            raise PackError("delta의 이전 팩이 이 팩과 같음")
    return d


def rewrite_descriptor(text: str, pack: str, tag: str, assets, delta=None) -> str:
    """pack/tag/asset/delta 줄만 바꾸고 주석·빈 줄은 그대로 둔다 (asset 묶음은 첫 asset 자리,
    delta 줄은 그 바로 뒤 — 옛 delta 줄은 지운다. delta가 None이면 delta 줄 없음)."""
    parse_descriptor(text, allow_empty=True)  # 모르는 키 등은 여기서 거부 (첫 팩은 줄이 없다)
    out = []
    placed = False
    for raw in text.lstrip("﻿").replace("\r\n", "\n").split("\n"):
        line = raw.strip()
        key = line.split("=", 1)[0].strip() if "=" in line and not line.startswith("#") else None
        if key == "pack":
            out.append(f"pack={pack}")
        elif key == "tag":
            out.append(f"tag={tag}")
        elif key == "asset":
            if not placed:
                out.extend(f"asset={n},{s},{z}" for n, s, z in assets)
                if delta is not None:
                    out.append("delta={},{},{},{}".format(*delta))
                placed = True
        elif key == "delta":
            continue
        else:
            out.append(raw)
    # 첫 팩 — 주석만 있는 기술자(새 목소리)에는 줄을 끝에 붙인다
    keys = {line.split("=", 1)[0].strip() for line in out if "=" in line and not line.lstrip().startswith("#")}
    while out and out[-1].strip() == "":
        out.pop()
    if "pack" not in keys:
        out.append(f"pack={pack}")
    if "tag" not in keys:
        out.append(f"tag={tag}")
    if not placed:
        out.extend(f"asset={n},{s},{z}" for n, s, z in assets)
        if delta is not None:
            out.append("delta={},{},{},{}".format(*delta))
    result = "\n".join(out)
    if not result.endswith("\n"):
        result += "\n"
    return result


def write_atomic(path: str, text: str) -> None:
    d = os.path.dirname(os.path.abspath(path))
    fd, tmp = tempfile.mkstemp(dir=d, prefix=".pack_audio-")
    try:
        with os.fdopen(fd, "w", encoding="utf-8", newline="\n") as f:
            f.write(text)
        os.replace(tmp, path)
    except BaseException:
        try:
            os.unlink(tmp)
        except OSError:
            pass
        raise


# ── 검증 ─────────────────────────────────────────────────────────────────

def verify_dir(folder: str, desc: dict, expect=None, with_delta: bool = True) -> list:
    """오류 목록을 던지고, 경고 목록을 돌려준다. 변경분 zip(delta)이 기술자에 있으면 그것도 —
    크기·sha256·루트 *.wav, 그리고 항목이 이 팩 zip 항목의 부분집합인지 (with_delta=False면 건너뜀)."""
    seen = set()
    for name, sha, size in desc["assets"]:
        p = os.path.join(folder, name)
        if not os.path.isfile(p):
            raise PackError(f"zip이 없음: {name}")
        if os.path.getsize(p) != size:
            raise PackError(f"크기가 기술자와 다름: {name} ({os.path.getsize(p)} ≠ {size})")
        if sha256_file(p) != sha:
            raise PackError(f"sha256이 기술자와 다름: {name}")
        entries = _check_zip_entries(p, name)
        dup = seen.intersection(entries)
        if dup or len(set(entries)) != len(entries):
            raise PackError(f"{name}: 중복 이름 {sorted(dup)[:5]}")
        seen.update(entries)
    delta = desc.get("delta") if with_delta else None
    if delta is not None:
        base, name, sha, size = delta
        p = os.path.join(folder, name)
        if not os.path.isfile(p):
            raise PackError(f"변경분 zip이 없음: {name}")
        if os.path.getsize(p) != size:
            raise PackError(f"크기가 기술자와 다름: {name} ({os.path.getsize(p)} ≠ {size})")
        if sha256_file(p) != sha:
            raise PackError(f"sha256이 기술자와 다름: {name}")
        entries = _check_zip_entries(p, name)
        if len(set(entries)) != len(entries):
            raise PackError(f"{name}: 중복 이름")
        stray = sorted(set(entries) - seen)
        if stray:
            raise PackError(f"{name}: 팩 zip에 없는 항목 {len(stray)}개 ({', '.join(stray[:3])})")
    warnings = []
    if expect is not None:
        missing = sorted(set(expect) - seen)
        if missing:
            shown = "\n".join("  " + n for n in missing[:20])
            raise PackError(f"멘트 집합이 팩과 다름 — 팩에 없는 파일 {len(missing)}개 "
                            f"(새 pack ID로 audio-pack 실행):\n{shown}")
        extra = len(seen - set(expect))
        if extra:
            warnings.append(f"팩에만 있는 파일 {extra}개 (지금 코드는 쓰지 않음)")
    print(f"팩 {desc['pack']} ({desc['tag']}): zip {len(desc['assets'])}개, wav {len(seen)}개 확인"
          + (f" + 변경분 {delta[1]} (이전 팩 {delta[0]})" if delta is not None else ""),
          file=sys.stderr)
    return warnings


def _read_names(path: str) -> set:
    return {ln.strip() for ln in _read_text(path).split("\n") if ln.strip()}


# ── 셀프테스트 ───────────────────────────────────────────────────────────

def _wav(path: str, size: int) -> None:
    """크기가 정확히 size인 가짜 wav (내용만 다르게)."""
    head = b"RIFF" + os.path.basename(path).encode()
    with open(path, "wb") as f:
        f.write((head * (size // len(head) + 1))[:size])


def selftest() -> int:
    fails = []
    passed = 0

    def check(cond, what):
        nonlocal passed
        if cond:
            passed += 1
        else:
            fails.append(what)

    def raises(fn, what):
        nonlocal passed
        try:
            fn()
        except PackError:
            passed += 1
        else:
            fails.append("거부 기대: " + what)

    # 분할 경계: 한도에 딱 맞으면 한 zip, 1바이트 넘으면 새 zip
    check(split_sizes([("a", 60), ("b", 40)], 100) == [["a", "b"]], "합계 = 한도면 한 zip")
    check(split_sizes([("a", 60), ("b", 41)], 100) == [["a"], ["b"]], "한도 + 1이면 새 zip")
    check(split_sizes([("a", 100), ("b", 1)], 100) == [["a"], ["b"]], "한도 크기 파일 하나")
    raises(lambda: split_sizes([("a", 101)], 100), "한도보다 큰 파일")
    check(order_names({"b.wav", "_seg1_tail.wav", "a.wav", "_seg1_click.wav"},
                      {"_seg1_click.wav", "_seg1_tail.wav"})
          == ["_seg1_click.wav", "_seg1_tail.wav", "a.wav", "b.wav"], "조립 자산 먼저, 나머지 정렬")
    check(zip_names("kokoro-v015", 4)[0] == "teamradio56_kokoro_v015_1of4.zip", "zip 이름 규칙 (v015)")
    check(zip_names("a.b-c", 2) == ["teamradio56_a_b_c_1of2.zip", "teamradio56_a_b_c_2of2.zip"],
          "zip 이름 규칙 (. - → _)")

    # 다음 팩 ID: 숫자 꼬리 +1, 자릿수 유지, 다른 집합으로 배포된 ID 건너뜀
    check(next_pack_id("kokoro-v015", known={}) == "kokoro-v016", "다음 ID v015 → v016")
    check(next_pack_id("kokoro-v099", known={}) == "kokoro-v100", "다음 ID 자리 올림")
    check(next_pack_id("p9", known={}) == "p10", "다음 ID 패딩 없음")
    # 실제 표는 팩을 낼 때마다 늘어난다 — 표 내용에 기대지 않는 성질만 본다
    check(all(next_pack_id(p) not in KNOWN_NAME_SETS for p in KNOWN_NAME_SETS),
          "집합을 모르면 배포된 ID는 다음 ID가 아님 (실제 KNOWN_NAME_SETS)")
    raises(lambda: next_pack_id("custom", known={}), "숫자 꼬리 없는 팩 ID")
    raises(lambda: next_pack_id("bad id1", known={}), "형식이 잘못된 팩 ID")
    taken = {"x-v002": name_set_sha({"a.wav"})}
    check(next_pack_id("x-v001", {"b.wav"}, taken) == "x-v003", "다른 집합으로 배포된 ID 건너뜀")
    check(next_pack_id("x-v001", None, taken) == "x-v003", "집합을 모르면 배포된 ID 건너뜀")
    check(next_pack_id("x-v001", {"a.wav"}, taken) == "x-v002", "같은 집합이면 그 ID 허용")

    with tempfile.TemporaryDirectory() as tmp:
        cache = os.path.join(tmp, "cache")
        os.makedirs(cache)
        first = ("_seg1_click.wav", "_seg1_tail.wav")
        expected = {"_seg1_click.wav": 10, "_seg1_tail.wav": 10, "aa_rfx3.wav": 300,
                    "bb_seg1.wav": 400, "cc_seg1.wav": 500}
        for n, s in expected.items():
            _wav(os.path.join(cache, n), s)
        _wav(os.path.join(cache, "aa.wav"), 50)        # 팩 밖 (raw) — 무시
        out = os.path.join(tmp, "out")

        raises(lambda: build_pack(cache, "bad id", out, expected, 2048, first), "공백 든 팩 ID")
        raises(lambda: build_pack(cache, "x..y", out, expected, 2048, first), "'..' 든 팩 ID")
        raises(lambda: build_pack(cache, "kokoro-v015", out, expected, 2048, first),
               "배포된 팩 ID에 다른 집합")
        raises(lambda: build_pack(cache, "p1", out, set(expected) | {"zz_seg1.wav"}, 2048, first),
               "캐시에 없는 파일")

        assets = build_pack(cache, "p1", out, expected, 720, first)
        check([a[0] for a in assets] == zip_names("p1", 2), "한도 720 → zip 2개")
        with zipfile.ZipFile(os.path.join(out, assets[0][0])) as zf:
            check(zf.namelist() == ["_seg1_click.wav", "_seg1_tail.wav", "aa_rfx3.wav", "bb_seg1.wav"],
                  "첫 zip 항목·순서")
            mt = os.path.getmtime(os.path.join(cache, "aa_rfx3.wav"))
            import time as _t
            check(zf.getinfo("aa_rfx3.wav").date_time[:5] == _t.localtime(mt)[:5],
                  "항목 시각 = 원본 mtime")
        raises(lambda: build_pack(cache, "p1", out, expected, 720, first), "비어 있지 않은 출력 폴더")

        desc_text = ("﻿# 머리 주석\r\n\r\npack=old\r\ntag=v0.1.0\r\n# 자산\r\n"
                     "asset=x_1of2.zip," + "a" * 64 + ",5\r\nasset=x_2of2.zip," + "b" * 64 + ",6\r\n"
                     "# 끝 주석\r\n")
        new_text = rewrite_descriptor(desc_text, "p1", "audio-p1", assets)
        check(not new_text.startswith("﻿") and "\r" not in new_text, "기술자: BOM·CRLF 제거")
        check(new_text.splitlines()[:5] == ["# 머리 주석", "", "pack=p1", "tag=audio-p1", "# 자산"],
              "기술자: 주석·순서 유지")
        check(new_text.rstrip("\n").splitlines()[-1] == "# 끝 주석", "기술자: 끝 주석 유지")
        d = parse_descriptor(new_text)
        check(d["pack"] == "p1" and d["tag"] == "audio-p1" and d["assets"] == assets,
              "기술자: 새 asset 줄")
        raises(lambda: rewrite_descriptor("pack=a\ntag=b\nasset=x.zip," + "a" * 64 + ",1\nfoo=1\n",
                                          "p", "t", assets), "모르는 키")
        dpath = os.path.join(tmp, "audio_pack.txt")
        write_atomic(dpath, new_text)
        check(_read_text(dpath) == new_text, "기술자 원자적 쓰기")

        check(verify_dir(out, d, set(expected)) == [], "verify 통과")
        check(len(verify_dir(out, d, set(expected) - {"cc_seg1.wav"})) == 1, "verify 남는 이름은 경고")
        raises(lambda: verify_dir(out, d, set(expected) | {"zz_seg1.wav"}), "verify 빠진 이름")

        def variant(label, entries=None, desc_fix=None):
            vdir = os.path.join(tmp, "v_" + label)
            os.makedirs(vdir)
            name = "teamradio56_v_1of1.zip"
            zpath = os.path.join(vdir, name)
            with zipfile.ZipFile(zpath, "w", zipfile.ZIP_DEFLATED) as zf:
                for n in entries or ["a.wav"]:
                    if n.endswith("/"):
                        zf.writestr(zipfile.ZipInfo(n), b"")
                    else:
                        zf.writestr(n, b"RIFF" + n.encode())
            vd = {"pack": "v", "tag": "audio-v",
                  "assets": [(name, sha256_file(zpath), os.path.getsize(zpath))]}
            if desc_fix:
                desc_fix(vd)
            return vdir, vd

        for label, entries in (("dir", ["a.wav", "sub/"]), ("nonwav", ["a.wav", "b.txt"]),
                               ("nested", ["a.wav", "sub/b.wav"])):
            vdir, vd = variant(label, entries)
            raises(lambda vdir=vdir, vd=vd: verify_dir(vdir, vd), "verify 거부: " + label)
        vdir, vd = variant("sha", desc_fix=lambda x: x.__setitem__(
            "assets", [(x["assets"][0][0], "0" * 64, x["assets"][0][2])]))
        raises(lambda: verify_dir(vdir, vd), "verify 거부: sha 불일치")
        vdir, vd = variant("size", desc_fix=lambda x: x.__setitem__(
            "assets", [(x["assets"][0][0], x["assets"][0][1], x["assets"][0][2] + 1)]))
        raises(lambda: verify_dir(vdir, vd), "verify 거부: 크기 불일치")
        dup_dir = os.path.join(tmp, "dup")
        os.makedirs(dup_dir)
        dup_assets = []
        for i in (1, 2):
            zp = os.path.join(dup_dir, f"d_{i}of2.zip")
            with zipfile.ZipFile(zp, "w") as zf:
                zf.writestr("same.wav", b"RIFF" + bytes([i]))
            dup_assets.append((os.path.basename(zp), sha256_file(zp), os.path.getsize(zp)))
        raises(lambda: verify_dir(dup_dir, {"pack": "d", "tag": "audio-d", "assets": dup_assets}),
               "verify 거부: zip 사이 중복")

        # ── 변경분 zip — 이전 팩 p0(cc 없음) → 새 팩 p1(위에서 만든 out) ──
        prev_out = os.path.join(tmp, "prev")
        prev_exp = {n: z for n, z in expected.items() if n != "cc_seg1.wav"}
        prev_assets = build_pack(cache, "p0", prev_out, prev_exp, 720, first)
        prev_names = zip_entries(prev_out, prev_assets)
        check(prev_names == set(prev_exp), "이전 팩 zip 항목 = 이전 집합")
        raises(lambda: zip_entries(prev_out, [(prev_assets[0][0], "0" * 64, prev_assets[0][2])]),
               "이전 팩 zip sha가 기술자와 다름")
        delta = build_delta(cache, "p1", "p0", prev_names, expected, out, 720)
        check(delta is not None and delta[0] == "p0" and delta[1] == delta_zip_name("p1", "p0")
              == "teamradio56_p1_from_p0.zip", "변경분 zip 이름·이전 팩")
        with zipfile.ZipFile(os.path.join(out, delta[1])) as zf:
            check(zf.namelist() == ["cc_seg1.wav"], "변경분 = 새 팩에만 있는 클립")
        check(build_delta(cache, "p1", "p1", prev_names, expected, out, 720) is None, "같은 팩 → 변경분 없음")
        check(build_delta(cache, "p9", "p0", prev_names, expected, out, 100) is None,
              "변경분이 한도보다 크면 없음 (전체만)")
        empty = build_delta(cache, "p8", "p1", set(expected), expected, out, 720)
        with zipfile.ZipFile(os.path.join(out, empty[1])) as zf:
            check(empty is not None and zf.namelist() == [], "새 클립이 없으면 빈 변경분 (표식만)")
        os.remove(os.path.join(out, empty[1]))

        with_delta = rewrite_descriptor(new_text, "p1", "audio-p1", assets, delta)
        dd = parse_descriptor(with_delta)
        check(dd["delta"] == delta and dd["assets"] == assets, "기술자: delta 줄 해석")
        lines = with_delta.splitlines()
        check(lines.index("delta={},{},{},{}".format(*delta)) == lines.index(
            "asset={},{},{}".format(*assets[-1])) + 1, "기술자: delta 줄은 asset 묶음 바로 뒤")
        check(parse_descriptor(rewrite_descriptor(with_delta, "p2", "audio-p2", assets))["delta"] is None,
              "기술자: 다시 쓰면 옛 delta 줄은 지운다")
        check(rewrite_descriptor(with_delta, "p1", "audio-p1", assets, delta) == with_delta,
              "기술자: 같은 값이면 그대로")
        check(verify_dir(out, dd, set(expected)) == [], "verify: 변경분 포함 통과")
        ok_sha = "a" * 64
        base_desc = "pack=p1\ntag=audio-p1\nasset=a.zip," + ok_sha + ",5\n"
        raises(lambda: parse_descriptor(base_desc + "delta=p0,d.zip," + ok_sha + ",1\n"
                                        + "delta=p0,e.zip," + ok_sha + ",1\n"), "delta 두 줄")
        raises(lambda: parse_descriptor(base_desc + "delta=p0,a.zip," + ok_sha + ",1\n"), "delta 이름 = asset")
        raises(lambda: parse_descriptor(base_desc + "delta=p1,d.zip," + ok_sha + ",1\n"), "delta 이전 팩 = 이 팩")
        raises(lambda: parse_descriptor(base_desc + "delta=p0,d.zip,abc,1\n"), "delta 짧은 sha")
        raises(lambda: parse_descriptor(base_desc + "delta=d.zip," + ok_sha + ",1\n"), "delta 칸 수")
        raises(lambda: parse_descriptor(base_desc + "delta=p0,d.wav," + ok_sha + ",1\n"), "delta zip 아님")
        check(parse_descriptor(base_desc)["delta"] is None, "delta 줄 없음 = 없음")
        # 새 목소리 — 주석만 있는 기술자: allow_empty로만 읽히고, 첫 빌드가 줄을 붙인다
        empty_desc = "# 한국어 남성 음성 팩 기술자\n# 첫 팩은 audio-pack이 채운다\n"
        raises(lambda: parse_descriptor(empty_desc), "빈 기술자 (allow_empty 없이)")
        check(parse_descriptor(empty_desc, allow_empty=True)["pack"] == "", "빈 기술자 → pack 빈 값")
        raises(lambda: parse_descriptor("pack=p1\n", allow_empty=True), "pack만 있는 기술자는 allow_empty여도 거부")
        first = rewrite_descriptor(empty_desc, "p1", "audio-p1", assets)
        check(first.startswith(empty_desc) and parse_descriptor(first)["pack"] == "p1"
              and len(parse_descriptor(first)["assets"]) == len(assets), "빈 기술자 첫 빌드 → 주석 뒤에 줄을 붙인다")

        # 변경분 zip이 틀린 경우 — 없음, sha 다름, 팩에 없는 항목
        def delta_variant(label, members=None, fix=None):
            vdir = os.path.join(tmp, "dv_" + label)
            import shutil
            shutil.copytree(out, vdir)
            dpath = os.path.join(vdir, delta[1])
            if members is not None:
                with zipfile.ZipFile(dpath, "w") as zf:
                    for n in members:
                        zf.writestr(n, b"RIFF" + n.encode())
            vd = dict(dd)
            vd["delta"] = (delta[0], delta[1], sha256_file(dpath), os.path.getsize(dpath))
            if fix:
                fix(vdir, vd)
            return vdir, vd
        vdir, vd = delta_variant("missing", fix=lambda d, x: os.remove(os.path.join(d, delta[1])))
        raises(lambda: verify_dir(vdir, vd), "verify 거부: 변경분 zip 없음")
        check(verify_dir(vdir, vd, with_delta=False) == [], "verify: with_delta=False면 변경분 건너뜀")
        vdir, vd = delta_variant("stray", members=["cc_seg1.wav", "zz_seg1.wav"])
        raises(lambda: verify_dir(vdir, vd), "verify 거부: 변경분에 팩에 없는 항목")
        vdir, vd = delta_variant("sha", fix=lambda d, x: x.__setitem__(
            "delta", (x["delta"][0], x["delta"][1], "0" * 64, x["delta"][3])))
        raises(lambda: verify_dir(vdir, vd), "verify 거부: 변경분 sha 불일치")

        # descriptor --print 의 DELTA 줄
        import io, contextlib
        dfile = os.path.join(tmp, "with_delta.txt")
        write_atomic(dfile, with_delta)
        buf = io.StringIO()
        with contextlib.redirect_stdout(buf):
            main(["descriptor", "--print", dfile])
        check("DELTA=p0:{}:{}:{}".format(delta[1], delta[2], delta[3]) in buf.getvalue().splitlines(),
              "descriptor --print: DELTA 줄")
        buf = io.StringIO()
        with contextlib.redirect_stdout(buf):
            main(["descriptor", "--print", dpath])
        check("DELTA=" in buf.getvalue().splitlines(), "descriptor --print: 변경분 없으면 빈 DELTA")

    if fails:
        print(f"❌ 음성 팩 도구 셀프테스트 실패 {len(fails)}건 (통과 {passed}건)")
        for f in fails:
            print("   - " + f)
        return 1
    print(f"✅ 음성 팩 도구 셀프테스트 {passed}건 통과")
    return 0


# ── CLI ──────────────────────────────────────────────────────────────────

def _tiers(s: str) -> tuple:
    return tuple(int(t) for t in s.split(",") if t.strip())


def main(argv=None) -> int:
    p = argparse.ArgumentParser(description="en 코코로 음성 팩 도구")
    sub = p.add_subparsers(dest="cmd", required=True)

    b = sub.add_parser("build")
    b.add_argument("--cache", required=True)
    b.add_argument("--pack", required=True)
    b.add_argument("--out", required=True)
    b.add_argument("--max-bytes", type=int, default=MAX_BYTES)
    b.add_argument("--tiers", default="1,2,3")
    b.add_argument("--voice", default="en-george", help="무전 목소리 ID (voices.py)")
    b.add_argument("--descriptor", default=None)
    b.add_argument("--tag", default=None)
    b.add_argument("--prev-dir", default=None,
                   help="이전 팩(--descriptor가 지금 가리키는 팩)의 zip 폴더 — 변경분 zip을 만든다")

    v = sub.add_parser("verify")
    v.add_argument("--dir", required=True)
    v.add_argument("--descriptor", required=True)
    v.add_argument("--expect-names", default=None)
    v.add_argument("--no-delta", action="store_true",
                   help="변경분 zip은 보지 않는다 (이전 팩을 받아 변경분을 만들 때 — 그 팩의 변경분은 안 받는다)")

    e = sub.add_parser("expected")
    e.add_argument("--tiers", default="1,2,3")
    e.add_argument("--voice", default="en-george", help="무전 목소리 ID (voices.py)")
    e.add_argument("--out", required=True)

    d = sub.add_parser("descriptor")
    d.add_argument("--print", dest="path", required=True, metavar="FILE")
    d.add_argument("--allow-empty", action="store_true",
                   help="아직 팩을 낸 적 없는 목소리의 기술자(주석만)면 PACK= 빈 값")

    nx = sub.add_parser("next-id")
    nx.add_argument("pack")
    nx.add_argument("--expect-names", default=None)

    sub.add_parser("selftest")
    args = p.parse_args(argv)

    try:
        if args.cmd == "selftest":
            return selftest()
        if args.cmd == "descriptor":
            desc = parse_descriptor(_read_text(args.path), allow_empty=args.allow_empty)
            print(f"PACK={desc['pack']}")
            print(f"TAG={desc['tag']}")
            print("ASSETS=" + " ".join(f"{n}:{s}:{z}" for n, s, z in desc["assets"]))
            dl = desc["delta"]
            # 변경분 zip — 이전팩:이름:sha256:크기 (없으면 빈 값)
            print("DELTA=" + (f"{dl[0]}:{dl[1]}:{dl[2]}:{dl[3]}" if dl else ""))
            return 0
        if args.cmd == "next-id":
            expect = _read_names(args.expect_names) if args.expect_names else None
            print(next_pack_id(args.pack, expect))
            return 0
        if args.cmd == "verify":
            desc = parse_descriptor(_read_text(args.descriptor))
            expect = _read_names(args.expect_names) if args.expect_names else None
            for w in verify_dir(args.dir, desc, expect, with_delta=not args.no_delta):
                print("⚠️  " + w)
            print("✅ 음성 팩 zip 확인 통과")
            return 0
        if args.cmd == "expected":
            names = expected_names(_tiers(args.tiers), args.voice)
            with open(args.out, "w", encoding="utf-8", newline="\n") as f:
                f.write("\n".join(sorted(names)) + "\n")
            print(f"팩 파일 이름 {len(names)}개 → {args.out} (집합 sha256 {name_set_sha(names)})",
                  file=sys.stderr)
            return 0
        # build
        if (args.descriptor is None) != (args.tag is None):
            raise PackError("--descriptor와 --tag는 함께 준다")
        if args.tag is not None and not is_safe_name(args.tag):
            raise PackError(f"태그 형식이 잘못됨: {args.tag!r}")
        if args.prev_dir is not None and args.descriptor is None:
            raise PackError("--prev-dir는 --descriptor(이전 팩 기술자)와 함께 준다")
        old = _read_text(args.descriptor) if args.descriptor else None
        # 렌더 결과를 쓰기 전에 거부 — 첫 팩(새 목소리)이면 줄이 없는 기술자
        old_desc = parse_descriptor(old, allow_empty=True) if old is not None else None
        if args.prev_dir is not None and not old_desc["pack"]:
            raise PackError("--prev-dir: 기술자에 이전 팩이 없습니다 (첫 팩은 변경분 없이)")
        # 이전 팩 zip을 먼저 확인한다 — 이름 집합만 쓰지만, 기술자와 다른 zip이면 변경분이 틀린다
        prev_names = zip_entries(args.prev_dir, old_desc["assets"]) if args.prev_dir else None
        names = expected_names(_tiers(args.tiers), args.voice)
        assets = build_pack(args.cache, args.pack, args.out, names, args.max_bytes, asset_names())
        for n, s, z in assets:
            print(f"asset={n},{s},{z}")
        delta = None
        if prev_names is not None:
            delta = build_delta(args.cache, args.pack, old_desc["pack"], prev_names, names, args.out,
                                args.max_bytes)
            if delta is not None:
                print("delta={},{},{},{}".format(*delta))
        if old is not None:
            write_atomic(args.descriptor, rewrite_descriptor(old, args.pack, args.tag, assets, delta))
            print(f"기술자 갱신: {args.descriptor} (pack={args.pack}, tag={args.tag}"
                  + (f", 변경분 {old_desc['pack']} → {args.pack}" if delta else "") + ")", file=sys.stderr)
        return 0
    except PackError as ex:
        print(f"❌ {ex}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
