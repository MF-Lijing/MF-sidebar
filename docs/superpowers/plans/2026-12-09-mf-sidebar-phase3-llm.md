# MF-Sidebar Phase 3：LLM 全链路 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task (subagent backend unavailable in this environment; inline execution). Steps use checkbox (`- [ ]`) syntax.

**Goal:** 让 MF-Sidebar 通过 OpenAI 兼容端点实现「标注→语义 / 语义→标注 / 标注问答批改」全链路，配置与密钥随 U 盘便携、不落注册表、不新增 NuGet。

**Architecture:** Core 新增纯 BCL 的 `Llm/` 客户端与提示/解析层（无 UseWPF）；宿主新增 `LlmController` 编排 + `LlmPanel` 面板，并把 Phase 2 画布的 `Layer=1` 生成层与 `Layer=0` 用户层物理隔离到 `PageRecord.LlmAnnotations`。所有配置落 `AppContext.BaseDirectory`，绝不回退 C 盘/注册表。

**Tech Stack:** C# / net8.0-windows / `HttpClient` + `System.Text.Json`（BCL）/ WPF 宿主 / xUnit

---

## File Structure

```
src/MF-Sidebar.Core/Llm/          LlmConfig, LlmConfigStore, LlmException, LlmRequest,
                                  LlmClient, LlmResultParser, PromptBuilder   (新建, public)
src/MF-Sidebar.Core/Documents/     DocumentSession.cs (PageRecord+LlmAnnotations) (改)
                                  SessionExporter.cs (BuildMarkdown AI 段) (改)
src/MFSidebar/Documents/          AnnotationBinder.cs (BindAll 过滤/BindLlm) (改)
                                  SessionController.cs (Flush 两层/Load 两层) (改)
                                  SessionExportRenderer.cs (导出前关聚光灯, Phase4 预置) (改)
src/MFSidebar/Llm/                LlmController.cs (新建)
src/MFSidebar/Windows/            LlmPanel.xaml(.cs) (新建)
                                  BallWindow.xaml(.cs) (加 LlmMenu) (改)
src/MFSidebar/App.xaml.cs        接线 (改)
.gitignore                        追加 llm.json / lecture.json / sessions/ / mfs_log.txt (改)
tests/MFSidebar.Core.Tests/Llm/   5 个单测类 (新建)
tests/MFSidebar.Integration.Tests/Llm/  LlmFullChainTests (新建)
```

