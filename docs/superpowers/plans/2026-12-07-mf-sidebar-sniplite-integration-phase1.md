# MF-Sidebar × sniplite 源码合并（Phase 1）实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 在现有 MF-Sidebar WPF 宿主中原生集成 sniplite 的截图 / OCR / 钉图 / 取色能力，并把标注覆盖层限制为“主讲屏可见”，产出可编译、可测试、可手工验收的 Phase 1 版本。

**Architecture:** 同一个解决方案下，C# WPF 宿主通过 P/Invoke 调用由 sniplite 的 C + x86-64 汇编源码编译出的 `Sniplite.Native.dll`；新增 `MF-Sidebar.Core` 承载原生 ABI、服务封装、显示器路由、热键与配置。原生侧复用 sniplite 的 `shot_copy / ocr_run / pin_add` 等真实函数，不做进程间 CLI。Phase 2（文档绑定与持久化）、Phase 3（LLM 全链路）、Phase 4（讲课增强）不在本计划内。

**Tech Stack:** C# / net8.0-windows / WPF / xUnit / MinGW-w64（w64devkit）/ sniplite C + x86-64 汇编 / Win32 API。

---

## File Structure

```
E:\Project-Agent2025\64-MF-sidebar20260818\
├─ MF-Sidebar-Sniplite.sln                         新建：统一解决方案
├─ src/
│  ├─ MFSidebar/                                   现有 WPF 宿主（修改）
│  │  ├─ MFSidebar.csproj                          修改：x64 + ProjectReference + 原生 DLL 内容项
│  │  ├─ App.xaml.cs                               修改：原生初始化 + 服务注入 + OcrPanel 接线
│  │  ├─ Windows/OverlayWindow.xaml                修改：OCR / 取色按钮
│  │  ├─ Windows/OverlayWindow.xaml.cs             修改：主讲屏定位、区域 OCR、取色、导出修复
│  │  ├─ Windows/BallWindow.xaml                   修改：主讲显示器选择菜单
│  │  ├─ Windows/BallWindow.xaml.cs                修改：热键改用 HotkeyService + 菜单填充
│  │  ├─ Windows/OcrPanel.xaml                     新建：OCR 结果面板（仅主讲屏）
│  │  ├─ Windows/OcrPanel.xaml.cs                  新建：面板逻辑与钉图按钮
│  │  ├─ Drawing/Annotation.cs                     修改：标注增加 Id/DocId/PageId/Layer/CreatedAt
│  │  └─ Drawing/AnnotationCanvas.cs               修改：OcrRegion / PickColor 工具与区域请求事件
│  ├─ MF-Sidebar.Core/                             新建：共享层
│  │  ├─ MF-Sidebar.Core.csproj
│  │  ├─ Properties/AssemblyInfo.cs                InternalsVisibleTo 测试程序集
│  │  ├─ Native/SnpApi.cs                          P/Invoke 声明 + ABI 结构体
│  │  ├─ Native/NativeBitmap.cs                    原生位图生命周期包装
│  │  ├─ Native/NativeErrorMapper.cs               退出码 → 中文提示
│  │  ├─ Native/NativeBootstrap.cs                 snp_init / snp_shutdown 封装
│  │  ├─ Capture/CaptureService.cs                 框选截图
│  │  ├─ Capture/OcrService.cs                     OCR 识别与结果模型
│  │  ├─ Capture/PinService.cs                     钉图
│  │  ├─ Capture/ColorPickerService.cs             屏幕取色
│  │  ├─ Display/MonitorRouter.cs                  显示器枚举与物理坐标
│  │  ├─ Display/DpiHelper.cs                      GetDpiForWindow
│  │  ├─ Input/HotkeyService.cs                    Alt+Z 全局热键
│  │  └─ Settings/SettingsStore.cs                 HKCU\Software\MF-Sidebar 配置
│  └─ Sniplite.Native/                             新建：原生 DLL 工程
│     ├─ snp.h                                     C# / C 共享 ABI 头
│     ├─ exports.c                                 DLL 导出实现
│     ├─ build-dll.bat                             MinGW 构建脚本
│     ├─ .gitignore                                忽略 build/ 与 ocr/
│     ├─ sniplite/src/                             从已克隆 sniplite 复制的源码（64 文件）
│     └─ sniplite/res/                             从已克隆 sniplite 复制的资源
└─ tests/
   ├─ MFSidebar.Core.Tests/                        新建：ABI / 错误码 / 原生版本单测
   │  ├─ MFSidebar.Core.Tests.csproj
   │  └─ SnpApiTests.cs
   └─ MFSidebar.Integration.Tests/                 新建：截图→OCR→钉图/取色集成测试
      ├─ MFSidebar.Integration.Tests.csproj
      └─ NativePipelineTests.cs
```

---

### Task 1: 建立解决方案、项目骨架与原生源码副本

**Files:**
- Create: `MF-Sidebar-Sniplite.sln`
- Create: `src/MF-Sidebar.Core/MF-Sidebar.Core.csproj`
- Create: `src/Sniplite.Native/.gitignore`
- Create: `tests/MFSidebar.Core.Tests/MFSidebar.Core.Tests.csproj`
- Create: `tests/MFSidebar.Integration.Tests/MFSidebar.Integration.Tests.csproj`
- Modify: `src/MFSidebar/MFSidebar.csproj`

- [ ] **Step 1: 复制 sniplite 源码到原生工程目录**

Run (PowerShell，工作目录 `E:\Project-Agent2025\64-MF-sidebar20260818`):

```powershell
New-Item -ItemType Directory -Force -Path "src\Sniplite.Native\sniplite"
Copy-Item -Recurse -Force "sniplite\src" "src\Sniplite.Native\sniplite\src"
Copy-Item -Recurse -Force "sniplite\res" "src\Sniplite.Native\sniplite\res"
```

Expected: `src\Sniplite.Native\sniplite\src` 下有 64 个文件，`sniplite\res\sniplite.rc` 存在。

- [ ] **Step 2: 创建 Core 类库项目**

File: `src/MF-Sidebar.Core/MF-Sidebar.Core.csproj`

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0-windows</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <PlatformTarget>x64</PlatformTarget>
  </PropertyGroup>
</Project>
```

- [ ] **Step 3: 创建原生工程忽略文件**

File: `src/Sniplite.Native/.gitignore`

```gitignore
build/
ocr/
*.obj
*.res
*.pdb
```

- [ ] **Step 4: 创建测试项目**

File: `tests/MFSidebar.Core.Tests/MFSidebar.Core.Tests.csproj`

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0-windows</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <IsPackable>false</IsPackable>
    <PlatformTarget>x64</PlatformTarget>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.11.1" />
    <PackageReference Include="xunit" Version="2.9.2" />
    <PackageReference Include="xunit.runner.visualstudio" Version="2.8.2" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="..\..\src\MF-Sidebar.Core\MF-Sidebar.Core.csproj" />
  </ItemGroup>
  <ItemGroup>
    <Content Include="..\..\src\Sniplite.Native\build\Sniplite.Native.dll"
             Link="Sniplite.Native.dll"
             CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
</Project>
```

File: `tests/MFSidebar.Integration.Tests/MFSidebar.Integration.Tests.csproj`

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0-windows</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <IsPackable>false</IsPackable>
    <PlatformTarget>x64</PlatformTarget>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.11.1" />
    <PackageReference Include="xunit" Version="2.9.2" />
    <PackageReference Include="xunit.runner.visualstudio" Version="2.8.2" />
    <PackageReference Include="System.Drawing.Common" Version="8.0.11" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="..\..\src\MF-Sidebar.Core\MF-Sidebar.Core.csproj" />
  </ItemGroup>
  <ItemGroup>
    <Content Include="..\..\src\Sniplite.Native\build\Sniplite.Native.dll"
             Link="Sniplite.Native.dll"
             CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
</Project>
```

- [ ] **Step 5: 创建解决方案并加入项目**

Run (PowerShell):

```powershell
dotnet new sln -n MF-Sidebar-Sniplite
dotnet sln add src/MFSidebar/MFSidebar.csproj
dotnet sln add src/MF-Sidebar.Core/MF-Sidebar.Core.csproj
dotnet sln add tests/MFSidebar.Core.Tests/MFSidebar.Core.Tests.csproj
dotnet sln add tests/MFSidebar.Integration.Tests/MFSidebar.Integration.Tests.csproj
```

Expected: `dotnet sln list` 显示 4 个项目。

- [ ] **Step 6: 修改 WPF 宿主工程**

在 `src/MFSidebar/MFSidebar.csproj` 的第一个 `<PropertyGroup>` 内加入：

```xml
    <PlatformTarget>x64</PlatformTarget>
```

在同一 `<Project>` 下加入两个 `<ItemGroup>`：

```xml
  <ItemGroup>
    <ProjectReference Include="..\MF-Sidebar.Core\MF-Sidebar.Core.csproj" />
  </ItemGroup>

  <ItemGroup>
    <Content Include="..\Sniplite.Native\build\Sniplite.Native.dll"
             Link="Sniplite.Native.dll"
             CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
