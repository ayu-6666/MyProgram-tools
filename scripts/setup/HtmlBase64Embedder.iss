; Inno Setup 脚本：HTML Base64 嵌入工具
#ifndef AppVersion
  #define AppVersion "1.1.0"
#endif
#ifndef StageDir
  #define StageDir "..\..\HtmlBase64Embedder\obj\packaging\stage"
#endif
#ifndef OutputDir
  #define OutputDir "..\..\publish"
#endif

[Setup]
AppId={{2D7B9C3E-6A4F-4E61-B8C2-1F5A9D0E7B22}
AppName=HTML Base64 嵌入工具
AppVersion={#AppVersion}
AppPublisher=Html2Base64
DefaultDirName={autopf}\HtmlBase64Embedder
DefaultGroupName=Html2Base64
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir={#OutputDir}
OutputBaseFilename=HtmlBase64Embedder_Setup_V{#AppVersion}
SetupIconFile=..\..\HtmlBase64Embedder\favicon.ico
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\HtmlBase64Embedder.exe
VersionInfoVersion={#AppVersion}.0
VersionInfoProductName=HTML Base64 嵌入工具
VersionInfoDescription=HTML Base64 嵌入工具安装程序

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加任务:"; Flags: unchecked

[Files]
Source: "{#StageDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\..\HtmlBase64Embedder\favicon.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\HTML Base64 嵌入工具"; Filename: "{app}\HtmlBase64Embedder.exe"; IconFilename: "{app}\favicon.ico"
Name: "{autodesktop}\HTML Base64 嵌入工具"; Filename: "{app}\HtmlBase64Embedder.exe"; IconFilename: "{app}\favicon.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\HtmlBase64Embedder.exe"; Description: "启动 HTML Base64 嵌入工具"; Flags: nowait postinstall skipifsilent
