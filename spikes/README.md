# 研究阶段产物（spikes）

本目录保存 v4 方案落地前的原型验证与实测记录，属于历史资料，不参与日常构建与发布，也不保证与当前代码同步。

| 目录 | 内容 |
|---|---|
| `panel-compare/` | pot 面板观感对比：WPF 与 WinForms 静态原型、2x 渲染截图与并排对比图 |
| `app-render/` | 实际应用面板 / 设置窗 / 托盘菜单的离屏渲染与视觉迭代截图（`--selftest render`、字体与主题调优） |
| `keyless-services-test/` | 免配置在线服务实测脚本与结论（`RESULTS.md`） |
| `dwrite-probe/` | DirectWrite 字体渲染探针 |
| `font-test/` | 字体 / 抗锯齿与 GDI 渲染对比探针 |
| `glyph-probe/` | 字形轮廓与路径渲染探针（语言栏字形、字号、字体对比） |
| `uia-probe/` | UI Automation 选区读取探针 |
| `opus_proto.py` | OPUS-MT / ONNX 离线翻译原型 |

说明：`.ref/` 中是本地只读参考仓库（pot-desktop 及社区插件源码），已被 `.gitignore` 忽略，不随仓库发布。
