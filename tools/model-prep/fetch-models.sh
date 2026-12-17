#!/usr/bin/env bash
# 从 hf-mirror 下载 OPUS-MT quantized ONNX 模型（约 500MB，双向；含 KV-cache merged decoder）。
# 用法：bash tools/model-prep/fetch-models.sh [en-zh|zh-en|all]
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
MIRROR="${HF_MIRROR:-https://hf-mirror.com}"
WHICH="${1:-all}"

fetch_repo() {
  local dir="$1" repo="$2"
  local out="$ROOT/models/$dir"
  mkdir -p "$out"
  echo "== $repo -> $out"
  for f in tokenizer.json config.json generation_config.json tokenizer_config.json; do
    [ -s "$out/$f" ] || curl -fL --retry 3 -o "$out/$f" "$MIRROR/$repo/resolve/main/$f"
  done
  for f in encoder_model_quantized.onnx decoder_model_merged_quantized.onnx; do
    if [ ! -s "$out/$f" ]; then
      echo "  downloading $f ..."
      curl -fL --retry 3 -o "$out/$f" "$MIRROR/$repo/resolve/main/onnx/$f"
    fi
  done
  echo "  done: $(du -sh "$out" | cut -f1)"
}

case "$WHICH" in
  en-zh) fetch_repo en-zh onnx-community/opus-mt-en-zh ;;
  zh-en) fetch_repo zh-en onnx-community/opus-mt-zh-en ;;
  all)
    fetch_repo en-zh onnx-community/opus-mt-en-zh
    fetch_repo zh-en onnx-community/opus-mt-zh-en
    ;;
  *) echo "usage: $0 [en-zh|zh-en|all]" >&2; exit 2 ;;
esac
echo "all models ready."
