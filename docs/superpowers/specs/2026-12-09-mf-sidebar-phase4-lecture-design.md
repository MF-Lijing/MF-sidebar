# MF-Sidebar Phase 4：讲课增强设计规格

- 日期：2026-12-09
- 状态：设计中（仅覆盖 Phase 4）
- 作者：OpenCode（Sisyphus）
- 项目根目录：`E:\Project-Agent2025\64-MF-sidebar20260818`
- 上游规格：`docs/superpowers/specs/2026-12-07-mf-sidebar-sniplite-integration-design.md`（§2 决策 3「仅演讲者可见」、§4 四期表、§9 开放项）
- 前序规格：`docs/superpowers/specs/2026-12-08-mf-sidebar-phase2-document-binding-design.md`、`docs/superpowers/specs/2026-12-09-mf-sidebar-phase3-llm-design.md`
- 当前基线：master HEAD `231660c`；Phase 3 按 D3 先落地并发布后，本 Phase 才开始编码

## 1. 背景与动机

Phase 1 交付覆盖层与标注工具；Phase 2 交付覆盖式文档会话与 U 盘便携存储；Phase 3 交付 LLM 全链路。上游 §4 把 Phase 4 定义为「讲课增强（提示卡、计时、术语卡）」，§2 决策 3 锁定「仅演讲者可见」——投屏只放 PPT/HTML，主讲屏显示边栏提示与标注。

本轮用户（2026-12-09）在多选题中**全选 5 项**：标注生成讲解要点、聚光灯/激光笔、计时器与进度、讲稿提示卡、mf-lecture 讲义联动；并明确「拆两份 spec/计划，先 Phase 3 后 Phase 4」。因此本文件只覆盖 Phase 4，且按 §3 的 P0/P1 分级保证先有可发布版本。

## 2. 已锁定决策

| 编号 | 决策 | 来源 |
|---|---|---|
| D1 | 讲课呈现 = 仅演讲者可见（投屏只放 PPT/HTML，主讲屏叠提示与标注） | 上游 §2 决策 3 |
| D2 | Phase 4 五项全选 | 本轮用户确认 |
| D3 | 先 Phase 3 落地发布，再 Phase 4；每期独立规格/计划/验收 | 本轮用户确认 |
| D4 | 拆两份 spec/计划 | 本轮用户确认 |
| D5 | mf-lecture 讲义联动采用「人工显式指定目录 → 先列讲义 → 选择打开」 | 本轮用户提出 |
| D6 | 配置一律落 exe 同目录 `lecture.json`，**不写注册表**，随 U 盘带走 | 本轮修正 4 |
| D7 | Phase 4 不新增任何 NuGet 包、不引入 WebView、不内置讲义渲染器 | 本轮修正 1/2 |
| D8 | 保持 Phase 1/2/3 全部已发布行为无回归 | 上游 §8 验收门槛 |
| D9 | 新面板只出现在主讲屏，复用 `MonitorRouter` + `DpiHelper` 定位 | 上游 §2 决策 3 |

## 3. 对「讲义联动」理解的评估与 4 条修正（重点审阅节）

用户原话：「讲义联动，可以选，但需要人工明确给出链接库->制定html/ppt讲义目录，先显示讲义列表，然后选择打开。这个理解是否正确，需要你给出意见，不要无原则服从。」

**结论：方向正确，但照字面实现会撞上已批准架构与上一轮便携原则，必须修正 4 处。用户可直接否决本节任意一条。**

### 3.1 成立的部分

- 「人工显式指定目录 → 先列讲义 → 选择打开」的交互顺序成立。
- 必须人工给路径：不扫描全盘、不猜路径、不写死目录，与 U 盘便携一致。
- 「先 Phase 3 后 Phase 4」成立：Phase 4 开工时 LLM 已落地，「标注生成讲解要点」不构成阻塞。
- 面板只显示讲义列表与提示卡、只出现在主讲屏，符合「仅演讲者可见」。

