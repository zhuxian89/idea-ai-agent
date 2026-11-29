#define ClientVersion GetStringFileInfo("..\..\build\windows-client\stage\LocalAIAgentClient.exe", "ProductVersion")
#define Stage "..\..\build\windows-client\stage"

[Setup]
AppId=LocalAIAgent.WindowsClient
AppName=Local AI Agent Client
AppVersion={#ClientVersion}
VersionInfoVersion={#ClientVersion}
AppPublisher=Local AI Agent
DefaultDirName={localappdata}\Programs\LocalAIAgentClient
PrivilegesRequired=lowest
SetupArchitecture=x64
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0
DisableProgramGroupPage=yes
UsePreviousAppDir=yes
SetupIconFile=..\..\windows\LocalAIAgentClient\LocalAIAgent.ico
UninstallDisplayIcon={app}\LocalAIAgentClient.exe
OutputDir=..\..\build\windows-client\dist
OutputBaseFilename=LocalAIAgentClient-{#ClientVersion}-windows-x64-setup
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
CloseApplicationsFilter=LocalAIAgentClient.exe
RestartApplications=no
ChangesAssociations=yes

[Files]
Source: "{#Stage}\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{userprograms}\Local AI Agent Client"; Filename: "{app}\LocalAIAgentClient.exe"

[Registry]
Root: HKCU; Subkey: "Software\Classes\localaiagent"; ValueType: string; ValueData: "URL:Local AI Agent"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\localaiagent"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\localaiagent\shell\open\command"; ValueType: string; ValueData: """{app}\LocalAIAgentClient.exe"" ""%1"""

[Run]
Filename: "{app}\LocalAIAgentClient.exe"; Description: "Open Local AI Agent Client"; Flags: nowait postinstall skipifsilent

[Code]
const EdgeKey = 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';

function HasRuntime(Root: Integer): Boolean;
var
  Value: String;
  Version: Int64;
begin
  Result := RegQueryStringValue(Root, EdgeKey, 'pv', Value) and StrToVersion(Value, Version) and
    (Version >= PackVersionComponents(141, 0, 3537, 50));
end;

function OfferDownload(const Name, Url: String): Boolean;
var Code: Integer;
begin
  if SuppressibleMsgBox(Name + ' is required. Open the Microsoft download page?', mbConfirmation, MB_YESNO, IDNO) = IDYES then
    ShellExec('open', Url, '', '', SW_SHOWNORMAL, ewNoWait, Code);
  Result := False;
end;

function InitializeSetup(): Boolean;
var Release: Cardinal;
begin
  if not RegQueryDWordValue(HKLM32, 'Software\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Release) or (Release < 528040) then
    Result := OfferDownload('.NET Framework 4.8', 'https://dotnet.microsoft.com/download/dotnet-framework/net48')
  else if not (HasRuntime(HKCU32) or HasRuntime(HKLM32)) then
    Result := OfferDownload('Microsoft Edge WebView2 Evergreen Runtime', 'https://developer.microsoft.com/microsoft-edge/webview2/')
  else Result := True;
end;
