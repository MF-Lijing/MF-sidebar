# Phase 2 覆盖式文档绑定 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task (subagent backend unavailable in this environment; controller implements inline). Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 给 MF-Sidebar 增加「覆盖阅读器」文档会话：为任意打开着的 PDF/Word/图片阅读器绑定标注，按页指纹区分页面，sidecar JSON 持久化，导出批注清单(md/json)+逐页叠加 PNG，绝不改原件。

**Architecture:** 保持全屏透明覆盖层不动；Core 层(net8.0-windows 纯类库, 无 WPF)新增纯数据 DTO + SessionStore(原子写) + PageFingerprint(9×8 dHash) + SessionExporter(纯文件复制) + DocumentSessionService；WPF 宿主层新增 AnnotationMapper/Binder/ExportRenderer + SessionController(屏摄/指纹/切页/1s 自动保存) + SessionPanel；悬浮球右键开子菜单接线。屏摄走已验证的 GDI+ `Graphics.CopyFromScreen` + `RenderToBitmap`（绕开 `NativeBitmap.ToBgra32Bytes()` 的 stride 单位缺陷）。

**Tech Stack:** C# / net8.0-windows / WPF / System.Text.Json / System.Drawing.Common(宿主) / xUnit。不新增 NuGet 包。

---

## File Structure

**Core (纯数据, 不引用 WPF)** `src/MF-Sidebar.Core/Documents/`:
- `AnnotationDto.cs` — 9 Kind 的纯数据标注 DTO (double/int/string/List), Kind 用 JsonStringEnumConverter
- `DocumentSession.cs` — DocumentSession/PageRecord/SessionSummary 数据模型
- `PageFingerprint.cs` — Compute/Hamming/Hex
- `SessionStore.cs` — 原子读写 sidecar JSON + 损坏备份
- `SessionExporter.cs` — 导出 md/json/PNG + 源文件路径守卫
- `DocumentSessionService.cs` — Start/Resume/RegisterPage/BindAndStore/End/Export 编排

**宿主 (WPF)** `src/MFSidebar/Documents/` + `Windows/`:
- `Documents/AnnotationMapper.cs` — WPF Annotation ⇄ AnnotationDto
- `Documents/AnnotationBinder.cs` — 持久化前批量绑定 docId/pageId/layer
- `Documents/SessionExportRenderer.cs` — 叠加 PNG 渲染(屏摄+RenderToBitmap)
- `Documents/SessionController.cs` — 屏摄指纹/切页/DispatcherTimer/Flush/导出编排
- `Windows/SessionPanel.xaml(.cs)` — 会话信息面板(仿 OcrPanel)

**修改**: `Windows/BallWindow.xaml(.cs)`(会话子菜单 + 事件)、`Windows/OverlayWindow.xaml.cs`(PageRegionRequested 复用 RegionRequested)、`App.xaml.cs`(接线 + ShowSessionPanel)。

**不改**: `Drawing/AnnotationCanvas.cs`、`Drawing/Annotation.cs`、`CommitText()`/`OnMouseLeftButtonUp` 提交逻辑 —— 保证 v0.0.2 手写感/思源字体/可拖动输入框零回归。

**测试** (只引用 Core, 不引用 WPF 宿主):
- `tests/MFSidebar.Core.Tests/Documents/` — PageFingerprintTests / DtoJsonTests / SessionStoreTests / SessionExporterTests / DocumentSessionServiceTests
- `tests/MFSidebar.Integration.Tests/Documents/` — SessionRoundTripTests / ExportGuardTests

---

## Task 1: Core 数据模型 + 单测

**Files:** Create `src/MF-Sidebar.Core/Documents/{AnnotationDto,DocumentSession,PageFingerprint}.cs`; Test `tests/MFSidebar.Core.Tests/Documents/{PageFingerprintTests,DtoJsonTests}.cs`