### 3.2 修正 1：「选择打开」不能是工具自己渲染讲义

Phase 2 已批准「覆盖阅读器（推荐）」= **不内置渲染器、不解析文档正文、不接管阅读器**。若工具内嵌 WebView2/CEF 打开 HTML deck 或自绘 PPTX，既违背该决策，又新增大依赖、在讲台电脑上易缺运行时。

正确形态：`Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })` 交给系统默认浏览器 / PowerPoint / PDF 阅读器；MF-Sidebar 只在自己的透明覆盖层上叠提示卡。复用 Phase 2「选 PDF 后自动用系统阅读器打开」的既有模式（`App.xaml.cs` 的 `StartSession` 已这么写）。**不引入 WebView。**

### 3.3 修正 2：内容解析必须分级，PPTX/PDF 不解析

- `*.html` / `*.htm`（mf-lecture 产物）：结构固定，零新依赖即可解析页级提示卡。已核实的锚点：`<section class="slide" data-slide-id="pNN" data-title="...">`（`build_main_template.py`、`build_v4_template.py`、`decorate.py`）、`<h1 class="pt">` 标题、`const SPEAKER_NOTES = [];` 备注占位、`check_deck.py` 用 `re.findall(r'data-slide-id="p(\d{2})"')` 数页数。用 `System.Text.RegularExpressions`（BCL）即可。
- `*.pptx` / `*.ppt` / `*.pdf`：**只列文件名 + 大小 + 修改时间，打开走系统程序，不解析内容**。理由：解析需 OpenXML / COM / PDF 库（新 NuGet 或依赖 Office），讲台电脑未必装 Office，违背 YAGNI 与 D7。
- 零命中或格式不符时降级为「单个文件条目」，不报错、不阻断。

### 3.4 修正 3：列表是两层；「链接库」本地目录优先

用户只描述了第一层。实际需要两层：

1. 第一层「讲义文件列表」：用户指定目录下的 html/pptx/ppt/pdf。
2. 选中 HTML 后第二层「该讲义页级提示卡列表」：`pNN` + `data-title`（+ 可选 `SPEAKER_NOTES`）；点击某页把标题/备注显示到提示卡面板。**不打开、不跳转讲义内部**，因为讲义由外部程序持有。

