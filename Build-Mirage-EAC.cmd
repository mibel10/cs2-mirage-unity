@echo off
setlocal
pushd "%~dp0" || exit /b 1
py -3 --version >nul 2>&1
if errorlevel 1 goto python_fallback
py -3 "Tools\Eac\build_protected_windows.py" --open-output %*
goto finished
:python_fallback
python --version >nul 2>&1
if errorlevel 1 (
    echo Instale Python 3.9 ou superior e abra este arquivo novamente.
    popd
    pause
    exit /b 1
)
python "Tools\Eac\build_protected_windows.py" --open-output %*
:finished
set "exitcode=%errorlevel%"
popd
if not defined CI pause
exit /b %exitcode%
