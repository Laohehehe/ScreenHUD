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

## 验证记录（2026-12-18，本机 Windows 11）

已实测通过：

- Release 构建 0 警告 0 错误；`build.ps1` 的 publish（自包含 win-x64，376 个文件）与 Inno Setup 编译（43 秒，生成 70.03 MB 安装包）成功。
- 开发输出与 publish 输出均可启动；界面切到「开始发送」后，接收端以 999–1001 ms 的间隔收到每帧约 37 KB 的 NDJSON；CPU 16 逻辑处理器、GPU 引擎/显存/温度、内存、SMTC 中文元数据与 256×256 JPEG 封面字段均正确。
- 设置保存（host 改为 localhost 再改回 127.0.0.1）写入 settings.json，重启后界面自动载入；127.0.0.1 连接约 25 ms，首帧不丢。
- 停止按钮；停掉接收端后显示「正在重连…」，重启接收端约 2 秒后自动重连并恢复发送（断线期间帧计入丢弃数）。
- 最小化按钮、右上角关闭按钮都会隐藏窗口到托盘：进程存活、日志记录、隐藏后仍持续向接收端发送（约 1 Hz）。
- 开机自启开关：勾选后 HKCU Run 写入 "exe" --minimized，取消后删除；--minimized 启动时无主窗口、托盘图标创建成功、自动连接并发送。
- 底部「退出程序」按钮：停止发送并退出进程；退出后再次启动，界面显示「未开始」。

未自动化验证（如实说明）：

- 托盘图标左键恢复主窗口、右键菜单「显示 / 退出」的实际点击：本机自动化环境的任务栏不可见且 Windows computer-use MCP 关闭，无法点击；代码使用与 HeartRateMonitor 相同的 H.NotifyIcon.WinUI 2.4.1 + ContextMenuMode=SecondWindow + Click 模式，图标创建已由日志确认。
- 安装包未实际安装到系统（只验证了编译与产物信息）；静默安装/卸载流程未运行。
- 非管理员运行时的 CPU 温度缺失提示未单独验证（测试进程本身有管理员权限）。