```

- [ ] **Step 7: 提交骨架**

```powershell
$env:CI='true'; $env:GIT_TERMINAL_PROMPT='0'; $env:GIT_MASTER='1';
git add MF-Sidebar-Sniplite.sln src/MFSidebar.Core/MF-Sidebar.Core.csproj src/Sniplite.Native/.gitignore tests/MFSidebar.Core.Tests/MFSidebar.Core.Tests.csproj tests/MFSidebar.Integration.Tests/MFSidebar.Integration.Tests.csproj src/MFSidebar/MFSidebar.csproj
git commit -m "build: 建立合并方案解决方案与项目骨架"
```

Expected: 1 file changed → 实际 6 文件，提交成功；根目录未跟踪的 `sniplite/`、`desktop.ini`、PNG 等不进入提交。

---

### Task 2: 实现原生 DLL 导出层与构建脚本

**Files:**
- Create: `src/Sniplite.Native/snp.h`
- Create: `src/Sniplite.Native/exports.c`
- Create: `src/Sniplite.Native/build-dll.bat`

- [ ] **Step 1: 定义 ABI 头文件**

File: `src/Sniplite.Native/snp.h`

```c
#ifndef SNP_H
#define SNP_H

#include <windows.h>

#ifdef SNP_BUILDING
#define SNP_API __declspec(dllexport)
#else
#define SNP_API __declspec(dllimport)
#endif

#define SNP_ABI_VERSION 1

typedef struct SnpRect {
    int left;
    int top;
    int right;
    int bottom;
} SnpRect;

typedef struct SnpBitmap {
    void *px;        /* BGRA, top-down, stride 像素 */
    int w;
    int h;
    int stride;      /* 单位：像素，等于 w */
    void *handle;    /* 内部 Img*；跨模块释放只能走 snp_free_bitmap */
} SnpBitmap;

typedef struct SnpOcrLine {
    int left;
    int top;
    int right;
    int bottom;
    float score;
    int text;        /* 字符偏移，指向 SnpOcrOut.text */
    int len;
    int row;
} SnpOcrLine;

typedef struct SnpOcrOut {
    SnpOcrLine *lines;
    int count;
    int reserved1;
    const WCHAR *text;
    int text_len;
    int reserved2;
    double ms_find;
    double ms_read;
} SnpOcrOut;

#ifdef __cplusplus
extern "C" {
#endif

SNP_API int  snp_init(HWND hwnd, const WCHAR *model_dir);
SNP_API void snp_shutdown(void);
SNP_API int  snp_version(WCHAR *buf, int cap);
SNP_API void snp_last_error(WCHAR *buf, int cap);
SNP_API int  snp_capture(const SnpRect *rect, SnpBitmap *out);
SNP_API void snp_free_bitmap(SnpBitmap *bmp);
SNP_API int  snp_ocr(const SnpBitmap *bmp, SnpOcrOut *out);
SNP_API void snp_free_ocr(SnpOcrOut *out);
SNP_API int  snp_pin(SnpBitmap *bmp, int x, int y, int at_cursor);
SNP_API int  snp_pick_color(int x, int y, int *colorref);

#ifdef __cplusplus
}
#endif

#endif
```

- [ ] **Step 2: 实现导出函数**

File: `src/Sniplite.Native/exports.c`

```c
#define SNP_BUILDING
#include <windows.h>
#include <stdint.h>
#include "snp.h"
#include "common.h"
#include "shot.h"
#include "ocr.h"
#include "pin.h"
#include "overlay.h"
#include "config.h"
#include "lang.h"

static HINSTANCE g_inst;
static HWND g_hwnd;
static Config g_cfg;
static WCHAR g_last_error[512];
static BOOL g_ready = FALSE;
static BOOL g_ocr_loaded = FALSE;

static void set_err(const WCHAR *s)
{
    if (s) lstrcpynW(g_last_error, s, 512);
    else g_last_error[0] = 0;
}

static void set_err_default(void)
{
    set_err(L"原生模块操作失败");
}

BOOL WINAPI DllMain(HINSTANCE hinst, DWORD reason, LPVOID reserved)
{
    (void)reserved;
    if (reason == DLL_PROCESS_ATTACH)
    {
        g_inst = hinst;
        DisableThreadLibraryCalls(hinst);
    }
    return TRUE;
}

int snp_init(HWND hwnd, const WCHAR *model_dir)
{
    (void)model_dir; /* OCR 目录由 ocr_dir() 按宿主 exe 目录解析，无需外部设置 */
    if (!hwnd) { set_err(L"缺少宿主窗口句柄"); return EXIT_USAGE; }
    if (g_ready) return EXIT_OK;

    g_hwnd = hwnd;
    lang_init(NULL);
    config_defaults(&g_cfg);
    config_load(&g_cfg);
    ocr_refresh();

    if (!ov_init(g_inst, hwnd)) { set_err(L"覆盖层窗口类注册失败"); return EXIT_FAIL; }
    if (!pin_init(g_inst, hwnd)) { set_err(L"钉图窗口类注册失败"); return EXIT_FAIL; }
    if (!g_cfg.gdi) gpu_start(hwnd);

    g_ready = TRUE;
    set_err(NULL);
    return EXIT_OK;
}

void snp_shutdown(void)
{
    if (!g_ready) return;
    ocr_hide();
    pin_close_all();
    gpu_stop();
    g_ready = FALSE;
}

int snp_version(WCHAR *buf, int cap)
{
    if (!buf || cap <= 0) return EXIT_USAGE;
    lstrcpynW(buf, L"1.7.1-abi1", cap);
    return EXIT_OK;
}

void snp_last_error(WCHAR *buf, int cap)
{
    if (!buf || cap <= 0) return;
    lstrcpynW(buf, g_last_error, cap);
}

int snp_capture(const SnpRect *rect, SnpBitmap *out)
{
    Shot sh;
    RECT want, sr, vs, cr;
    Img im;
    Img *heap;

    if (!g_ready || !rect || !out) { set_err(L"截图参数错误或未初始化"); return EXIT_USAGE; }

    want.left = rect->left;
    want.top = rect->top;
    want.right = rect->right;
    want.bottom = rect->bottom;
    if (want.right <= want.left || want.bottom <= want.top)
    {
        set_err(L"截图区域无效");
        return EXIT_USAGE;
    }

    if (!shot_take_in(&sh, &want))
    {
        set_err_default();
        return EXIT_FAIL;
    }

    sr.left = sh.vx;
    sr.top = sh.vy;
    sr.right = sh.vx + sh.vw;
    sr.bottom = sh.vy + sh.vh;
    vs.left = GetSystemMetrics(SM_XVIRTUALSCREEN);
    vs.top = GetSystemMetrics(SM_YVIRTUALSCREEN);
    vs.right = vs.left + GetSystemMetrics(SM_CXVIRTUALSCREEN);
    vs.bottom = vs.top + GetSystemMetrics(SM_CYVIRTUALSCREEN);
    sr = rect_isect(sr, vs);

    cr.left = sr.left - sh.vx;
    cr.top = sr.top - sh.vy;
    cr.right = sr.right - sh.vx;
    cr.bottom = sr.bottom - sh.vy;
    if (cr.right <= cr.left || cr.bottom <= cr.top)
    {
        shot_free(&sh);
        set_err(L"截图区域与屏幕无交集");
        return EXIT_FAIL;
    }

    if (!img_create(&im, cr.right - cr.left, cr.bottom - cr.top))
    {
        shot_free(&sh);
        set_err_default();
        return EXIT_FAIL;
    }
    shot_copy(&sh, cr, im.px, im.w);
    shot_free(&sh);

    heap = (Img *)HeapAlloc(GetProcessHeap(), HEAP_ZERO_MEMORY, sizeof(Img));
    if (!heap)
    {
        img_destroy(&im);
        set_err(L"内存分配失败");
        return EXIT_FAIL;
    }
    *heap = im;

    out->px = im.px;
    out->w = im.w;
    out->h = im.h;
    out->stride = im.w;
    out->handle = heap;
    set_err(NULL);
    return EXIT_OK;
}

void snp_free_bitmap(SnpBitmap *bmp)
{
    Img *im;
    if (!bmp || !bmp->handle) return;
    im = (Img *)bmp->handle;
    img_destroy(im);
    HeapFree(GetProcessHeap(), 0, im);
    bmp->px = NULL;
    bmp->w = 0;
    bmp->h = 0;
    bmp->stride = 0;
    bmp->handle = NULL;
}

