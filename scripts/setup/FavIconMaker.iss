; Inno Setup 脚本：FavIcon 图标制作工具
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef StageDir
  #define StageDir "..\..\FavIconMaker\obj\packaging\stage"
#endif
#ifndef OutputDir
  #define OutputDir "..\..\publish"
#endif

[Setup]
AppId={{6F3D2B84-7C1E-4A39-8B52-0E4D9A61C7F3}
AppName=FavIcon 图标制作工具
AppVersion={#AppVersion}
AppPublisher=Html2Base64
DefaultDirName={autopf}\FavIconMaker
DefaultGroupName=Html2Base64
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir={#OutputDir}
OutputBaseFilename=FavIconMaker_Setup_V{#AppVersion}
SetupIconFile=..\..\FavIconMaker\favicon.ico
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\FavIconMaker.exe
VersionInfoVersion={#AppVersion}.0
VersionInfoProductName=FavIcon 图标制作工具
VersionInfoDescription=FavIcon 图标制作工具安装程序

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加任务:"; Flags: unchecked

[Files]
Source: "{#StageDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\..\FavIconMaker\favicon.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\FavIcon 图标制作工具"; Filename: "{app}\FavIconMaker.exe"; IconFilename: "{app}\favicon.ico"
Name: "{autodesktop}\FavIcon 图标制作工具"; Filename: "{app}\FavIconMaker.exe"; IconFilename: "{app}\favicon.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\FavIconMaker.exe"; Description: "启动 FavIcon 图标制作工具"; Flags: nowait postinstall skipifsilent
