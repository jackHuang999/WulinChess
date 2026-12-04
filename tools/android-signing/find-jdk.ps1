# 找 JDK 17 以上：先看 JAVA_HOME，再看 Visual Studio 與 Android Studio 的安裝位置
function Find-Jdk {
    $candidates = @()
    if ($env:JAVA_HOME) { $candidates += $env:JAVA_HOME }
    foreach ($pattern in @(
            "${env:ProgramFiles(x86)}\Android\openjdk\jdk-*",
            "$env:ProgramFiles\Android\openjdk\jdk-*",
            "$env:ProgramFiles\Microsoft\jdk-*",
            "$env:ProgramFiles\Android\Android Studio\jbr")) {
        $candidates += @(Get-Item -Path $pattern -ErrorAction SilentlyContinue | ForEach-Object FullName)
    }
    foreach ($dir in $candidates) {
        $release = Join-Path $dir 'release'
        if ((Test-Path -LiteralPath (Join-Path $dir 'bin\keytool.exe')) -and (Test-Path -LiteralPath $release)) {
            if ((Get-Content -LiteralPath $release -Raw) -match 'JAVA_VERSION="(\d+)' -and [int]$Matches[1] -ge 17) { return $dir }
        }
    }
    throw '找不到 JDK 17 以上，請設定 JAVA_HOME。'
}
