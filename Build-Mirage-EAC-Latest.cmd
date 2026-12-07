@echo off
setlocal
pushd "%~dp0" || exit /b 1
git symbolic-ref --quiet --short HEAD | findstr /x /c:"main" >nul
if errorlevel 1 goto wrong_branch
git pull --ff-only origin main
if errorlevel 1 goto no_pull
call "%~dp0Build-Mirage-EAC.cmd" %*
set "result=%errorlevel%"
popd
exit /b %result%
:wrong_branch
echo Abra este atalho na branch main. Nenhuma mudanca foi feita.
goto stopped
:no_pull
echo Nao foi possivel atualizar sem merge. A build nao foi iniciada.
:stopped
popd
if not defined CI pause
exit /b 1
