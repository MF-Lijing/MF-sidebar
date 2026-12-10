# MF-Sidebar 与 sniplite 源码合并设计规格

- 日期：2026-12-07
- 状态：设计中（首期范围）
- 作者：OpenCode（Sisyphus）
- 项目根目录：`E:\Project-Agent2025\64-MF-sidebar20260818`

## 1. 背景与动机

现有 **MF-Sidebar** 是 C# WPF（`net8.0-windows`）全局屏幕注释工具：右下角悬浮球 + `Alt+Z` 切换全屏透明覆盖层，提供 Pen/Eraser/Arrow/Rect/Circle/Line/Check/Cross/Wave/Text 十种工具、颜色与粗细、撤销、清屏、导出 PNG、点击穿透切换以及外部录屏程序调用。核心源码位于 `src/MFSidebar/`，重点文件：

- `Windows/BallWindow.xaml.cs`（悬浮球、全局热键 `RegisterHotKey`、托盘菜单）
- `Windows/OverlayWindow.xaml.cs`（虚拟桌面覆盖层、`WS_EX_LAYERED` + `WS_EX_TRANSPARENT`、工具栏、导出）
- `Drawing/Annotation.cs`、`Drawing/AnnotationCanvas.cs`（标注模型与渲染）
- `Native/Win32.cs`（Win32 P/Invoke）

当前缺口：标注仅存内存、无持久化、无文档绑定、无 OCR、无 LLM、无 PDF/Word/图片导入。

新安装的 **sniplite**（`sniplite/`，v1.7.1，C + x86-64 汇编，MIT）提供截图、钉图、取色、OCR 与完整 CLI。关键事实：

- 后台 daemon + `sniplite.com` 前端，`WM_COPYDATA` IPC；退出码 0 成功 / 1 失败 / 2 参数错 / 3 未运行 / 4 无可贴内容 / 5 热键占用 / 6 取消。
- CLI：`start`/`capture`/`pin`/`pick`/`ocr`/`status`/`quit`/`settings`；`capture` 支持 `--full --rect x,y,w,h --out --clip --pin --wait --once --json --gdi/--dxgi`。
- OCR 为可选模块：程序旁 `ocr/` 目录需放 ONNX Runtime + PP-OCR det/rec 模型；`sniplite.exe --ocr-file <picture> [--tab]` 把识别文字以 UTF-8 输出到 stdout（退出码 0 有文字 / 1 失败 / 4 无文字）；`OcrLine` 含文本框、置信度、文本、行号；`ocr_table` 支持表格列。
- 源码构建需 w64devkit/MinGW-w64（`gcc` + `windres`）+ `build.bat`；本机 PATH 暂无工具链，仓库内目前只有源码，未编译二进制。

两款工具能力互补：MF-Sidebar 缺的 OCR/截图/钉图由 sniplite 补，sniplite 缺的连续标注与讲课交互由 MF-Sidebar 补。

## 2. 已锁定决策（来自用户需求确认）

1. **结合深度**：源码合并重写（同一仓库、同一解决方案、单一进程体验），不是进程间松耦合，也不是简单内嵌窗口。
2. **标注层 LLM 可识别**：全链路都要——标注→语义、语义→标注、标注问答/批改。
3. **讲课呈现**：仅演讲者可见——投屏只放 PPT/HTML，主讲屏显示边栏提示与标注。
4. **阅读/批改**：支持 PDF/Word/图片；标注写入副本或导出批注清单，绝不修改原件。

## 3. 目标与非目标

### 3.1 首期（Phase 1）目标

- 一个 Visual Studio 解决方案，从源码构建出宿主与原生 DLL，不提交预编译二进制。
- 保留 MF-Sidebar 现有全部标注交互（十种工具、热键、穿透、撤销、导出 PNG）。
- 新增原生截图、区域 OCR、钉图、取色能力，由宿主统一调用。
- 实现「仅演讲者可见」的覆盖层路由：扩展双屏时标注只在主讲显示器，投影显示器只显示 PPT/HTML；单屏复制时提供明确的降级行为。

