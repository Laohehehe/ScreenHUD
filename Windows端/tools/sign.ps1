<#
.SYNOPSIS
  Self-sign ScreenHUD binaries with the existing 此处为敏感内容,已省略 CP signing certificate
  (leaf CN=此处为敏感内容,已省略, issuer CN=此处为敏感内容,已省略) and install its trust chain.

.DESCRIPTION
  PFX / CA / leaf certificate are reused from the sibling project
  ..\..\此处为敏感内容,已省略\resources\ by default; they are never copied into this repo.
  PFX password lookup order:
    -PfxPass, SCREENHUD_PFX_PASS, 此处为敏感内容,已省略,
    <ScreenHUDPfxPass> in Windows端\build.local.props,
    <此处为敏感内容,已省略> in the sibling project's build.local.props.
  Trust is installed for the current user always, and into LocalMachine stores when
  running elevated (UAC only trusts LocalMachine stores for the publisher name).
  Each file is signed with SHA-256 + DigiCert timestamp (falls back to no timestamp)
  and verified with Get-AuthenticodeSignature == Valid.

.EXAMPLE
  pwsh -File Windows端\tools\sign.ps1 -Files Windows端\publish\ScreenHudSender.exe
#>
param(
    [string[]]$Files = @(),
    [string]$PfxPath = '',
    [string]$CaCertPath = '',
    [string]$LeafCertPath = '',
    [string]$PfxPass = '',
    [switch]$TrustOnly,
    [switch]$SkipTrust
)

$ErrorActionPreference = 'Stop'
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$winRoot = Split-Path -Parent $scriptDir
$repoRoot = Split-Path -Parent $winRoot
$workspaceRoot = Split-Path -Parent $repoRoot
$sibling = Join-Path $workspaceRoot '此处为敏感内容,已省略'

if (-not $PfxPath) { $PfxPath = Join-Path $sibling 'resources\此处为敏感内容,已省略' }
if (-not $CaCertPath) { $CaCertPath = Join-Path $sibling 'resources\此处为敏感内容,已省略' }
if (-not $LeafCertPath) { $LeafCertPath = Join-Path $sibling 'resources\此处为敏感内容,已省略' }

function Get-PropValue([string]$file, [string]$name) {
    if (-not (Test-Path $file)) { return '' }
    $m = [regex]::Match((Get-Content $file -Raw), "<$name>([^<]*)</$name>")
    if ($m.Success) { return $m.Groups[1].Value.Trim() }
    return ''
}

if (-not $PfxPass) { $PfxPass = $env:SCREENHUD_PFX_PASS }
if (-not $PfxPass) { $PfxPass = $env:此处为敏感内容,已省略 }
if (-not $PfxPass) { $PfxPass = Get-PropValue (Join-Path $winRoot 'build.local.props') 'ScreenHUDPfxPass' }
if (-not $PfxPass) { $PfxPass = Get-PropValue (Join-Path $sibling 'build.local.props') '此处为敏感内容,已省略' }
if (-not $PfxPass) {
    throw 'PFX password not configured. Set SCREENHUD_PFX_PASS, or add <ScreenHUDPfxPass> to Windows端\build.local.props, or reuse the sibling project build.local.props (<此处为敏感内容,已省略>).'
}
if (-not (Test-Path $PfxPath)) { throw "PFX not found: $PfxPath" }
if (-not (Test-Path $CaCertPath)) { throw "CA certificate not found: $CaCertPath" }