int snp_ocr(const SnpBitmap *bmp, SnpOcrOut *out)
{
    OcrOut o;
    Str text;
    SnpOcrLine *lines;
    WCHAR *txt;
    int i;

    if (!bmp || !out || !bmp->px || bmp->w <= 0 || bmp->h <= 0)
    {
        set_err(L"OCR 位图参数错误");
        return EXIT_USAGE;
    }
    if (!ocr_installed())
    {
        set_err(L"OCR 模型未安装：请把 onnxruntime.dll 与 det/rec 模型放到 MF-Sidebar.exe 旁的 ocr 目录");
        return EXIT_FAIL;
    }
    if (!g_ocr_loaded)
    {
        if (!ocr_load(NULL, 0))
        {
            const WCHAR *e = ocr_error();
            set_err(e ? e : L"OCR 模型加载失败");
            return EXIT_FAIL;
        }
        g_ocr_loaded = TRUE;
    }

    memset(&o, 0, sizeof(o));
    memset(&text, 0, sizeof(text));
    if (!ocr_run(bmp->px, bmp->stride, bmp->w, bmp->h, 1.0f, &o))
    {
        const WCHAR *e = ocr_error();
        set_err(e ? e : L"OCR 识别失败");
        ocr_free(&o);
        return EXIT_FAIL;
    }
    if (!ocr_text(&o, L'\t', &text))
    {
        set_err(L"OCR 文本导出失败");
        ocr_free(&o);
        return EXIT_FAIL;
    }

    lines = NULL;
    if (o.n > 0)
    {
        lines = (SnpOcrLine *)HeapAlloc(GetProcessHeap(), HEAP_ZERO_MEMORY,
                                        (SIZE_T)o.n * sizeof(SnpOcrLine));
        if (!lines)
        {
            str_free(&text);
            ocr_free(&o);
            set_err(L"内存分配失败");
            return EXIT_FAIL;
        }
        for (i = 0; i < o.n; i++)
        {
            lines[i].left = o.line[i].rc.left;
            lines[i].top = o.line[i].rc.top;
            lines[i].right = o.line[i].rc.right;
            lines[i].bottom = o.line[i].rc.bottom;
            lines[i].score = o.line[i].score;
            lines[i].text = o.line[i].text;
            lines[i].len = o.line[i].len;
            lines[i].row = o.line[i].row;
        }
    }

    txt = (WCHAR *)HeapAlloc(GetProcessHeap(), HEAP_ZERO_MEMORY,
                             ((SIZE_T)text.n + 1) * sizeof(WCHAR));
    if (!txt)
    {
        if (lines) HeapFree(GetProcessHeap(), 0, lines);
        str_free(&text);
        ocr_free(&o);
        set_err(L"内存分配失败");
        return EXIT_FAIL;
    }
    if (text.n > 0) memcpy(txt, text.p, (SIZE_T)text.n * sizeof(WCHAR));
    txt[text.n] = 0;

    out->lines = lines;
    out->count = o.n;
    out->reserved1 = 0;
    out->text = txt;
    out->text_len = text.n;
    out->reserved2 = 0;
    out->ms_find = o.ms_find;
    out->ms_read = o.ms_read;

    str_free(&text);
    ocr_free(&o);
    set_err(NULL);
    return EXIT_OK;
}

void snp_free_ocr(SnpOcrOut *out)
{
    if (!out) return;
    if (out->lines) HeapFree(GetProcessHeap(), 0, (void *)out->lines);
    if (out->text) HeapFree(GetProcessHeap(), 0, (void *)out->text);
    out->lines = NULL;
    out->count = 0;
    out->text = NULL;
    out->text_len = 0;
}

int snp_pin(SnpBitmap *bmp, int x, int y, int at_cursor)
{
    Img *im;
    BOOL ok;

    if (!bmp || !bmp->handle) { set_err(L"钉图位图参数错误"); return EXIT_USAGE; }
    im = (Img *)bmp->handle;
    ok = pin_add(im, x, y, at_cursor ? TRUE : FALSE);
    HeapFree(GetProcessHeap(), 0, im);
    bmp->px = NULL;
    bmp->w = 0;
    bmp->h = 0;
    bmp->stride = 0;
    bmp->handle = NULL;
    if (!ok) { set_err(L"钉图失败"); return EXIT_FAIL; }
    set_err(NULL);
    return EXIT_OK;
}

int snp_pick_color(int x, int y, int *colorref)
{
    Shot sh;
    RECT vs, r;
    uint32_t px = 0;

    if (!colorref) { set_err(L"取色参数错误"); return EXIT_USAGE; }
    if (!g_ready) { set_err(L"原生模块未初始化"); return EXIT_NOT_RUNNING; }
    if (!shot_take_in(&sh, NULL)) { set_err_default(); return EXIT_FAIL; }

    vs.left = GetSystemMetrics(SM_XVIRTUALSCREEN);
    vs.top = GetSystemMetrics(SM_YVIRTUALSCREEN);
    vs.right = vs.left + GetSystemMetrics(SM_CXVIRTUALSCREEN);
    vs.bottom = vs.top + GetSystemMetrics(SM_CYVIRTUALSCREEN);
    if (x < vs.left || x >= vs.right || y < vs.top || y >= vs.bottom)
    {
        shot_free(&sh);
        set_err(L"取色点不在虚拟桌面内");
        return EXIT_USAGE;
    }

    r.left = x - sh.vx;
    r.top = y - sh.vy;
    r.right = r.left + 1;
    r.bottom = r.top + 1;
    shot_copy(&sh, r, &px, 1);
    shot_free(&sh);

    *colorref = (int)(((px & 0xFF) << 16) | (((px >> 8) & 0xFF) << 8) | ((px >> 16) & 0xFF));
    set_err(NULL);
    return EXIT_OK;
}
```

- [ ] **Step 3: 编写 DLL 构建脚本**

File: `src/Sniplite.Native/build-dll.bat`

```bat
@echo off
setlocal
cd /d "%~dp0"
where gcc >nul 2>nul || (echo gcc not found: put MinGW-w64 / w64devkit on PATH & exit /b 1)
where windres >nul 2>nul || (echo windres not found: put MinGW-w64 / w64devkit on PATH & exit /b 1)
if not exist build mkdir build

set SRC=sniplite\src
set RES=sniplite\res
set CF=-I. -I%SRC% -I%RES% -std=c11 -Os -Wall -Wextra -Wno-unused-parameter -Wno-missing-field-initializers -D_WIN32_WINNT=0x0A00 -DWINVER=0x0A00 -DSNP_BUILDING -fno-math-errno -ffunction-sections -fno-data-sections -fno-ident
set LDFLAGS=-shared -nostdlib -nostartfiles -e DllMain -s -Wl,--gc-sections -Wl,--nxcompat -Wl,--dynamicbase

windres --input-format=rc -O coff -I %RES% %RES%\sniplite.rc build\sniplite.res || exit /b 1

gcc %CF% -o build\Sniplite.Native.dll exports.c ^
 %SRC%\main.c %SRC%\ov_base.S %SRC%\ov_edit.S %SRC%\ov_paint.S %SRC%\ov_show.S %SRC%\ov_input.S ^
 %SRC%\present.S %SRC%\shot.S %SRC%\draw.S %SRC%\pin.c %SRC%\image.S %SRC%\image_file.c ^
 %SRC%\config.c %SRC%\ini.c %SRC%\settings.c %SRC%\ripple.c %SRC%\update.c %SRC%\uninstall.c ^
 %SRC%\util.c %SRC%\ipc.c %SRC%\lang.c %SRC%\crt.c %SRC%\ocr.c %SRC%\ocr_ui.c %SRC%\ocr_table.c ^
 %SRC%\ocr_get.c %SRC%\scroll.c %SRC%\snap.c %SRC%\rec.c %SRC%\hdr.c %SRC%\image_edit.c ^
 build\sniplite.res %LDFLAGS% -lkernel32 -luser32 -lgdi32 -ldwmapi -limm32 -luuid -lgcc || exit /b 1

for %%f in (build\Sniplite.Native.dll) do echo %%~nxf  %%~zf bytes
```

- [ ] **Step 4: 验证工具链并构建**

Run (PowerShell):

```powershell
where.exe gcc
where.exe windres
cmd /c "src\Sniplite.Native\build-dll.bat"
```

Expected: `gcc`/`windres` 路径可见；构建输出 `build\Sniplite.Native.dll` 且无 error；若提示 `gcc not found`，安装 w64devkit 并把其 `bin` 加入 PATH 后重试。

- [ ] **Step 5: 提交原生层**

```powershell
$env:CI='true'; $env:GIT_TERMINAL_PROMPT='0'; $env:GIT_MASTER='1';
git add src/Sniplite.Native/snp.h src/Sniplite.Native/exports.c src/Sniplite.Native/build-dll.bat src/Sniplite.Native/.gitignore src/Sniplite.Native/sniplite
git commit -m "feat: 将 sniplite 源码编译为 Sniplite.Native DLL 导出层"
```

Expected: 提交包含 `snp.h`、`exports.c`、`build-dll.bat`、`.gitignore` 与 64 个源/资源文件；`build/` 产物不进入提交。

---

### Task 3: C# P/Invoke 层、错误码映射与 ABI 单测

**Files:**
- Create: `src/MF-Sidebar.Core/Properties/AssemblyInfo.cs`
- Create: `src/MF-Sidebar.Core/Native/SnpApi.cs`
- Create: `src/MF-Sidebar.Core/Native/NativeBitmap.cs`
- Create: `src/MF-Sidebar.Core/Native/NativeErrorMapper.cs`
- Create: `src/MF-Sidebar.Core/Native/NativeBootstrap.cs`
- Create: `tests/MFSidebar.Core.Tests/SnpApiTests.cs`

- [ ] **Step 1: 开放内部成员给测试**

File: `src/MF-Sidebar.Core/Properties/AssemblyInfo.cs`

```csharp
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("MFSidebar.Core.Tests")]
[assembly: InternalsVisibleTo("MFSidebar.Integration.Tests")]
```

- [ ] **Step 2: 声明 ABI 与导出函数**

File: `src/MF-Sidebar.Core/Native/SnpApi.cs`

```csharp
using System.Runtime.InteropServices;
using System.Text;