「链接库」若指 GitHub Pages / Release URL：讲台现场可能无网，故 **本地目录优先**——默认 exe 同目录 `publish\讲义\` 或用户在 `lecture.json` 里显式指定的绝对/相对路径；`LectureUrl` 仅作可选字段，且必须先离线缓存到本地才可用，默认关闭。不扫描全盘、不自动下载。

### 3.5 修正 4：配置不能进注册表

现有 `src/MF-Sidebar.Core/Settings/SettingsStore.cs` 写 `HKCU\Software\MF-Sidebar`，换讲台电脑即丢，与上一轮「标注必须留在 U 盘」冲突。Phase 3 的 `llm.json` 与 Phase 4 的 `lecture.json` 一律 `Path.Combine(AppContext.BaseDirectory, ...)`；`AppContext.BaseDirectory` 已实测等于 exe 所在目录。`lecture.json` 加入 `.gitignore`。

### 3.6 用户审阅决议（2026-12-09，已批准）

用户原话：「保证U盘便携性优先，其他均同意。1. 工具不内嵌渲染、不引入 WebView。利用现场电脑的浏览器进行阅读，如果出现不能调用或未安装浏览器（概率很低），则提示即可。仅不能代开文档。不能全局锁死，就是可以降低标准。2. 同1处理；3. 同意；4. 同意；」

据此锁定，本节优先于 §3.2–§3.5 的措辞：

- **治理原则（最高优先级）**：U 盘便携性优先。所有配置、`llm.json` / `lecture.json` / `cue-cards.md` / `sessions\` / `mfs_log.txt` 一律落 exe 同目录，随盘带走；绝不因任何降级分支静默回退到 C 盘或注册表。
- **修正 1 批准并补充降级**：不内嵌渲染、不引入 WebView 确认成立；「选择打开」用 `Process.Start(UseShellExecute=true)` 交现场电脑系统默认浏览器。**若浏览器无法调用或未安装（低概率），仅给出中文提示即可（「请手动双击讲义文件」），不得全局锁死/硬失败整个应用**——这是允许的「降低标准」：功能局部降级，其余讲课功能照常可用。
- **修正 2 同修正 1 处理**：PPTX/PDF 仍只列文件名 + 系统程序打开、不解析内容；系统程序（PowerPoint/PDF 阅读器）缺失时同样只提示、不锁死，不引入 OpenXML/COM/PDF 库。
- **修正 3、4 批准**：两层列表 + 本地目录优先；配置不进注册表。
- 「仅不能代开文档」按工程含义落实为：工具**只做「提示用户手动打开」这一件事的降级**，不接管阅读器、不代为渲染、不因打开失败阻断其它功能。

### 3.7 范围与优先级

五项全选使 Phase 4 成为最大一期。按依赖分级：

- **P0（纯本地、不依赖 LLM，先达可发布状态）**：讲稿提示卡、计时器与进度、聚光灯/激光笔、讲义文件列表与系统程序打开、HTML 讲义页级提示卡、配置与存储。
- **P1（依赖 Phase 3）**：标注生成讲解要点（复用 `LlmController.AskAsync`）。

验收门槛：P0 全绿即可发布 Phase 4；因 D3 规定 Phase 3 先发布，P1 同批交付，但若 LLM 未配置/离线，P0 完全不受影响（P1 按钮置灰并提示）。

## 4. 目标与非目标

### 4.1 目标

- 讲稿提示卡：仅主讲屏、可翻页、字号可调、思源字体、半透明面板。
- 计时器与进度：开始/暂停/重置、已讲时长、总时长进度条、到点前提醒、卡片序号/总卡数 + 页序号/总页数。
- 聚光灯/激光笔：主讲屏覆盖层上鼠标周围挖空压暗、跟随鼠标的红色激光点，半径可调。
- 讲义联动：人工指定目录 → 两层列表 → 系统程序打开 → HTML 页级提示卡。
- 标注生成讲解要点：当前页标注 + 备注 + 讲义页标题 → 3–5 条要点，可写入本页备注。
- 全部配置落 exe 同目录、随 U 盘带走；不新增 NuGet、不写注册表、不内置渲染器。

### 4.2 非目标

- 内置 HTML/PPTX/PDF 渲染器、讲义内容编辑、讲义翻页同步控制外部程序。
- PPTX/PDF 正文解析、OpenXML/COM/PDF 库、云端讲义库自动同步。
- 自动下载远程讲义、扫描全盘、猜测目录。
- 全局翻页快捷键（见 §13 默认关闭的理由）。
- 修改 Phase 2 的「覆盖阅读器」架构、修改原件、写注册表。

## 5. 架构与文件结构

```
src/MF-Sidebar.Core/Lecture/              (纯 BCL，无 UseWPF / 无 System.Drawing)
  LectureConfig.cs        lectureDir / lectureUrl / totalMinutes=45 / spotlightRadius=160 / cueCardFontScale=1.0
  LectureConfigStore.cs   exe 同目录 lecture.json 读写、MF_LECTURE_DIR 覆盖、损坏备份、ProbeWritable
  CueCard.cs              Title / Body / Source(卡片来源)
  CueCardService.cs       解析 cue-cards.md（按 ## 分段）+ 当前会话 PageRecord.Notes 作为附加卡
  LectureDeckIndex.cs     HTML deck 正则解析 → DeckSlide{Id,Title,Notes}；PPTX/PDF 只产 LectureFileEntry
  LectureTimerState.cs    纯状态机：Elapsed / Total / Progress / IsWarning / IsExpired / Start/Pause/Reset/Tick
