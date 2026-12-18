; ============================================================================
; ScreenHUD Windows 端 —— Inno Setup 安装包脚本
;
; 版本号规则：跟随发布日期（本次 26.12.19.2）
;
; 编译（发布目录必须显式传入）：
;   ISCC.exe /DPublishDir="D:\path\to\publish" ScreenHUD.iss
;
; 产物：Installer\output\ScreenHUD-<版本>-setup.exe
; ============================================================================

#define MyAppName "ScreenHUD 发送端"
#define MyAppVersion "26.12.19.2"
#define MyAppPublisher "此处为敏感内容,已省略"
#define MyAppExeName "ScreenHudSender.exe"
#define MyAppUrl "https://github.com/Laohehehe/ScreenHUD"

; 发布产物目录，由命令行 /DPublishDir 传入（build.ps1 会传）
#ifndef PublishDir
  #error 请在命令行指定发布目录，例如：ISCC.exe /DPublishDir="D:\...\publish" ScreenHUD.iss
#endif

[Setup]
; AppId 一经确定不要修改，否则升级会变成并存安装
AppId={{B8E7F6A1-3C42-4D5E-9F10-7A2B6C9D4E81}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppUrl}
AppSupportURL={#MyAppUrl}
AppUpdatesURL={#MyAppUrl}/releases
DefaultDirName={autopf}\ScreenHUD
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=output
OutputBaseFilename=ScreenHUD-{#MyAppVersion}-setup
SetupIconFile=..\ScreenHudSender\Assets\AppIcon.ico
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName} {#MyAppVersion}
VersionInfoVersion={#MyAppVersion}

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\卸载 {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent
