# M110 语音桥

Windows x64 托盘程序，将讯飞 M110 鼠标的语音键和拾音功能接入微信输入法。当前版本 **1.1.0**。本项目为非官方适配工具。

按住鼠标语音键时，程序通过 USB 接收器启动拾音，使用本机组件解码为 16 kHz 单声道 PCM，经 VB-CABLE 送入微信输入法。程序模拟右 Ctrl 触发听写，松开后结束。桥接程序不保存录音，语音识别由微信输入法处理。

## 从源码构建

在 Windows x64 上安装 .NET Framework 4.8，将源码解压到本地，在项目目录打开 PowerShell，执行以下命令。

~~~powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /platform:x64 /target:winexe /win32icon:mic.ico /out:M110VoiceBridge.exe *.cs
~~~

## 首次使用

1. 插入 M110 USB 接收器。已测试 Windows 11 x64 和 M110 固件 1.0.0.8，未测试蓝牙。
2. 安装 [微信输入法](https://wetype.weixin.qq.com/) 和 [VB-CABLE](https://vb-audio.com/Cable/)，按驱动厂商说明重启。
3. 从[讯飞官网](https://mouse.iflytek.com/#/download)获取有权使用的 Assistant5_5.1.2.9_x64-setup.exe。无需执行该安装包。将其放在语音桥旁边，运行编译出的 M110VoiceBridge.exe，按提示导入组件。其他版本会因校验失败停止导入。
4. 微信输入法的语音输入设置中，麦克风选 **CABLE Output**，按住说话设为 **右 Ctrl**，启用全局快捷键。若讯飞助手已运行，请从托盘退出它。
5. 先在记事本中按住语音键，出现听写浮窗后再说话。一次最多 90 秒。

安装会设置当前用户登录自启，备份并替换匹配的讯飞助手启动项。可右击绿色麦克风图标暂停、退出或关闭自启。在 Windows 已安装的应用中卸载。详细步骤及驱动排查见[安装与使用](安装与使用.txt)。

## 组件和授权

M110VoiceBridge.cs 为桥接程序，mic.ico 为托盘图标。其余 C# 文件来自 Igor Pavlov 的 [LZMA SDK 26.06](https://www.7-zip.org/sdk.html) 公有领域解压代码。

仓库未附带讯飞组件、录音、抓包、驱动安装包或任何账户数据。免装助手仍需本地解码库。部署前请核对各软件授权，包括 [VB-Audio 企业授权](https://vb-audio.com/Services/licensing.htm)。请勿将第三方专有组件提交到此仓库。

## 自动打包

在 Windows 上运行 `./build.ps1`，即可在 `bin` 目录得到带版本号的 ZIP。包内包含主程序、使用说明和 SHA-256 校验文件。

在 GitHub 的 Actions 页面选择 Windows x64 package，点击 Run workflow 可手动构建。推送与程序集版本匹配的标签（如 v1.1.0）也会触发构建。普通 main 分支推送不会触发发布。构建产物保留 14 天，仅对有权访问仓库的人可见。