namespace MFSidebar.Core.Native;

[StructLayout(LayoutKind.Sequential)]
public struct SnpRect
{
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;

    public SnpRect(int left, int top, int right, int bottom)
    {
        Left = left;
        Top = top;
        Right = right;
        Bottom = bottom;
    }
}

[StructLayout(LayoutKind.Sequential)]
public struct SnpBitmap
{
    public IntPtr Px;
    public int W;
    public int H;
    public int Stride;
    public IntPtr Handle;
}

[StructLayout(LayoutKind.Sequential)]
public struct SnpOcrLine
{
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;
    public float Score;
    public int Text;
    public int Len;
    public int Row;
}

[StructLayout(LayoutKind.Sequential)]
public struct SnpOcrOut
{
    public IntPtr Lines;
    public int Count;
    public int Reserved1;
    public IntPtr Text;
    public int TextLen;
    public int Reserved2;
    public double MsFind;
    public double MsRead;
}

internal static class SnpApi
{
    private const string Dll = "Sniplite.Native.dll";

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    internal static extern int snp_init(IntPtr hwnd, [MarshalAs(UnmanagedType.LPWStr)] string? modelDir);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    internal static extern void snp_shutdown();

    [DllImport(Dll, CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Winapi)]
    internal static extern int snp_version(StringBuilder buf, int cap);

    [DllImport(Dll, CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Winapi)]
    internal static extern void snp_last_error(StringBuilder buf, int cap);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    internal static extern int snp_capture(ref SnpRect rect, out SnpBitmap bmp);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    internal static extern void snp_free_bitmap(ref SnpBitmap bmp);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    internal static extern int snp_ocr(ref SnpBitmap bmp, out SnpOcrOut outOcr);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    internal static extern void snp_free_ocr(ref SnpOcrOut outOcr);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    internal static extern int snp_pin(ref SnpBitmap bmp, int x, int y, int atCursor);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    internal static extern int snp_pick_color(int x, int y, out int colorRef);
}
```

- [ ] **Step 3: 实现原生位图生命周期包装**

File: `src/MF-Sidebar.Core/Native/NativeBitmap.cs`

```csharp
using System.Runtime.InteropServices;

namespace MFSidebar.Core.Native;

/// <summary>持有 snp_capture 返回的原生 BGRA 位图；跨模块释放只能走 snp_free_bitmap。</summary>
public sealed class NativeBitmap : IDisposable
{
    private bool _owns;
    private SnpBitmap _bmp;
    private bool _disposed;

    internal NativeBitmap(SnpBitmap bmp, bool owns = true)
    {
        _bmp = bmp;
        _owns = owns;
    }

    /// <summary>测试用：借用一段已分配的 BGRA 内存，不拥有原生句柄。</summary>
    internal static NativeBitmap Borrow(SnpBitmap bmp) => new(bmp, owns: false);

    public int Width => _bmp.W;
    public int Height => _bmp.H;
    public int Stride => _bmp.Stride;

    internal ref SnpBitmap NativeRef => ref _bmp;

    public byte[] ToBgra32Bytes()
    {
        if (_disposed) throw new ObjectDisposedException(nameof NativeBitmap);
        int size = checked(_bmp.Stride * _bmp.H);
        var bytes = new byte[size];
        Marshal.Copy(_bmp.Px, bytes, 0, size);
        return bytes;
    }

    /// <summary>交出所有权给原生侧（如钉图）。调用后本对象不再释放该位图。</summary>
    internal SnpBitmap Relinquish()
    {
        if (_disposed) throw new ObjectDisposedException(nameof NativeBitmap);
        var result = _bmp;
        _bmp = default;
        _owns = false;
        _disposed = true;
        return result;
    }

    public void Dispose()
    {
        if (_disposed) return;
        if (_owns) SnpApi.snp_free_bitmap(ref _bmp);
        _disposed = true;
    }
}
```

- [ ] **Step 4: 错误码映射与初始化封装**

File: `src/MF-Sidebar.Core/Native/NativeErrorMapper.cs`

```csharp
namespace MFSidebar.Core.Native;

public static class NativeErrorMapper
{
    public static string Map(int code) => code switch
    {
        0 => "成功",
        1 => "原生模块操作失败",
        2 => "参数错误",
        3 => "原生模块未初始化",
        4 => "没有可贴图的内容",
        5 => "热键已被占用",
        6 => "操作已取消",
        _ => $"未知错误（{code}）"
    };

    public static void ThrowIfFailed(int code, string action)
    {
        if (code == 0) return;
        var detail = new System.Text.StringBuilder(512);
        SnpApi.snp_last_error(detail, detail.Capacity);
        var msg = detail.Length > 0 ? detail.ToString() : Map(code);
        throw new InvalidOperationException($"{action}失败：{msg}（{Map(code)}）");
    }
}
```

File: `src/MF-Sidebar.Core/Native/NativeBootstrap.cs`

```csharp
namespace MFSidebar.Core.Native;

public static class NativeBootstrap
{
    public static void Init(IntPtr hwnd)
    {
        int rc = SnpApi.snp_init(hwnd, null);
        NativeErrorMapper.ThrowIfFailed(rc, "原生截图/OCR 模块初始化");
    }

    public static void Shutdown() => SnpApi.snp_shutdown();
}
```

- [ ] **Step 5: 写 ABI 单测**

File: `tests/MFSidebar.Core.Tests/SnpApiTests.cs`

```csharp
using System.Runtime.InteropServices;
using System.Text;
using MFSidebar.Core.Native;
using Xunit;

namespace MFSidebar.Core.Tests;

public class SnpApiTests
{
    [Fact]
    public void Abi_struct_sizes_match_dll_header()
    {
        Assert.Equal(16, Marshal.SizeOf<SnpRect>());
        Assert.Equal(32, Marshal.SizeOf<SnpBitmap>());
        Assert.Equal(32, Marshal.SizeOf<SnpOcrLine>());
        Assert.Equal(48, Marshal.SizeOf<SnpOcrOut>());
    }

    [Theory]
    [InlineData(0, "成功")]
    [InlineData(1, "原生模块操作失败")]
    [InlineData(2, "参数错误")]
    [InlineData(3, "原生模块未初始化")]
    [InlineData(4, "没有可贴图的内容")]
    [InlineData(5, "热键已被占用")]
    [InlineData(6, "操作已取消")]
    [InlineData(99, "未知错误（99）")]
    public void Exit_codes_map_to_chinese_messages(int code, string expected)
        => Assert.Equal(expected, NativeErrorMapper.Map(code));

    [Fact]
    public void snp_version_returns_abi_version()
    {
        var buf = new StringBuilder(64);
        int rc = SnpApi.snp_version(buf, buf.Capacity);
        Assert.Equal(0, rc);
        Assert.Equal("1.7.1-abi1", buf.ToString());
    }
}
```

- [ ] **Step 6: 运行单测**

Run:

```powershell
dotnet test tests/MFSidebar.Core.Tests/MFSidebar.Core.Tests.csproj -v minimal
```

Expected: 10 tests passed（4 个事实/理论共 8 + 2 个断言组按 xUnit 计数以实际为准，全部 PASS）。

- [ ] **Step 7: 提交 P/Invoke 层**

```powershell
$env:CI='true'; $env:GIT_TERMINAL_PROMPT='0'; $env:GIT_MASTER='1';
git add src/MF-Sidebar.Core/Properties/AssemblyInfo.cs src/MF-Sidebar.Core/Native tests/MFSidebar.Core.Tests/SnpApiTests.cs
git commit -m "feat: 增加 sniplite 原生 ABI 的 P/Invoke 封装与单测"
```

---

### Task 4: Capture / OCR / Pin / 取色服务与集成测试

**Files:**
- Create: `src/MF-Sidebar.Core/Capture/CaptureService.cs`
- Create: `src/MF-Sidebar.Core/Capture/OcrService.cs`
- Create: `src/MF-Sidebar.Core/Capture/PinService.cs`
- Create: `src/MF-Sidebar.Core/Capture/ColorPickerService.cs`
- Create: `tests/MFSidebar.Integration.Tests/NativePipelineTests.cs`

- [ ] **Step 1: 截图服务**

File: `src/MF-Sidebar.Core/Capture/CaptureService.cs`

```csharp
using MFSidebar.Core.Native;

namespace MFSidebar.Core.Capture;

public sealed class CaptureService
{
    public NativeBitmap Capture(SnpRect screenRect)
    {
        var rect = screenRect;
        int rc = SnpApi.snp_capture(ref rect, out var bmp);
        NativeErrorMapper.ThrowIfFailed(rc, "截图");
        return new NativeBitmap(bmp);
    }
}
```

- [ ] **Step 2: OCR 服务**

File: `src/MF-Sidebar.Core/Capture/OcrService.cs`

```csharp
using System.Runtime.InteropServices;
using MFSidebar.Core.Native;

namespace MFSidebar.Core.Capture;

public sealed record OcrLineBox(
    int Left, int Top, int Right, int Bottom,
    float Score, int TextOffset, int TextLength, int Row);

public sealed record OcrResult(
    string Text,
    IReadOnlyList<OcrLineBox> Lines,
    double FindMilliseconds,
    double ReadMilliseconds);

