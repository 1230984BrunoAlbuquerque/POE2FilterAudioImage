@echo off
setlocal
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
for /f "usebackq tokens=*" %%i in (`"%VSWHERE%" -all -products * -property installationPath`) do if exist "%%i\VC\Auxiliary\Build\vcvars64.bat" set "VSDIR=%%i"
if not defined VSDIR exit /b 1
call "%VSDIR%\VC\Auxiliary\Build\vcvars64.bat" >nul
if errorlevel 1 exit /b 1
cl /nologo /O2 /MT /LD /EHsc /Foobj\Composition.obj src\Frontend\Overlay\Composition.cpp /link /OUT:obj\OverlayGPU.dll /IMPLIB:obj\OverlayGPU.lib dcomp.lib d3d11.lib user32.lib
