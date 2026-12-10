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
