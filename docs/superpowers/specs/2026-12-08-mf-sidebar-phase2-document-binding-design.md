# MF-Sidebar Phase 2：覆盖式文档绑定与批注副本设计规格

- 日期：2026-12-08
- 状态：设计中（Phase 2 范围）
- 作者：OpenCode（Sisyphus）
- 项目根目录：`E:\Project-Agent2025\64-MF-sidebar20260818`
- 上游规格：`docs/superpowers/specs/2026-12-07-mf-sidebar-sniplite-integration-design.md`
- 上游计划：`docs/superpowers/plans/2026-12-07-mf-sidebar-sniplite-integration-phase1.md`

## 1. 背景与动机

Phase 1 已完成并合并（master HEAD `bc43c29`）：单一解决方案从源码构建 WPF 宿主与 `Sniplite.Native.dll`，保留十种标注工具/`Alt+Z`/穿透/撤销/导出，新增截图、区域 OCR、钉图、取色、主讲显示器路由、OCR 模型自动安装、手写感形状、思源字体、可拖动文字输入框，版本 v0.0.2。唯一可运行版本为 `publish\MF-Sidebar.exe`。

按上游规格 §4 拆期，Phase 2 = **文档绑定 + 标注持久化 + 批注副本导出**。当前缺口（上游规格 §1 已列）：标注仅存内存、无文档绑定、无持久化、无 PDF/Word/图片会话、无批注副本。

**本轮架构决策（用户 2026-12-08 确认）**：采用「**覆盖阅读器**」——不内置文档渲染器，用户继续在任意 PDF/Word/图片阅读软件中打开文档，MF-Sidebar 保持现有全屏透明覆盖层，只负责把标注关联到「当前看到的那一页」并持久化。理由：改动最小、贴合现有架构、不挑阅读器软件、不引入 PDF/Word 解析与渲染依赖。代价：页级绑定靠画面指纹识别，精度低于内置查看器，故设计上提供「强制新页」人工纠正入口。

## 2. 已锁定决策

| 编号 | 决策 | 来源 |
|---|---|---|
| D1 | 结合深度 = 源码合并重写（单一解决方案、单一进程） | 上游 §2 决策 1 |
| D2 | 阅读/批改支持 PDF/Word/图片；标注写入副本或导出批注清单，**绝不修改原件** | 上游 §2 决策 4 |
| D3 | Phase 2 不解析文档内容、不接管阅读器；架构 = 覆盖阅读器 | 本轮用户确认 |
| D4 | Word 默认 `.docx`（不处理 `.doc`） | 上游 §9 |
| D5 | 每期独立走 spec → plan → implementation；本文件只覆盖 Phase 2 | 上游 §4 |
| D6 | 保持 Phase 1 全部已发布行为无回归（含 v0.0.2 外观与手写感形状） | 上游 §8 验收门槛 |

**对上游规格的一处澄清（以代码为准）**：`src/MFSidebar/Drawing/Annotation.cs` 中 `Layer` 的实际类型是 `int`，上游 §6.5 写作 `Layer=llm`（字符串）属措辞偏差。本设计约定 `Layer` 数值语义：`0 = user`（默认）、`1 = llm`（Phase 3 预留）、`2 = ocr`（OCR 结果层预留）。Phase 2 只写入 `0`。

## 3. 目标与非目标

### 3.1 目标

- 新增「文档会话」：把一次阅读/批改过程组织为可恢复的会话，标注按页归属。
- 标注跨会话持久化到 sidecar JSON；重启程序可恢复会话与全部标注。
- 页级切换：翻页后当前页只显示本页标注，上一页标注自动写回会话。
- 导出批注副本：批注清单（md + json）与逐页叠加 PNG，**输出路径永远不等于源文件路径**。
- 全部写操作只落在会话目录与用户选定的导出目录，不触碰源文件字节。

### 3.2 非目标

- LLM 语义化、语义→标注、批改问答（Phase 3）。
- 讲稿提示卡、计时器、术语卡（Phase 4）。
- 内置 PDF/Word/图片渲染器、分页解析器（本轮已否决）。
- 写回 PDF 批注对象、生成带批注的副本 PDF（列为可选后续增强，不引入 PDF 库）。
- 修改原件、云端同步、多机共享会话。

## 4. 架构：覆盖阅读器