src/MF-Sidebar.Core/Documents/           无修改（复用 PageRecord.Notes / SessionSummary）
src/MFSidebar/Lecture/
  LectureController.cs    编排配置、两层列表、打开、计时、聚光灯开关、P1 要点生成（新建）
src/MFSidebar/Windows/
  LecturePanel.xaml(.cs)  两层列表 + 提示卡 + 计时 + 开关 + 要点区（新建，仿 SessionPanel）
  BallWindow.xaml(.cs)    新增「讲课增强」子菜单与事件（修改）
  OverlayWindow.xaml.cs   MouseMove 更新聚光灯中心；暴露 SetSpotlight/SetLaser（修改）
  App.xaml.cs             接线（修改）
src/MFSidebar/Drawing/
  AnnotationCanvas.cs     仅新增 Spotlight/Laser 可空开关与 additive OnRender 绘制（修改）
.gitignore                追加 lecture.json / llm.json / sessions/ / mfs_log.txt（修改）
```

分层理由：Core 无 `UseWPF`、无 `System.Drawing`，只能放纯数据、正则解析与状态机；`CombinedGeometry` 挖空、面板、鼠标位置、WPF 类型转换全在宿主。`LectureTimerState` 做成纯状态机便于单测，不依赖 `DispatcherTimer`。

## 6. 组件职责

| 组件 | 职责 | 依赖 |
|---|---|---|
| `LectureConfig` / `LectureConfigStore` | `lecture.json` 位于 `AppContext.BaseDirectory`；`MF_LECTURE_DIR` 覆盖讲义目录；`MF_LECTURE_CONFIG` 覆盖配置路径；损坏复制 `.bak` + 默认配置 | `System.Text.Json` |
| `CueCardService` | 读 exe 同目录 `cue-cards.md`（UTF-8，按 `## ` 切分）；空文件返回空列表；把当前会话当前页 `Notes` 追加为「本页备注」卡 | Core.Documents |
| `LectureDeckIndex` | `ListFiles(dir)` 按白名单列条目；`ParseHtmlSlides(path)` 正则取 `data-slide-id` / `data-title` / 可选 `SPEAKER_NOTES`；零命中返回单条目 | `System.Text.RegularExpressions` |
| `LectureTimerState` | `Start/Pause/Reset/Tick(TimeSpan)`；`Progress∈[0,1]`；剩余 ≤5 分钟 `IsWarning`；`Elapsed≥Total` 时 `IsExpired` | 纯 BCL |
| `LectureController` | 读配置、列两层列表、`Process.Start(UseShellExecute=true)` 打开、把选中页标题送提示卡、驱动计时、开关聚光灯/激光笔、P1 调 `LlmController.AskAsync`、把要点写 `SessionController.SetNotes` | Core.Lecture + 宿主 Documents/Windows |
| `LecturePanel` | 左「讲义文件」列表、右「页级提示卡」列表、下方提示卡正文、计时条与进度、聚光灯/激光笔开关、P1「生成讲解要点」与「写入本页备注」 | `LectureController` |

## 7. 五项功能详述

### 7.1 讲稿提示卡（P0）

- 卡片来源二选一/合并：exe 同目录 `cue-cards.md`（`## 标题` 分段）+ 当前会话当前页 `PageRecord.Notes`（Phase 2 的可编辑备注，天然复用）。
- 面板「上一张 / 下一张」+ 当前卡正文；思源字体；半透明背景沿用 `ToolPanelBrush` 一类的 DynamicResource；字号由 `cueCardFontScale` 调。
- 进度显示：`第 k / N 张`；若会话活跃再显示 `第 m / M 页`（来自 `DocumentSession.Pages`）。
- 不注册全局翻页快捷键（理由见 §13），只用面板按钮与悬浮球菜单。

### 7.2 计时器与进度（P0）

