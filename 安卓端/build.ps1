#requires -Version 7
<#
.SYNOPSIS
  Build the ScreenHUD Android receiver APK without Gradle/AGP.
.DESCRIPTION
  Pipeline: aapt2 compile/link -> javac -> d8 -> add classes.dex -> zipalign -> apksigner.
  Needs: Android SDK platform android-30 + build-tools 35.0.0, and a JDK (javac + keytool).
  Default SDK location: 此处为敏感内容,已省略 (override with -Sdk or ANDROID_HOME).

  NOTE: aapt2 cannot open non-ASCII paths on Windows (verified with 30.0.3 and 35.0.0), and this repository lives under
  a Chinese path. The script therefore mirrors app/ into an ASCII-only temp directory, builds
  there, then copies the signed APK back to dist\ScreenHUD-android.apk.
#>
[CmdletBinding()]
param(
    [string]$Sdk,
    [string]$Jdk
)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$app = Join-Path $here 'app'

# ---- Android SDK ----
$sdkCandidates = @($Sdk, $env:ANDROID_HOME, $env:ANDROID_SDK_ROOT, '此处为敏感内容,已省略', '此处为敏感内容,已省略') | Where-Object { $_ }
foreach ($candidate in $sdkCandidates) {
    if ((Test-Path -LiteralPath (Join-Path $candidate 'platforms\android-30\android.jar')) -and (Test-Path -LiteralPath (Join-Path $candidate 'build-tools\35.0.0\d8.bat'))) { $Sdk = $candidate; break }
}
if (-not $Sdk -or -not (Test-Path -LiteralPath (Join-Path $Sdk 'platforms\android-30\android.jar'))) {
    throw '未找到 Android SDK（需要 platforms\android-30\android.jar 与 build-tools\35.0.0）。见 安卓端/README.md 的“构建环境”。'
}
$androidJar = Join-Path $Sdk 'platforms\android-30\android.jar'
$bt = Join-Path $Sdk 'build-tools\35.0.0'
foreach ($tool in 'aapt2.exe', 'zipalign.exe', 'd8.bat', 'apksigner.bat') {
    if (-not (Test-Path -LiteralPath (Join-Path $bt $tool))) { throw "Android SDK 缺少 $tool（需要 build-tools 35.0.0）" }
}

# ---- JDK ----
$javacCandidates = @()
if ($Jdk) { $javacCandidates += (Join-Path $Jdk 'bin\javac.exe') }
if ($env:JAVA_HOME) { $javacCandidates += (Join-Path $env:JAVA_HOME 'bin\javac.exe') }
$javacOnPath = Get-Command javac.exe -ErrorAction SilentlyContinue
if ($javacOnPath) { $javacCandidates += $javacOnPath.Source }
$javacCandidates += '此处为敏感内容,已省略'
$javac = $null
foreach ($p in $javacCandidates) { if ($p -and (Test-Path -LiteralPath $p)) { $javac = $p; break } }
if (-not $javac) { throw '未找到 javac。请安装 JDK 并设置 JAVA_HOME，或用 -Jdk 指定 JDK 目录。' }
$jdkHome = Split-Path -Parent (Split-Path -Parent $javac)
$keytool = Join-Path $jdkHome 'bin\keytool.exe'
$env:JAVA_HOME = $jdkHome
if (($env:PATH -split ';') -notcontains (Join-Path $jdkHome 'bin')) { $env:PATH = (Join-Path $jdkHome 'bin') + ';' + $env:PATH }
Write-Host "JDK: $jdkHome"
Write-Host "SDK: $Sdk"

# ---- ASCII-only working copy ----
$work = Join-Path ([System.IO.Path]::GetTempPath()) 'screenhud-android-work'
if ($work -match '[^\x00-\x7F]') { $work = '此处为敏感内容,已省略' }
if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
$obj = Join-Path $work 'obj'
$bin = Join-Path $work 'bin'
$distWork = Join-Path $work 'dist'
New-Item -ItemType Directory -Force -Path $obj, $bin, $distWork | Out-Null
$workApp = Join-Path $work 'app'
Copy-Item -LiteralPath $app -Destination $workApp -Recurse
Write-Host "Work dir: $work"

