# Okk Tools

<img src="OkkTools/Header.png" width="64" alt="白猫图标">

面向 Windows 11 x64 的 FFmpeg 桌面工具。把视频拖到对应的功能卡片即可开始处理，也可以用命令行模式保存常用参数。

[下载最新版安装包](https://github.com/Geron-yang/OkkTools/releases/latest) · [查看所有版本](https://github.com/Geron-yang/OkkTools/releases)

## 使用

下载 Releases 中的安装 EXE，选择安装路径和是否创建桌面快捷方式。安装需要管理员权限，当前安装包未签名。卸载时，在 Windows 设置的「应用 → 安装的应用」中搜索 Okk Tools。

- 格式转换、视频压缩、剪切、提取序列帧、音频和字幕。
- 将分开的音频和视频合成一个文件，或将图片序列合成为视频。
- 支持批量任务、命令模板、预设、深浅色主题和 Windows 右键菜单。

## 本地开发

安装 .NET 8 SDK。在 OkkTools/Media 下放置 Windows x64 版 ffmpeg.exe、ffprobe.exe 和该构建依赖的 DLL。也可从已安装的 Okk Tools 的 Media 目录复制。仓库不包含这些二进制文件。

~~~powershell
dotnet run --project OkkTools
~~~

主程序使用 C# 和 WPF。Smoke 目录包含测试工程，Shell 目录包含资源管理器菜单扩展和安装向导。

## 构建安装包

构建脚本按 Visual Studio 2022 Community（C++ 桌面开发）、Windows SDK 10.0.22621.0 和 Inno Setup 6.7.3 的路径配置。将 Inno Setup 编译工具放在 .build/inno673/tools，或按实际位置调整脚本。首次构建须先还原运行时包。

~~~powershell
$env:DOTNET_CLI_HOME = Join-Path $PWD '.build'
$env:NUGET_PACKAGES = Join-Path $PWD '.build\.nuget\packages'
dotnet restore OkkTools -r win-x64 -p:SelfContained=true -p:RuntimeFrameworkVersion=8.0.34
.\Shell\Build.ps1
.\Shell\BuildWizard.ps1
~~~

安装程序输出到 Release 文件夹。

## 第三方组件

1.1.3 通过独立进程调用 FFmpeg N-109079-g3ab11dc5bb-20221114。参见 [FFmpeg 对应版本源码](https://github.com/FFmpeg/FFmpeg/tree/3ab11dc5bb)、[构建参数](OkkTools/Media/FFmpeg-build.txt) 和 [FFmpeg 许可证](OkkTools/Media/FFmpeg-LICENSE.txt)。该许可证文件仅指 FFmpeg 组件。