- [ ] Step 1 写失败测试 `PageFingerprintTests.cs`: 同色图 valid=false；纯色图两次 Compute 相同；`Hamming(x,x)==0`、`Hamming(0,0xff..)==64`；`Hex(v).Length==16`；渐变图 valid=true。
- [ ] Step 2 跑 `dotnet test tests/MFSidebar.Core.Tests --no-restore -v minimal` 期望 FAIL(类型未定义)。
- [ ] Step 3 实现 `AnnotationDto.cs`(enum AnnoKind 9 值 Stroke/Arrow/Rect/Circle/Line/Check/Cross/Wave/Text + 字段 Id/DocId/PageId/Layer/CreatedAt/ColorArgb/Size/Points/Start/End/Pos/Text/FontSize), `DocumentSession.cs`(SchemaVersion=1; DocId/DisplayName/SourcePath/SourceHash/CreatedAt/UpdatedAt/Pages:List<PageRecord>; PageRecord{PageId,Fingerprint,FingerprintValid,Region,SnapshotFile,OverlayFile,Annotations:List<AnnotationDto>}), `PageFingerprint.cs`(Compute(byte[] bgra,int w,int h,out bool valid): 9×8 采样→lum=0.299R+0.587G+0.114B→相邻列比较得 64bit, valid=(max-min)>12; Hamming=BitOperations.PopCount; Hex; Threshold=8)。
- [ ] Step 4 写 `DtoJsonTests.cs`: 9 种 Kind 各造 DTO，JsonSerializer 往返后 Kind/坐标/点数/ColorArgb 一致，且 JSON 中 Kind 为字符串。
- [ ] Step 5 跑测试期望 PASS。
- [ ] Step 6 Commit `feat: 增加 Phase2 文档会话核心数据模型与页指纹`。

## Task 2: SessionStore + 单测

**Files:** Create `src/MF-Sidebar.Core/Documents/SessionStore.cs`; Test `tests/MFSidebar.Core.Tests/Documents/SessionStoreTests.cs`

- [ ] Step 1 写 `SessionStoreTests.cs`: 用临时 `MF_SESSION_DIR`; Save→Load 往返字段一致且 UpdatedAt 被刷新; 缺文件→空会话无 warning; 写入非法 JSON→返回空且生成 `.bak` 且 warning 非空; 原子写后目录无 `.tmp` 残留。
- [ ] Step 2 跑测试期望 FAIL。
- [ ] Step 3 实现 `SessionStore.cs`: static DefaultRoot=env MF_SESSION_DIR 或 `%LOCALAPPDATA%\MF-Sidebar\sessions`; `Load(string docId,out string? warning)`; `Save(DocumentSession)` 用 `Directory.CreateDirectory` + 写 `.tmp` + `File.Move(tmp,final,overwrite:true)`; `ListRecent(int max=8)` 按 UpdatedAt 倒序。
- [ ] Step 4 跑测试期望 PASS。
- [ ] Step 5 Commit `feat: 增加文档会话 sidecar 原子存储`。

## Task 3: SessionExporter + 单测

**Files:** Create `src/MF-Sidebar.Core/Documents/SessionExporter.cs`; Test `tests/MFSidebar.Core.Tests/Documents/SessionExporterTests.cs`

- [ ] Step 1 写 `SessionExporterTests.cs`: 造含 2 页(各带 Text 标注)会话，Export 到临时目录 → 断言生成 md/json/2 张 PNG，md 含文字，json 可反序列化；**导出目标=SourcePath 时抛 InvalidOperationException**；导出前后 `SHA256(File.ReadAllBytes(SourcePath))` 不变。
- [ ] Step 2 跑测试期望 FAIL。
- [ ] Step 3 实现 `SessionExporter.Export(DocumentSession session,string sessionDir,string exportDir):List<string>`: 先算所有输出全路径，任一 == `Path.GetFullPath(SourcePath)` 抛; 写 `<DisplayName>.md`(按页表格+Text 全文)/`<DisplayName>.json`/逐页复制 `OverlayFile` 优先 `SnapshotFile` → `<DisplayName>-p<n>.png`; 返回产物路径列表。
- [ ] Step 4 跑测试期望 PASS。
- [ ] Step 5 Commit `feat: 增加文档批注清单与叠加图导出`。