- `LectureTimerState` + 宿主 `DispatcherTimer`（1 秒）；开始/暂停/重置。
- 总时长默认 45 分钟（`totalMinutes` 可改）；面板显示 `已讲 mm:ss / 总 mm:ss` 与进度条。
- 剩余 ≤5 分钟进度条变橙、`IsExpired` 时变红；**只变色，不弹 MessageBox、不出声**，避免打断投屏。
- 计时器状态不持久化（关程序即重置），符合「一次讲课」语义。

### 7.3 聚光灯 / 激光笔（P0）

- `AnnotationCanvas` 新增可空开关 `SpotlightEnabled` / `SpotlightRadius` / `SpotlightCenter` / `LaserEnabled`。
- `OnRender` 在现有绘制之前（或之后，见实施计划固定顺序）追加：`CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(全屏), new EllipseGeometry(center, r, r))` → `dc.DrawGeometry(半透明黑笔刷, null, combined)`；激光点为 `dc.DrawEllipse` 红点 + 外圈光晕。
- **仅在开关启用时绘制**；关闭时 `OnRender` 与当前逐字一致，保证 v0.0.2 手写感形状、思源字体、预览/导出一致性零回归。导出快照不受聚光灯影响：聚光灯只画在覆盖层实时渲染，`RenderToBitmap` 走同一 `OnRender`——故实施计划须在导出前临时关闭聚光灯/激光笔再恢复，避免把遮罩烤进 PNG。
- `OverlayWindow.Window_MouseMove`（现有仅日志）在开关启用时更新 `SpotlightCenter = e.GetPosition(AnnoCanvas)` 并 `InvalidateVisual()`。
- 穿透模式下覆盖层隐藏，聚光灯/激光笔自然不显示；绘图模式下生效。只作用于主讲屏覆盖层，投屏不受影响。

### 7.4 mf-lecture 讲义联动（P0，重点审阅节）

交互链（严格按 §3 修正）：

1. 悬浮球 →「讲课增强」→「选择讲义目录…」：`SaveFileDialog` 取所选路径的目录部分（与 Phase 3 `ExportSession` 同一手法，规避未验证的 `OpenFolderDialog`），写入 `lecture.json` 的 `lectureDir`。**不扫描全盘、不猜路径。**
2. 「讲义与提示卡…」打开 `LecturePanel`：第一层列出该目录下 `*.html;*.htm;*.pptx;*.ppt;*.pdf` 文件名 + 大小 + 修改时间。
3. 选中 HTML → 第二层列出 `pNN` + `data-title` 页级提示卡；选中某页 → 把标题/备注显示到提示卡正文区（**不跳转外部讲义内部**）。
4. 选中任意条目 →「打开」→ `Process.Start(UseShellExecute=true)` 交系统默认浏览器 / PowerPoint / PDF 阅读器；工具不渲染、不接管。**打开失败（无浏览器/无 Office/无关联程序）时按 §3.6 降级：仅状态行中文提示「请手动双击讲义文件」，不抛异常、不弹阻断对话框、不锁死其余讲课功能。**
5. 选中 PPTX/PDF → 只列条目、只打开、不解析内容；系统程序缺失同第 4 步降级。
6. `LectureUrl` 为可选字段，默认空；非空时必须先离线缓存到本地 `lectureDir` 才出现在列表，现场无网不影响 P0。

HTML 解析锚点（已核实）：`<section class="slide" data-slide-id="pNN" data-title="...">`、`<h1 class="pt">`、`const SPEAKER_NOTES = [];`、`check_deck.py` 的 `re.findall(r'data-slide-id="p(\d{2})"')`。解析容错：缺 `data-title` 用「第 NN 页」；零 `section` 降级为单文件条目；不执行脚本、不请求外部 CDN（`html-spec.md` 约定无外部 CDN）。

### 7.5 标注生成讲解要点（P1，依赖 Phase 3）