$X509 = [System.Security.Cryptography.X509Certificates.X509Certificate2]
$leaf = $null
try { $leaf = New-Object $X509($PfxPath, $PfxPass, 'Exportable') } catch { $leaf = $null }
if (-not $leaf -or -not $leaf.HasPrivateKey) { throw "Cannot open PFX with private key: $PfxPath (wrong password?)" }
$ca = New-Object $X509($CaCertPath)
Write-Host ("Signer: " + $leaf.Subject + " | issuer: " + $leaf.Issuer + " | thumb=" + $leaf.Thumbprint)

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $SkipTrust) {
    $certutil = Join-Path $env:SystemRoot 'System32\certutil.exe'
    function Ensure-StoreCert([string]$scope, [string]$store, [string]$file, [string]$thumb) {
        $certPath = if ($scope -eq 'user') { "Cert:\CurrentUser\$store\$thumb" } else { "Cert:\LocalMachine\$store\$thumb" }
        if (Test-Path $certPath) {
            Write-Host ("  already trusted: " + $scope + "\" + $store + " " + $thumb)
            return
        }
        $certArgs = @()
        if ($scope -eq 'user') { $certArgs += '-user' }
        $certArgs += @('-addstore', '-f', $store, $file)
        & $certutil @certArgs 2>&1 | Out-Null
        Write-Host ("  install " + $scope + "\" + $store + " exit=" + $LASTEXITCODE)
        if ($LASTEXITCODE -ne 0) { throw ("certutil failed for " + $scope + "\" + $store) }
    }
    if ($isAdmin) {
        Ensure-StoreCert 'machine' 'Root' $CaCertPath $ca.Thumbprint
        Ensure-StoreCert 'machine' 'TrustedPublisher' $CaCertPath $ca.Thumbprint
        if (Test-Path $LeafCertPath) {
            Ensure-StoreCert 'machine' 'TrustedPublisher' $LeafCertPath $leaf.Thumbprint
        }
    } else {
        Write-Host 'Not elevated: LocalMachine certificate stores skipped; UAC may still show "Unknown publisher".' -ForegroundColor Yellow
    }
    Ensure-StoreCert 'user' 'Root' $CaCertPath $ca.Thumbprint
    Ensure-StoreCert 'user' 'TrustedPublisher' $CaCertPath $ca.Thumbprint
    if (Test-Path $LeafCertPath) {
        Ensure-StoreCert 'user' 'TrustedPublisher' $LeafCertPath $leaf.Thumbprint
    } else {
        Write-Host ("Leaf certificate not found (TrustedPublisher leaf skipped): " + $LeafCertPath) -ForegroundColor Yellow
    }
}

if ($TrustOnly) { exit 0 }
if (-not $Files -or $Files.Count -eq 0) { throw 'No files to sign; pass -Files <paths>.' }

function Find-SignTool {
    $cmd = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $patterns = @(
        '此处为敏感内容,已省略',
        '此处为敏感内容,已省略',
        '此处为敏感内容,已省略'
    )
    $patterns += (Join-Path $env:USERPROFILE '.nuget\packages\microsoft.windows.sdk.buildtools\*\bin\*\x64\signtool.exe')
    $candidates = @()
    foreach ($pattern in $patterns) {
        $candidates += Get-ChildItem $pattern -ErrorAction SilentlyContinue
    }
    $found = @($candidates | Where-Object { $_ -and (Test-Path $_.FullName) } | Sort-Object FullName -Descending | Select-Object -First 1)
    if ($found.Count -gt 0) { return $found[0].FullName }
    return $null
}

$signtool = Find-SignTool
if (-not $signtool) { throw 'signtool.exe not found.' }
Write-Host ("signtool: " + $signtool)

foreach ($file in $Files) {
    if (-not (Test-Path $file)) { throw "File not found: $file" }
    $full = (Resolve-Path $file).Path
    Write-Host ("Signing: " + $full)
    & $signtool sign /fd SHA256 /a /f $PfxPath /p $PfxPass /tr http://timestamp.digicert.com /td SHA256 $full
    if ($LASTEXITCODE -ne 0) {
        Write-Host 'Timestamped signing failed; retrying without timestamp...' -ForegroundColor Yellow
        & $signtool sign /fd SHA256 /a /f $PfxPath /p $PfxPass $full
    }
    if ($LASTEXITCODE -ne 0) { throw "signtool failed for $full (exit $LASTEXITCODE)" }
    $sig = Get-AuthenticodeSignature -FilePath $full
    $subject = ''
    if ($sig.SignerCertificate) { $subject = $sig.SignerCertificate.Subject }
    Write-Host ("  status=" + $sig.Status + " | signer=" + $subject)
    if ($sig.Status -ne 'Valid') { throw "Signature verification failed for ${full}: $($sig.Status) $($sig.StatusMessage)" }
}

Write-Host 'Signing completed.'
