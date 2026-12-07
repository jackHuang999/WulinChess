; 棋盤論劍闖江湖 電腦版安裝包（Inno Setup 6）
; 編譯：installer\build-installer.bat [版本號]（需先執行專案根目錄的 build.bat 產生 publish\）
; 版本號可用 /DMyAppVersion=1.2.3 傳入；省略時用下面的預設值。

#ifndef MyAppVersion
  #define MyAppVersion "1.0.1"
#endif
#define MyAppName "棋盤論劍闖江湖"
#define MyAppExe "WulinChess.Api.exe"
#define PublishDir "..\publish"

[Setup]
; AppId 固定不變，之後的新版才會被視為同一個程式、直接覆蓋升級
AppId={{6D1B7C58-3F0E-4F5B-9B6E-2C7B9A41E5D3}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=WulinChess
DefaultDirName={autopf}\WulinChess
DefaultGroupName={#MyAppName}
UninstallDisplayIcon={app}\WulinChess.ico
SetupIconFile=WulinChess.ico
OutputDir=output
OutputBaseFilename=WulinChess-Setup-v{#MyAppVersion}
Compression=lzma2/max
SolidCompression=yes
; 只裝 64 位元 Windows（程式以 win-x64 打包）
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; 預設只裝給目前使用者（不需系統管理員）；安裝時可選「為所有使用者安裝」
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
WizardStyle=modern
DisableProgramGroupPage=yes

[Languages]
Name: "chinesetraditional"; MessagesFile: "compiler:Languages\ChineseTraditional.isl"

[Tasks]
Name: "desktopicon"; Description: "在桌面建立捷徑"; GroupDescription: "額外工作："
Name: "firewall"; Description: "允許區域網路的手機／其他電腦連線（加入 Windows 防火牆規則）"; GroupDescription: "額外工作："; Check: IsAdminInstallMode

[Files]
Source: "{#PublishDir}\{#MyAppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PublishDir}\aspnetcorev2_inprocess.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PublishDir}\appsettings.json"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PublishDir}\Content\*"; DestDir: "{app}\Content"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#PublishDir}\wwwroot\*"; DestDir: "{app}\wwwroot"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "start-game.bat"; DestDir: "{app}"; Flags: ignoreversion
Source: "WulinChess.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\start-game.bat"; WorkingDir: "{app}"; IconFilename: "{app}\WulinChess.ico"
Name: "{group}\解除安裝 {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\start-game.bat"; WorkingDir: "{app}"; IconFilename: "{app}\WulinChess.ico"; Tasks: desktopicon

[Run]
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""{#MyAppName}"" dir=in action=allow program=""{app}\{#MyAppExe}"" enable=yes profile=private,domain"; Flags: runhidden; Tasks: firewall
Filename: "{app}\start-game.bat"; Description: "立即開始遊戲"; WorkingDir: "{app}"; Flags: postinstall nowait skipifsilent shellexec

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/f /im {#MyAppExe}"; Flags: runhidden; RunOnceId: "StopServer"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""{#MyAppName}"""; Flags: runhidden; RunOnceId: "DeleteFirewallRule"

[Code]
// 安裝／升級前先關掉執行中的伺服器，否則 exe 被占用、無法覆蓋
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/f /im {#MyAppExe}', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Result := '';
end;
