# MF-Sidebar Phase 3：LLM 全链路设计规格

- 日期：2026-12-09
- 状态：设计中（仅覆盖 Phase 3）
- 作者：OpenCode（Sisyphus）
- 项目根目录：`E:\Project-Agent2025\64-MF-sidebar20260818`
- 上游规格：`docs/superpowers/specs/2026-12-07-mf-sidebar-sniplite-integration-design.md`（§2 决策 2、§4 四期表、§5 数据流、§9 开放项）
- 前序规格：`docs/superpowers/specs/2026-12-08-mf-sidebar-phase2-document-binding-design.md`
- 当前基线：master HEAD `231660c`，build 0 警告 0 错误，Core.Tests 47/47、Integration.Tests 5/5

## 1. 背景与动机

Phase 1 交付单一解决方案（WPF 宿主 + `Sniplite.Native.dll`）与十种标注工具；Phase 2 交付「覆盖式文档会话」——标注按页绑定、sidecar JSON 持久化、批注副本导出，并把会话目录改为 exe 同目录 `sessions\` 以兼容 U 盘。上游规格 §2 决策 2 定义「标注层 LLM 可以识别」= **全链路**：标注→语义、语义→标注、标注问答/批改；§9 明确「LLM 提供方 Phase 3 再定，默认 OpenAI-compatible 端点 + 环境变量密钥」。

本轮用户（2026-12-09）锁定：LLM 接入 = **OpenAI 兼容端点**；两期推进 = **拆两份 spec/计划，先 Phase 3 落地并发布，再 Phase 4**；每期独立规格/计划/验收。因此本文件只覆盖 Phase 3，Phase 4 见独立规格。

当前缺口：无任何 LLM 客户端、无提示构建、无批改/问答界面、无「语义→标注」回写路径；`Layer` 虽已预留 `1 = llm` 但从未写入；`AnnotationBinder.BindAll` 会把所有标注强制写为 `Layer=0`，直接复用会污染用户层。

## 2. 已锁定决策

| 编号 | 决策 | 来源 |
|---|---|---|
| D1 | LLM 接入 = OpenAI 兼容端点 `/v1/chat/completions`，不绑定厂商（DeepSeek / 通义 / OpenAI / Ollama 均可） | 本轮用户确认 |
| D2 | 三条管线全要：标注→语义、语义→标注、标注问答/批改 | 上游 §2 决策 2 |
| D3 | 拆两份 spec/计划；先 Phase 3 编码测试发布，再 Phase 4 | 本轮用户确认 |
| D4 | 密钥不入库、不写进代码、不写日志；环境变量优先，其次 exe 同目录 `llm.json`（gitignore） | 上游 §9 + 本轮对便携原则的修正 |
| D5 | 配置不进注册表（现有 `SettingsStore` 写 `HKCU\Software\MF-Sidebar`，换电脑即丢），一律落 exe 同目录 | 本轮修正 4 |
| D6 | 不新增任何 NuGet 包；`HttpClient` + `System.Text.Json` 均为 BCL，`OcrInstaller` 已验证 Core 可用 | 本轮核对结论 |
| D7 | 默认只上传标注文字描述与本页备注，**不上传屏摄原图**；图片作为显式可选开关 | 隐私与带宽默认 |
| D8 | LLM 回写层与用户层物理隔离：独立 `PageRecord.LlmAnnotations` 字段，`Layer=1`；`SchemaVersion` 保持 1 以兼容既有 sidecar | 本轮设计 |
| D9 | 保持 Phase 1/2 全部已发布行为无回归（v0.0.2 手写感形状、思源字体、可拖动输入框、U 盘便携） | 上游 §8 验收门槛 |
| D10 | 不修改 `AnnotationCanvas.cs` 的绘制与提交逻辑 | Phase 2 既定约束 |
| D11 | **U 盘便携性为最高治理优先级（用户审阅 2026-12-09 确认）**：`llm.json` / `sessions\` / `mfs_log.txt` 一律落 exe 同目录，随盘带走；任何降级分支（配置损坏/不可写/调用失败）都绝不静默回退 C 盘或注册表，只给中文提示并允许功能局部降级、不锁死应用 | 用户 m0739 审阅决议 |

## 3. 目标与非目标

### 3.1 目标

- Core 新增可配置的 OpenAI 兼容客户端：BaseUrl / Model / ApiKey / 超时 / 可选 vision。
- 面板内可编辑配置并保存到 exe 同目录 `llm.json`；环境变量 `MF_LLM_BASE_URL` / `MF_LLM_MODEL` / `MF_LLM_API_KEY` / `MF_LLM_TIMEOUT_SECONDS` 优先。
- 管线 A「标注→语义」：把当前页标注与本页备注转成结构化要点/疑点/建议。
- 管线 B「语义→标注」：自然语言指令或管线 A 结果 → 一组 `Layer=1` 标注，回写画布与 sidecar，可一键清除。
- 管线 C「标注问答 / 批改」：自由提问与严格审阅两种预设，回答可复制、可写入本页备注。
- LLM 层标注参与导出：批注清单 md 增加「AI 层标注」段，json 自然包含新字段。
- 全部调用由用户显式点击触发；未配置 / 离线 / 失败都有明确中文提示，绝不静默。

### 3.2 非目标

- 讲稿提示卡、计时器、聚光灯/激光笔、mf-lecture 讲义联动、标注生成讲解要点（Phase 4）。
- 本地离线模型推理、向量库、RAG、多轮对话记忆、流式输出。
- 自动调用 LLM（无后台轮询、无标注变更即触发）。
- 内置网页渲染 / WebView、新增 NuGet 包、写注册表、云端同步。
- 修改 PDF/Word 原件、修改 Phase 2 已批准的「覆盖阅读器」架构。

## 4. 架构与文件结构

```
src/MF-Sidebar.Core/Llm/                 (纯 BCL，net8.0-windows，无 UseWPF)
  LlmConfig.cs         配置 POCO + 环境变量覆盖 + 默认值
  LlmConfigStore.cs    exe 同目录 llm.json 读写、可写性探测、损坏备份
  LlmRequest.cs        System / User / SnapshotPng? 请求体
  LlmClient.cs         POST /chat/completions，可注入 HttpMessageHandler 便于单测
  LlmException.cs      分类异常（配置/网络/鉴权/限流/服务端/解析）
  PromptBuilder.cs     9 种标注文字化 + 5 套 system/user 提示
  LlmResultParser.cs   choices[0].message.content 提取、容错 JSON/fenced 解析、坐标校验
