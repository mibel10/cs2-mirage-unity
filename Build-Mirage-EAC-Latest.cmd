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
git symbolic-ref --quiet --short HEAD | findstr /x /c:"main" >nul
if errorlevel 1 goto wrong_branch
git pull --ff-only origin main
if errorlevel 1 goto no_pull
call "%~dp0Build-Mirage-EAC.cmd" %SAVEDARGS%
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
