param([string]$TestRun='release-files',[string]$BuildDirectory='', [string]$EvidenceDirectory='')
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
$build=if($BuildDirectory){[IO.Path]::GetFullPath($BuildDirectory)}else{Join-Path $root 'build'}
$evidence=if($EvidenceDirectory){[IO.Path]::GetFullPath($EvidenceDirectory)}else{Join-Path $build 'evidence'}
New-Item -ItemType Directory -Force -Path $build,$evidence | Out-Null
$common=@('-std=c++17','-O2','-Wall','-Wextra','-Werror','-static','-static-libgcc','-static-libstdc++','-finput-charset=UTF-8','-fexec-charset=UTF-8')
$safeRun=($TestRun -replace '[^A-Za-z0-9_.-]','_')
# After migration this project is below the game installation.  The safety
# tests must write their temporary fixture outside that protected tree.
$testRoot=Join-Path ([IO.Path]::GetTempPath()) ("Ys8MaterialTests-"+$safeRun+"-"+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $testRoot | Out-Null
function Compile([string[]]$Arguments){& g++ @Arguments;if($LASTEXITCODE -ne 0){throw "Compiler failed $LASTEXITCODE"}}
Compile ($common+@('-municode',(Join-Path $root 'core_tests.cpp'),(Join-Path $root 'material_core.cpp'),'-o',(Join-Path $build 'core_tests.exe')))
& (Join-Path $build 'core_tests.exe') $testRoot 2>&1 | Tee-Object -FilePath (Join-Path $evidence ($TestRun+'.log'))
if($LASTEXITCODE -ne 0){throw 'Core tests failed'}
Compile ($common+@('-municode',(Join-Path $root 'unowned_tests.cpp'),(Join-Path $root 'material_core.cpp'),'-o',(Join-Path $build 'unowned_tests.exe')))
& (Join-Path $build 'unowned_tests.exe') (Join-Path $testRoot 'unowned') 2>&1 | Tee-Object -FilePath (Join-Path $evidence ($TestRun+'-unowned.log'))
if($LASTEXITCODE -ne 0){throw 'Unowned material tests failed'}
Compile ($common+@('-municode',(Join-Path $root 'copy_test_driver.cpp'),(Join-Path $root 'material_core.cpp'),'-o',(Join-Path $build 'copy_test_driver.exe')))
Compile ($common+@('-municode','-mwindows',(Join-Path $root 'material_editor.cpp'),(Join-Path $root 'material_core.cpp'),'-lcomdlg32','-lshell32','-lgdi32','-o',(Join-Path $build 'Ys8MaterialCopyEditor.exe')))
Get-ChildItem -LiteralPath $build -Filter '*.exe' | Get-FileHash -Algorithm SHA256 | Select-Object Path,Hash | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $evidence 'build-sha256.json') -Encoding UTF8
Write-Output 'Build and private core tests completed. No game was started or attached.'