src/MF-Sidebar.Core/Documents/
  DocumentSession.cs   PageRecord 增加 LlmAnnotations 字段（修改）
  SessionExporter.cs   BuildMarkdown 增加「AI 层标注」段（修改）
src/MFSidebar/Documents/
  AnnotationBinder.cs  BindAll 过滤 Layer==0；新增 BindLlm（修改）
  SessionController.cs Flush / LoadCurrentPageIntoCanvas 处理 LlmAnnotations（修改）
  LlmController.cs     编排配置、三条管线、清除生成层（新建）
src/MFSidebar/Windows/
  LlmPanel.xaml(.cs)  配置页 + 三条管线 + 回答区（新建，仿 SessionPanel）
  BallWindow.xaml(.cs) 新增「AI 批改 / 问答」子菜单与事件（修改）
  App.xaml.cs          接线（修改）
.gitignore             追加 llm.json / lecture.json / sessions/ / mfs_log.txt（修改）
```

分层理由：Core 类库无 `UseWPF`、无 `System.Drawing` 引用，只能放纯数据与 HTTP；所有 WPF 类型转换（`AnnotationMapper.FromDto`）、画布操作、面板留在宿主。`LlmClient` 构造接受可选 `HttpMessageHandler`，使单测无需真实网络。

## 5. 组件职责

| 组件 | 职责 | 依赖 |
|---|---|---|
| `LlmConfig` | `BaseUrl` / `Model` / `ApiKey` / `TimeoutSeconds=120` / `IncludeSnapshot=false` / `Temperature=0.3`；`ApplyEnvironment()` 覆盖 | BCL |
| `LlmConfigStore` | `ConfigPath = Path.Combine(AppContext.BaseDirectory, "llm.json")`（`MF_LLM_CONFIG` 可覆盖路径）；`Load()` / `Save()` / `ProbeWritable()`；损坏时复制 `.bak` 并返回默认配置 | `System.Text.Json`、`SessionStore.ProbeWritable` 同一思路 |
| `LlmClient` | 组装 URL（BaseUrl 去尾 `/`，若不含 `/v1` 则补 `/v1`，再拼 `/chat/completions`）、`Authorization: Bearer`（ApiKey 空则不发该头，兼容 Ollama）、POST JSON、`stream:false`、解析 `choices[0].message.content`、错误映射 | `HttpClient` |
| `PromptBuilder` | `Describe(AnnotationDto)` 把 9 种标注文字化；`BuildSemantic / BuildGrading / BuildQa / BuildAnnotationGeneration / BuildKeyPoints` 五套提示 | 纯字符串 |
| `LlmResultParser` | 提取正文；`ParseAnnotations(content, width, height)` 从裸 JSON / ```json 围栏 / 前后夹带文字中取出数组，逐项校验 Kind 合法、坐标在页内、强制 `Layer=1`；`ParseKeyPoints(content)` 取 3–5 行 | `System.Text.Json`、正则 |
| `LlmController` | 读当前会话/页、调用三条管线、把生成标注加入画布、清除生成层、把回答写入备注 | Core.Llm + Core.Documents + 宿主 Documents/Windows |
| `LlmPanel` | 配置表单（BaseUrl/Model/ApiKey/超时/含图开关/保存）、三个动作按钮、回答只读区、复制/写入备注、状态提示 | `LlmController` |

