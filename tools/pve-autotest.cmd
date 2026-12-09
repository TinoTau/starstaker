@echo off
rem 自动测试对局（PvE）：机器人玩家代打整场对局。流程说明见 docs\PVE-TUNING-WORKFLOW.md。
rem   tools\pve-autotest.cmd
rem       tuning\pve-candidate.txt 里有数值时：同样的对局先用默认数值跑、再用候选数值跑，列出各项指标的变化；
rem       文件里没有生效的行时：只跑默认数值。两种情况都对照 tuning\pve-targets.txt 里的目标，结果存到 results\。
rem   tools\pve-autotest.cmd --landform canyon --civ 3 --seeds 5      只跑一部分（默认 5 种地貌 x 5 级文明 x 1 个种子 = 25 局）
rem   tools\pve-autotest.cmd --label chief-hp                         给这一批起个名字（写进文件名）
rem 同时跑的局数默认是 CPU 核数的一半；每局结果是确定的，不受并行影响。
setlocal
set ROOT=%~dp0..
set /a JOBS=%NUMBER_OF_PROCESSORS%/2
if %JOBS% LSS 1 set JOBS=1
set COMPARE=
findstr /r /c:"^[ ]*[^# ]" "%ROOT%\tuning\pve-candidate.txt" >nul 2>&1 && set COMPARE=--compare
dotnet run -c Release --project "%ROOT%\server\P1k.PveMatch" -- --seeds 1 --jobs %JOBS% --tuning-file "%ROOT%\tuning\pve-candidate.txt" %COMPARE% --targets "%ROOT%\tuning\pve-targets.txt" --out "%ROOT%\results" %*
exit /b %ERRORLEVEL%
