# 一键构建 P0a 的三种产物（Windows、Web 单线程、Web 多线程）。
# 用法：  .\tools\build.ps1 -Unity "C:\Program Files\Unity\Hub\Editor\<版本>\Editor\Unity.exe"
param(
  [Parameter(Mandatory = $true)][string]$Unity,
  [string]$Project = "$PSScriptRoot\..\unity\StarStaker"
)
$log = Join-Path $Project "Builds\p0a-build.log"
New-Item -ItemType Directory -Force -Path (Split-Path $log) | Out-Null
& $Unity -batchmode -quit -projectPath $Project -executeMethod StarStaker.P0a.EditorTools.P0aTools.BuildAllCI -logFile $log | Out-Null
if ($LASTEXITCODE -ne 0) { Write-Error "构建失败，查看日志：$log"; exit 1 }
Write-Host "构建完成：$Project\Builds  （日志：$log）"
