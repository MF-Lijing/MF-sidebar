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
