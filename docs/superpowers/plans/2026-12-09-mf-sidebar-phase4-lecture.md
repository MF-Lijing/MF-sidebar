# MF-Sidebar Phase 4：讲课增强 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task (subagent backend unavailable; inline execution). Steps use checkbox (`- [ ]`) syntax.

**Goal:** 在覆盖层上加入讲课辅助五项（提示卡、计时进度、聚光灯/激光笔、mf-lecture 讲义联动、标注生成讲解要点），纯本地优先、U 盘便携、不内置渲染器、不引 WebView、不写注册表、不新增 NuGet。

**Architecture:** Core 新增纯 BCL `Lecture/` 数据与服务层；宿主 `LectureController` 编排 + `LecturePanel`；`AnnotationCanvas` 仅 additive 加开关与 OnRender 末尾挖空遮罩。讲义「打开」= `Process.Start(UseShellExecute=true)` 交系统默认程序，缺失仅中文提示、不锁死；HTML deck 用正则解析页级提示卡，PPTX/PDF 只列文件名。配置落 exe 同目录 `lecture.json`。

**Tech Stack:** C# / net8.0-windows / `System.Text.RegularExpressions` + `System.Text.Json`（BCL）/ WPF / xUnit

---

## File Structure

```
src/MF-Sidebar.Core/Lecture/     LectureConfig, LectureConfigStore, CueCard,
                                  CueCardService, LectureDeckIndex, LectureTimerState  (新建, public)
tests/MFSidebar.Core.Tests/Lecture/         4 个单测类 (新建)
tests/MFSidebar.Integration.Tests/Lecture/  LectureP0ChainTests (新建)
src/MFSidebar/Lecture/LectureController.cs   (新建)
src/MFSidebar/Windows/LecturePanel.xaml(.cs)(新建, 仿 LlmPanel/SessionPanel)
src/MFSidebar/Drawing/AnnotationCanvas.cs    (改: 仅 additive 4 属性 + OnRender 末尾挖空/激光, 关闭时逐字一致)
src/MFSidebar/Windows/OverlayWindow.xaml.cs  (改: Window_MouseMove 更新聚光灯中心 + ExportSnapshot 导出前临时关)
src/MFSidebar/Windows/BallWindow.xaml(.cs)   (改: LectureMenu 8 项 + 事件)
src/MFSidebar/App.xaml.cs                    (改: 接线 LectureController + ShowLecturePanel)
```

## Task 1 — Core `Lecture/` 纯 BCL 层（P0 数据）
- [ ] `LectureConfig.cs`：`string LectureDir=""`, `string LectureUrl=""`, `int TotalMinutes=45`, `double SpotlightRadius=160`, `double DimOpacity=0.55`, `double LaserPointSize=6`, `string FileWhitelist="*.html;*.htm;*.pptx;*.ppt;*.pdf"`, `[JsonIgnore] bool Configured => LectureDir 非空`。
- [ ] `LectureConfigStore.cs`：仿 `LlmConfigStore`。`ConfigPath`=env `MF_LECTURE_CONFIG` 否则 exe 同目录 `lecture.json`；`LoadFrom(path,getenv?)`/`SaveTo`/`Load()`/`Save()`/`ProbeWritable()`；`ApplyEnvironment` 处理 `MF_LECTURE_DIR`（覆盖 LectureDir）；损坏备份 `.bak`；原子 tmp→Move。**绝不写注册表**。
- [ ] `CueCard.cs`：`CardId`, `Title`, `Body`, `FileName`；`Label => $"{Title}（{FileName}）"`。
- [ ] `CueCardService.cs`：`Build(string dir,string whitelist)` 只列白名单文件 → 每个用 `LectureDeckIndex` 解析；`LoadMarkdown(string path)` 把 `## ` 段落切成提示卡；`FromNotes(string pageId,string notes)` 把当前页备注转成提示卡；`Merge(...)` 合并去重。
- [ ] `LectureDeckIndex.cs`：`ParseHtml(string path)` 用 BCL 正则提取 `<section class="slide" data-slide-id="pNN" data-title="...">` → `CueCard` 列表；`const SPEAKER_NOTES = [...]` 作为备注补充；非 HTML 返回仅一个「文件卡片」(不解析内容)；`ListFiles(dir,whitelist)` 路径守卫（`Path.GetFullPath` 必须以目录开头，拒绝 `..` 逃逸）。
- [ ] `LectureTimerState.cs`：`TotalMinutes`, `Elapsed`, `Running`, `Remaining`, `Progress`(0..1), `WarningAt`(默认剩 5 分钟), `Start()/Pause()/Reset()/Tick(TimeSpan)`；纯状态、不持久化。
- [ ] `dotnet build src/MF-Sidebar.Core/MF-Sidebar.Core.csproj --no-restore` 0 错。

## Task 2 — Core P0 测试
- [ ] `LectureConfigStoreTests`(env 覆盖/文件往返/损坏备份/ConfigPath 落 exe 同目录)、`CueCardServiceTests`(HTML `##` 段切卡/备注转卡/合并)、`LectureDeckIndexTests`(slide 正则解析 pNN+title/非 HTML 只列文件名/`..` 逃逸被拒)、`LectureTimerStateTests`(Start/Pause/Reset/Tick/Progress 夹取/剩余告警)。
- [ ] `dotnet test tests/MFSidebar.Core.Tests/... --no-restore` 全绿。