### 3.2 非目标（首期不做）

- PDF/Word 文件导入、页级标注、批注副本导出（Phase 2）。
- 标注 JSON 持久化、文档绑定（Phase 2）。
- LLM 语义化/批改/问答（Phase 3）。
- 讲稿提示卡、计时器、术语卡（Phase 4）。

## 4. 整体拆期

| 期 | 内容 | 产出 |
|---|---|---|
| Phase 1（本规格） | 核心宿主 + 截图/OCR/钉图/取色 + 讲师-only 覆盖层 | 单一解决方案、原生 DLL、双屏路由 |
| Phase 2 | 文档绑定 + 标注持久化 + 批注副本导出 | PDF/Word/图片会话、JSON、副本导出 |
| Phase 3 | LLM 全链路 | 标注→语义、语义→标注、批改问答 |
| Phase 4 | 讲课增强 | 提示卡、计时、术语卡 |

每期独立走 spec → plan → implementation 流程；本文件只覆盖 Phase 1。

## 5. 架构（方案二：原生 DLL 合并编译）

### 5.1 解决方案结构

```
src/
  MFSidebar/              # 现有 WPF 宿主，net8.0-windows
  MF-Sidebar.Core/        # 新增：标注模型、服务接口（net8.0 类库）
  Sniplite.Native/        # 来自 sniplite/src C+汇编源码，编译为 DLL
docs/superpowers/specs/   # 本设计文档
```

- `Sniplite.Native` 直接引用 sniplite 现有 `src/` 源码（`main.c`/`settings.c`/`ocr.c`/`ocr_ui.c`/`ocr_get.c`/`image_edit.c` 及 `*.S`），通过新增 `exports.c` 暴露 C ABI；保留 `common.h` 的退出码语义与 `WM_COPYDATA` 协议定义供内部使用。
- 宿主通过 P/Invoke 调用 DLL；不再启动 `sniplite.exe` 进程，也没有第二套窗口。
- 原生 DLL 构建需要先安装 w64devkit 或 MinGW-w64（`gcc` + `windres`）；该工具链是 Phase 1 实施前置条件，安装后用 `build.bat` 的编译参数生成 `Sniplite.Native.dll`。

### 5.2 原生 ABI（C ABI，调用约定 `cdecl`）

| 导出函数 | 作用 | 返回 |
|---|---|---|
| `int snp_version(char* buf, int len)` | 版本字符串 | 0 成功 |
| `int snp_capture(const SnpRect* rect, SnpBitmap* out)` | 截取虚拟桌面区域，支持 GDI/DXGI | 退出码 0–6 |
| `int snp_ocr(const SnpBitmap* bmp, SnpOcrOut* out)` | OCR 文字 + 文本框 + 置信度 | 0 有文字 / 4 无文字 / 1 失败 |
| `int snp_pin(const SnpBitmap* bmp)` | 生成置顶钉图窗口 | 0 成功 |
| `int snp_pick_color(uint32_t* rgb)` | 屏幕取色 | 0 成功 |
| `void snp_free_bitmap(SnpBitmap*)` / `void snp_free_ocr(SnpOcrOut*)` | 释放原生内存 | void |

`SnpRect` 使用虚拟桌面坐标（允许负 x/y）；`SnpBitmap` 含 `width/height/stride/pixels(BGRA)`；`SnpOcrOut` 含行数组与每行 `left/top/right/bottom/text/confidence/row`。

### 5.3 宿主组件

- `HotkeyService`：保留 `Alt+Z` 全局热键，冲突时（退出码 5）在托盘菜单改成 `Ctrl+Alt+Z`。
- `MonitorRouter`：用 `EnumDisplayMonitors` 枚举显示器；用户在托盘菜单指定「投影显示器」与「主讲显示器」；扩展双屏时覆盖层只为主讲显示器创建，投影显示器不承载任何标注窗口。
- `OverlayWindow`：保留 `SystemParameters.VirtualScreen` 尺寸、`WS_EX_LAYERED` + `WS_EX_TRANSPARENT` 穿透切换、工具栏、端点拖动；按 `MonitorRouter` 结果定位。
- `AnnotationCanvas`：沿用现有 `Annotation`/`StrokeAnnotation`/`ShapeAnnotation`/`TextAnnotation` 模型，增加与后续文档绑定兼容的元数据字段（Phase 1 仅定义字段，不启用持久化）：`Id`、`DocId`、`PageId`、`Layer`、`CreatedAt`。
- `CaptureService` / `OcrPanel` / `PinService`：封装 P/Invoke，区域 OCR 结果以只读文本面板显示在主讲屏，可一键复制。

