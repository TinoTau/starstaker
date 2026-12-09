@echo off
rem 自动调参（PvE）：按 tuning\pve-autotune.txt 里的目标与可调范围自动搜索，最好的一组数值写进 tuning\pve-candidate.txt。
rem 说明见 docs\PVE-TUNING-WORKFLOW.md。默认每一轮跑 5 种地貌 x 文明 1 级，两种打法各一遍（10 局）；跑完整个搜索要几十分钟。
rem   tools\pve-autotune.cmd                       用默认范围
rem   tools\pve-autotune.cmd --civ 3              换一个文明等级（后面的参数覆盖前面的）
setlocal
set ROOT=%~dp0..
set /a JOBS=%NUMBER_OF_PROCESSORS%-2
if %JOBS% LSS 1 set JOBS=1
set P=dotnet run -c Release --project "%ROOT%\server\P1k.PveMatch" --
set COMMON=--civ 1 --seeds 1 --jobs %JOBS% --out "%ROOT%\results"
%P% --landform all %COMMON% --tune "%ROOT%\tuning\pve-autotune.txt" --tune-out "%ROOT%\tuning\pve-candidate.txt" %*
exit /b %ERRORLEVEL%