## Task 3 — 宿主 P0：控制器 + 面板 + 画布挖空
- [ ] `LectureController(SessionController,LlmController?,OverlayWindow)`：`Config/SaveConfig/StorageError`；`RefreshCards()`；`Cards`；`OpenFile(CueCard)` → `Process.Start(UseShellExecute=true)`，catch 返回中文「未找到可打开该文件的程序，请手动双击：…」，**绝不抛异常/不锁死**；`SetSpotlight(bool)/SetLaser(bool)` → 只改 `AnnoCanvas` 的 additive 开关；计时器用 `DispatcherTimer` 1s → `Tick` + `StateChanged` 事件；`TimerText()`/`Progress()`；`GenerateKeyPoints(CancellationToken)`(P1) → 复用 `_llm?.AskAsync(PromptBuilder.BuildKeyPoints(...))`，未配置 → 中文降级提示；`AppendKeyPointsToNotes`。
- [ ] `LecturePanel.xaml(.cs)`：仿 `LlmPanel`(ToolWindow/Topmost/ShowInTaskbar=False，思源字体)。列表=两层（左「讲义/提示卡」ListBox、选中显示 Body）；计时区（开始/暂停/重置 + ProgressBar + 剩余时间 + 到点变色）；聚光灯/激光笔 CheckBox；「配置讲义目录…」按钮(SaveFileDialog 取目录→LectureDir→SaveConfig→RefreshCards)；「生成讲解要点」(P1)+「写入本页备注」；StatusText。async void 处理器统一 try/catch。
- [ ] `AnnotationCanvas.cs` **仅 additive**：在字段区加 `public bool SpotlightEnabled`, `double SpotlightRadius=160`, `double DimOpacity=0.55`, `double LaserPointSize=6`, `Point SpotlightCenter`, `bool LaserEnabled`；`OnRender` 末尾（`}` 前）追加：仅当 `SpotlightEnabled` 用 `CombinedGeometry(GeometryCombineMode.Exclude, 全屏矩形, 圆形挖空)` 画半透明暗罩；仅当 `LaserEnabled` 在 `SpotlightCenter` 画红色圆点。**关闭时 OnRender 逐字一致，绝不改 DrawAnnotation 分派/手写感/HandFont**。
- [ ] `OverlayWindow.xaml.cs`：`Window_MouseMove` 在原有 Log 后加 `AnnoCanvas.SpotlightCenter = e.GetPosition(AnnoCanvas); if(Spotlight||Laser) InvalidateVisual();`；`ExportSnapshot` 在 `RenderToBitmap` 前临时保存并关闭 `SpotlightEnabled/LaserEnabled`，`finally` 恢复（避免暗罩/激光烤进导出 PNG）。
- [ ] `dotnet build MF-Sidebar-Sniplite.sln --no-restore` 0 警告 0 错误。

## Task 4 — 宿主接线 + 集成测试
- [ ] `BallWindow.xaml`：在 `LlmMenu` 之后、`<Separator/>` 之前插 `LectureMenu` 8 项：`打开讲课面板…`/`开始计时`/`暂停计时`/`重置计时`/`聚光灯 开/关`/`激光笔 开/关`/`生成讲解要点…`/`设置讲义目录…`；`BallWindow.xaml.cs` 加 8 个 `Action?`(或 `Action<bool>?`) 事件 + Click handler。
- [ ] `App.xaml.cs`：`_lectureController`/`_lecturePanel`；OnStartup 在 `_llmController` 之后 `new LectureController(_sessionController,_llmController,_overlay)`，订阅 8 个 Lecture* 事件；`ShowLecturePanel(string?)` 仿 ShowLlmPanel 定位主讲屏；聚光灯/激光笔菜单传 bool；`OnExit` 先 `_lectureController?.StopTimer()` 再 `_sessionController?.Shutdown()`。
- [ ] `tests/MFSidebar.Integration.Tests/Lecture/LectureP0ChainTests.cs`：tempDir 造 1 个 mf-lecture 风格 HTML(含 2 个 section)+1 个 PDF → `LectureDeckIndex.ListFiles` 得 2、`ParseHtml` 得 2 卡含 p01/p02 标题、PDF 只 1 文件卡；`CueCardService.Merge` 去重；`LectureTimerState` 进度；配置往返。**不联网、不依赖 WPF 宿主**。

## Task 5 — 端到端验证
- [ ] `dotnet restore MF-Sidebar-Sniplite.sln -r win-x64 --source https://api.nuget.org/v3/index.json --nologo` → `dotnet build ... --no-restore`(0/0) → `dotnet test ... --no-restore`(全绿)。
- [ ] 查无运行中 MF-Sidebar.exe → `dotnet publish src/MFSidebar/MFSidebar.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "publish" --no-restore --nologo`（`publish/ocr/` 11 + `publish/sessions/` 不清空）；`git diff --check`；中文 SEMANTIC 提交；批判性复审；GUI 手工验收清单；8 todo 全 completed。不 push/merge。

## Self-Review
- Spec coverage：五项功能 = Task3/4（聚光灯、计时、提示卡、讲义联动）+ Task3（P1 讲解要点）；§3.6 审阅决议（不内嵌渲染/不解析 PPTX/本地目录/不写注册表/缺失仅提示）全部落到 Task1/3；P0→P1 分级 = Task1-4(P0) → Task3 面板 P1 按钮。
- Placeholder scan：无 TBD/TODO/待定；每 Task 有明确文件与验证。
- Type consistency：`LectureController(LlmController?)` 复用 `AskAsync(system,user,ct)`；`PromptBuilder.BuildKeyPoints` 返回 `(system,user)`；`AnnotationCanvas` 新属性名在控制器/导出/鼠标移动三处一致。

## Execution Handoff
按 executing-plans 当前会话内联执行 Task 1→5（subagent 后端 API key 缺失，不可用）。
