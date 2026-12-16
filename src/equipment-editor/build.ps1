param([string]$BuildDirectory = "$PSScriptRoot\build")
$ErrorActionPreference = 'Stop'
$framework = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
New-Item -ItemType Directory -Path $BuildDirectory -Force | Out-Null
& "$framework\csc.exe" /nologo /optimize+ /target:winexe "/win32icon:$PSScriptRoot\Compass.ico" /platform:x64 /codepage:65001 /warnaserror `
    "/resource:$PSScriptRoot\Fields.xaml,Fields.xaml" "/out:$BuildDirectory\伊苏8修改器.exe" "/r:$framework\WPF\PresentationCore.dll" `
    "/r:$framework\WPF\PresentationFramework.dll" "/r:$framework\WPF\WindowsBase.dll" /r:System.Xaml.dll /r:System.Web.Extensions.dll `
    "$PSScriptRoot\Equipment.cs" "$PSScriptRoot\LiveGear.cs" "$PSScriptRoot\Editor.cs" "$PSScriptRoot\Character.cs" "$PSScriptRoot\SkillTable.cs" "$PSScriptRoot\PartyWindow.cs" "$PSScriptRoot\Weapons.cs" "$PSScriptRoot\WorkshopLive.cs" "$PSScriptRoot\Workshop.cs" "$PSScriptRoot\Hub.cs" "$PSScriptRoot\ConsolePage.cs" "$PSScriptRoot\Scene.cs" "$PSScriptRoot\KeyPage.cs" "$PSScriptRoot\IslandSave.cs" "$PSScriptRoot\IslandData.cs" "$PSScriptRoot\LiveIsland.cs" "$PSScriptRoot\Drop.cs" "$PSScriptRoot\Guide.cs" "$PSScriptRoot\GuideData.cs" "$PSScriptRoot\Terrain.cs" "$PSScriptRoot\Travel.cs" "$PSScriptRoot\MapTravel.cs" "$PSScriptRoot\RoutePanel.cs" "$PSScriptRoot\Atlas.cs" "$PSScriptRoot\Trial.cs" "$PSScriptRoot\Arena.cs" "$PSScriptRoot\Race.cs" "$PSScriptRoot\Journal.cs" "$PSScriptRoot\TrialData.cs" "$PSScriptRoot\VoyageKeys.cs" "$PSScriptRoot\Voyage.cs" "$PSScriptRoot\LogBook.cs" "$PSScriptRoot\Ledger.cs" "$PSScriptRoot\Journey.cs" "$PSScriptRoot\QuickPanel.cs" "$PSScriptRoot\Bindings.cs" "$PSScriptRoot\Assist.cs" "$PSScriptRoot\Adventure46.cs" "$PSScriptRoot\AdventurePage.cs" "$PSScriptRoot\Maintenance.cs" "$PSScriptRoot\SupportPage47.cs" "$PSScriptRoot\Compass.cs" "$PSScriptRoot\Vault.cs" "$PSScriptRoot\Hunt.cs"
if ($LASTEXITCODE) { throw "Equipment editor compile failed" }