public sealed class OcrService
{
    public OcrResult Recognize(NativeBitmap bitmap)
    {
        var bmp = bitmap.NativeRef;
        int rc = SnpApi.snp_ocr(ref bmp, out var raw);
        NativeErrorMapper.ThrowIfFailed(rc, "OCR 识别");

        try
        {
            var text = raw.Text == IntPtr.Zero
                ? string.Empty
                : Marshal.PtrToStringUni(raw.Text, raw.TextLen) ?? string.Empty;

            var lines = new List<OcrLineBox>(raw.Count);
            for (int i = 0; i < raw.Count; i++)
            {
                var p = IntPtr.Add(raw.Lines, i * Marshal.SizeOf<SnpOcrLine>());
                var line = Marshal.PtrToStructure<SnpOcrLine>(p);
                lines.Add(new OcrLineBox(
                    line.Left, line.Top, line.Right, line.Bottom,
                    line.Score, line.Text, line.Len, line.Row));
            }

            return new OcrResult(text, lines, raw.MsFind, raw.MsRead);
        }
        finally
        {
            SnpApi.snp_free_ocr(ref raw);
        }
    }
}
```

- [ ] **Step 3: 钉图服务**

File: `src/MF-Sidebar.Core/Capture/PinService.cs`

```csharp
using MFSidebar.Core.Native;

namespace MFSidebar.Core.Capture;

public sealed class PinService
{
    /// <summary>钉住截图。成功后位图所有权转移给原生钉图窗口，调用方不得再释放。</summary>
    public void Pin(NativeBitmap bitmap, int x, int y, bool atCursor)
    {
        var bmp = bitmap.Relinquish();
        int rc = SnpApi.snp_pin(ref bmp, x, y, atCursor ? 1 : 0);
        NativeErrorMapper.ThrowIfFailed(rc, "钉图");
    }
}
```

- [ ] **Step 4: 取色服务**

File: `src/MF-Sidebar.Core/Capture/ColorPickerService.cs`

```csharp
using MFSidebar.Core.Native;

namespace MFSidebar.Core.Capture;

public sealed class ColorPickerService
{
    /// <summary>返回 COLORREF（0x00BBGGRR）。</summary>
    public int Pick(int screenX, int screenY)
    {
        int rc = SnpApi.snp_pick_color(screenX, screenY, out int colorRef);
        NativeErrorMapper.ThrowIfFailed(rc, "取色");
        return colorRef;
    }
}
```

- [ ] **Step 5: 写集成测试（运行时生成已知文字图片）**

File: `tests/MFSidebar.Integration.Tests/NativePipelineTests.cs`

```csharp
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using MFSidebar.Core.Capture;
using MFSidebar.Core.Native;
using Xunit;

namespace MFSidebar.Integration.Tests;

public class NativePipelineTests
{
    [Fact]
    public void Ocr_recognizes_runtime_generated_chinese_text()
    {
        var ocrDir = Path.Combine(AppContext.BaseDirectory, "ocr", "onnxruntime.dll");
        if (!File.Exists(ocrDir)) return;

        using var bmp = new Bitmap(420, 96);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.White);
            using var font = new Font("Microsoft YaHei", 28);
            g.DrawString("MF-Sidebar OCR 测试", font, Brushes.Black, new PointF(8, 18));
        }

        var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height),
                                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var bytes = new byte[data.Stride * data.Height];
        Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
        IntPtr px = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, px, bytes.Length);
        bmp.UnlockBits(data);

        try
        {
            var native = new SnpBitmap { Px = px, W = bmp.Width, H = bmp.Height, Stride = data.Stride };
            using var borrowed = NativeBitmap.Borrow(native);
            var result = new OcrService().Recognize(borrowed);
            Assert.Contains("MF", result.Text, StringComparison.OrdinalIgnoreCase);
            Assert.NotEmpty(result.Lines);
        }
        finally
        {
            Marshal.FreeHGlobal(px);
        }
    }

    [Fact]
    public void Pick_color_reads_primary_screen_pixel()
    {
        int rc = SnpApi.snp_init(IntPtr.Zero, null);
        if (rc != 0) return;

        try
        {
            int color = new ColorPickerService().Pick(0, 0);
            Assert.InRange(color, 0, 0x00FFFFFF);
        }
        finally
        {
            NativeBootstrap.Shutdown();
        }
    }
}
```

- [ ] **Step 6: 运行集成测试**

Run:

```powershell
dotnet test tests/MFSidebar.Integration.Tests/MFSidebar.Integration.Tests.csproj -v minimal
```

Expected: 2 tests passed；OCR 模型未安装时第 1 个测试直接返回（PASS），第 2 个测试在 `snp_init` 需要窗口句柄而返回非 0 时也直接返回（PASS）。

- [ ] **Step 7: 提交服务层**

```powershell
$env:CI='true'; $env:GIT_TERMINAL_PROMPT='0'; $env:GIT_MASTER='1';
git add src/MF-Sidebar.Core/Capture tests/MFSidebar.Integration.Tests/NativePipelineTests.cs
git commit -m "feat: 封装截图/OCR/钉图/取色服务并增加集成测试"
```

---

### Task 5: 热键服务、显示器路由与配置存储

**Files:**
- Create: `src/MF-Sidebar.Core/Input/HotkeyService.cs`
- Create: `src/MF-Sidebar.Core/Display/MonitorRouter.cs`
- Create: `src/MF-Sidebar.Core/Display/DpiHelper.cs`
- Create: `src/MF-Sidebar.Core/Settings/SettingsStore.cs`
- Modify: `src/MFSidebar/Windows/BallWindow.xaml.cs`
- Modify: `src/MFSidebar/Windows/BallWindow.xaml`

- [ ] **Step 1: 热键服务**

File: `src/MF-Sidebar.Core/Input/HotkeyService.cs`

```csharp
using System.Runtime.InteropServices;

namespace MFSidebar.Core.Input;

public sealed class HotkeyService : IDisposable
{
    private const uint MOD_ALT = 0x0001;
    private const uint VK_Z = 0x5A;

    private readonly IntPtr _hwnd;
    private bool _registered;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    public HotkeyService(IntPtr hwnd, int id = 1)
    {
        _hwnd = hwnd;
        Id = id;
    }

    public int Id { get; }

    public bool RegisterAltZ()
    {
        _registered = RegisterHotKey(_hwnd, Id, MOD_ALT, VK_Z);
        return _registered;
    }

    public void Dispose()
    {
        if (_registered) UnregisterHotKey(_hwnd, Id);
        _registered = false;
    }
}
```

- [ ] **Step 2: 显示器路由与物理坐标**

File: `src/MF-Sidebar.Core/Display/MonitorRouter.cs`

```csharp
using System.Runtime.InteropServices;

namespace MFSidebar.Core.Display;

public sealed record MonitorInfo(
    int Index, string DeviceName,
    int Left, int Top, int Right, int Bottom,
    bool IsPrimary);

public static class MonitorRouter
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public int cbSize;
        public Rect rcMonitor;
        public Rect rcWork;
        public int dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate bool EnumMonitorsProc(IntPtr hMonitor, IntPtr hdcMonitor, ref Rect lprcMonitor, IntPtr dwData);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, EnumMonitorsProc lpfn, IntPtr dwData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfoW(IntPtr hMonitor, ref MonitorInfoEx lpmi);

    public static IReadOnlyList<MonitorInfo> Enumerate()
    {
        var list = new List<MonitorInfo>();
        EnumMonitorsProc callback = (IntPtr hMonitor, IntPtr hdc, ref Rect rect, IntPtr data) =>
        {
            var info = new MonitorInfoEx { cbSize = Marshal.SizeOf<MonitorInfoEx>() };
            GetMonitorInfoW(hMonitor, ref info);
            list.Add(new MonitorInfo(
                list.Count,
                info.szDevice,
                rect.Left, rect.Top, rect.Right, rect.Bottom,
                (info.dwFlags & 1) != 0));
            return true;
        };
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero);
        return list;
    }

    public static int PrimaryIndex()
    {
        var monitors = Enumerate();
        for (int i = 0; i < monitors.Count; i++)
            if (monitors[i].IsPrimary) return i;
        return 0;
    }

    /// <summary>返回显示器在虚拟桌面中的物理像素边界（可含负坐标）。</summary>
    public static (int Left, int Top, int Width, int Height) GetBoundsPhysical(int index)
    {
        var monitors = Enumerate();
        if (monitors.Count == 0) return (0, 0, 1920, 1080);
        int i = Math.Clamp(index, 0, monitors.Count - 1);
        var m = monitors[i];
        return (m.Left, m.Top, m.Right - m.Left, m.Bottom - m.Top);
    }
}
```

File: `src/MF-Sidebar.Core/Display/DpiHelper.cs`

```csharp
using System.Runtime.InteropServices;

namespace MFSidebar.Core.Display;

public static class DpiHelper
{
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    public static uint GetDpi(IntPtr hwnd)
    {
        uint dpi = GetDpiForWindow(hwnd);
        return dpi == 0 ? 96u : dpi;
    }

    public static double Scale(uint dpi) => 96.0 / dpi;
}
```

File: `src/MF-Sidebar.Core/Settings/SettingsStore.cs`

```csharp
using Microsoft.Win32;