## 6. 配置与密钥纪律

- 读取顺序：环境变量 `MF_LLM_BASE_URL`、`MF_LLM_MODEL`、`MF_LLM_API_KEY`、`MF_LLM_TIMEOUT_SECONDS` 优先 → 其余取 `llm.json` → 缺省回默认值。
- `MF_LLM_CONFIG` 可把配置文件路径指到别处（仍在 U 盘内为宜）。
- 面板「保存」时：若 ApiKey 来自环境变量，文件里该字段写空串，保证换机后仍由环境变量提供；**绝不把环境变量读到的密钥写进文件**。
- `llm.json` 加入 `.gitignore`；`publish/` 本就被忽略，但源码根若出现同名文件不得入库。
- 日志（`mfs_log.txt`）只记录「调用开始 / 耗时毫秒 / 成功或失败类别」，**不记录 URL 中的密钥、不记录请求体、不记录回答正文**。
- 异常消息与 MessageBox 中出现端点返回的错误文本前，先剔除任何形如 `sk-...` 的令牌串。
- 首次启用含图开关或首次调用时，面板显示一次提示：「标注文字与本页备注将发送到你配置的第三方端点」。

## 7. 三条管线数据流

### 7.1 管线 A：标注 → 语义

1. 用户点「生成语义摘要」→ `LlmController` 从 `_sessionController.Service.Session` 取当前 `PageRecord.Annotations` 与 `Notes`。
2. `PromptBuilder.BuildSemantic` 生成 system「你是文档批注分析助手，输出 要点 / 疑点 / 建议 三段中文」+ user「9 种标注的文字化描述 + 文字批注全文 + 本页备注」。
3. `LlmClient.ChatAsync` 请求；回答原样显示在面板回答区。
4. 用户可「复制」或「写入本页备注」（调用 `SessionController.SetNotes`，随 1 秒自动保存落盘）。

### 7.2 管线 B：语义 → 标注（回写 `Layer=1`）

