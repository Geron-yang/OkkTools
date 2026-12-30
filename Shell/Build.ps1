$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $out=Join-Path $root '.build\release-1.1.3'
    $env:DOTNET_CLI_HOME=Join-Path $root '.build'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
    New-Item -ItemType Directory -Force -Path $out | Out-Null
    & "$PSScriptRoot\Icons.ps1"
    dotnet publish OkkTools -r win-x64 --self-contained true -p:RuntimeFrameworkVersion=8.0.34 -p:NuGetAudit=false -p:RestoreSources="$root\OkkTools\Media" -c Release -o $out
    if($LASTEXITCODE){throw 'Publish failed'}
    cmd.exe /d /c 'call "C:\Program Files\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat" >nul && cl /nologo /std:c++17 /utf-8 /EHsc /O2 /MT /LD Shell\Menu.cpp /Fo.build\Menu.obj /Fe.build\OkkMenu.dll /link /DEF:Shell\Menu.def runtimeobject.lib ole32.lib shlwapi.lib'
    if($LASTEXITCODE){throw 'Shell build failed'}
    Copy-Item '.build\OkkMenu.dll','Shell\AppxManifest.xml' -Destination $out
    $packages=Join-Path $root '.build\.nuget\packages'
    Copy-Item "$packages\microsoft.netcore.app.runtime.win-x64\8.0.34\LICENSE.TXT" "$out\DotNet-LICENSE.TXT"
    Copy-Item "$packages\microsoft.netcore.app.runtime.win-x64\8.0.34\THIRD-PARTY-NOTICES.TXT" "$out\DotNet-NOTICES.TXT"
    Copy-Item "$packages\microsoft.windowsdesktop.app.runtime.win-x64\8.0.34\LICENSE" "$out\WindowsDesktop-LICENSE.txt"
} finally { Pop-Location }
