; MeteorFlash Inno Setup 6 安装脚本（按用户安装，免管理员权限）
; 由 tools\build-installer.ps1 调用，也可直接用 ISCC 编译：
;   ISCC.exe /dMyAppVersion=1.1.2 /dMyAppVersion4=1.1.2.0 installer.iss
; 安装范围：当前用户（%LOCALAPPDATA%\Programs\MeteorFlash），
; 控制面板「程序和功能」中显示卸载项（写入 HKCU Uninstall），卸载时自动清理。

#ifndef MyAppVersion
  #define MyAppVersion "1.1.2"
#endif
#ifndef MyAppVersion4
  #define MyAppVersion4 "1.1.2.0"
#endif
#ifndef StageDir
  #define StageDir "..\publish\MeteorFlash-win-x64"
#endif

#define MyAppName "MeteorFlash"
#define MyAppPublisher "MeteorFlash"
#define MyAppExeName "MeteorFlash.exe"

[Setup]
; AppId 固定不变，后续升级安装可复用同一卸载项
AppId={{31D6FE91-21AC-4F72-AECD-C62DA9E119D6}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
VersionInfoVersion={#MyAppVersion4}
VersionInfoProductName={#MyAppName}
VersionInfoProductTextVersion={#MyAppVersion}
VersionInfoDescription={#MyAppName} Installer
DefaultDirName={localappdata}\Programs\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
#ifdef Lite
OutputBaseFilename={#MyAppName}-Setup-{#MyAppVersion}-lite
#else
OutputBaseFilename={#MyAppName}-Setup-{#MyAppVersion}
#endif
SetupIconFile=..\src\MeteorFlash.App\Assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
LicenseFile=..\LICENSE
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
; 主程序单实例互斥量；安装/覆盖时若正在运行会提示先退出
AppMutex=MeteorFlash.SingleInstance

[Languages]
; 安装向导只提供中文与英文
#ifdef HasChinese
Name: "chs"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
#endif
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#StageDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
; 程序内「开机自启」写的 Run 值：不在安装时写入，卸载时一并清掉，避免残留指向已删除的 exe
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "MeteorFlash"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "PotMeteor"; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: dirifempty; Name: "{app}"