1. 用户输入自然语言指令（如「在标题下画个叉，并写需要核对」）或直接用管线 A 的回答。
2. `PromptBuilder.BuildAnnotationGeneration(instruction, width, height)` 要求模型**只输出 JSON 数组**，每项字段与 `AnnotationDto` 对齐：`Kind` / `Start` / `End` / `Pos` / `Text` / `ColorArgb` / `Size` / `FontSize`。
3. `LlmResultParser.ParseAnnotations` 容错解析，强制 `Layer=1`、`Id` 重新生成、`DocId/PageId` 由控制器补全、越界坐标夹到页内、未知 Kind 丢弃。
4. 宿主 `AnnotationMapper.FromDto` 转成 WPF `Annotation`，设 `Layer=1`、统一 LLM 层颜色（紫 `#A855F7`），加入 `AnnoCanvas.Annotations`。因沿用 `DrawAnnotation` 分派，自动获得 v0.0.2 手写感形状与思源字体，且与预览/导出一致。
5. 持久化隔离：
   - `PageRecord.LlmAnnotations`（新增 `List<AnnotationDto>`，带 `= new()` 初始化器，旧 sidecar 缺该字段时反序列化后仍为空列表，`SchemaVersion` 保持 1）。
   - `AnnotationBinder.BindAll` 改为只绑定 `a.Layer == 0` 的用户层，避免把生成层误写进 `PageRecord.Annotations`；新增 `BindLlm` 只绑定 `Layer == 1`。
   - `SessionController.Flush` 在 `BindAndStore` 之后把 `BindLlm` 结果写入 `page.LlmAnnotations`（直接赋值，无需新增 Core API），再 `Save()`。
   - `SessionController.LoadCurrentPageIntoCanvas` 同时载入 `page.Annotations` 与 `page.LlmAnnotations`，切页/恢复后生成层仍在。
6. 「清除 AI 层」：从画布移除所有 `Layer != 0` 的项、清空 `page.LlmAnnotations`、`Save()`；用户层完全不动。

### 7.3 管线 C：标注问答 / 批改

- 「问答」：用户自由提问 + 当前页标注文字化 + 本页备注 → 自由文本回答。
- 「批改」：预设严格审阅 system「按 否决项 / 扣分点 / 修改建议 三段输出，逐条引用标注编号」→ 结构化批改意见。
- 两种结果均可复制、可写入本页备注；不自动产生标注、不自动改原件。
- Phase 4 的「标注生成讲解要点」复用本管线的 `AskAsync` 通道（见 Phase 4 spec P1），故 `LlmController` 暴露通用 `Task<string> AskAsync(string system, string user, CancellationToken)`。

### 7.4 可选 vision

`IncludeSnapshot=false`（默认）时请求体只有文本。为 `true` 时，`LlmRequest.SnapshotPng` 取当前页 `<PageId>-snapshot.png`（Phase 2 已存），base64 后以 OpenAI 兼容 `image_url`  content 数组发送；该开关在面板显式勾选，且提示数据将外发。

## 8. 回写机制（与 `BindAll` 的冲突处理）

`src/MFSidebar/Documents/AnnotationBinder.cs` 现有 `BindAll` 对传入的每个 `Annotation` 无条件设 `a.Layer=0`。若 Phase 3 生成层混入画布，现有 `SessionController.Flush` 会把它们当作用户层写进 `PageRecord.Annotations`，随后 `LoadCurrentPageIntoCanvas` 又载入一次，造成重复与层次错乱。

本设计的最小修复：`BindAll` 内部遍历时跳过 `a.Layer != 0`；新增 `BindLlm` 只处理 `Layer == 1` 并置 `DocId/PageId/Layer=1`。`SessionController.Flush` 顺序固定为「用户层 BindAndStore → 生成层写 `LlmAnnotations` → Save」，保证两层互不覆盖。这是对 Phase 2 文件的一处定向正确性修改，不是重构，且**不触碰 `AnnotationCanvas.cs`**。

## 9. UI 挂载点