- 复用 `LlmController.AskAsync(system, user, ct)`：system「你是讲课助手，输出 3–5 条可直接口述的要点」；user = 当前页标注文字化 + 本页备注 + 已选讲义页标题（若有）。
- 结果显示在面板要点区；「写入本页备注」调 `SessionController.SetNotes`，随 Phase 2 的 1 秒自动保存落盘并进入导出清单。
- **不自动回写为标注**（避免污染画布与 LLM 层）。
- LLM 未配置 / 离线 / 失败 → 按钮置灰 + 状态行中文提示；P0 全部功能不受影响。

## 8. 配置与存储

- `lecture.json`：`Path.Combine(AppContext.BaseDirectory, "lecture.json")`，字段 `lectureDir` / `lectureUrl`（默认空）/ `totalMinutes=45` / `spotlightRadius=160` / `cueCardFontScale=1.0`。
- 覆盖：环境变量 `MF_LECTURE_DIR` 覆盖 `lectureDir`；`MF_LECTURE_CONFIG` 覆盖配置路径。
- `cue-cards.md` 与讲义文件放 exe 同目录（U 盘内），随盘带走；`publish/` 已被 `.gitignore` 忽略，源码根若出现同名配置需追加忽略。
- **不写注册表**：`SettingsStore` 仍只用于 `PresenterMonitorIndex`、`RecorderPath` 等既有整数项，Phase 4 不新增任何 `SetInt` 调用。
- 损坏 / 不可写：复制 `.bak`、返回默认配置、面板状态行告警；不静默回退 C 盘。
- 默认讲义目录 `publish\讲义\` 不存在时**不自动创建**，状态行提示用户指定目录。

## 9. UI 挂载点

- `BallWindow.xaml` 在 `SessionMenu`（及 Phase 3 的 `LlmMenu`）之后、操作提示 `Separator` 之前插入 `<MenuItem x:Name="LectureMenu" Header="讲课增强">`，含 8 项：`选择讲义目录…`、`讲义与提示卡…`、`开始计时`、`暂停计时`、`重置计时`、`聚光灯 开/关`、`激光笔 开/关`、`生成讲解要点`（P1）。工具栏**不新增按钮**。
- `BallWindow.xaml.cs` 新增对应 `Action?` / `Action<bool>?` 事件；`App.xaml.cs` 在 `OnStartup` 订阅并路由到 `LectureController` / `ShowLecturePanel()`。
- `LecturePanel.xaml` 仿 `SessionPanel`：WindowStyle=ToolWindow / Topmost=True / ShowInTaskbar=False / 思源字体 / 可拖动（复用工具栏拖动范本）；Grid 左列表、右列表、提示卡正文、计时条、开关、要点区、状态行。
- 定位沿用 `ShowOcrPanel` / `ShowSessionPanel` / Phase 3 `ShowLlmPanel`：`SettingsStore.GetInt("PresenterMonitorIndex") ?? MonitorRouter.PrimaryIndex()` → `MonitorRouter.GetBoundsPhysical(index)` → `DpiHelper.Scale(DpiHelper.GetDpi(new WindowInteropHelper(_overlay).EnsureHandle()))` → `Left/Top = (bounds.Left + 40) * scale` 等。**所有新面板只出现在主讲屏。**

## 10. 数据流

1. 用户指定 `lectureDir` → `LectureConfigStore.Save` 落 `lecture.json`（exe 同目录）。
2. `LecturePanel` 打开 → `LectureDeckIndex.ListFiles(dir)` → 第一层列表。
3. 选中 HTML → `LectureDeckIndex.ParseHtmlSlides(path)` → 第二层页级提示卡列表。
4. 选中卡片 → `LectureController` 把标题/备注送提示卡正文区（叠加在主讲屏覆盖层之上）。
5. 「打开」→ `Process.Start(UseShellExecute=true)` 交外部程序；工具不渲染。
6. 「开始计时」→ `LectureTimerState.Start()` + 宿主 `DispatcherTimer` 每秒 `Tick` → 面板进度条与变色提醒。
7. 聚光灯/激光笔开关 → `OverlayWindow.SetSpotlight/SetLaser` → `AnnotationCanvas.OnRender` additive 绘制；`Window_MouseMove` 更新中心。
8. P1「生成讲解要点」→ `LlmController.AskAsync` → 要点区 →「写入本页备注」→ `SessionController.SetNotes` → Phase 2 sidecar 自动保存 → 导出清单含要点。
9. 退出程序：`LectureController` 停止计时器、恢复聚光灯/激光笔为关，`App.OnExit` 既有 `SessionController.Shutdown()` + `NativeBootstrap.Shutdown()` 顺序不变。

## 11. 错误处理

| 情形 | 行为 |
|---|---|
| 讲义目录不存在 / 无权限 | 状态行中文提示 + 不创建目录；列表为空 |
| 目录内无白名单文件 | 状态行「未发现讲义文件」；不报错 |
| HTML 零 `section` / 缺 `data-title` | 降级单文件条目 / 用「第 NN 页」；不阻断 |
| 外部程序打开失败（无浏览器/Office） | 按 §3.6 降级：仅状态行中文提示「请手动双击讲义文件」，**不抛异常、不锁死应用**；其它讲课功能照常 |
| `lecture.json` 损坏 / 不可写 | 复制 `.bak` + 默认配置 + 状态行告警 |
| 显示器被拔 / DPI 变化 | 面板按 `MonitorRouter`/`DpiHelper` 重新定位；越界夹到主讲屏内 |
| LLM 未配置 / 离线（P1） | P1 按钮置灰 + 提示；P0 不受影响 |
| 计时器溢出 | `Progress` 夹到 1，`IsExpired` 只变色 |
| 聚光灯导出污染 | 导出前临时关闭开关、渲染后恢复（实施计划固定步骤） |
| 会话未开始（P1） | 提示「请先开始文档会话」，与 Phase 2/3 一致 |
| 快捷键冲突 | 默认不注册全局键（见 §13） |

## 12. 测试

### 12.1 单测（`tests/MFSidebar.Core.Tests/Lecture/`，只引用 Core）

- `LectureConfigStoreTests`：环境变量 `MF_LECTURE_DIR` 优先、文件往返、缺字段回默认、损坏生成 `.bak`、`ProbeWritable` 对文件路径报错。
- `CueCardServiceTests`：`## ` 分段正确、空文件返回空列表、当前页 `Notes` 追加为「本页备注」卡、标题去空白。
- `LectureDeckIndexTests`：HTML 正则解析 `data-slide-id="pNN"` 与 `data-title`、缺 title 降级、零 section 降级单条目、PPTX/PDF 只产文件条目不解析、白名单过滤、文件路径遍历被拒。
- `LectureTimerStateTests`：`Start/Pause/Reset`、`Progress∈[0,1]`、剩余 ≤5 分钟 `IsWarning`、`Elapsed≥Total` 时 `IsExpired`、`Tick` 累加。