## 6. 数据流

1. 启动：悬浮球出现；`MonitorRouter` 读取显示器配置；`Alt+Z` 切换绘制/穿透。
2. 讲课：用户框选幻灯片区域 → `snp_capture` → 位图交 `OverlayWindow` 显示 → `snp_ocr` → 文字面板（仅主讲屏）→ 用户标注叠加在原画面上，投影屏不受影响。
3. 钉图/取色：捕获区域可 `snp_pin` 成置顶窗；`snp_pick_color` 取色进入色板。
4. 导出：`Graphics.CopyFromScreen` + `AnnotationCanvas.RenderToBitmap` 合成 PNG（保留现有 `MF_EXPORT_PATH` 行为）；Phase 1 修正虚拟桌面负坐标换算，避免多显示器错位。
5. Phase 2+：`DocId/PageId` 激活后，标注按文档页持久化；LLM 结果回写为 `Layer=llm` 层。

## 7. 错误处理

| 场景 | 处理 |
|---|---|
| Native 退出码 0–6 | 映射为中文用户提示，不静默失败 |
| OCR 模型缺失 | 明确提示把 ONNX Runtime + PP-OCR 模型放到 `ocr/` 目录 |
| GDI 截图失败 | 自动降级 DXGI；两者都失败才报错 |
| 热键占用（码 5） | 提示改用托盘菜单改键 |
| 导出失败 | 不生成半成品文件，提示重试 |
| 标注 JSON 损坏（Phase 2） | 备份后重建，不覆盖原备份 |
| DPI/负坐标 | 进程设置 Per-Monitor DPI Aware V2，统一虚拟桌面坐标换算 |
| 单屏复制投影 | 降级为同屏开关式标注，界面明确提示「切扩展屏可实现仅演讲者可见」 |

## 8. 测试

- **单元测试**：`SnpRect`/`SnpBitmap` 编解码；OCR 文本解析（含表格 `--tab`）；宿主退出码映射；`AnnotationCanvas.RenderToBitmap` 与标注序列化往返。
- **集成测试**：已知文字的 PNG → `snp_ocr` 断言文字；捕获→钉图→取色链路；导出 PNG 尺寸与内容断言。
- **手工验收**：双屏扩展模式下主讲屏有标注、投影屏无标注；`Alt+Z`、十种工具、端点拖动、撤销、清屏、导出行为与旧版一致；单屏降级提示正确。
- **验收门槛**：主屏/投影隔离成立；从源码构建成功；不修改任何已发布 exe；现有功能无回归。

## 9. 开放项（均已有默认方案，不阻塞实施）

| 项 | 默认方案 | 何时确认 |
|---|---|---|
| 讲课电脑屏幕拓扑 | 扩展双屏；单屏复制走降级 | 实施前由用户实测确认 |
| 编译工具链 | 安装 w64devkit/MinGW-w64 | Phase 1 实施前 |
| OCR 模型文件 | 随包提供放置说明，不提交模型二进制 | Phase 1 集成测试前 |
| LLM 提供方 | Phase 3 再定，默认 OpenAI-compatible 端点 + 环境变量密钥 | Phase 3 |
| Word 处理格式 | Phase 2 再定，默认 `.docx`（不处理 `.doc`） | Phase 2 |

## 10. 设计自检

写完文档后执行：占位符标记扫描、内部一致性检查（架构与功能描述一致）、范围检查（仅 Phase 1）、歧义检查（屏幕拓扑与工具链已给默认方案）。检查结果记录在同次提交说明中。
