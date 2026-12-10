# MF-Sidebar · 全局屏幕注释与讲课辅助工具

> **一句话定位**：一款 U 盘便携的 Windows 全屏透明标注层工具，覆盖任意应用/讲义/PDF 之上书写批注，并集成截图 OCR、钉图取色、文档会话批注副本、LLM 全链路与讲课增强（提示卡 / 计时 / 聚光灯 / 讲义联动）。

## 基本信息

| 字段 | 值 |
|---|---|
| 应用名称 | MF-Sidebar（MF-CubIC™） |
| 当前版本 | 0.0.3 |
| 开发起始 | 2026-08（v0.0.1） |
| 最近归档 | 2026-12-10 |
| 物理地址 | `E:\Project-Agent2025\64-MF-sidebar20260818` |
| 技术栈 | C# / WPF (net8.0-windows) + C / x86-64 汇编（sniplite） |
| 运行形态 | 自包含单文件 `publish\MF-Sidebar.exe`（win-x64，约 147 MB），无需安装运行时 |
| 许可证 | MIT（sniplite 部分，见 `src/Sniplite.Native/LICENSE`） |

## 设计决策（四期）

1. **源码合并重写**：与 sniplite（MrTangLuyao/sniplite，v1.7.1）合为同一解决方案，C/汇编编成 `Sniplite.Native.dll`，宿主 P/Invoke 调用，不做进程间 CLI。
2. **LLM 全链路**：标注→语义、语义→标注、问答/批改，采用 OpenAI 兼容端点，不绑定厂商。
3. **仅演讲者可见**：投屏只放 PPT/HTML，主讲屏显示边栏提示与标注；单屏复制降级为同屏开关式标注。
4. **覆盖阅读器**：不内置渲染器、不解析文档正文、不接管阅读器；PDF/Word/图片用截图+页指纹绑定，标注存 sidecar、导出批注清单/叠加 PNG，**不改原件**，全部落在 exe 同目录随 U 盘带走。

## 主要功能

- **标注层**：右下角悬浮球（75% 不透明），单击或 `Alt+Z` 切换全屏透明覆盖层；点击穿透开关；主讲显示器路由 + 每显示器 DPI 感知（Per-Monitor V2）。
- **绘制工具**：画笔、橡皮、箭头、直线、对勾、叉、波浪线、矩形、圆、文字；Check/Cross/Wave 为手写感抖动 + 圆润转角，文字用思源字体（`Noto Sans SC`），文字输入框可按住标题条拖动；工具栏按屏幕底色自动切换深/浅主题、可在空白处拖动。
- **原生能力**：区域截图、OCR（PP-OCRv6 + onnxruntime，模型缺失时自动下载到 exe 旁 `ocr/`）、钉图（可拖动/缩放/关闭）、屏幕取色、录屏（OBS 或 Win+G Game Bar）、导出当前屏+标注为 PNG（支持多屏负坐标）。
- **文档会话（Phase 2）**：开始/临时会话、页指纹登记/切换/强制新页、可编辑「本页备注」、最近会话恢复、原子化 sidecar `sessions/<DocId>/session.json`、导出 md+json+逐页叠加 PNG；存储与日志全部在 exe 同目录（U 盘便携优先，可写性探测告警，绝不静默回退 C 盘）。
- **AI 批注（Phase 3）**：OpenAI 兼容 `/v1/chat/completions`，配置存 `llm.json`（密钥走环境变量 `MF_LLM_API_KEY` 优先、不写日志、异常脱敏）；独立 AI 标注层（`Layer=1`，紫色，与用户层 `Layer=0` 隔离）；语义摘要 / 问答 / 批改 / 语义→标注；导出清单含「AI 层标注」段。
- **讲课增强（Phase 4）**：讲稿提示卡（解析 mf-lecture HTML deck 的页级 `<section>`，PPTX/PDF 只列文件名交系统程序打开）、计时器与进度、聚光灯/激光笔（独立穿透指示窗口，全局光标跟随，可选投影屏同步指示）、讲义两层列表（选中即用系统浏览器打开，不内嵌 WebView）、讲解要点生成（复用 LLM 通道）。

## 解决方案结构

`MF-Sidebar-Sniplite.sln` 是**开发/构建期入口**（组织 4 个项目、一次 `dotnet build`/`test`、VS 打开、管项目引用与配置映射），运行期不需要。

| 项目 | 职责 |
|---|---|
| `src/MFSidebar/` | WPF 宿主，产出 `MF-Sidebar.exe`（窗口、画布、面板、控制器接线） |
| `src/MF-Sidebar.Core/` | 纯类库（net8.0-windows，无 UseWPF）：P/Invoke ABI、截图/OCR/钉图/取色服务、文档会话、LLM 客户端与解析、讲义模型与坐标映射 |
| `src/Sniplite.Native/` | sniplite C/汇编源码 + `exports.c` 导出层，编成 `Sniplite.Native.dll`（10 个 `snp_*` ABI） |
| `tests/MFSidebar.Core.Tests/` | 单元测试（141 项） |
| `tests/MFSidebar.Integration.Tests/` | 集成测试（10 项） |

规格与实施计划见 `docs/superpowers/specs/` 与 `docs/superpowers/plans/`（phase1 / phase2 / phase3-llm / phase4-lecture 各一份）。

## 构建 / 测试 / 发布

> 本机 NuGet 全局配置含无效本地源，必须显式 `--source`；`-r win-x64` 不可省（否则 NETSDK1047）。

```powershell
dotnet restore MF-Sidebar-Sniplite.sln -r win-x64 --source https://api.nuget.org/v3/index.json --nologo
dotnet build MF-Sidebar-Sniplite.sln --no-restore -v minimal --nologo
dotnet test MF-Sidebar-Sniplite.sln --no-restore -v minimal --nologo
dotnet restore src/MFSidebar/MFSidebar.csproj -r win-x64 --source https://api.nuget.org/v3/index.json --nologo
dotnet publish src/MFSidebar/MFSidebar.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "publish" --no-restore --nologo
```

原生 DLL 重建需 w64devkit/MinGW-w64（gcc + windres），执行 `src/Sniplite.Native/build-dll.bat`。发布前须确保无运行中的 `MF-Sidebar.exe`（否则覆盖失败 MSB4018）。

## 便携运行约定

`publish/` 为唯一可运行版本，目录内应包含：`MF-Sidebar.exe`、`Sniplite.Native.dll`、`ocr/`（11 个模型/运行库文件）、`sessions/`（运行时生成）、可选 `llm.json` / `lecture.json` / `cue-cards.md`、`mfs_log.txt`（日志）。以上运行时状态均在 exe 同目录，**不写注册表（仅少量 UI 设置除外）、不写 C 盘 AppData**，可直接整目录拷到 U 盘在讲台电脑运行。

## 已知取舍

- 工具不内嵌浏览器/渲染器：讲义与文档由系统默认程序打开，缺失时仅提示手动双击、不锁死其余功能。
- 展开标注层（绘图模式）会拦截下层应用鼠标；聚光灯/激光笔改用独立穿透窗口解决这一冲突。
- 全局翻页快捷键默认不注册（避免抢 PPT 的 PageDown）。
- Phase 3/4 的高级能力依赖现场电脑网络（LLM 端点 / OCR 模型下载）；离线时降级为纯本地功能。
