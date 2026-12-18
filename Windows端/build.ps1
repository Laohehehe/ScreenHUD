<#
.SYNOPSIS
  ScreenHUD Windows 端构建脚本：dotnet publish（自包含、unpackaged WinUI 3）→ Inno Setup 打包。

.DESCRIPTION
  用法: pwsh -File build.ps1 [-Configuration Release] [-SkipInstaller] [-DotnetPath <dotnet.exe>]
  产物: Windows端\publish\（运行目录）与 Windows端\Installer\output\ScreenHUD-<版本>-setup.exe
#>
param(
    [string]$Configuration = 'Release',
    [switch]$SkipInstaller,
    [switch]$SkipSigning,
    [string]$DotnetPath = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $root 'ScreenHudSender\ScreenHudSender.csproj'
$publishDir = Join-Path $root 'publish'

function Test-Dotnet10([string]$path) {
    if (-not $path -or -not (Test-Path $path)) { return $false }
    try {
        $sdks = & $path --list-sdks 2>$null
    }
    catch {
        return $false
    }
    return [bool]($sdks -match '^10\.')
}

$dotnet = $DotnetPath
if (-not $dotnet) {
    $candidates = @()
    $dotnetCommand = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($dotnetCommand) { $candidates += $dotnetCommand.Source }
    $candidates += '此处为敏感内容,已省略'
    $candidates += (Join-Path $env:ProgramFiles 'dotnet\dotnet.exe')
    foreach ($candidate in $candidates) {
        if (Test-Dotnet10 $candidate) {
            $dotnet = $candidate
            break
        }
    }
}
if (-not $dotnet -or -not (Test-Dotnet10 $dotnet)) {
    throw '找不到 .NET 10 SDK；请安装或用 -DotnetPath 指定 dotnet.exe。'
}

Write-Host "dotnet: $dotnet"
& $dotnet publish $project -c $Configuration -r win-x64 --self-contained true -p:WindowsPackageType=None -p:WindowsAppSDKSelfContained=true -o $publishDir
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish 失败（退出码 $LASTEXITCODE）"
}

$exe = Join-Path $publishDir 'ScreenHudSender.exe'
if (-not (Test-Path $exe)) {
    throw '发布目录缺少 ScreenHudSender.exe'
}

$signScript = Join-Path $root 'tools\sign.ps1'
if (-not $SkipSigning) {
    if (-not (Test-Path $signScript)) { throw "缺少签名脚本: $signScript" }
    Write-Host '正在为程序 exe 自签名…'
    & $signScript -Files $exe
}

if (-not $SkipInstaller) {
    $iscc = ''
    $isccCommand = Get-Command ISCC -ErrorAction SilentlyContinue
    if ($isccCommand) { $iscc = $isccCommand.Source }
    if (-not $iscc) {
        foreach ($candidate in @('此处为敏感内容,已省略', '此处为敏感内容,已省略')) {
            if (Test-Path $candidate) {
                $iscc = $candidate
                break
            }
        }
    }
    if (-not $iscc) {
        throw '找不到 Inno Setup 的 ISCC.exe；可用 -SkipInstaller 跳过打包。'
    }
    $iss = Join-Path $root 'Installer\ScreenHUD.iss'
    Write-Host "iscc: $iscc"
    & $iscc "/DPublishDir=$publishDir" $iss
    if ($LASTEXITCODE -ne 0) {
        throw "Inno Setup 编译失败（退出码 $LASTEXITCODE）"
    }
    $setup = Get-ChildItem (Join-Path $root 'Installer\output') -Filter 'ScreenHUD-*-setup.exe' |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $setup) { throw '未找到 Inno Setup 生成的安装包。' }
    if (-not $SkipSigning) {
        Write-Host '正在为安装包自签名…'
        & $signScript -Files $setup.FullName
    }
    Write-Host "installer: $($setup.FullName)"
}

Write-Host "publish: $publishDir"