## Task 1 — Core `Llm/` 纯 BCL 层
- [ ] 写 7 个文件：`LlmConfig`(POCO+IsConfigured+`[JsonIgnore] ApiKeyFromEnv`)、`LlmConfigStore`(`ConfigPath`=MF_LLM_CONFIG 或 exe 同目录 llm.json；`LoadFrom(path,getenv?)`/`SaveTo(path,cfg)`/`Load()`/`Save()`/`ProbeWritable()`；env `MF_LLM_BASE_URL/MODEL/API_KEY/TIMEOUT_SECONDS` 优先；损坏备份 .bak；Save 不写 env 密钥)、`LlmException`(LlmErrorKind + `Redact` 剔除 sk- 串)、`LlmRequest`(System/User/SnapshotPng?)、`LlmClient`(`LlmClient(LlmConfig,HttpMessageHandler?)`；URL 含/不含 /v1 拼接；Bearer 仅密钥非空；POST model/messages/temperature/stream:false；401/403→Unauthorized、429→RateLimited、5xx→Server、HttpRequestException→Network、TaskCanceled(非 ct)→Timeout、ct→Cancelled；`ChatAsync` 返回 content)、`LlmResultParser`(`ExtractContent` 解析 choices[0].message.content,缺则 Parse；`ParseAnnotations(content,w,h)` 容错 ```json/裸数组/夹带文字,强制 Layer=1/新 Id/坐标夹取/未知 Kind 丢弃；`ParseKeyPoints`)、`PromptBuilder`(`Describe(AnnotationDto)` 9 种；`BuildSemantic/BuildQa/BuildGrading/BuildAnnotationGeneration/BuildKeyPoints` 返回 (system,user))。
- [ ] `dotnet build src/MF-Sidebar.Core/MF-Sidebar.Core.csproj --no-restore` 0 错。

## Task 2 — Core 数据模型与导出
- [ ] `PageRecord` 加 `public List<AnnotationDto> LlmAnnotations { get; set; } = new();`（SchemaVersion 保持 1）。
- [ ] `SessionExporter.BuildMarkdown` 每页追加「### AI 层标注」表（遍历 `page.LlmAnnotations`），标注总数分列用户层/AI 层。
- [ ] `SessionExportRenderer.RenderOverlay` 在 `rtb.Render(canvas)` 前临时保存并置 `SpotlightEnabled=false/LaserEnabled=false`，finally 恢复（Phase 4 additive；当前画布无这些属性时编译器会报错，故本 Task 不加，留到 Phase 4）。

## Task 3 — 宿主两层隔离
- [ ] `AnnotationBinder.BindAll` 跳过 `a.Layer != 0`；新增 `BindLlm(IEnumerable<Annotation>,docId,pageId)` 只处理 `Layer==1`，强制紫色 `#A855F7`? 否：颜色由生成时设定，绑定不改颜色。
- [ ] `SessionController.Flush`：`BindAndStore(pageId, BindAll(...))` 之后 `page.LlmAnnotations = BindLlm(canvas,...)` 再 Save。
- [ ] `LoadCurrentPageIntoCanvas` 载入 `page.Annotations` + `page.LlmAnnotations`（`?? new()` 兼容旧 sidecar）。

## Task 4 — 宿主 LlmController + LlmPanel + 接线
- [ ] `LlmController(SessionController,OverlayWindow)`：`AskAsync(system,user,ct)` 通用通道；`GenerateSemanticAsync/GenerateQaAsync/GenerateGradingAsync`；`GenerateAnnotationsAsync(instruction,ct)` 解析→设 Layer=1/紫 `#A855F7`/DocId/PageId→`AnnotationMapper.FromDto`→加入画布→Flush；`ClearGenerated()` 移除画布 Layer!=0 + Flush；`AppendAnswerToNotes`。会话未开始/未配置抛 `LlmException` 中文提示。
- [ ] `LlmPanel.xaml(.cs)`：配置表单(BaseUrl/Model/ApiKey/超时/含图/保存)、5 个动作按钮、指令/提问框、只读回答区、复制/写入备注、状态行、`SetAnswer/SetBusy/SetStatus`；async void 处理器 try/catch 全部中文提示，按钮忙时禁用。
- [ ] `BallWindow` 加 `LlmMenu` 4 项 + 4 个 `Action?` 事件；`App.OnStartup` 订阅，`ShowLlmPanel(message?)` 用 MonitorRouter/DpiHelper 定位主讲屏；`RunLlmSemantic` async void 调控制器并写回面板。
- [ ] `.gitignore` 追加 `llm.json` / `lecture.json` / `sessions/` / `mfs_log.txt` / `cue-cards.md`。

## Task 5 — 测试
- [ ] Core.Tests/Llm：`LlmConfigStoreTests`(env 覆盖纯函数/文件往返/损坏 .bak/Save 不写 env 密钥)、`PromptBuilderTests`(9 Kind/Text 全文/5 system)、`LlmResultParserTests`(choices/围栏/夹带/裸数组/未知 Kind/越界/Layer=1/KeyPoints/Parse 异常)、`LlmClientTests`(mock handler: URL 含不含 /v1、Bearer 空/非空、请求体字段、401/429/5xx/Timeout、密钥不入异常)、`DocumentSessionLlmLayerTests`(LlmAnnotations 往返/旧 sidecar 为空/md 含 AI 段)。
- [ ] Integration.Tests/Llm：`LlmFullChainTests`：SessionStore(tempRoot)+Service 建会话→用户层/AI 层各若干 DTO→Save→Resume 断言两层分离→Export md 含两段、原件 SHA 不变。不联网。

## Task 6 — 端到端验证
- [ ] `dotnet restore MF-Sidebar-Sniplite.sln -r win-x64 --source https://api.nuget.org/v3/index.json --nologo` → `dotnet build MF-Sidebar-Sniplite.sln --no-restore -v minimal --nologo`(0/0) → `dotnet test MF-Sidebar-Sniplite.sln --no-restore -v minimal --nologo`(全绿)。
- [ ] 查无运行中 MF-Sidebar.exe → `dotnet publish src/MFSidebar/MFSidebar.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "publish" --no-restore --nologo`；`git diff --check`；提交中文 SEMANTIC。

## Self-Review
- Spec coverage：§2 D1–D11 全部有对应 Task；三条管线=Task4；两层隔离=Task3；导出=Task2；错误分类=Task1；测试=Task5；U 盘便携=全局。
- Placeholder scan：无 TBD/TODO/待定；每 Task 有明确文件与验证。
- Type consistency：`LlmController.AskAsync` 与 Phase 4 P1 依赖一致；`AnnotationDto.Layer` int；`BindLlm`/`BindAll` 分层固定。

## Execution Handoff
按 executing-plans 在当前会话内联执行 Task 1→6（subagent 后端 API key 缺失，不可用）。Phase 3 全绿发布后另起 Phase 4 计划。
