# ScreenHUD

屏幕信息显示（ScreenHUD）：Windows 端负责采集并发送电脑状态，安卓端负责显示（待定）。

## 目录

| 路径 | 说明 |
| --- | --- |
| Windows端/ScreenHudSender | Windows 信息获取端（WinUI 3 + C#，.NET 10） |
| Windows端/Installer | Inno Setup 安装包脚本 |
| Windows端/tools | 本地测试接收脚本（Python 3，仅标准库） |
| 安卓端 | 安卓信息显示端（待定） |
| Protocol.md | Windows 端 → 显示端的数据协议（TCP NDJSON） |

## 功能（Windows 端）

- 每秒采集一帧：CPU 总/每逻辑处理器使用率、平均频率、CPU 温度；内存；GPU 型号/使用率/显存/温度（含各 D3D 引擎占用）；SMTC 标题/艺术家/专辑/播放状态/进度时长/来源应用 + 256px 缩略封面。
- 以 TCP 长连接向界面中配置的 IP/主机名与端口（默认 9000）发送 NDJSON，一行一帧，断线约 1.5 秒自动重连。
- 界面实时预览；设置持久化；关闭/最小化到系统托盘；开机自启（登录后以托盘形态启动并自动开始发送）。
- 温度与 GPU 传感器来自 LibreHardwareMonitor：通常需以管理员身份运行才能读取 CPU 温度；非管理员时其余数据正常发送，warnings 中提示。

## 构建与打包

~~~powershell
pwsh -File Windows端\build.ps1
~~~

依赖：.NET 10 SDK（本机 此处为敏感内容,已省略，或 PATH 中的 dotnet）与 Inno Setup（本机 此处为敏感内容,已省略）。

产物：
- Windows端\publish\（自包含运行目录）
- Windows端\Installer\output\ScreenHUD-26.12.18.1-setup.exe

## 本地验证

~~~powershell
python Windows端\tools\receive_ndjson.py --port 9000 --save-covers Windows端\test-output\covers --raw Windows端\test-output\frames.ndjson
~~~

然后在程序里把地址设为 127.0.0.1、端口 9000，点击「开始发送」。

详细字段说明见 [Protocol.md](Protocol.md)，Windows 端使用说明见 [Windows端/README.md](Windows端/README.md)。
