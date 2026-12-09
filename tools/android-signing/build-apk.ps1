# 打包可發布的 APK：建置前端 → 以正式金鑰簽章的 arm64 Release → publish\WulinChess-v<版本>.apk
# 一般用法見專案根目錄的 build-apk.bat。
param(
    [string]$Version,                 # 例如 1.0.1209.1530；省略時依 version.txt 與目前時間產生
    [string]$KeyStore = (Join-Path $PSScriptRoot '..\..\keystore\wulinchess.keystore'),
    [string]$Alias = 'wulinchess',
    [switch]$DebugKey,                # 只供自己測試：改用開發用除錯金鑰
    [switch]$SkipFrontend
)
$ErrorActionPreference = 'Stop'
$KeyStore = [System.IO.Path]::GetFullPath($KeyStore)
. (Join-Path $PSScriptRoot 'find-jdk.ps1')

$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$project = Join-Path $root 'backend\WulinChess.Android\WulinChess.Android.csproj'
$jdk = Find-Jdk

function Stop-Build([string]$message) {
    Write-Host $message -ForegroundColor Red
    exit 1
}

# 版本號：省略 -Version 時為 <version.txt>.<月日>.<時分>（tools\release\version.ps1）。
# versionCode 與版本號分開，取 2025-01-01 起算的分鐘數：Android 只允許往上升，月日時分跨年會歸零，不能拿來換算。
if (-not $Version) { $Version = & (Join-Path $root 'tools\release\version.ps1') }
if ($Version -notmatch '^\d{1,5}(\.\d{1,5}){1,3}$') { Stop-Build "版本號格式應為 2～4 段數字：$Version" }
$code = [int][Math]::Floor(((Get-Date).ToUniversalTime() - [datetime]'2025-01-01').TotalMinutes)
$versionArgs = @("-p:ApplicationDisplayVersion=$Version", "-p:ApplicationVersion=$code")
Write-Host "版本號：$Version（versionCode $code）" -ForegroundColor Cyan

if ($DebugKey) {
    $KeyStore = Join-Path $env:LOCALAPPDATA 'Xamarin\Mono for Android\debug.keystore'
    $Alias = 'androiddebugkey'
    if (-not (Test-Path -LiteralPath $KeyStore)) { Stop-Build "找不到除錯金鑰：$KeyStore（先建置一次 Android 專案就會產生）" }
}
elseif (-not (Test-Path -LiteralPath $KeyStore)) {
    Stop-Build "找不到簽章金鑰：$KeyStore`n第一次打包請先執行：powershell -ExecutionPolicy Bypass -File tools\android-signing\create-keystore.ps1"
}

# 密碼只放在這個程序的環境變數，以 env: 交給建置工具，不出現在命令列與檔案
$askedPassword = $false
if ($DebugKey) { $env:WULIN_KEYSTORE_PASS = 'android' }   # Android 除錯金鑰的公開固定密碼
elseif (-not $env:WULIN_KEYSTORE_PASS) {
    $secure = Read-Host '金鑰密碼' -AsSecureString
    $env:WULIN_KEYSTORE_PASS = (New-Object System.Net.NetworkCredential('', $secure)).Password
    $askedPassword = $true
}

try {
    if (-not $SkipFrontend) {
        Write-Host "`n[1/3] 編譯 Angular 前端..." -ForegroundColor Cyan
        Push-Location (Join-Path $root 'frontend')
        try { & npm.cmd run build; if ($LASTEXITCODE -ne 0) { Stop-Build 'Angular 建置失敗！' } }
        finally { Pop-Location }
    }

    Write-Host "`n[2/3] 建置並簽章 APK（arm64）..." -ForegroundColor Cyan
    $output = Join-Path $root 'backend\WulinChess.Android\bin\Release\net10.0-android'
    # 先清掉舊產物，避免建置失敗時誤拿上一次的檔案
    Get-ChildItem -Path $output -Filter '*.apk' -Recurse -ErrorAction SilentlyContinue | Remove-Item -Force
    & dotnet build $project -c Release -t:Rebuild `
        -p:RuntimeIdentifiers=android-arm64 `
        -p:WebViewDebug=false `
        -p:JavaSdkDirectory="$jdk" `
        -p:AndroidKeyStore=true `
        -p:AndroidSigningKeyStore="$KeyStore" `
        -p:AndroidSigningKeyAlias=$Alias `
        -p:AndroidSigningStorePass=env:WULIN_KEYSTORE_PASS `
        -p:AndroidSigningKeyPass=env:WULIN_KEYSTORE_PASS `
        @versionArgs
    if ($LASTEXITCODE -ne 0) { Stop-Build 'APK 建置失敗！（密碼錯誤也會在簽章步驟失敗）' }

    $apk = Get-ChildItem -Path $output -Filter '*-Signed.apk' -Recurse | Select-Object -First 1
    if (-not $apk) { Stop-Build "找不到簽章後的 APK：$output" }
}
finally {
    if ($askedPassword -or $DebugKey) { Remove-Item Env:WULIN_KEYSTORE_PASS -ErrorAction SilentlyContinue }
}

$sdk = Join-Path ${env:ProgramFiles(x86)} 'Android\android-sdk'
if ($env:ANDROID_HOME) { $sdk = $env:ANDROID_HOME }
$tools = Get-ChildItem -Path (Join-Path $sdk 'build-tools') -Directory -ErrorAction SilentlyContinue |
    Sort-Object { [version]($_.Name -replace '[^\d.].*$') } | Select-Object -Last 1
$shown = $Version
if ($tools) {
    $badging = & (Join-Path $tools.FullName 'aapt2.exe') dump badging $apk.FullName
    if (($badging | Select-String "versionName='([^']+)'")) { $shown = ($badging | Select-String "versionName='([^']+)'").Matches[0].Groups[1].Value }
}
if (-not $shown) { $shown = 'unknown' }

$publish = Join-Path $root 'publish'
New-Item -ItemType Directory -Force -Path $publish | Out-Null
$suffix = if ($DebugKey) { '-debugkey' } else { '' }
$target = Join-Path $publish "WulinChess-v$shown$suffix.apk"
Copy-Item -LiteralPath $apk.FullName -Destination $target -Force

Write-Host "`n[3/3] 完成！" -ForegroundColor Green
Write-Host ("APK：{0}（{1:N1} MB）" -f $target, ((Get-Item -LiteralPath $target).Length / 1MB))
if ($tools) {
    $env:JAVA_HOME = $jdk
    & (Join-Path $tools.FullName 'apksigner.bat') verify --print-certs $target | Select-String 'certificate DN'
}
if ($DebugKey) { Write-Host '注意：這是除錯金鑰簽章的測試版，不要拿來發布。' -ForegroundColor Yellow }