## Task 4: DocumentSessionService + 单测

**Files:** Create `src/MF-Sidebar.Core/Documents/DocumentSessionService.cs`; Test `tests/MFSidebar.Core.Tests/Documents/DocumentSessionServiceTests.cs`

- [ ] Step 1 写 `DocumentSessionServiceTests.cs`: `Start(null)`→DocId 以 `t-` 开头; `Start(tempfile)`→DocId 以 `d-` 开头且 SourceHash=SHA256; `RegisterPage` 相同指纹复用同 PageId、差异大指纹新建、forceNew 强制新建、valid=false 新建; `BindAndStore` 同页二次绑定替换不累加; `End` 后 Save 落盘。
- [ ] Step 2 跑测试期望 FAIL。
- [ ] Step 3 实现 `DocumentSessionService`: 构造注入 `SessionStore`; `Start(string? path)`/`Resume(docId)`/`RegisterPage(ulong fp,bool valid,int w,int h,bool forceNew,string? snapshotFile)`/`BindAndStore(pageId,IEnumerable<AnnotationDto>)`/`GetPage`/`Save()`/`End()`/`Export(dir)`/`CurrentPageId`(内存) / `Session` 属性。
- [ ] Step 4 跑测试期望 PASS。
- [ ] Step 5 Commit `feat: 增加文档会话编排服务`。

## Task 5: 宿主映射/绑定/导出渲染 + 2 集成测试

**Files:** Create `src/MFSidebar/Documents/{AnnotationMapper,AnnotationBinder,SessionExportRenderer}.cs`; Test `tests/MFSidebar.Integration.Tests/Documents/{SessionRoundTripTests,ExportGuardTests}.cs`