# ---- 1. resources ----
Write-Host '[1/5] aapt2 compile + link'
$aapt2 = Join-Path $bt 'aapt2.exe'
$resZip = Join-Path $obj 'res.zip'
& $aapt2 compile --dir (Join-Path $workApp 'res') -o $resZip
if ($LASTEXITCODE -ne 0) { throw 'aapt2 compile failed' }
$baseApk = Join-Path $obj 'base.apk'
& $aapt2 link -o $baseApk -I $androidJar --manifest (Join-Path $workApp 'AndroidManifest.xml') $resZip
if ($LASTEXITCODE -ne 0) { throw 'aapt2 link failed' }

# ---- 2. javac ----
Write-Host '[2/5] javac'
$sources = @(Get-ChildItem -LiteralPath (Join-Path $workApp 'src') -Recurse -Filter '*.java' | ForEach-Object { $_.FullName })
$classesDir = Join-Path $obj 'classes'
New-Item -ItemType Directory -Force -Path $classesDir | Out-Null
$lambdaStubs = Join-Path $bt 'core-lambda-stubs.jar'
$javacClasspath = $androidJar + ';' + $lambdaStubs
& $javac -encoding UTF-8 -source 8 -target 8 -Xlint:-options -bootclasspath $androidJar -classpath $javacClasspath -d $classesDir @sources
if ($LASTEXITCODE -ne 0) { throw 'javac failed' }

# ---- 3. d8 ----
Write-Host '[3/5] d8'
$classFiles = @(Get-ChildItem -LiteralPath $classesDir -Recurse -Filter '*.class' | ForEach-Object { $_.FullName })
$dexDir = Join-Path $bin 'dex'
New-Item -ItemType Directory -Force -Path $dexDir | Out-Null
& (Join-Path $bt 'd8.bat') --release --min-api 30 --lib $androidJar --output $dexDir @classFiles
if ($LASTEXITCODE -ne 0) { throw 'd8 failed' }
$dex = Join-Path $dexDir 'classes.dex'
if (-not (Test-Path -LiteralPath $dex)) { throw 'classes.dex was not produced' }

# ---- 4. package + zipalign ----
Write-Host '[4/5] package + zipalign'
$unsigned = Join-Path $obj 'unsigned.apk'
Copy-Item -LiteralPath $baseApk -Destination $unsigned -Force
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::Open($unsigned, [System.IO.Compression.ZipArchiveMode]::Update)
try {
    $existing = $zip.GetEntry('classes.dex')
    if ($existing) { $existing.Delete() }
    [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $dex, 'classes.dex', [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
} finally {
    $zip.Dispose()
}
$aligned = Join-Path $bin 'aligned.apk'
& (Join-Path $bt 'zipalign.exe') -f -p 4 $unsigned $aligned
if ($LASTEXITCODE -ne 0) { throw 'zipalign failed' }

# ---- 5. sign + verify ----
Write-Host '[5/5] sign + verify'
$repoKs = Join-Path $here 'keystore\screenhud-debug.jks'
$ks = Join-Path $work 'keystore\screenhud-debug.jks'
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $ks) | Out-Null
$newKey = $false
if (Test-Path -LiteralPath $repoKs) {
    Copy-Item -LiteralPath $repoKs -Destination $ks -Force
} else {
    $newKey = $true
    & $keytool -genkeypair -keystore $ks -storepass android -keypass android -alias screenhud -keyalg RSA -keysize 2048 -validity 10000 -dname 'CN=ScreenHUD, OU=Android, O=此处为敏感内容,已省略, L=Shanghai, ST=Shanghai, C=CN'
    if ($LASTEXITCODE -ne 0) { throw 'keytool failed' }
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $repoKs) | Out-Null
    Copy-Item -LiteralPath $ks -Destination $repoKs -Force
}
$apkWork = Join-Path $distWork 'ScreenHUD-android.apk'
& (Join-Path $bt 'apksigner.bat') sign --ks $ks --ks-key-alias screenhud --ks-pass pass:android --key-pass pass:android --out $apkWork $aligned
if ($LASTEXITCODE -ne 0) { throw 'apksigner sign failed' }
& (Join-Path $bt 'apksigner.bat') verify --verbose $apkWork
if ($LASTEXITCODE -ne 0) { throw 'apksigner verify failed' }

# ---- publish to repo dist ----
$repoDist = Join-Path $here 'dist'
New-Item -ItemType Directory -Force -Path $repoDist | Out-Null
$repoApk = Join-Path $repoDist 'ScreenHUD-android.apk'
Copy-Item -LiteralPath $apkWork -Destination $repoApk -Force
Write-Host ''
Write-Host ("APK: {0} ({1:N1} MB)" -f $repoApk, ((Get-Item -LiteralPath $repoApk).Length / 1MB))
