# pot 社区「免配置」在线翻译服务可用性实测

- 日期：2026-12-14（结果有时效性）
- 环境：本机 Windows + Node 24 / curl；测试脚本 `test.mjs`、`bing.mjs`、`debug.mjs`、`final-check.mjs`
- 网络说明：默认出网经环境代理（能访问 Google）；对关键项另用 `curl --noproxy '*'` 直连复核。延迟为单次实测，仅供参考；译文质量只看是否合理，未做系统评估。
- 插件源码在 `.ref/plugins/`（浅克隆）。

## 结论表

| 服务（插件来源） | 接口 | 配置 | 实测 | 延迟 | 建议 |
|---|---|---|---|---|---|
| **火山翻译**（TechDecryptor，插件列表标 illegal） | `POST translate.volcengine.com/crx/translate/v1`（307→末尾 `/`），body `{source_language,target_language,text}` | 无 | en→zh、zh→en、auto→zh 均正确 | 0.21–0.56s（直连） | ✅ **内置（首选）** |
| **腾讯翻译君**（TechDecryptor，illegal） | `GET wxapp.translator.qq.com/api/translate?source=I18N&target=I18N&sourceText=..&platform=WeChat_APP&guid=固定&candidateLangs=en|zh`，微信 UA + Referer | 无 | en→zh、zh→en 均正确 | 0.45–1.06s（直连） | ✅ **内置** |
| **彩云小译**（TechDecryptor，illegal） | `POST interpreter.cyapi.cn/v1/translator`，固定 `x-authorization: token ssdj273ksdiwi923bsd9`，iOS UA，`trans_type=en2zh` | 无 | en→zh 正确（偏意译：Hello world→“大家好”）；未测 zh→en | 0.49–0.77s（直连） | ✅ **内置**（质量风格需接受） |
| **Papago**（TechDecryptor，illegal） | `POST papago.naver.com/api/text/translation`，form-urlencoded | 无 | en→zh、zh→en 均正确 | 1.7–3.0s（直连） | ✅ **内置**（小语种/韩语强项，稍慢） |
| 微软翻译新接口（zhp2333 插件，替代失效的内置 Bing） | `POST edge.microsoft.com/translate/translatetext?from=en&to=zh-Hans`，body `["文本"]`，必须带浏览器 UA | 无 | en→zh 正确；**zh→en / zh→ja 持续 500** | 1.1–1.8s（直连） | ◐ 可选：仅作英→中补充；反向未踩实，需先复核 |
| 腾讯交互翻译 TranSmart（TechDecryptor，illegal） | `POST transmart.qq.com/api/imt` | 无 | 直连/代理均超时（10s） | — | ❌ 不可用 |
| 有道（TechDecryptor，illegal） | `POST dict.youdao.com/webtranslate`，MD5 sign + AES-CBC 解密 | 无 | 解密成功但**返回无关句子**（如 Hello world→“神：说出你的愿望。”），疑似风控投毒 | 0.07s | ❌ 不可用（返回“看似成功”的垃圾，最危险） |
| 百度（TechDecryptor，illegal） | `POST res.d.hjfile.cn/v10/dict/translation/en/cn`（沪江代理） | 无 | HTTP 200 但 `data.content` 为空 | 0.15s | ❌ 不可用 |
| MOJi 辞書（TechDecryptor，illegal，日语查词） | `POST api.mojidict.com/parse/functions/union-api` | 无 | `code 100000006` 拒绝 | 0.3s | ❌ 不可用 |
| LibreTranslate（Integral-Tech） | 默认实例 `translate.atomjump.com` | 需 URL（可选 key） | 返回 HTML，非 API | — | ❌ 不算免配置；自建/自配另说 |
| SimplyTranslate（qinsh-gx） | `POST api.simplytranslate.ai/translate` | 无 | 403「无效的来源」 | 0.58s | ❌ 不可用 |
| pot 内置 Lingva（`lingva.pot-app.com`） | `GET /api/v1/{from}/{to}/{text}` | 无 | 连接失败（实例已停） | 0.13s | ❌ 不可用 |
| pot 内置 Bing（`edge.microsoft.com/translate/auth` 取 token） | GET token → `api-edge.cognitive.microsofttranslator.com/translate` | 无 | token 端点 **HTTP 404**（微软 2026-08 前后下线，社区多项目同报） | — | ❌ 已失效；pot 已归档无人修 |
| pot 内置 Google（gtx） | `translate.google.com/translate_a/single?client=gtx...` | 无 | 经代理可用；**直连失败**（大陆网络不通） | 1.8s | ◐ 仅网络可达时用，不作默认 |
| pot 内置 Bing 词典 | `www.bing.com/api/v6/dictionarywords/search?...` | 无 | 403 `Access disabled` | — | ❌ 已停用（替代：`bing.com/tlookupv3`） |
| Free Dictionary API（Integral-Tech） | `api.dictionaryapi.dev` | 无 | 可用 | 0.27–0.65s | ◐ 英英词典；英汉已有离线 ECDICT，可不内置 |
| Tatoeba 例句（pot 官方） | `tatoeba.org/eng/api_v0/search` | 无 | 超时 | — | ❌/◐ 本次不可用 |
| pot 官方词典接口 `pot-app.com/api/dict` | — | 无 | 404 | 0.8s | ❌ 不依赖 pot 官方服务器 |

## 说明

- pot 插件列表把 TechDecryptor 的这批“免配置”插件都标了 `illegal`（非常规手段）：走的是各家网页/App/小程序自己的内部接口，带固定内置 token 或逆向签名，随时可能被下游改掉或风控。本次实测已证明这不是假设：内置 Bing、Lingva、百度、有道、腾讯交互、MOJi 都已不同程度失效。
- 仍可用的 4 个（火山、腾讯翻译君、彩云、Papago）共同点：国内直连可通、延迟 0.2–3s、无需任何 key。建议按「每个 provider 独立、可单独开关、失败只影响自己那张卡片、带 1 条黄金用例冒烟」的方式内置；不要把它们当稳定承诺。
- 所有需要 API key / 本地模型的服务（DeepSeek、Qwen、OpenAI、Gemini、DeepL、Azure、百度云、腾讯云、火山云、有道云、Caiyun 云、Ollama、llama.cpp 等）都不属于“免配置”，统一由「OpenAI 兼容」一种 Provider 覆盖即可（DeepSeek/Qwen/Ollama/llama.cpp 均为 OpenAI 兼容协议）。
- 内置优先级建议：火山 → 腾讯翻译君 → 彩云 → Papago（前两个 0.5–0.75 人日先做，全部 4 个约 1–1.5 人日，每个 provider 含语言码映射约 0.25–0.5 人日）。
