param([switch]$RunTests,[string]$BuildDirectory='', [string]$EvidenceDirectory='')
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
$test=Join-Path (Split-Path $root) 'difficulty-backend-tests\xp'
$build=if($BuildDirectory){[IO.Path]::GetFullPath($BuildDirectory)}else{Join-Path $root 'build'}
$evidence=if($EvidenceDirectory){[IO.Path]::GetFullPath($EvidenceDirectory)}else{Join-Path $build 'evidence'}
New-Item -ItemType Directory -Force -Path $build,$evidence | Out-Null
$common=@('-std=c++17','-O2','-Wall','-Wextra','-Werror','-static','-static-libgcc','-static-libstdc++','-finput-charset=UTF-8','-fexec-charset=UTF-8','-municode')
$vitals=Join-Path (Split-Path $root) 'vitals-module-v2'
function Compile([string[]]$a){& g++ @a;if($LASTEXITCODE -ne 0){throw "compile failed $LASTEXITCODE"}}
Compile ($common+@('-shared',(Join-Path $root 'trainer_app.cpp'),(Join-Path $root 'map_texture.cpp'),(Join-Path $root 'game_status_overlay.cpp'),(Join-Path $root 'native\speed_backend.cpp'),(Join-Path $root 'native\xp_backend.cpp'),(Join-Path $root 'native\xp_stub.S'),(Join-Path $vitals 'hp_backend.cpp'),(Join-Path $vitals 'sp_backend.cpp'),(Join-Path $vitals 'vitals_stub.S'),(Join-Path $vitals 'vitals_sp_stub.S'),'-lbcrypt','-lcomctl32','-lgdi32','-o',(Join-Path $build 'Ys8Core.dll')))
if($RunTests){
 Compile @('-std=c++17','-O2','-Wall','-Wextra','-Werror',(Join-Path $root 'refill_hotkeys_tests.cpp'),'-o',(Join-Path $build 'refill_hotkeys_tests.exe'))
 & (Join-Path $build 'refill_hotkeys_tests.exe') 2>&1 | Tee-Object -FilePath (Join-Path $evidence 'refill-hotkeys.log')
 if($LASTEXITCODE -ne 0){throw 'Refill hotkey tests failed'}
 Compile @('-std=c++17','-O2','-Wall','-Wextra','-Werror',(Join-Path $root 'ui_tick_policy_tests.cpp'),'-o',(Join-Path $build 'ui_tick_policy_tests.exe'))
 & (Join-Path $build 'ui_tick_policy_tests.exe') 2>&1 | Tee-Object -FilePath (Join-Path $evidence 'ui-tick-policy.log')
 if($LASTEXITCODE -ne 0){throw 'UI tick policy tests failed'}
 Compile @('-std=c++17','-O2','-Wall','-Wextra','-Werror',(Join-Path $root 'material_editor_path_tests.cpp'),'-o',(Join-Path $build 'material_editor_path_tests.exe'))
 & (Join-Path $build 'material_editor_path_tests.exe') 2>&1 | Tee-Object -FilePath (Join-Path $evidence 'material-editor-path.log')
 if($LASTEXITCODE -ne 0){throw 'Material editor path tests failed'}
 Compile @('-std=c++17','-O2','-Wall','-Wextra','-Werror',(Join-Path $root 'resource_refresh_policy_tests.cpp'),'-o',(Join-Path $build 'resource_refresh_policy_tests.exe'))
 & (Join-Path $build 'resource_refresh_policy_tests.exe') 2>&1 | Tee-Object -FilePath (Join-Path $evidence 'resource-refresh-policy.log')
 if($LASTEXITCODE -ne 0){throw 'Resource refresh policy tests failed'}
 Compile @('-std=c++17','-O2','-Wall','-Wextra','-Werror',(Join-Path $root 'vitals_ui_tests.cpp'),'-o',(Join-Path $build 'vitals_ui_tests.exe'))
 & (Join-Path $build 'vitals_ui_tests.exe') 2>&1 | Tee-Object -FilePath (Join-Path $evidence 'vitals-ui.log')
 if($LASTEXITCODE -ne 0){throw 'Vitals UI state policy tests failed'}
 Compile @('-std=c++17','-O2','-Wall','-Wextra','-Werror',(Join-Path $root 'game_status_overlay_tests.cpp'),(Join-Path $root 'game_status_overlay.cpp'),'-lgdi32','-luser32','-o',(Join-Path $build 'game_status_overlay_tests.exe'))
 & (Join-Path $build 'game_status_overlay_tests.exe') 2>&1 | Tee-Object -FilePath (Join-Path $evidence 'game-status-overlay.log')
 if($LASTEXITCODE -ne 0){throw 'Game status overlay tests failed'}
 Compile @('-std=c++17','-O2','-Wall','-Wextra','-Werror','-DYS8UI_AGGREGATE_CLEANUP_V1',(Join-Path $root 'cleanup_tests.cpp'),'-o',(Join-Path $build 'cleanup_tests.exe'))
 & (Join-Path $build 'cleanup_tests.exe') 2>&1 | Tee-Object -FilePath (Join-Path $evidence 'cleanup.log')
 if($LASTEXITCODE -ne 0){throw 'Cleanup aggregation policy tests failed'}
 Compile @('-std=c++17','-O2','-Wall','-Wextra','-Werror',(Join-Path $root 'policy_tests.cpp'),'-o',(Join-Path $build 'policy_tests.exe'))
 & (Join-Path $build 'policy_tests.exe') 2>&1 | Tee-Object -FilePath (Join-Path $evidence 'policy.log')
 if($LASTEXITCODE -ne 0){throw 'Ctrl key policy tests failed'}
 Compile @('-std=c++17','-O2','-Wall','-Wextra','-Werror',(Join-Path $root 'ctrl_input_tests.cpp'),'-o',(Join-Path $build 'ctrl_input_tests.exe'))
 & (Join-Path $build 'ctrl_input_tests.exe') 2>&1 | Tee-Object -FilePath (Join-Path $evidence 'ctrl-input.log')
 if($LASTEXITCODE -ne 0){throw 'Ctrl input event tests failed'}
}
if($RunTests){
 $speedTest=Join-Path (Split-Path $root) 'difficulty-backend-tests\speed'
 Compile @('-std=c++17','-O2','-Wall','-Wextra','-Werror',('-I'+(Join-Path $root 'native')),(Join-Path $speedTest 'speed_factor_tests.cpp'),'-o',(Join-Path $build 'speed_factor_tests.exe'))
 & (Join-Path $build 'speed_factor_tests.exe') 2>&1 | Tee-Object -FilePath (Join-Path $evidence 'speed-factor.log')
 if($LASTEXITCODE -ne 0){throw 'Speed factor policy tests failed'}
 Compile ($common+@((Join-Path $test 'xp_fixture.cpp'),(Join-Path $test 'xp_gate.S'),'-o',(Join-Path $build 'xp_fixture.exe')))
 Compile ($common+@('-DYS8_XP_TESTING',('-I'+(Join-Path $root 'native')),(Join-Path $test 'xp_tests.cpp'),(Join-Path $root 'native\xp_backend.cpp'),(Join-Path $root 'native\xp_stub.S'),'-lbcrypt','-o',(Join-Path $build 'xp_tests.exe')))
 & (Join-Path $build 'xp_tests.exe') (Join-Path $build 'xp_fixture.exe') (Join-Path $evidence 'xp.jsonl') 2>&1 | Tee-Object -FilePath (Join-Path $evidence 'xp-console.log')
 if($LASTEXITCODE -ne 0){throw 'XP fixture tests failed'}
}
Get-FileHash -LiteralPath (Join-Path $build 'Ys8Core.dll') -Algorithm SHA256