- [ ] Step 1 写 2 集成测试: 把 Core DTO 经 `System.Text.Json` 往返 + `SessionStore.Save/Load` + `SessionExporter.Export` 串成完整链路(标注→JSON→重载→导出)，断言不改原件、产物齐全、导出路径守卫生效。
- [ ] Step 2 跑 `dotnet test tests/MFSidebar.Integration.Tests --no-restore -v minimal` 期望 FAIL。
- [ ] Step 3 实现 `AnnotationMapper`(WPF Annotation ⇄ AnnotationDto, Color→#AARRGGBB int)、`AnnotationBinder.BindAll(IEnumerable<Annotation>,docId,pageId)`(批量写 DocId/PageId/Layer=0)、`SessionExportRenderer`(GDI+ CopyFromScreen(_presenterBounds) 底图 + RenderToBitmap 全屏标注层叠加 → PNG; PageRegion 小位图 LockBits 取 BGRA 喂 PageFingerprint.Compute)。渲染器对外暴露纯可测的静态字节拼装 helper 供集成测试用(避免 STA 依赖)。
- [ ] Step 4 跑测试期望 PASS。
- [ ] Step 5 Commit `feat: 增加宿主标注映射、绑定与叠加图渲染`。

## Task 6: 宿主 UI 接线

**Files:** Create `src/MFSidebar/Windows/SessionPanel.xaml(.cs)`, `src/MFSidebar/Documents/SessionController.cs`; Modify `Windows/BallWindow.xaml(.cs)`, `Windows/OverlayWindow.xaml.cs`, `App.xaml.cs`

- [ ] Step 1 `BallWindow.xaml` 在 PresenterMenu 后插入「文档会话」子菜单(8 项: 绑定文件/临时会话/登记本页/强制新页/保存/导出/结束/最近会话); `.cs` 加 8 个 `Action?` 事件 + `SetRecentSessions(IEnumerable<(string label,string docId)>)`。
- [ ] Step 2 `SessionPanel.xaml(.cs)` 仿 OcrPanel: 只读会话摘要(文档名/页数/当前页/标注数)+状态+复制清单/导出/关闭按钮; 构造接收 `DocumentSessionService` + 回调。
- [ ] Step 3 `SessionController.cs` 编排: 订阅 Ball 事件; 屏摄→指纹→`RegisterPage`→`AnnotationBinder.BindAll`→DTO→`BindAndStore`→`Flush`; `DispatcherTimer` 1s 自动 `Flush(renderOverlay:false)`; 切页/结束/导出 `Flush(renderOverlay:true)` 预渲染 `pages/<PageId>-overlay.png`; 结束/OnExit 强制 Save; 导出弹 SaveFileDialog/FolderBrowserDialog。
- [ ] Step 4 `OverlayWindow.xaml.cs` 加 `bool _awaitingPageRegion` + `event Action<Rect>? PageRegionRequested`; RegionRequested 处理里若 `_awaitingPageRegion` 则改发 PageRegionRequested(不触发 OCR)。
- [ ] Step 5 `App.xaml.cs` 建 SessionController 接线、ShowSessionPanel(用 DpiHelper.Scale 定位主讲屏)、OnExit 调 controller.Shutdown() 保存。
- [ ] Step 6 `dotnet build MF-Sidebar-Sniplite.sln --no-restore` 期望 0 警告 0 错误。
- [ ] Step 7 Commit `feat: 接入文档会话菜单、面板与自动保存编排`。

## Task 7: 端到端验证与发布

- [ ] Step 1 `dotnet restore MF-Sidebar-Sniplite.sln -r win-x64 --source https://api.nuget.org/v3/index.json --nologo`。
- [ ] Step 2 `dotnet build MF-Sidebar-Sniplite.sln --no-restore -v minimal --nologo` 期望 0 警告 0 错误。
- [ ] Step 3 `dotnet test MF-Sidebar-Sniplite.sln --no-restore -v minimal --nologo` 期望全部通过(Core 原 10 + 新增、Integration 原 2 + 新增)。
- [ ] Step 4 查无运行中 MF-Sidebar.exe → `dotnet restore src/MFSidebar/MFSidebar.csproj -r win-x64 --source ... --nologo` → `dotnet publish src/MFSidebar/MFSidebar.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "publish" --no-restore --nologo`(不清空 publish/ocr)。
- [ ] Step 5 `git diff --check` clean; 提交计划文档 `docs: 新增 Phase 2 覆盖式文档绑定实施计划`。
- [ ] Step 6 手工 GUI 验收清单(需用户): ①绑定 PDF/图片文件产生 sidecar; ②翻页按指纹新建/复用 PageId; ③标注自动保存、重开会话恢复; ④导出 md/json/叠加 PNG 且原件哈希不变; ⑤穿透/收起再展开标注保留、手写感/思源字体/输入框拖动零回归; ⑥单屏/多屏定位正常。

---

## Self-Review

1. **Spec coverage**: §5 模型→T1; §8 sidecar→T2; §7/§7.1 导出→T3/T5; §6 组件→T1-T6; §10 UI→T6; §11 错误处理(损坏备份/路径守卫/指纹误合并)→T2/T3/T4; §12 测试→各 Task; §9 不改原件→T3 双断言 + T5。§6.5 Layer int 已在 T1 落实。全覆盖。
2. **Placeholder scan**: 无 TBD/TODO/「实现时再定」; 每步给出文件/命令/预期。
3. **Type consistency**: AnnotationDto ← AnnotationMapper/Binder/Service 全程同名; PageRecord/SessionSummary/DocumentSessionService 方法签名跨 T1/T3/T4/T6 一致; `RegisterPage(fp,valid,w,h,forceNew,snapshotFile)` 全计划统一; `Flush(bool renderOverlay)` 统一。

## Execution Handoff

Plan 采用 **Inline Execution**（本会话 subagent 后端 API key 缺失，按 executing-plans 内联逐 Task 实施 + 每阶段 build/test 验证 + 频繁提交）。用户已授权「进入编码」，不再等待二次确认。