- `BallWindow.xaml` 在 `SessionMenu` 之后、操作提示 `Separator` 之前插入 `<MenuItem x:Name="LlmMenu" Header="AI 批改 / 问答">`，含 4 项：`打开 AI 面板…`、`生成语义摘要`、`清除 AI 层标注`、`LLM 设置…`（面板内切换）。仿 `SessionMenu` 的 8 项挂载方式，工具栏**不新增按钮**。
- `BallWindow.xaml.cs` 新增 4 个 `Action?` 事件；`App.xaml.cs` 在 `OnStartup` 订阅，统一路由到 `ShowLlmPanel()` / `LlmController.GenerateSemantic()` / `LlmController.ClearGenerated()`。
- `LlmPanel.xaml` 仿 `SessionPanel`：WindowStyle=ToolWindow / Topmost / ShowInTaskbar=False / 思源字体；上部配置表单（可折叠），中部动作按钮，下部只读回答区 + 复制/写入备注 + 状态行。
- 面板定位沿用 `ShowOcrPanel` / `ShowSessionPanel`：`SettingsStore.GetInt("PresenterMonitorIndex") ?? MonitorRouter.PrimaryIndex()` → `MonitorRouter.GetBoundsPhysical` → `DpiHelper.Scale(DpiHelper.GetDpi(...))`，只出现在主讲屏。
- 未配置时动作按钮仍可点，但点击后状态行明确提示「未配置 LLM：请在上方填写 BaseUrl / Model，或设置环境变量」，并自动展开配置区，不弹重复对话框。

## 10. 错误处理

| 情形 | 行为 |
|---|---|
| 未配置 BaseUrl / Model | 状态行中文提示 + 展开配置区；不发请求 |
| 配置文件损坏 / 不可写 | 复制 `llm.json.bak`、返回默认配置、状态行告警；不静默回退到 C 盘 |
| 网络不可达 / DNS / 超时 | `LlmException(Network)`，提示检查网络与超时设置；不自动重试 |
| 401 / 403 | 提示密钥无效或权限不足，**不回显密钥** |
| 429 | 提示限流，建议稍后或降低调用频率；不重试风暴 |
| 5xx / 非 2xx | 读取响应体摘要（剔除令牌串）作为提示 |
| 响应无 `choices[0].message.content` | `LlmException(Parse)`，提示端点返回格式不兼容 |
| 语义→标注返回非 JSON / 字段缺失 / 越界 | 容错提取；逐项校验，丢弃非法项；全部非法时提示「未生成有效标注」而非写入空层 |
| 回答超长 | 原样保留（不做截断），面板只读区可滚动 |
| 会话未开始 | 三条管线均提示「请先开始文档会话」，与 Phase 2 一致 |
| sidecar 写失败 | 复用 `SessionStore` 告警路径，状态行显示原因 |
| 用户取消 | `CancellationToken` 传递，状态行显示「已取消」 |

## 11. 测试

### 11.1 单测（`tests/MFSidebar.Core.Tests/Llm/`，只引用 Core）

