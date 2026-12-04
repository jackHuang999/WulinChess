# 建立 APK 的正式簽章金鑰（只需做一次）。密碼由 keytool 直接向你詢問，不會經過任何檔案或參數。
#
#   powershell -ExecutionPolicy Bypass -File tools\android-signing\create-keystore.ps1
#
# 金鑰預設放在專案的 keystore\ 資料夾（已排除版控，GitHub 上不會有備份）。請另外備份金鑰檔並記住密碼：
# 遺失任何一個，就無法再發布能覆蓋安裝的新版，使用者必須先解除安裝。
param(
    [string]$KeyStore = (Join-Path $PSScriptRoot '..\..\keystore\wulinchess.keystore'),
    [string]$Alias = 'wulinchess'
)
$ErrorActionPreference = 'Stop'
$KeyStore = [System.IO.Path]::GetFullPath($KeyStore)
. (Join-Path $PSScriptRoot 'find-jdk.ps1')

if (Test-Path -LiteralPath $KeyStore) {
    Write-Host "金鑰已經存在，不覆蓋：$KeyStore" -ForegroundColor Yellow
    exit 1
}
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $KeyStore) | Out-Null

Write-Host "接下來請設定金鑰密碼（至少 6 個字元，輸入時不會顯示，需輸入兩次）。" -ForegroundColor Cyan
& (Join-Path (Find-Jdk) 'bin\keytool.exe') -genkeypair -keystore $KeyStore -storetype pkcs12 `
    -alias $Alias -keyalg RSA -keysize 2048 -validity 10000 -dname 'CN=WulinChess'
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $KeyStore)) {
    Write-Host "金鑰沒有建立成功。" -ForegroundColor Red
    exit 1
}
Write-Host ""
Write-Host "金鑰已建立：$KeyStore" -ForegroundColor Green
Write-Host "請現在就把這個檔案備份到安全的地方，並記下密碼。" -ForegroundColor Yellow
