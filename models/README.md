# 离线模型目录

大文件不入库（见 `.gitignore`），可用 `tools/model-prep/fetch-models.sh` 从 hf-mirror 下载。

```
models/
  en-zh/
    encoder_model_quantized.onnx       50.4 MB
    decoder_model_quantized.onnx      184.0 MB   （非缓存版 decoder，v0.1 使用）
    tokenizer.json                      6.1 MB
    config.json / generation_config.json / tokenizer_config.json
  zh-en/
    encoder_model_quantized.onnx       50.4 MB
    decoder_model_quantized.onnx      184.0 MB
    tokenizer.json                      6.1 MB
    config.json / generation_config.json / tokenizer_config.json
```

来源与下载 URL（均已实测可下）：

- `https://hf-mirror.com/onnx-community/opus-mt-en-zh/resolve/main/onnx/encoder_model_quantized.onnx`
- `https://hf-mirror.com/onnx-community/opus-mt-en-zh/resolve/main/onnx/decoder_model_quantized.onnx`
- `https://hf-mirror.com/onnx-community/opus-mt-en-zh/resolve/main/tokenizer.json`
- `https://hf-mirror.com/onnx-community/opus-mt-zh-en/resolve/main/...`（同上文件名）

运行期查找顺序：程序目录下的 `models/`，其次从输出目录向上最多 7 层查找仓库根目录 `models/`（开发期用）。

说明：

- 方向判定：`en → zh_cn/zh_tw` 用 `en-zh`，`zh_cn/zh_tw → en` 用 `zh-en`，其它语言对返回「离线引擎暂不支持」。
- `en-zh` 模型是多目标模型，需要在源序列前加目标语言标记 `>>cmn_Hans<<`（代码已处理）；`zh-en` 不需要。
- 解码方式：贪心，`decoder_start_token_id = 65000`，`eos = 0`；输入长度上限 512，生成上限 `min(220, srcLen*2.2+16)`。
- 也可从 HuggingFace 原站（`huggingface.co`）下载同名文件；目录结构保持即可。