- `LlmConfigStoreTests`：环境变量优先于文件、文件往返、缺字段回默认、损坏文件生成 `.bak`、环境变量密钥不被 `Save` 写回文件。
- `PromptBuilderTests`：9 种 `AnnoKind` 文字化均含类型与坐标、`Text` 批注全文出现在 user 提示、五套 system 提示各有角色、`IncludeSnapshot=false` 时请求无图片部件。
- `LlmResultParserTests`：正常 `choices` 提取、```json 围栏、前后夹带文字、裸数组、未知 Kind 丢弃、坐标越界夹取、`Layer` 强制为 1、`ParseKeyPoints` 行数限制、错误响应体映射为 `LlmException`。
- `LlmClientTests`：注入 mock `HttpMessageHandler`，断言 URL 拼接（含/不含 `/v1`）、Bearer 头（空密钥时不发）、请求体含 `model`/`messages`/`stream:false`、401/429/5xx/超时分别映射异常类别、密钥不出现在异常消息。
- `DocumentSessionLlmLayerTests`：`PageRecord.LlmAnnotations` JSON 往返、旧 sidecar（无该字段）加载后为空列表而非 null、`SessionExporter.BuildMarkdown` 含「AI 层标注」段。

### 11.2 集成（`tests/MFSidebar.Integration.Tests/`）

- `LlmFullChainTests`：真实 `SessionStore` + `DocumentSessionService` 建会话 → 写入用户层与 LLM 层各若干 DTO → Save → 新实例 Resume → 断言两层分离、用户层 `Layer` 全 0、生成层全 1 → Export → 断言 md 含两层段落、原件 SHA 不变。
- 不调用真实网络端点；`LlmClient` 全程用 mock handler。

### 11.3 手工 GUI 验收（本会话无法执行，需用户验证）

1. 面板填写 BaseUrl/Model/ApiKey → 保存 → 重启程序配置仍在（exe 同目录 `llm.json`）。
2. 环境变量覆盖生效；密钥不出现在日志与任何提示框。
3. 三条管线各自返回可读结果；未配置/断网时提示明确。
4. 语义→标注生成的标注出现在画布、颜色为紫、手写感形状与思源字体一致、导出 PNG 中同样可见。
5. 切页 / 恢复会话后 AI 层仍在；「清除 AI 层」只删生成层，用户手写标注不丢。
6. 旧功能无回归：OCR、录屏、穿透、Alt+Z、v0.0.2 外观、Phase 2 备注与 U 盘 `sessions\`。

### 11.4 验收门槛

build 0 警告 0 错误；原有 47 + 5 个测试全绿且新增测试全绿；publish 成功且 `publish\MF-Sidebar.exe` 更新；`git diff --check` clean。

## 12. 安全与隐私

- 默认只发送标注文字描述与本页备注；屏摄图必须用户显式勾选才发送，且发送前提示。
- 密钥优先级：环境变量 > 文件；文件不入库（`.gitignore`）；日志、异常、MessageBox 均做令牌剔除。
- 不记录回答正文、不缓存多轮对话、不写注册表、不后台自动调用。
- 端点由用户自行填写，工具不做域名白名单也不做代理；提示用户自行确认第三方数据政策。
- 所有网络调用带 `CancellationToken`，面板关闭即取消。

## 13. 开放项默认

| 项 | 默认 |
|---|---|
| Temperature | 0.3 |
| 超时 | 120 秒（`MF_LLM_TIMEOUT_SECONDS` 可改） |
| 含图（vision） | 关 |
| 单次请求范围 | 仅当前页标注 + 本页备注，不跨页 |
| 生成讲解要点 | Phase 4 P1 复用 `AskAsync`，本 Phase 不提供按钮 |
| 重试 | 不重试 |
| 流式输出 | 不用 |
| 模型名 | 必填，不设默认厂商模型 |
| 日志内容 | 仅「开始 / 耗时 / 成功或失败类别」 |
| 新增 NuGet | 无 |
| 注册表写入 | 无 |

## 14. 自检

- 占位符标记扫描：全文未出现任何未完成标记；所有开放项在 §13 给出默认。
- 内部一致性：§2 D8 的「SchemaVersion 保持 1」与 §7.2 的「带初始化器的可选字段」一致，不触发 `SessionStore.Load` 的高版本备份分支；§8 的 `BindAll` 过滤与 §7.2 第 5 步的写入顺序一致；§5 的 `LlmController.AskAsync` 与 Phase 4 spec 的 P1 依赖一致。
- 范围检查：本文件只覆盖 Phase 3；Phase 4 的五项功能、讲义联动修正均在独立规格中。
- 歧义检查：URL 拼接规则、密钥落盘规则、两层隔离规则、vision 开关、失败分类均已给出唯一解释。
- 依赖检查：不新增 NuGet、不改注册表、不引入 WebView、不修改 `AnnotationCanvas.cs` 绘制逻辑，与 §2 D6/D9/D10 一致。
