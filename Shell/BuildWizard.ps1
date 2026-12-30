$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$src=Join-Path $root '.build\release-1.1.3'
$package=Join-Path $root '.build\identity-1.1.3'
New-Item -ItemType Directory -Path $package -Force | Out-Null
Copy-Item -Path "$src\Logo.png","$src\Small.png" -Destination $package
$xml=[IO.File]::ReadAllText((Join-Path $src 'AppxManifest.xml')).Replace('Publisher="CN=Okk Tools"','Publisher="CN=Okk Tools, OID.2.25.311729368913984317654407730594956997722=1"')
$xml=$xml.Replace('Version="1.0.0.0"','Version="1.1.3.0"').Replace('xmlns:uap5=', 'xmlns:uap10="http://schemas.microsoft.com/appx/manifest/uap/windows10/10" xmlns:uap5=').Replace('uap uap5 desktop4','uap uap5 uap10 desktop4')
$xml=$xml.Replace('</Properties>','<uap10:AllowExternalContent>true</uap10:AllowExternalContent></Properties>').Replace('EntryPoint="Windows.FullTrustApplication"','uap10:TrustLevel="mediumIL" uap10:RuntimeBehavior="win32App"').Replace('<uap:VisualElements DisplayName=', '<uap:VisualElements AppListEntry="none" DisplayName=')
$xml=$xml.Replace('</Capabilities>','<rescap:Capability Name="unvirtualizedResources"/></Capabilities>')
[IO.File]::WriteAllText((Join-Path $package 'AppxManifest.xml'),$xml)
& 'C:\Program Files (x86)\Windows Kits\10\bin\10.0.22621.0\x64\makeappx.exe' pack /o /nv /d $package /p "$root\.build\MenuIdentity.msix"
if($LASTEXITCODE){throw 'Identity package failed'}
& "$root\.build\inno673\tools\ISCC.exe" /Qp "$PSScriptRoot\Wizard.iss"
if($LASTEXITCODE){throw 'Installer compilation failed'}
$exe=Join-Path $root 'Release\OkkTools-Setup-1.1.3-x64.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ "/win32icon:$root\OkkTools\OkkTools.ico" "/win32manifest:$PSScriptRoot\SetupLauncher.manifest" "/resource:$root\.build\OkkWizard.exe,Wizard.exe" "/out:$exe" "$PSScriptRoot\SetupLauncher.cs"
if($LASTEXITCODE){throw 'Launcher compilation failed'}
(Get-FileHash $exe).Hash+'  '+[IO.Path]::GetFileName($exe) | Set-Content "$root\.build\OkkWizard.sha256" -Encoding ascii
Get-Item $exe|Select-Object FullName,Length

