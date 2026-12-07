#!/usr/bin/env bash
# Supertonic 3 모델(한국어 음성 팩 렌더)을 패키지가 고정한 리비전으로 받는다 — supertonic==1.3.1은
# Supertone/supertonic-3 @ 724fb5ab를 고정한다 (Hugging Face 커밋 = 내용 주소). 이미 받아 둔 폴더면
# 그대로 쓰고, 목소리(M1·F4)와 모델 라이선스(OpenRAIL-M) 파일이 있는지만 본다.
#
#   supertonic-models.sh <모델 폴더>
set -euo pipefail

DIR=${1:?models dir}
python - "$DIR" <<'PY'
import pathlib
import sys

from supertonic import TTS
from supertonic.config import get_model_revision

PINNED = "724fb5abbf5502583fb520898d45929e62f02c0b"
d = pathlib.Path(sys.argv[1])
rev = get_model_revision("supertonic-3")
if rev != PINNED:
    raise SystemExit(f"::error::supertonic 패키지의 모델 리비전 {rev} ≠ 고정 {PINNED} — "
                     "소리가 바뀐다: tools/requirements-pack-ko.txt와 voices.py의 엔진 이름을 함께 바꾸세요")
tts = TTS(model="supertonic-3", model_dir=d)
for voice in ("M1", "F4"):
    tts.get_voice_style(voice)
lic = d / "LICENSE"
if not lic.is_file() or "RAIL" not in lic.read_text(encoding="utf-8", errors="replace"):
    raise SystemExit("::error::모델 LICENSE(OpenRAIL-M)가 없습니다")
print(f"✅ Supertonic 3 모델 ({rev[:8]}, 목소리 M1·F4, OpenRAIL-M) — {d}")
PY
