@echo off
setlocal EnableDelayedExpansion
pushd "%~dp0" || exit /b 1
rem Reject cmd metacharacters in forwarded args before any %* line is parsed with them.
rem The scan shifts args, so save the original %* first and forward that.
set "SAVEDARGS=%*"
:scan_args
if "%~1"=="" goto args_ok
set "ARGV=%~1"
set "t=!ARGV!"
set "t=!t:&=!"
if "!t!" neq "!ARGV!" goto bad_arg
set "t=!ARGV!"
set "t=!t:|=!"
if "!t!" neq "!ARGV!" goto bad_arg
set "t=!ARGV!"
set "t=!t:>=!"
if "!t!" neq "!ARGV!" goto bad_arg
set "t=!ARGV!"
set "t=!t:<=!"
if "!t!" neq "!ARGV!" goto bad_arg
set "t=!ARGV!"
set "t=!t:^=!"
if "!t!" neq "!ARGV!" goto bad_arg
shift
goto scan_args
:bad_arg
echo Argumento rejeitado: caracteres especiais do cmd nao sao aceitos nos argumentos.
popd
if not defined CI pause
exit /b 2
:args_ok
py -3 --version >nul 2>&1
if errorlevel 1 goto python_fallback
py -3 "Tools\Eac\build_protected_windows.py" --open-output %SAVEDARGS%
goto finished
:python_fallback
python --version >nul 2>&1
if errorlevel 1 (
    echo Instale Python 3.9 ou superior e abra este arquivo novamente.
    popd
    pause
    exit /b 1
)
python "Tools\Eac\build_protected_windows.py" --open-output %SAVEDARGS%
:finished
set "exitcode=%errorlevel%"
popd
if not defined CI pause
exit /b %exitcode%
