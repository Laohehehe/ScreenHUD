# ScreenHUD Windows 端（发送端）

WinUI 3 + C#（.NET 10）桌面程序：每秒采集一次系统状态与 SMTC 媒体会话，通过 TCP 长连接把 NDJSON 帧发送到界面中配置的接收端 IP/端口。

## 功能

- **每秒一帧**：CPU 总/每逻辑处理器使用率、平均频率、CPU 温度、内存用量、GPU 型号/使用率/显存/温度（含 D3D 引擎占用）、SMTC（标题/艺术家/专辑/播放状态/进度/时长/来源应用 + 256px 缩略封面）。
- **接收端可设置**：IP/主机名 + 端口（默认 9000），保存到 %LOCALAPPDATA%\ScreenHUD\settings.json，重启后保留。
- **发送控制**：开始发送 / 停止；连接状态、已发送帧数、丢弃帧数；断线约 1.5 秒自动重连。
- **实时预览**：界面每秒刷新 CPU、内存、GPU、SMTC 与封面。
- **完整桌面体验**：关闭或最小化窗口隐藏到系统托盘（左键显示，右键菜单「显示 / 退出」）；开机自启开关（登录后以托盘形态启动并自动开始发送）；退出按钮。
- **温度传感器**：使用 LibreHardwareMonitorLib 0.9.6。通常需要以管理员身份运行才能读取 CPU 温度；非管理员时其余数据照常发送，warnings 中给出提示。

## 数据协议

见仓库根目录 Protocol.md。默认端口 9000，每行一条 UTF-8 JSON（NDJSON）。

## 构建

需要 .NET 10 SDK（本机位于 此处为敏感内容,已省略）与 Inno Setup（本机位于 此处为敏感内容,已省略）。

~~~powershell
pwsh -File Windows端\build.ps1
~~~

- 发布目录：Windows端\publish\（自包含 win-x64，unpackaged WinUI 3）
- 安装包：Windows端\Installer\output\ScreenHUD-26.12.18.1-setup.exe
- 仅发布不打包：pwsh -File Windows端\build.ps1 -SkipInstaller

说明：csproj 里有 CopyXamlArtifactsToPublish 目标，发布后会把 *.xbf 与 ScreenHudSender.pri 补进 publish 目录（缺少它们发布会崩溃）。

## 运行

- 直接运行：Windows端\publish\ScreenHudSender.exe
- 开机自启或手动模拟：ScreenHudSender.exe --minimized（不显示主窗口，直接开始发送；托盘图标可用）

## 本地联调

~~~powershell
python Windows端\tools\receive_ndjson.py --port 9000 --save-covers Windows端\test-output\covers --raw Windows端\test-output\frames.ndjson
~~~~

然后在程序里把地址设为 127.0.0.1、端口 9000，点击「开始发送」。接收端会打印每帧摘要与帧间隔（dt≈1.000s）。

接收端默认只监听本机回环地址（127.0.0.1），不会触发 Windows 防火墙弹窗；如需让局域网其他设备连接，加 --host 0.0.0.0（首次会弹防火墙授权）。

## 设置与日志

- 设置：%LOCALAPPDATA%\ScreenHUD\settings.json
- 日志：%LOCALAPPDATA%\ScreenHUD\screenhud.log（隐藏到托盘时排查问题用）
- 开机自启注册表：HKCU\Software\Microsoft\Windows\CurrentVersion\Run 的 ScreenHUD 值（"exe" --minimized）