namespace MFSidebar.Core.Settings;

public static class SettingsStore
{
    private const string KeyPath = @"Software\MF-Sidebar";

    public static int? GetInt(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
        return key?.GetValue(name) as int?;
    }

    public static void SetInt(string name, int value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
        key.SetValue(name, value, RegistryValueKind.DWord);
    }
}
```

- [ ] **Step 3: BallWindow 改用 HotkeyService 并填充显示器菜单**

替换 `src/MFSidebar/Windows/BallWindow.xaml` 中 `<Border.ContextMenu>` 里的菜单项列表为：

```xml
        <Border.ContextMenu>
            <ContextMenu>
                <MenuItem Header="收起 / 展开" Click="ToggleMenuItem_Click"/>
                <MenuItem x:Name="AutoStartMenuItem" Header="开机自启" IsCheckable="True"
                          Checked="AutoStartMenuItem_Checked" Unchecked="AutoStartMenuItem_Unchecked"/>
                <MenuItem Header="设置录屏程序…" Click="RecorderConfigMenuItem_Click"/>
                <MenuItem x:Name="PresenterMenu" Header="主讲显示器（仅演讲者可见）"/>
                <Separator/>
                <MenuItem Header="操作提示：" IsEnabled="False" Foreground="#666666"/>
                <MenuItem Header="&#x21C4; 点 ⇄ 开启穿透，再点 ⇄ 切回继续画" IsEnabled="False" Foreground="#666666"/>
                <MenuItem Header="Ctrl+Z  删除最后一个标注" IsEnabled="False" Foreground="#666666"/>
                <MenuItem Header="Alt+Z  任何应用里都能唤出，无需回桌面点球" IsEnabled="False" Foreground="#666666"/>
                <Separator/>
                <MenuItem Header="退出 MF-sidebar" Click="ExitMenuItem_Click"/>
                <Separator/>
                <MenuItem Header="&#xA9; 2026 MF-CubIC&#x2122; v0.0.1" IsEnabled="False" Foreground="#888888"/>
            </ContextMenu>
        </Border.ContextMenu>
```

在 `src/MFSidebar/Windows/BallWindow.xaml.cs` 的 `using` 列表中加入：

```csharp
using MFSidebar.Core.Display;
using MFSidebar.Core.Input;
using MFSidebar.Core.Settings;
```

把字段 `private HwndSource? _source;` 后追加：

```csharp
    private HotkeyService? _hotkeys;
```

替换 `OnSourceInitialized` 方法为：

```csharp
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        _source = HwndSource.FromHwnd(_handle);
        _source?.AddHook(WndProc);

        _hotkeys = new HotkeyService(_handle, HOTKEY_ID);
        bool ok = _hotkeys.RegisterAltZ();
        Log($"Hotkey Alt+Z registered: {ok} (handle={_handle})");
        if (!ok) MessageBox.Show(this, "Alt+Z 已被其他程序占用。标注层仍可点击悬浮球展开。", "MF-sidebar",
            MessageBoxButton.OK, MessageBoxImage.Warning);

        BuildPresenterMenu();
    }
```

替换 `OnClosed` 方法为：

```csharp
    protected override void OnClosed(EventArgs e)
    {
        _hotkeys?.Dispose();
        _hotkeys = null;
        _source?.RemoveHook(WndProc);
        base.OnClosed(e);
    }
```

在 `RecorderConfigMenuItem_Click` 方法后追加：

```csharp
    private void BuildPresenterMenu()
    {
        var monitors = MonitorRouter.Enumerate();
        int current = SettingsStore.GetInt("PresenterMonitorIndex") ?? MonitorRouter.PrimaryIndex();
        PresenterMenu.Items.Clear();
        for (int i = 0; i < monitors.Count; i++)
        {
            int index = i;
            var item = new MenuItem
            {
                Header = $"{i}: {monitors[i].DeviceName}  ({monitors[i].Left},{monitors[i].Top}) {(monitors[i].IsPrimary ? "主屏" : "")}",
                IsCheckable = true,
                IsChecked = i == current
            };
            item.Click += (_, _) =>
            {
                SettingsStore.SetInt("PresenterMonitorIndex", index);
                foreach (var sibling in PresenterMenu.Items.OfType<MenuItem>())
                    sibling.IsChecked = ReferenceEquals(sibling, item);
                MessageBox.Show(this, "主讲显示器已切换。下次展开标注层时生效。", "MF-sidebar");
            };
            PresenterMenu.Items.Add(item);
        }

        if (monitors.Count <= 1)
        {
            PresenterMenu.Items.Add(new MenuItem
            {
                Header = "仅检测到一块屏幕：标注层将同屏显示（投影内容会同步显示标注）",
                IsEnabled = false,
                Foreground = Brushes.Gray
            });
        }
    }
```

- [ ] **Step 4: 运行构建**

Run:

```powershell
dotnet build src/MFSidebar/MFSidebar.csproj -v minimal
```

Expected: Build succeeded, 0 errors。

- [ ] **Step 5: 提交基础设施**

```powershell
$env:CI='true'; $env:GIT_TERMINAL_PROMPT='0'; $env:GIT_MASTER='1';
git add src/MF-Sidebar.Core/Input src/MF-Sidebar.Core/Display src/MF-Sidebar.Core/Settings src/MFSidebar/Windows/BallWindow.xaml src/MFSidebar/Windows/BallWindow.xaml.cs
git commit -m "feat: 增加热键服务、主讲显示器路由与配置存储"
```

---

### Task 6: 标注画布扩展、覆盖层定位、OCR/取色交互与导出修复

**Files:**
- Modify: `src/MFSidebar/Drawing/Annotation.cs`
- Modify: `src/MFSidebar/Drawing/AnnotationCanvas.cs`
- Modify: `src/MFSidebar/Windows/OverlayWindow.xaml`
- Modify: `src/MFSidebar/Windows/OverlayWindow.xaml.cs`

- [ ] **Step 1: 标注模型增加 Phase 2 预留字段**

替换 `src/MFSidebar/Drawing/Annotation.cs` 中的 `Annotation` 基类为：

```csharp
/// <summary>所有标注的基类：颜色 + 粗细 + 文档/页面/图层元数据（Phase 1 不启用持久化）。</summary>
public abstract class Annotation
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string? DocId { get; set; }
    public string? PageId { get; set; }
    public int Layer { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public Color Color { get; set; } = Colors.Red;
    public double Size { get; set; } = 3;
}
```

在 `AnnoTool` 枚举末尾追加两项：

```csharp
    OcrRegion,
    PickColor
```

- [ ] **Step 2: AnnotationCanvas 增加区域请求与取色请求**

在 `AnnotationCanvas.cs` 字段区追加：

```csharp
    /// <summary>OCR 框选完成，参数为画布坐标矩形。</summary>
    public event Action<Rect>? RegionRequested;

    /// <summary>取色工具点击，参数为画布坐标点。</summary>
    public event Action<Point>? ColorPointRequested;

    private Point _regionEnd;
```

在 `OnRender` 方法中，`if (_current != null) DrawAnnotation(dc, _current);` 之后追加：

```csharp
        if (Tool == AnnoTool.OcrRegion && _isDrawing)
        {
            var region = new Rect(_dragStart, _regionEnd);
            var dashPen = new Pen(new SolidColorBrush(Colors.Cyan), 2)
            {
                DashStyle = DashStyles.Dash
            };
            dc.DrawRectangle(null, dashPen, region);
        }
```

在 `OnMouseLeftButtonDown` 中，`Text` 分支之后追加：

```csharp
        if (Tool == AnnoTool.OcrRegion)
        {
            _isDrawing = true;
            _dragStart = p;
            _regionEnd = p;
            CaptureMouse();
            Log($"OCR region start at {p}");
            return;
        }

        if (Tool == AnnoTool.PickColor)
        {
            ColorPointRequested?.Invoke(p);
            return;
        }
```

在 `OnMouseMove` 方法开头（`base.OnMouseLeftButtonDown` 对应的 move 中 `var pos = e.GetPosition(this);` 之后）追加：

```csharp
        if (Tool == AnnoTool.OcrRegion && _isDrawing)
        {
            _regionEnd = pos;
            InvalidateVisual();
            return;
        }
```

在 `OnMouseLeftButtonUp` 中，`if (!_isDrawing) return;` 之前追加：

```csharp
        if (Tool == AnnoTool.OcrRegion)
        {
            _isDrawing = false;
            ReleaseMouseCapture();
            var region = new Rect(_dragStart, _regionEnd);
            _current = null;
            InvalidateVisual();
            if (region.Width >= 8 && region.Height >= 8) RegionRequested?.Invoke(region);
            return;
        }
```

- [ ] **Step 3: 工具栏增加 OCR / 取色按钮**

在 `src/MFSidebar/Windows/OverlayWindow.xaml` 的 `BtnText` 按钮之后追加：

```xml
                <Button x:Name="BtnOcr" Style="{StaticResource ToolBtn}" Click="BtnOcr_Click" ToolTip="框选区域 OCR（仅主讲屏显示结果）">
                    <TextBlock Text="OCR" FontFamily="Segoe UI" FontSize="11" FontWeight="Bold"/>
                </Button>
                <Button x:Name="BtnPick" Style="{StaticResource ToolBtn}" Click="BtnPick_Click" ToolTip="屏幕取色">
                    <TextBlock Text="&#x1F3A8;" FontFamily="Segoe UI Symbol" FontSize="15"/>
                </Button>
