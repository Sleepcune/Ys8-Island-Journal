$ErrorActionPreference='Stop'
$base=Split-Path $PSScriptRoot -Parent
$src=Join-Path $base 'src\equipment-editor'
$fw="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$files=@(Get-ChildItem -LiteralPath $src -Filter '*.cs' | Where-Object Name -ne 'CharacterTests.cs' | ForEach-Object FullName)
New-Item -ItemType Directory -Path "$base\build" -Force | Out-Null
& "$fw\csc.exe" /nologo /optimize+ /target:exe /platform:x64 /codepage:65001 /warnaserror "/resource:$src\Fields.xaml,Fields.xaml" "/out:$base\build\MaintenanceTests.exe" "/r:$fw\WPF\PresentationCore.dll" "/r:$fw\WPF\PresentationFramework.dll" "/r:$fw\WPF\WindowsBase.dll" /r:System.Xaml.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:Microsoft.VisualBasic.dll /main:Ys8Gear.MaintenanceTests $files "$PSScriptRoot\MaintenanceTests.cs"
if($LASTEXITCODE){throw 'Cannot compile maintenance checks'}
& "$base\build\MaintenanceTests.exe"
if($LASTEXITCODE){throw 'Maintenance checks failed'}
