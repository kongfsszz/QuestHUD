@echo off
setlocal
chcp 65001 >nul
cd /d "%~dp0"
where.exe py.exe >nul 2>&1
if not errorlevel 1 (
  py -3 -I -B -X utf8 "bridge\connect.py"
) else (
  python -I -B -X utf8 "bridge\connect.py"
)
pause
