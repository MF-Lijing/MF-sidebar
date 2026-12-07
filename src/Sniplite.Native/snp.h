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
