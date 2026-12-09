; Inno Setup 脚本：CHM 文档生成器
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef StageDir
  #define StageDir "..\..\ChmGenerator\obj\packaging\stage"
#endif
#ifndef OutputDir
  #define OutputDir "..\..\publish"
#endif

[Setup]
AppId={{8C6E5F0A-3B1D-4A52-9F1A-7D2B5C4E9A11}
AppName=CHM 文档生成器
AppVersion={#AppVersion}
AppPublisher=Html2Base64
DefaultDirName={autopf}\ChmGenerator
DefaultGroupName=Html2Base64
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir={#OutputDir}
OutputBaseFilename=ChmGenerator_Setup_V{#AppVersion}
SetupIconFile=..\..\ChmGenerator\favicon.ico
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\ChmGenerator.exe
VersionInfoVersion={#AppVersion}.0
VersionInfoProductName=CHM 文档生成器
VersionInfoDescription=CHM 文档生成器安装程序

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加任务:"; Flags: unchecked

[Files]
Source: "{#StageDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\..\ChmGenerator\favicon.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\CHM 文档生成器"; Filename: "{app}\ChmGenerator.exe"; IconFilename: "{app}\favicon.ico"
Name: "{autodesktop}\CHM 文档生成器"; Filename: "{app}\ChmGenerator.exe"; IconFilename: "{app}\favicon.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\ChmGenerator.exe"; Description: "启动 CHM 文档生成器"; Flags: nowait postinstall skipifsilent
