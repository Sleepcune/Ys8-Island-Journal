[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$GameDirectory,
    [Parameter(Mandatory=$true)][string]$EvidenceDirectory,
    [switch]$All,
    [string]$SaveSandbox,
    [switch]$Interface
)
$ErrorActionPreference='Stop'
$fw="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$base=Split-Path -Parent $PSScriptRoot
$src=Join-Path $base 'src\equipment-editor'
$game=(Get-Item -LiteralPath $GameDirectory).FullName
$core=Join-Path $base 'build\core\Ys8Core.dll'
if(!(Test-Path -LiteralPath $core -PathType Leaf)){throw '请先从仓库根目录执行 build.ps1。'}
if(!(Test-Path -LiteralPath "$game\inc\scr_inc.h" -PathType Leaf)){throw '需要含有本机地图数据的游戏根目录。'}
if($Interface -and (Get-Process -Name 'ys8','伊苏8修改器' -ErrorAction SilentlyContinue)){throw '先退出游戏和修改器，再运行界面夹具。'}
$parent=[IO.Directory]::CreateDirectory($EvidenceDirectory).FullName
$evidence=Join-Path $parent ('map-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $evidence | Out-Null
Write-Output "测试输出位于 $evidence"
Copy-Item -LiteralPath $core -Destination $evidence
function Build-YsFixture([string]$code,[string]$entry,[string]$extra,[string]$to){
 $code=[IO.Path]::GetFullPath($code)
 $to=[IO.Path]::GetFullPath($to)
 $files=@(Get-ChildItem -LiteralPath $code -File -Filter '*.cs' |Where-Object Name -ne 'CharacterTests.cs'|ForEach-Object FullName)
 if($extra){$files+=[IO.Path]::GetFullPath($extra)}
 & "$fw/csc.exe" /nologo /optimize+ /target:exe /platform:x64 /codepage:65001 /warnaserror "/resource:$code\Fields.xaml,Fields.xaml" "/out:$to" "/r:$fw\WPF\PresentationCore.dll" "/r:$fw\WPF\PresentationFramework.dll" "/r:$fw\WPF\WindowsBase.dll" /r:System.Xaml.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:Microsoft.VisualBasic.dll "/main:Ys8Gear.$entry" $files
 if($LASTEXITCODE){throw 'compile'}
}

function Invoke-YsFixture([string]$entry,[string]$extra,[string[]]$arguments){
    $exe=Join-Path $evidence "$entry.exe"
    $log=Join-Path $evidence "$entry.log"
    Build-YsFixture $src $entry $extra $exe
    & $exe @arguments *> $log
    if($LASTEXITCODE){
        Get-Content -LiteralPath $log -Tail 12
        throw "测试失败，详见 $log"
    }
    $checks=@(Select-String -Pattern '^PASS ' -LiteralPath $log)
    if(!$checks.Count){throw "没有读到测试结果，请查看 $log"}
    Write-Output "$entry 通过 $($checks.Count) 项"
}
$options=@($game,$evidence)
if($All){$options+='--all'}
if($Interface){
    if(!$SaveSandbox){throw '请提供 -SaveSandbox，指向隔离副本的上级目录。其中应包含 savedata\steamsave。'}
    $isolated=(Get-Item -LiteralPath $SaveSandbox).FullName
    if($isolated -eq $game -or !(Test-Path -LiteralPath "$isolated\savedata\steamsave")){throw '请选择独立存档副本。'}
    $options+=@('--saves',$isolated)
}
Invoke-YsFixture MapChecks "$PSScriptRoot\MapChecks.cs" $options
if($Interface){
    Invoke-YsFixture FieldChecks "$PSScriptRoot\FieldChecks.cs" @($game,$isolated,$evidence)
    Invoke-YsFixture ProgressChecks "$PSScriptRoot\ProgressChecks.cs" @($game,$isolated,$evidence)
    Invoke-YsFixture CharacterTests "$src\CharacterTests.cs" @($game,"$evidence\hero.png","$evidence\weapons.png",$isolated)
}
