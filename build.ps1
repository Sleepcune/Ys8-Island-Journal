param([switch]$RunTests)
$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot 'src'
$cache=Join-Path $PSScriptRoot 'build'
$dist=Join-Path $cache '伊苏8修改器-R50'
if(!(Get-Command g++ -ErrorAction SilentlyContinue) -or (g++ -dumpmachine) -notmatch '^x86_64-w64-mingw32'){throw '请先在 PATH 中提供 64 位 MinGW-w64 g++。'}
if(!(Test-Path -LiteralPath "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe")){throw '未找到 .NET Framework x64 编译器。'}
New-Item -ItemType Directory -Force -Path $dist|Out-Null
if($RunTests){ & "$PSScriptRoot\tests\run.ps1" }
& "$src\difficulty-app\build.ps1" -BuildDirectory "$cache\core" -RunTests:$RunTests
& "$src\material-editor\build.ps1" -BuildDirectory "$cache\material" -TestRun 'R50'
& "$src\equipment-editor\build.ps1" -BuildDirectory $dist
Copy-Item -LiteralPath "$cache\core\Ys8Core.dll","$cache\material\Ys8MaterialCopyEditor.exe","$PSScriptRoot\LICENSE","$PSScriptRoot\defaults\hotkeys.txt","$PSScriptRoot\docs\使用说明.txt","$PSScriptRoot\docs\道具清单.txt","$PSScriptRoot\docs\README.md" -Destination $dist -Force
Get-ChildItem -LiteralPath $dist -File | Get-FileHash -Algorithm SHA256 | Format-Table -AutoSize
