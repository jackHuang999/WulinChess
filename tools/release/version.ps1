# 輸出本次打包的版本號：<version.txt 的前兩段>.<月日>.<時分>，例如 1.0.1209.1530。
# 前兩段在專案根目錄的 version.txt 手動維護；PC 版與 Android 版共用這套規則。
$ErrorActionPreference = 'Stop'
$file = Join-Path $PSScriptRoot '..\..\version.txt'
$prefix = (Get-Content -LiteralPath $file -Raw).Trim()
if ($prefix -notmatch '^\d{1,3}\.\d{1,3}$') { throw "version.txt 應為兩段數字（例如 1.0）：$prefix" }
"$prefix.$((Get-Date).ToString('MMdd.HHmm'))"