### 12.2 集成（`tests/MFSidebar.Integration.Tests/`）

- `LectureP0ChainTests`：`LectureConfigStore` + `CueCardService` + `LectureDeckIndex` + `LectureTimerState` 组合链路（纯 Core，测试项目可跑）：写临时目录含 1 个 HTML deck + 1 个 PDF → 列表 2 条 → 解析 HTML 得 N 张卡片 → PPTX/PDF 不产卡片 → 计时进度正确 → 配置往返。
- 不调用真实外部程序、不调用网络；`Process.Start` 只在手工验收覆盖。

### 12.3 手工 GUI 验收（本会话无法执行，需用户验证）

1. 选择讲义目录 → 两层列表正确；「打开」走系统默认浏览器/PowerPoint，工具不内嵌渲染。
2. HTML 讲义页级提示卡显示在主讲屏；投屏只有 PPT/HTML 本体。
3. 提示卡翻页、字号、半透明面板可读；当前页备注卡出现。
4. 计时器开始/暂停/重置、进度条与 5 分钟变色；不弹窗打断投屏。
5. 聚光灯挖空与激光点跟随鼠标；关闭后导出的 PNG 不含遮罩；穿透模式自动隐藏。
6. `lecture.json` 与 `cue-cards.md` 在 exe 同目录，整目录拷到 U 盘换机可用。
7. P1：生成讲解要点、写入本页备注、导出清单含要点；LLM 未配置时 P0 不受影响。
8. 旧功能无回归：OCR、录屏、穿透、Alt+Z、v0.0.2 手写感形状/思源字体/可拖动输入框、Phase 2 备注与 U 盘 `sessions\`、Phase 3 三条 LLM 管线。

### 12.4 验收门槛

build 0 警告 0 错误；Phase 3 之后全部既有测试 + 新增测试全绿；publish 成功且 `publish\MF-Sidebar.exe` 更新；`git diff --check` clean。P0 全绿即可发布；P1 在 Phase 3 已发布前提下同批交付。

## 13. 开放项默认

| 项 | 默认 | 理由 |
|---|---|---|
| 总时长 | 45 分钟 | 常见一课时 |
| 聚光灯半径 | 160 DIP | 可配 |
| 暗罩不透明度 | 0.55 | 既能压暗又能看清周边 |
| 激光点 | 6px 红 `#EF4444` + 外圈光晕 | 醒目但不刺眼 |
| `cue-cards.md` 分段 | `## ` 标题行 | 与 Markdown 习惯一致 |
| 讲义白名单 | `*.html;*.htm;*.pptx;*.ppt;*.pdf` | 覆盖 mf-lecture 产物与常见格式 |
| 默认讲义目录 | exe 同目录 `讲义\`，不存在不自动创建 | U 盘便携、不猜路径 |
| `lectureUrl` | 空，需离线缓存才用 | 讲台可能无网 |
| 全局翻页快捷键 | **不注册** | PPT 讲课用 PageDown/方向键翻页，工具抢键会翻错页；只用面板按钮与菜单 |
| P1 要点数 | 3–5 条 | 口述友好 |
| 计时器持久化 | 不持久化 | 一次讲课语义 |
| 新增 NuGet | 无 | D7 |
| 注册表写入 | 无 | D6 |
| WebView / 内置渲染 | 无 | D7 + 修正 1 |
| PPTX/PDF 内容解析 | 不做 | 修正 2 |

## 14. 自检

- 占位符标记扫描：全文未出现任何未完成标记；所有开放项在 §13 给出默认与理由。
- 内部一致性：§3.6 的 P0/P1 分级与 §7 各功能标注、§12.4 验收门槛一致；§3 的 4 条修正逐条落到 §7.4（不内置渲染）、§7.4（解析分级）、§7.4（两层列表 + 本地优先）、§8（不写注册表）；§7.3 的「导出前关闭聚光灯」与 §11 错误表一致；§9 定位公式与 Phase 2/3 面板一致。
- 范围检查：本文件只覆盖 Phase 4；Phase 3 的 LLM 客户端/配置/三条管线在独立规格中，本文件只通过 `LlmController.AskAsync` 消费。
- 依赖检查：D3 保证 Phase 3 先发布，故 §7.5 的 P1 依赖已满足；P0 完全不依赖 LLM。
- 歧义检查：列表层数、解析格式边界、URL 处理、配置落盘、快捷键、导出时聚光灯状态均已给出唯一解释。
- 回归检查：§7.3 明确「关闭时 OnRender 逐字一致 + 导出前临时关闭」，§2 D8 保持前序全部行为；`AnnotationCanvas.cs` 的修改限定为 additive 开关与绘制，不改现有 `DrawAnnotation` 分派、不触碰手写感形状与 `HandFont`。
