<#
  The mouse and the volume in the player (files\player.lua): a click on the speaker, M, the slider, the wheel, a finger.
    tools\test-player.ps1
  A few seconds, no window, no sound, no internet: the mouse and the clock are made up (test-player.lua). Exit code = errors.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$work = Join-Path $env:TEMP 'potatube-test\player'
New-Item -ItemType Directory -Force $work | Out-Null
$out = Join-Path $work 'result.txt'; [IO.File]::Delete($out); [IO.File]::Delete((Join-Path $work 'playback.tsv'))
[IO.File]::WriteAllText((Join-Path $work 'volume.txt'), "70`n")
$opts = "test-out=$out,test-player=$((Join-Path $root 'files\player.lua') -replace '\\','/'),player-log=$(Join-Path $work 'playback.tsv')"
$a = '--no-config', '--vo=null', '--ao=null', "--script=$(Join-Path $PSScriptRoot 'test-player.lua')", "--script-opts=$opts", 'av://lavfi:testsrc2=s=640x360:d=60' | ForEach-Object { '"' + $_ + '"' }
$p = Start-Process (Join-Path $root 'programs\mpv\mpv.exe') $a -WindowStyle Hidden -PassThru
if (-not $p.WaitForExit(30000)) { $p.Kill(); Write-Output 'ERROR mpv did not end' }
$lines = @(if (Test-Path $out) { Get-Content $out })
$lines | Where-Object { $_ -ne 'END' }
$errors = @($lines | Where-Object { $_ -like 'ERROR*' }).Count
if ($lines -notcontains 'END') { Write-Output 'ERROR the test did not reach its end'; $errors++ }
exit $errors