```
用户阅读器（Edge / Adobe / Word / 看图软件，任意第三方）
        │  用户自行翻页、缩放
        ▼
主讲显示器画面  ──snp_capture──▶  页区域位图（BGRA）
        │                              │
        │                              ├─▶ PageFingerprint（dHash 64bit）→ PageId
        │                              └─▶ 页底图 PNG（会话目录内，供导出叠加）
        ▼
MF-Sidebar 全屏透明覆盖层（保持现状：WS_EX_LAYERED + WS_EX_TRANSPARENT、Alt+Z、穿透）
        │  AnnotationCanvas 提交标注
        ▼
AnnotationBinder 附加 Id / DocId / PageId / Layer=0 / CreatedAt
        ▼
DocumentSessionService  ──▶  SessionStore（sidecar JSON，原子写）
        │
        ▼
SessionExporter  ──▶  批注清单 md/json + 逐页叠加 PNG（用户选定目录）
```

关键点：工具**不打开、不解析、不复制**源文件；源文件只用于计算 `DocId` 与导出文件命名。阅读器与 MF-Sidebar 之间无 IPC、无窗口嵌入、无钩子。

## 5. 核心概念

### 5.1 DocumentSession（会话）

| 字段 | 类型 | 说明 |
|---|---|---|
| `SchemaVersion` | int | 固定 `1`；读取时遇到更高版本拒绝加载并提示升级 |
| `DocId` | string | 会话标识，见 5.2 |
| `SourcePath` | string? | 源文件绝对路径，仅作记录与导出命名；文件不存在时会话仍可打开 |
| `SourceHash` | string? | 源文件 SHA-256 十六进制（小写） |
| `DisplayName` | string | 导出文件名前缀，取源文件名（无扩展名）或「临时会话-yyyyMMdd-HHmmss」 |
| `CreatedAt` / `UpdatedAt` | DateTimeOffset | UTC |
| `PageRegion` | 矩形（Left/Top/Width/Height，物理像素） | 首次登记本页时用户框选的页面区域，后续翻页复用 |
| `Pages` | List\<PageEntry\> | 页登记表 |
| `Annotations` | List\<AnnotationDto\> | **全量**标注（所有页），按 `PageId` 归属 |

### 5.2 DocId

`DocId = "d-" + SHA256(源文件全部字节).Hex[..32]`。好处：与路径无关，文件移动后仍可命中同一会话；内容变更自动视为新文档。

「临时会话」（用户不选文件、只想给当前屏幕分组标注）：`DocId = "t-" + DateTimeOffset.UtcNow.ToUnixTimeSeconds()`，不写 `SourcePath`/`SourceHash`，不跨重启保证同名（重启后按最近会话列表恢复）。

### 5.3 PageId 与页指纹

- 图片文档：单页，`PageId = "p-1"`。
- PDF/Word 文档：由**画面指纹**识别。
  - 登记本页时对 `PageRegion` 位图降采样到 9×8 灰度，计算 64bit dHash（比较相邻像素亮度）。
  - 与 `Pages` 中已有指纹求汉明距离，`≤ 8` 视为同一页 → 复用 `PageId`；`> 8` → 新建 `PageId = "p-" + (Pages.Count+1)`。
  - 页面内容相似但确属不同页（如套用同一模板的两页）会误合并，故提供「强制新页」按钮跳过指纹匹配。
- `PageEntry`：`PageId`、`Fingerprint`（16 位 hex）、`Width`/`Height`（物理像素）、`CreatedAt`、`SnapshotFile`（页底图 PNG 文件名，位于会话目录）。

### 5.4 图层与元数据

`Annotation` 基类已有且无需改动：`Id`(string, Guid N)、`DocId`(string?)、`PageId`(string?)、`Layer`(int)、`CreatedAt`(DateTimeOffset)、`Color`(Color)、`Size`(double)。Phase 2 只负责在**提交时**填充这些字段，不改模型定义。

`AnnoTool` 已含 12 项（Pen…Text、OcrRegion、PickColor）。Phase 2 不新增工具。

## 6. 组件与文件结构

**依赖约束（已核实）**：`src/MF-Sidebar.Core/MF-Sidebar.Core.csproj` 为 `net8.0-windows` 纯类库，**无 `UseWPF`**，不能引用 `System.Windows.Media.Color` / `System.Windows.Point`。因此 Core 侧一律使用纯数据 DTO（double / int / string），WPF 类型只在宿主侧转换。

