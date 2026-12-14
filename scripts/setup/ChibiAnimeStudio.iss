; Inno Setup 脚本：ChibiAnimeStudio Q版动漫视频制作工坊
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef StageDir
  #define StageDir "..\..\ChibiAnimeStudio\obj\packaging\stage"
#endif
#ifndef OutputDir
  #define OutputDir "..\..\publish"
#endif

[Setup]
AppId={{7C4F1E92-58D3-4B76-9A2F-3E61D8B45C08}
AppName=ChibiAnimeStudio Q版动漫视频制作工坊
AppVersion={#AppVersion}
AppPublisher=Html2Base64
DefaultDirName={autopf}\ChibiAnimeStudio
DefaultGroupName=Html2Base64
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir={#OutputDir}
OutputBaseFilename=ChibiAnimeStudio_Setup_V{#AppVersion}
SetupIconFile=..\..\ChibiAnimeStudio\favicon.ico
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\ChibiAnimeStudio.exe
VersionInfoVersion={#AppVersion}.0
VersionInfoProductName=ChibiAnimeStudio Q版动漫视频制作工坊
VersionInfoDescription=ChibiAnimeStudio Q版动漫视频制作工坊安装程序

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加任务:"; Flags: unchecked

[Files]
Source: "{#StageDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\..\ChibiAnimeStudio\favicon.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\ChibiAnimeStudio Q版动漫视频制作工坊"; Filename: "{app}\ChibiAnimeStudio.exe"; IconFilename: "{app}\favicon.ico"
Name: "{autodesktop}\ChibiAnimeStudio Q版动漫视频制作工坊"; Filename: "{app}\ChibiAnimeStudio.exe"; IconFilename: "{app}\favicon.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\ChibiAnimeStudio.exe"; Description: "启动 ChibiAnimeStudio"; Flags: nowait postinstall skipifsilent