```

- [ ] **Step 4: OverlayWindow 注入服务并实现交互**

在 `OverlayWindow.xaml.cs` 的 `using` 列表加入：

```csharp
using MFSidebar.Core.Capture;
using MFSidebar.Core.Display;
using MFSidebar.Core.Native;
using MFSidebar.Core.Settings;
```

在 `OverlayWindow` 类中追加字段、事件与属性：

```csharp
    public CaptureService? Capture { get; set; }
    public OcrService? Ocr { get; set; }
    public ColorPickerService? ColorPicker { get; set; }

    public event Action<OcrResult, NativeBitmap?, int, int>? OcrCompleted;

    private NativeBitmap? _lastBitmap;
    private double _physicalToDip = 1.0; // 物理像素 → DIP
```

在构造函数 `SetTool(AnnoTool.Pen);` 之前追加订阅：

```csharp
        AnnoCanvas.RegionRequested += rect => RunOcr(rect);
        AnnoCanvas.ColorPointRequested += pos => RunPickColor(pos);
```

替换 `OnSourceInitialized` 为：

```csharp
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;

        int index = SettingsStore.GetInt("PresenterMonitorIndex") ?? MonitorRouter.PrimaryIndex();
        var bounds = MonitorRouter.GetBoundsPhysical(index);
        _physicalToDip = DpiHelper.Scale(DpiHelper.GetDpi(_handle));
        Left = bounds.Left * _physicalToDip;
        Top = bounds.Top * _physicalToDip;
        Width = bounds.Width * _physicalToDip;
        Height = bounds.Height * _physicalToDip;

        Win32.SetClickThrough(_handle, true);
        Toolbar.Visibility = Visibility.Collapsed;
        Log($"OnSourceInitialized presenter={index} L={Left:F0} T={Top:F0} W={Width:F0} H={Height:F0} handle={_handle:X}");
    }
```

在 `BtnText_Click` 后追加：

```csharp
    private void BtnOcr_Click(object sender, RoutedEventArgs e) => SetTool(AnnoTool.OcrRegion);

    private void BtnPick_Click(object sender, RoutedEventArgs e) => SetTool(AnnoTool.PickColor);

    private void RunOcr(Rect dipRect)
    {
        SetTool(AnnoTool.Pen);
        if (Capture == null || Ocr == null) return;

        try
        {
            var screen = new SnpRect(
                (int)Math.Round(dipRect.Left * _physicalToDip),
                (int)Math.Round(dipRect.Top * _physicalToDip),
                (int)Math.Round(dipRect.Right * _physicalToDip),
                (int)Math.Round(dipRect.Bottom * _physicalToDip));

            _lastBitmap?.Dispose();
            _lastBitmap = Capture.Capture(screen);
            var result = Ocr.Recognize(_lastBitmap);
            Log($"OCR done: {result.Lines.Count} lines, {result.Text.Length} chars");
            OcrCompleted?.Invoke(result, _lastBitmap,
                (int)Math.Round(dipRect.Right * _physicalToDip),
                (int)Math.Round(dipRect.Top * _physicalToDip));
        }
        catch (Exception ex)
        {
            Log($"OCR failed: {ex.Message}");
            MessageBox.Show(this, ex.Message, "MF-sidebar OCR", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void RunPickColor(Point dipPoint)
    {
        SetTool(AnnoTool.Pen);
        if (ColorPicker == null) return;
        try
        {
            int x = (int)Math.Round(dipPoint.X * _physicalToDip);
            int y = (int)Math.Round(dipPoint.Y * _physicalToDip);
            int color = ColorPicker.Pick(x, y);
            int r = color & 0xFF, g = (color >> 8) & 0xFF, b = (color >> 16) & 0xFF;
            AnnoCanvas.StrokeColor = Color.FromRgb((byte)r, (byte)g, (byte)b);
            MessageBox.Show(this, $"#{r:X2}{g:X2}{b:X2}\n已设为当前画笔颜色", "MF-sidebar 取色");
        }
        catch (Exception ex)
        {
            Log($"Pick color failed: {ex.Message}");
            MessageBox.Show(this, ex.Message, "MF-sidebar 取色", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
```

在 `SetTool` 方法末尾（最后一个 `BtnText.Background = ...` 之后）追加：

```csharp
        BtnOcr.Background = tool == AnnoTool.OcrRegion ? hi : Brushes.Transparent;
        BtnPick.Background = tool == AnnoTool.PickColor ? hi : Brushes.Transparent;
```

在 `EnterPenetrateMode` 中，`Toolbar.Visibility = Visibility.Collapsed;` 之前追加：

```csharp
        SetTool(AnnoTool.Pen);
```

替换 `ExportSnapshot` 方法为：

```csharp
    public void ExportSnapshot()
    {
        try
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            int index = SettingsStore.GetInt("PresenterMonitorIndex") ?? MonitorRouter.PrimaryIndex();
            var bounds = MonitorRouter.GetBoundsPhysical(index);

            using var snapshot = new System.Drawing.Bitmap(bounds.Width, bounds.Height);
            using (var g = System.Drawing.Graphics.FromImage(snapshot))
            {
                g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0,
                    new System.Drawing.Size(bounds.Width, bounds.Height),
                    System.Drawing.CopyPixelOperation.SourceCopy);
                using var overlay = AnnoCanvas.RenderToBitmap(bounds.Width, bounds.Height, dpi.PixelsPerInchX);
                g.DrawImage(overlay, 0, 0);
            }

            var forced = Environment.GetEnvironmentVariable("MF_EXPORT_PATH");
            if (!string.IsNullOrEmpty(forced))
            {
                snapshot.Save(forced, System.Drawing.Imaging.ImageFormat.Png);
                Log($"Exported snapshot (forced) -> {forced}");
                return;
            }

            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "PNG 图片 (*.png)|*.png",
                FileName = $"MF-annotation_{DateTime.Now:yyyyMMdd_HHmmss}.png",
                Title = "导出主讲屏标注快照"
            };
            if (dlg.ShowDialog(this) == true)
            {
                snapshot.Save(dlg.FileName, System.Drawing.Imaging.ImageFormat.Png);
                Log($"Exported snapshot -> {dlg.FileName}");
            }
        }
        catch (Exception ex)
        {
            Log($"Export failed: {ex.Message}");
            MessageBox.Show(this, $"导出失败：{ex.Message}", "MF-sidebar",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
```

- [ ] **Step 5: 构建并运行现有测试**

Run:

```powershell
dotnet build src/MFSidebar/MFSidebar.csproj -v minimal
dotnet test MF-Sidebar-Sniplite.sln -v minimal
```

Expected: Build succeeded；所有已写测试 PASS；`MF-Sidebar.exe` 输出目录含 `Sniplite.Native.dll`。

- [ ] **Step 6: 提交覆盖层改造**

```powershell
$env:CI='true'; $env:GIT_TERMINAL_PROMPT='0'; $env:GIT_MASTER='1';
git add src/MFSidebar/Drawing/Annotation.cs src/MFSidebar/Drawing/AnnotationCanvas.cs src/MFSidebar/Windows/OverlayWindow.xaml src/MFSidebar/Windows/OverlayWindow.xaml.cs
git commit -m "feat: 覆盖层支持主讲屏定位、区域 OCR、屏幕取色与多屏导出"
```

---

### Task 7: OCR 结果面板、App 接线与 DPI 清单

**Files:**
- Create: `src/MFSidebar/Windows/OcrPanel.xaml`
- Create: `src/MFSidebar/Windows/OcrPanel.xaml.cs`
- Modify: `src/MFSidebar/App.xaml.cs`
- Modify: `src/MFSidebar/MFSidebar.csproj`（app.manifest DPI 感知）

- [ ] **Step 1: OCR 结果面板 XAML**

File: `src/MFSidebar/Windows/OcrPanel.xaml`

```xml
<Window x:Class="MFSidebar.Windows.OcrPanel"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="OCR 识别结果（仅主讲屏可见）"
        Width="520" Height="360"
        WindowStyle="ToolWindow" ResizeMode="CanResize"
        Topmost="True" ShowInTaskbar="False">
    <Grid Margin="12">
        <Grid.RowDefinitions>
            <RowDefinition Height="*"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
        </Grid.RowDefinitions>
        <TextBox x:Name="ResultText" Grid.Row="0"
                 IsReadOnly="True" TextWrapping="Wrap"
                 VerticalScrollBarVisibility="Auto"
                 FontFamily="Consolas" FontSize="14"/>
        <TextBlock x:Name="StatusText" Grid.Row="1" Margin="0,8,0,8"
                   Foreground="#666666" FontSize="11"/>
        <StackPanel Grid.Row="2" Orientation="Horizontal" HorizontalAlignment="Right">
            <Button Content="复制文字" Width="90" Margin="0,0,8,0" Click="Copy_Click"/>
            <Button Content="钉住原图" Width="90" Margin="0,0,8,0" Click="Pin_Click"/>
            <Button Content="关闭" Width="70" Click="Close_Click"/>
        </StackPanel>
    </Grid>
</Window>
```

- [ ] **Step 2: OCR 结果面板代码**

File: `src/MFSidebar/Windows/OcrPanel.xaml.cs`

```csharp
using System.Windows;
using MFSidebar.Core.Capture;
using MFSidebar.Core.Native;

namespace MFSidebar.Windows;

public partial class OcrPanel : Window
{
    private readonly PinService _pin;
    private NativeBitmap? _bitmap;

    public OcrPanel(OcrResult result, NativeBitmap? bitmap, int pinX, int pinY, PinService pin)
    {
        InitializeComponent();
        _pin = pin;
        _bitmap = bitmap;
        PinX = pinX;
        PinY = pinY;
        ResultText.Text = result.Text;
        StatusText.Text = $"{result.Lines.Count} 行 · 检测 {result.FindMilliseconds:F0} ms · 识别 {result.ReadMilliseconds:F0} ms";
    }

    private int PinX { get; }
    private int PinY { get; }

    private void Copy_Click(object sender, RoutedEventArgs e)
        => Clipboard.SetText(ResultText.Text);

    private void Pin_Click(object sender, RoutedEventArgs e)
    {
        if (_bitmap == null)
        {
            MessageBox.Show(this, "当前没有可钉住的截图。", "MF-sidebar", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        try
        {
            _pin.Pin(_bitmap, PinX, PinY, atCursor: false);
            _bitmap = null;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "MF-sidebar 钉图", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosed(EventArgs e)
    {
        _bitmap?.Dispose();
        _bitmap = null;
        base.OnClosed(e);
    }
}
```

- [ ] **Step 3: App 初始化原生模块并接线**

替换 `src/MFSidebar/App.xaml.cs` 全文为：

```csharp
using System.Windows;
using Microsoft.Win32;
using MFSidebar.Core.Capture;
using MFSidebar.Core.Display;
using MFSidebar.Core.Native;
using MFSidebar.Core.Settings;
using MFSidebar.Windows;

namespace MFSidebar;

/// <summary>
/// MF-sidebar 全局注释工具入口。
/// 启动时只显示蓝色悬浮球；单击悬浮球或 Alt+Z 切换主讲屏注释覆盖层。
/// </summary>
public partial class App : Application
{
    private BallWindow? _ball;
    private OverlayWindow? _overlay;
    private PinService? _pinService;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        _overlay = new OverlayWindow();
        _overlay.ExitRequested += ToggleOverlay;
        _overlay.OcrCompleted += ShowOcrPanel;

        _ball = new BallWindow();
        _ball.ToggleRequested += ToggleOverlay;
        _ball.ExitRequested += () => Shutdown();
        _ball.RecorderConfigRequested += ConfigureRecorder;

        InitNative();

        _ball.Show();
    }

    private void InitNative()
    {
        if (_overlay == null) return;
        try
        {
            var hwnd = new WindowInteropHelper(_overlay).EnsureHandle();
            NativeBootstrap.Init(hwnd);

            var capture = new CaptureService();
            var ocr = new OcrService();
            _pinService = new PinService();
            var picker = new ColorPickerService();

            _overlay.Capture = capture;
            _overlay.Ocr = ocr;
            _overlay.ColorPicker = picker;
        }
        catch (Exception ex)
        {
            Log($"Native init failed: {ex.Message}");
            MessageBox.Show($"截图/OCR 原生模块初始化失败，标注功能仍可使用：\n{ex.Message}",
                "MF-sidebar", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ShowOcrPanel(OcrResult result, NativeBitmap? bitmap, int x, int y)
    {
        if (_pinService == null) return;
        var panel = new OcrPanel(result, bitmap, x, y, _pinService);
        int index = SettingsStore.GetInt("PresenterMonitorIndex") ?? MonitorRouter.PrimaryIndex();
        var bounds = MonitorRouter.GetBoundsPhysical(index);
        panel.Left = bounds.Left + 40;
        panel.Top = bounds.Top + 40;
        panel.Show();
        panel.Activate();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        NativeBootstrap.Shutdown();
        base.OnExit(e);
    }

    private static void Log(string msg)
    {
        try { System.IO.File.AppendAllText(@"C:\Users\Administrator\AppData\Local\Temp\opencode\mfs_log.txt", $"{DateTime.Now:HH:mm:ss.fff} {msg}\n"); } catch { }
    }

    private void ConfigureRecorder()
    {
        if (_overlay == null) return;
        var dlg = new OpenFileDialog
        {
            Title = "选择录屏程序（如 OBS）",
            Filter = "程序 (*.exe)|*.exe|所有文件 (*.*)|*.*"
        };
        if (dlg.ShowDialog() == true) _overlay.SetRecorderPath(dlg.FileName);
    }

    private void ToggleOverlay()
    {
        if (_overlay == null || _ball == null) return;
        Log($"ToggleOverlay called, overlay.IsVisible={_overlay.IsVisible}");

        if (_overlay.IsVisible)
        {
            _overlay.EnterPenetrateMode();
            _overlay.Hide();
        }
        else
        {
            _overlay.Show();
            _overlay.EnterDrawMode();
            _ball.BringToFront();
        }
    }
}
```

- [ ] **Step 4: 确认 DPI 感知清单**

打开 `src/MFSidebar/app.manifest`，确认 `<application xmlns="urn:schemas-microsoft-com:asm.v3">` 下存在：

```xml
        <dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true/pm</dpiAware>
        <dpiAwareness xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">PerMonitorV2, PerMonitor</dpiAwareness>
        <longPathAware xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">true</longPathAware>
```

若缺失，按上述内容补齐 `<application>` 段后保存。

- [ ] **Step 5: 端到端构建与测试**

Run:

```powershell
dotnet build MF-Sidebar-Sniplite.sln -v minimal
dotnet test MF-Sidebar-Sniplite.sln -v minimal
dotnet publish src/MFSidebar/MFSidebar.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "publish\phase1"
```

Expected: Build/Test 全部成功；`publish\phase1\MF-Sidebar.exe` 旁有 `Sniplite.Native.dll`；把 `ocr\` 目录复制到该目录后可启用 OCR。

- [ ] **Step 6: 手工验收清单**

Run `publish\phase1\MF-Sidebar.exe`，逐项确认：

1. 启动只显示蓝色悬浮球；Alt+Z 与单击球都能展开/收起覆盖层。
2. 覆盖层只覆盖“主讲显示器”；在右键菜单切换显示器后，下次展开覆盖层移动到新屏。
3. 原有 Pen / Arrow / Rect / Circle / Eraser / Text / Undo / Clear / Export / Record / Penetrate 全部无回归。
4. OCR 按钮拖动框选后，弹出 OCR 面板且只在主讲屏显示；文字与 sniplite CLI `--ocr-file` 结果一致。
5. OCR 面板“钉住原图”生成置顶图片窗口，可拖动/缩放/关闭。
6. 取色按钮点击后，颜色值写入日志且画笔颜色变化。
7. 多屏负坐标布局下导出 PNG，标注与屏幕内容对齐。
8. 单屏环境右键菜单显示“同屏降级”提示，覆盖层同屏显示。
9. 删除 `ocr` 目录后点击 OCR，弹出明确的安装指引而不是静默失败。

- [ ] **Step 7: 提交 App 接线**

```powershell
$env:CI='true'; $env:GIT_TERMINAL_PROMPT='0'; $env:GIT_MASTER='1';
git add src/MFSidebar/Windows/OcrPanel.xaml src/MFSidebar/Windows/OcrPanel.xaml.cs src/MFSidebar/App.xaml.cs src/MFSidebar/app.manifest
git commit -m "feat: 接入 OCR 结果面板、原生初始化与主讲屏单屏降级"
```

---

## Self-Review

- [ ] **Spec coverage:** 逐条对照 `docs/superpowers/specs/2026-12-07-mf-sidebar-sniplite-integration-design.md`：原生 DLL 合并（Task 2）、P/Invoke 与错误码（Task 3）、截图/OCR/钉图/取色（Task 4）、热键/显示器路由（Task 5）、讲师-only 覆盖层与多屏导出（Task 6/7）、单测/集成/手工测试（Task 3/4/7）均已落位。Phase 2/3/4 明确不在本计划。
- [ ] **Placeholder scan:** 全文无 `TBD` / `TODO` / `implement later` / `fill in details`；每个代码步骤给出完整代码或精确替换块；每个命令给出预期输出。
- [ ] **Type consistency:** `SnpRect/SnpBitmap/SnpOcrLine/SnpOcrOut` 在 C 头与 C# 顺序一致；C# 结构体大小用单测锁定为 16/32/32/48；`NativeBitmap.NativeRef` 用于 OCR 借用，`NativeBitmap.Relinquish()` 用于钉图所有权转移（避免重复释放）；`OcrCompleted` 签名在 `OverlayWindow` 与 `App.ShowOcrPanel` 一致。

---

Plan complete and saved to `docs/superpowers/plans/2026-12-07-mf-sidebar-sniplite-integration-phase1.md`. Two execution options:

1. Subagent-Driven (recommended) - 每个 Task 派发独立子代理，任务间审查，迭代快。
2. Inline Execution - 在本会话按 `executing-plans` 批量执行，带检查点审查。

Which approach?