```
src/MF-Sidebar.Core/Documents/            （新增，纯数据，不依赖 WPF）
  DocumentSession.cs        会话模型 + PageEntry（§5.1）
  AnnotationDto.cs          标注 DTO：Kind 枚举 + 各类型字段（见下）
  PageFingerprint.cs        dHash 计算（输入 NativeBitmap.ToBgra32Bytes 的 BGRA + w/h/stride）与 Hamming 比较
  SessionStore.cs           sidecar 读写、原子写、损坏备份、SchemaVersion 校验、最近会话列表
  SessionExporter.cs        批注清单 md/json 生成、页底图落盘、导出路径安全校验
  DocumentSessionService.cs 编排：Start/End、登记页、翻页、绑定、Save/Load

src/MFSidebar/Documents/                  （新增，宿主侧，可用 WPF）
  AnnotationMapper.cs       Annotation ⇄ AnnotationDto（含 Color→#AARRGGBB、Point→x/y）
  AnnotationBinder.cs       在提交点统一写入 Id/DocId/PageId/Layer/CreatedAt
  SessionExportRenderer.cs   叠加 PNG 合成：页底图 + AnnotationCanvas.RenderToBitmap 标注层

src/MFSidebar/Windows/SessionPanel.xaml(.cs)  （新增，仿 OcrPanel 的 ToolWindow 只读面板）
src/MFSidebar/Windows/BallWindow.xaml(.cs)    （修改：右键菜单新增会话入口）
src/MFSidebar/App.xaml.cs                    （修改：会话生命周期、服务注入、退出时强制 Save）
src/MFSidebar/Windows/OverlayWindow.xaml.cs  （修改：提交点接 AnnotationBinder；页切换换页标注；导出叠加 PNG 入口）
```

