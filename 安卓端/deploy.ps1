#requires -Version 7
<#
.SYNOPSIS
  Install ScreenHUD-android.apk on the adb-connected device and launch it.
#>
[CmdletBinding()]
param(
    [string]$Serial = '192.168.31.10:42000',
    [switch]$Build,
    [switch]$NoLaunch
)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
if ($Build) { & (Join-Path $here 'build.ps1') }
$apk = Join-Path $here 'dist\ScreenHUD-android.apk'
if (-not (Test-Path -LiteralPath $apk)) { throw "APK 不存在：$apk（先运行 build.ps1）" }
& adb connect $Serial | Out-Host
$state = (& adb -s $Serial get-state 2>&1 | Out-String).Trim()
if ($state -ne 'device') { throw "adb 设备不可用：$Serial（get-state: $state）" }
& adb -s $Serial install -r $apk
if ($LASTEXITCODE -ne 0) { throw 'adb install failed' }
if (-not $NoLaunch) {
    & adb -s $Serial shell am force-stop com.laohehehe.screenhud
    & adb -s $Serial shell am start -n com.laohehehe.screenhud/.MainActivity
}
