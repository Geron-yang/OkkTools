[Setup]
AppId={{BFAD5809-4C24-4ECC-9554-1C0735565A04}
AppName=Okk Tools
AppVersion=1.1.3
AppPublisher=Okk Tools
AppVerName=Okk Tools 1.1.3
VersionInfoVersion=1.1.3.0
DefaultDirName={autopf}\Okk Tools
DefaultGroupName=Okk Tools
DisableProgramGroupPage=yes
DisableDirPage=no
DisableWelcomePage=no
UsePreviousAppDir=yes
UsePreviousTasks=yes
AllowUNCPath=no
PrivilegesRequired=admin
MinVersion=10.0.22000
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern
WizardSizePercent=110,110
OutputDir=..\.build
OutputBaseFilename=OkkWizard
SetupIconFile=..\OkkTools\OkkTools.ico
UninstallDisplayIcon={app}\OkkTools.exe
UninstallDisplayName=Okk Tools
Compression=lzma2/fast
SolidCompression=yes
SetupLogging=yes
CloseApplications=no
RestartApplications=no
ChangesAssociations=yes
[Languages]
Name: "zhcn"; MessagesFile: "compiler:Default.isl"
[LangOptions]
LanguageName=简体中文
LanguageID=$0804
DialogFontName=Microsoft YaHei UI
DialogFontSize=9
[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式(&D)"; GroupDescription: "快捷方式"
[Files]
Source: "..\.build\release-1.1.3\*"; DestDir: "{app}"; Excludes: "AppxManifest.xml,*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\.build\MenuIdentity.msix"; DestDir: "{app}"; Flags: ignoreversion
[Icons]
Name: "{group}\Okk Tools"; Filename: "{app}\OkkTools.exe"; WorkingDir: "{app}"
Name: "{group}\打开安装目录"; Filename: "{app}"
Name: "{group}\卸载 Okk Tools"; Filename: "{uninstallexe}"
Name: "{commondesktop}\Okk Tools"; Filename: "{app}\OkkTools.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Messages]
SetupAppTitle=安装程序
SetupWindowTitle=安装 %1
UninstallAppTitle=卸载程序
UninstallAppFullTitle=卸载 %1
NameAndVersion=%1 %2
WelcomeLabel1=欢迎使用 [name] 安装向导
WelcomeLabel2=本向导将安装 [name/ver]。%n%n你可以选择安装目录，并决定是否在桌面上创建快捷方式。已包含 .NET 8、FFmpeg 和 Windows 11 右键菜单。%n%n升级前请先关闭旧版程序。安装不会删除你的视频和个人预设。
ButtonBack=上一步(&B)
ButtonNext=下一步(&N)
ButtonInstall=安装(&I)
ButtonCancel=取消
ButtonFinish=完成(&F)
ButtonOK=确定
ButtonYes=是(&Y)
ButtonNo=否(&N)
ButtonBrowse=浏览(&B)…
ButtonWizardBrowse=浏览(&R)…
ButtonNewFolder=新建文件夹
NewFolderName=新建文件夹
BrowseDialogTitle=选择文件夹
BrowseDialogLabel=请选择安装位置，然后单击“确定”。
ClickNext=单击“下一步”继续，或单击“取消”退出。
ClickFinish=单击“完成”退出安装向导。
ExitSetupTitle=退出安装
ExitSetupMessage=尚未安装完成，确定要退出吗？
WizardSelectDir=选择安装位置
SelectDirDesc=你希望将 [name] 安装到哪里？
SelectDirLabel3=[name] 将安装到以下文件夹。
SelectDirBrowseLabel=单击“浏览”更改安装目录，再单击“下一步”。建议使用独立的 Okk Tools 文件夹。
DiskSpaceGBLabel=至少需要 [gb] GB 可用磁盘空间。
DiskSpaceMBLabel=至少需要 [mb] MB 可用磁盘空间。
DirExistsTitle=文件夹已存在
DirExists=文件夹已存在：%n%1%n%n是否继续安装到这个文件夹？
DirDoesntExistTitle=创建文件夹
DirDoesntExist=是否创建文件夹？%n%1
WizardSelectTasks=选择附加任务
SelectTasksDesc=是否需要桌面快捷方式？
SelectTasksLabel2=安装 [name] 时会自动创建开始菜单和卸载入口。请在下方选择是否添加桌面图标。
WizardReady=准备安装
ReadyLabel1=即将安装 [name]，请核对以下设置。
ReadyLabel2a=单击“安装”开始，或单击“上一步”修改。
ReadyLabel2b=单击“安装”开始。
ReadyMemoDir=安装位置：
ReadyMemoGroup=开始菜单：
ReadyMemoTasks=附加任务：
WizardPreparing=准备安装
PreparingDesc=正在为安装 [name] 做准备。
WizardInstalling=正在安装
InstallingLabel=正在安装 [name]，请稍候。
StatusCreateDirs=正在创建安装目录…
StatusExtractFiles=正在解压应用文件…
StatusCreateIcons=正在创建快捷方式…
StatusCreateRegistryEntries=正在写入安装信息…
StatusSavingUninstall=正在保存卸载信息…
StatusRunProgram=正在完成安装…
StatusRollback=正在撤销更改…
FinishedHeadingLabel=[name] 安装完成
FinishedLabel=[name] 已安装。请从开始菜单或桌面快捷方式打开程序，也可以在系统设置中找到安装目录。%n%n如需卸载，请在 Windows 的“已安装的应用”中搜索 Okk Tools，或在开始菜单中选择“卸载 Okk Tools”。
FinishedLabelNoIcons=[name] 安装完成。
ConfirmUninstall=确定卸载 %1 吗？%n%n将移除程序文件、快捷方式和右键菜单。保留视频、个人预设与命令历史。
WizardUninstalling=正在卸载
UninstallStatusLabel=正在移除 %1，请稍候。
StatusUninstalling=正在卸载 %1…
UninstalledAll=已成功卸载 %1。
UninstalledMost=%1 已卸载，部分文件仍在使用中。请关闭相关程序后检查安装目录。
[Code]

function SetEnvironmentVariable(lpName,lpValue: String): Boolean;
 external 'SetEnvironmentVariableW@kernel32.dll stdcall';
function PS(Code: String): Boolean;
var RC: Integer;
begin
  Result := Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -NonInteractive -Command "$ErrorActionPreference=''Stop''; '+Code+'"',
    '', SW_HIDE, ewWaitUntilTerminated, RC) and (RC=0);
  Log('PowerShell result: '+IntToStr(RC));
end;
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if not PS('if(Get-Process OkkTools -ErrorAction SilentlyContinue){exit 7}') then
    Result := '请先退出正在运行的 Okk Tools，再继续安装。';
end;
procedure CurStepChanged(Step: TSetupStep);
begin
  if Step=ssPostInstall then begin
    WizardForm.StatusLabel.Caption := '正在注册 Windows 11 右键菜单…';
    if not SetEnvironmentVariable('OKK_INSTALL_FOLDER',ExpandConstant('{app}')) or
       not PS('$d=$env:OKK_INSTALL_FOLDER; Add-AppxPackage -Path (Join-Path $d ''MenuIdentity.msix'') -AllowUnsigned -ExternalLocation $d; $p=Get-AppxPackage -Name Geron.OkkTools; if(!$p -or $p.Version -ne ''1.1.3.0'' -or $p.Status -ne ''Ok''){exit 3}') then
      SuppressibleMsgBox('主程序已安装，但 Windows 右键菜单注册失败。请查看安装日志。',mbError,MB_OK,IDOK);
  end;
end;
function InitializeUninstall(): Boolean;
begin
  Result := PS('if(Get-Process OkkTools -ErrorAction SilentlyContinue){exit 7}');
  if not Result then begin
    SuppressibleMsgBox('请先退出 Okk Tools，再重新卸载。',mbError,MB_OK,IDOK);
    exit;
  end;
end;
procedure CurUninstallStepChanged(Step: TUninstallStep);
begin
  if Step=usUninstall then begin
    if not PS('$p=Get-AppxPackage -Name Geron.OkkTools; if($p -and $p.PackageFullName -eq ''Geron.OkkTools_1.1.3.0_x64__3ah6c1zvqsqp2''){Remove-AppxPackage -Package $p.PackageFullName -PreserveRoamableApplicationData}') then
      SuppressibleMsgBox('未能移除右键菜单，请检查 Windows 应用包状态。',mbError,MB_OK,IDOK);
  end;
end;