`AnnotationDto.Kind` 取值与 `Annotation.cs` 一一对应：`Pen`、`Arrow`、`Rect`、`Circle`、`Line`、`Check`、`Cross`、`Wave`、`Text`。字段：
- 公共：`Id`、`DocId`、`PageId`、`Layer`、`CreatedAt`(ISO8601 字符串)、`Color`(#AARRGGBB)、`Size`。
- `Pen`：`Points` → `List<DtoPoint{X,Y}>`。
- 8 种形状：`Start`/`End` → `DtoPoint`。
- `Text`：`Pos` → `DtoPoint`、`Text`、`FontSize`。

`OcrRegion` 与 `PickColor` 是瞬时交互工具，不产生 Annotation，不进 DTO。

## 7. 数据流

1. **开始会话**：悬浮球右键「开始文档会话…」→ `OpenFileDialog`（过滤器 `PDF|*.pdf|Word|*.docx|图片|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff|全部|*.*`）→ 计算 `DocId` → `SessionStore.Load(docId)`：命中则恢复 `Pages`/`Annotations`/`PageRegion`；未命中则新建空会话。另提供「临时会话」菜单项跳过选文件。
2. **登记本页**：用户把阅读器翻到目标页 → 点「登记本页」→ 首次走 `AnnotationCanvas.RegionRequested`（复用 Phase 1 OCR 区域框选交互）框选页面区域并存入 `PageRegion`；后续翻页复用该区域 → `CaptureService.Capture(rect)` 得 `NativeBitmap` → `PageFingerprint.Compute` → 匹配或新建 `PageId` → 页底图写 `<sessionDir>\pages\<PageId>.png` → 载入该页标注。
3. **翻页/切页**：`DocumentSessionService.SwitchPage(newPageId)` 先把当前 `AnnoCanvas.Annotations` 全量写回会话（按当前 `PageId` 替换），清空画布，再载入目标页标注并 `InvalidateVisual`。`Annotations` 保持「当前页视图」语义，避免改动 `AnnotationCanvas` 的 List 结构。
4. **标注提交**：宿主所有提交点（`OnMouseLeftButtonUp` 的各分支、`CommitText`）先经 `AnnotationBinder.Bind(annotation, session, pageId)` 填元数据，再 `Annotations.Add`。随后触发节流保存（1 秒去抖）+ 退出/结束会话时强制 `Save`。
5. **导出**：菜单「导出批注副本…」→ `FolderBrowserDialog`（或 `MF_EXPORT_PATH` 环境变量）→ `SessionExporter.Export(session, exportDir)` 生成：
   - `<DisplayName>-批注清单.md`：按页分节，表格列出每条标注的类型、页码、坐标、颜色、粗细、时间；`Text` 标注给出全文。
   - `<DisplayName>-批注清单.json`：与 md 同源的结构化数据，便于 Phase 3 LLM 消费。
   - `<DisplayName>-p<n>.png`：每页叠加图（见 7.1）。
6. **结束/退出**：`App.OnExit` 与「结束会话」菜单都调用 `DocumentSessionService.End()` → 强制 `Save` → 释放 `NativeBitmap` → 清空画布（可选，默认保留到下次展开）。

### 7.1 叠加 PNG 合成（宿主侧）

`SessionExportRenderer` 对每页：读 `pages\<PageId>.png` 作底图（`System.Drawing.Bitmap`，宿主已有 `System.Drawing.Common 8.0.11`）→ 把该页 `AnnotationDto` 经 `AnnotationMapper` 还原为 `Annotation` 并临时载入 `AnnotationCanvas` → `RenderToBitmap(width, height, dpi)` 得透明标注层 → `Graphics.DrawImage` 合成 → 输出 PNG。复用 Phase 1 已验证的 `RenderToBitmap` 绘制路径，保证与屏幕所见一致（含手写感形状与思源字体）。

## 8. 持久化格式

- 目录：`%LOCALAPPDATA%\MF-Sidebar\sessions\<DocId>\`；环境变量 `MF_SESSION_DIR` 可覆盖根路径。
- 文件：`session.json`（会话全量）、`pages\*.png`（页底图）、`session.json.bak`（损坏时的备份）。
- `session.json` 结构示例（字段完整，无占位符）：

```json
{
  "schemaVersion": 1,
  "docId": "d-3f8a...c21",
  "sourcePath": "D:\\docs\\讲义.pdf",
  "sourceHash": "9c1f...e07",
  "displayName": "讲义",
  "createdAt": "2026-12-08T09:12:33+08:00",
  "updatedAt": "2026-12-08T09:40:10+08:00",
  "pageRegion": { "left": 120, "top": 80, "width": 1400, "height": 900 },
  "pages": [
    { "pageId": "p-1", "fingerprint": "a1b2c3d4e5f60718",
      "width": 1400, "height": 900, "createdAt": "2026-12-08T09:13:02+08:00",
      "snapshotFile": "pages\\p-1.png" }
  ],
  "annotations": [
    { "kind": "Check", "id": "6f1e...", "docId": "d-3f8a...c21",
      "pageId": "p-1", "layer": 0, "createdAt": "2026-12-08T09:20:11+08:00",
      "color": "#FFFF0000", "size": 3,
      "start": { "x": 300, "y": 240 }, "end": { "x": 420, "y": 360 } }
  ]
}
```

- 序列化：`System.Text.Json`，`WriteIndented=true`，`PropertyNameCaseInsensitive=true`；用 `AnnotationDto` 显式 DTO 而非多态 `JsonDerivedType`，避免派生类型转换坑。
- **原子写**：先写 `session.json.tmp` → `File.Move(tmp, session.json, overwrite:true)`；写失败保留旧文件。
- **损坏处理**：`JsonException` / `SchemaVersion > 1` → 把损坏文件复制为 `session.json.bak`，新建空会话，UI 明确提示「会话数据损坏，已备份为 .bak 并重建」，不静默覆盖（上游 §7 已列此规则）。

## 9. 批注副本导出与「不改原件」保证

- 代码级断言：`Path.GetFullPath(exportDir)` 及其所有输出文件全路径，均不得等于 `Path.GetFullPath(session.SourcePath)`；`SessionExporter` 在写第一个文件前统一校验，违例抛 `InvalidOperationException` 并中止整个导出。
- 所有写路径只允许两处：会话目录（`%LOCALAPPDATA%...`）与用户选定导出目录。导出目录通过 `FolderBrowserDialog` 显式选择，默认取 `MF_EXPORT_PATH` 环境变量或「文档」文件夹。
- 清单 md 中记录 `SourcePath` 原文（只读展示），不复制、不嵌入源文件。
- 源文件被移动/删除：会话按 `DocId` 仍可打开，`SessionPanel` 显示「源文件不可达（不影响已存标注与导出）」；不因文件缺失而清空会话。
- 单元测试对「导出路径 ≠ 源文件路径」与「导出前后源文件 SHA-256 不变」各设一条断言。

## 10. UI 挂载点（基于已核实源码）

`BallWindow.xaml` 右键 `ContextMenu` 新增（放在 `PresenterMenu` 之后、操作提示 `Separator` 之前）：

| 菜单项 | 行为 |
|---|---|
| `开始文档会话…` | OpenFileDialog → `DocumentSessionService.Start(file)` |
| `临时会话（不选文件）` | `Start(null)` |
| `登记本页 / 切换页` | 触发登记流程；已登记过 `PageRegion` 时直接截图比对 |
| `强制新页` | 跳过指纹匹配，新建 `PageId` |
| `会话信息…` | 打开 `SessionPanel` |
| `导出批注副本…` | 选目录 → `SessionExporter.Export` |
| `最近会话` | 子菜单列出 `SessionStore.ListRecent()`（最多 8 条），点击恢复 |
| `结束会话` | `End()` |

工具栏**不新增按钮**（Phase 1 已有 18 个按钮，避免拥挤）；会话操作全部收敛到悬浮球右键菜单与 `SessionPanel`。

`SessionPanel`（仿 `OcrPanel` 的 `ToolWindow`、`ShowInTaskbar=False`、`Topmost`）：显示 `DisplayName` / `DocId` 短码 / 当前 `PageId` / 页数 / 本页标注数 / 总标注数；按钮「登记本页」「强制新页」「导出批注副本」「关闭」。定位沿用 `App.ShowOcrPanel` 的主讲屏 + `DpiHelper` 换算逻辑。

`App.xaml.cs`：新增 `_sessionService` 字段；`OnStartup` 构造并注入 `_overlay`；`OnExit` 调 `_sessionService.End()` 后再 `NativeBootstrap.Shutdown()`；新增 `ShowSessionPanel()` 按主讲屏定位。

`OverlayWindow.xaml.cs`：在 `AnnoCanvas` 的标注提交点接 `AnnotationBinder`；新增 `LoadPageAnnotations(IReadOnlyList<Annotation>)` 供切页调用；`ExportSnapshot` 保持 Phase 1 行为不变（导出当前屏），Phase 2 的批注副本导出是独立入口，二者不冲突。

## 11. 错误处理

| 场景 | 处理 |
|---|---|
| 退出码 0–6（截图失败等） | 沿用 `NativeErrorMapper` 中文提示，不静默 |
| 页指纹误合并 | 「强制新页」人工纠正；阈值常量 `FingerprintThreshold = 8` 集中在 `PageFingerprint` |
| `session.json` 损坏 / 版本过高 | 备份 `.bak` 后重建空会话并明确提示 |
| 磁盘写失败 / 目录无权限 | 保留旧文件，`MessageBox` + `Log`，不吞异常 |
| 源文件不可达 | 会话可打开，面板提示，导出仍用已存页底图 |
| 导出路径 == 源文件路径 | 抛异常中止导出，提示重选目录 |
| 用户取消选文件 / 取消框选 | 保持原状态，不新建半截会话 |
| DPI / 多屏负坐标 | 复用 Phase 1 已修好的 `ToPhysical` / `_presenterBounds` / `_dipToPhysical`；`PageRegion` 一律存物理像素 |
| 空白页 / 全黑页指纹退化 | dHash 全 0 时视为无效指纹，强制新建 `PageId` 并提示重选框区 |

## 12. 测试

**单元测试（`tests/MFSidebar.Core.Tests`，新增 `Documents/` 子目录）**：
- `PageFingerprintTests`：同一位图两次 Compute 结果相等；轻微亮度变化汉明距离 ≤ 8；完全不同画面 > 8；全黑位图返回无效标记。
- `AnnotationDtoTests`：9 种 `Kind` 各做一次 `Annotation → Dto → Annotation` 往返，断言坐标、颜色（#AARRGGBB）、字号、文字、元数据全等。
- `SessionStoreTests`：原子写后可读回；`SchemaVersion=999` 拒绝加载；人为写坏 JSON 后生成 `.bak` 且返回空会话；`ListRecent()` 按 `UpdatedAt` 倒序且上限 8。
- `ExporterTests`：清单 md 含页数与每条文字标注全文；导出路径 == 源文件路径时抛 `InvalidOperationException`；导出前后源文件字节哈希不变。

**集成测试（`tests/MFSidebar.Integration.Tests`）**：
- `SessionRoundTripTests`：用 GDI+ 生成两张已知图片作页底图 → 建会话 → 登记 2 页 → 各加 3 条不同类型标注 → `Save` → 重新 `Load` → 断言页数、标注数、坐标、PageId 归属一致。
- `ExportPipelineTests`：上一步会话 `Export` 到临时目录 → 断言 md/json/两张 `<DisplayName>-p<n>.png` 存在、PNG 尺寸等于页底图尺寸。
- 模型缺失/原生模块不可用时沿用 Phase 1 集成测试的 `return` 降级策略，不使 CI 失败。

**手工验收**：
- 在 Edge（PDF）、Word（.docx）、看图软件（PNG）各完成一次「开始会话 → 框选页区 → 标注 → 翻页 → 再标注 → 翻回第一页」；确认标注按页正确切换、不串页。
- 重启程序 → 「最近会话」恢复 → 标注数与位置一致。
- 导出批注副本 → 核对清单内容与叠加 PNG 与屏幕所见一致（含手写感形状、思源字体）。
- 用 `Get-FileHash` 前后对比源文件，确认字节未变。
- Phase 1 全部功能无回归：悬浮球 75% 不透明、`Alt+Z`/点击/右键返回且标注保留、十种工具、OCR 自动安装、录屏配置、穿透、多屏导出、v0.0.2 菜单。

**验收门槛**：`dotnet build` 0 警告 0 错误；全部单测与集成测试通过；`publish` 成功且 `publish\ocr\` 保持 11 文件；不修改任何已发布 exe 之外的源文件；不改原件。

## 13. 开放项（均有默认方案，不阻塞实施）

| 项 | 默认方案 |
|---|---|
| 页识别触发方式 | 手动「登记本页」按钮 + 进入绘图模式时自动比对一次；**不做连续轮询**（性能与隐私） |
| 页区域来源 | 首次由用户框选（复用 `RegionRequested`），存入 `PageRegion` 后续复用 |
| 指纹算法 | 9×8 灰度 dHash 64bit，汉明距离阈值 8 |
| sidecar 位置 | `%LOCALAPPDATA%\MF-Sidebar\sessions\<DocId>\`，`MF_SESSION_DIR` 覆盖 |
| 批注副本格式 | 清单 md + json + 逐页叠加 PNG；生成副本 PDF 列为可选后续增强，不引入 PDF 库 |
| Word 处理 | 不解析 `.docx` 内容，仅作文件选择与 `DocId` 来源；分页完全靠画面指纹 |
| 临时会话 | 允许不选文件，`DocId` 用 UTC 时间戳 |
| `Layer` 语义 | `0=user`（Phase 2 唯一写入值）、`1=llm`、`2=ocr` 预留 |
| 会话自动保存 | 1 秒去抖 + 退出强制保存 |

## 14. 设计自检

- **占位符扫描**：全文无 TBD / TODO / 待定 / 实现时再定；所有开放项在 §13 给出默认。
- **内部一致性**：§4 架构与 §6 组件一一对应；§5 `Layer` 为 int（与 `Annotation.cs` 一致，并澄清上游措辞）；§6 明确 Core 无 UseWPF 故用 DTO，§7.1 把叠加渲染放在宿主侧，三者自洽。
- **范围检查**：只覆盖 Phase 2；Phase 3/4、内置渲染器、写回 PDF 批注均列入 §3.2 非目标。
- **歧义检查**：`DocId`/`PageId`/`PageRegion`/导出目录/不改原件的判定均已给出唯一规则；`AnnotationDto.Kind` 与 `Annotation.cs` 派生类逐项对齐，未覆盖的 `OcrRegion`/`PickColor` 明确说明不产生标注。
- **依赖检查**：不新增 NuGet 包；复用 `System.Text.Json`（BCL）、`System.Drawing.Common 8.0.11`（宿主已有）、Phase 1 的 `CaptureService`/`NativeBitmap`/`RegionRequested`/`RenderToBitmap`/`DpiHelper`/`MonitorRouter`/`NativeErrorMapper`。
