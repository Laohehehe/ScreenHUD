# ScreenHUD

屏幕信息显示（ScreenHUD）：Windows 端负责采集并发送电脑状态，安卓端负责横屏全屏显示（Java 原生自绘，无 WebView）。

## 目录

| 路径 | 说明 |
| --- | --- |
| Windows端/ScreenHudSender | Windows 信息获取端（WinUI 3 + C#，.NET 10） |
| Windows端/Installer | Inno Setup 安装包脚本 |
| Windows端/tools | 本地测试接收脚本（receive_ndjson.py）、签名脚本（sign.ps1） |
| 安卓端 | 安卓信息显示端（Java 原生 Canvas 自绘；构建、部署与测试见 [安卓端/README.md](安卓端/README.md)） |
| Protocol.md | Windows 端 → 显示端的数据协议（TCP NDJSON） |

## 功能（Windows 端）

- 每秒采集一帧：CPU 总/每逻辑处理器使用率、当前平均频率（PDH 动态）、CPU 温度；内存；GPU 型号/使用率/显存/温度（含各 D3D 引擎占用）；SMTC 标题/艺术家/专辑/播放状态/进度时长/来源应用 + 64–512px（默认 128）缩略封面。
- SMTC 封面节流（26.12.19.2）：发送端按媒体缓存封面，歌词写入 artist 的每秒变化不会触发重发；`thumbnail.base64` 仅在封面 hash 变化或接收端重连后携带，其余帧为空字符串；安卓端缓存同 hash 的上一张封面，`thumbnail=null` 时清空。
- 以 TCP 长连接向界面中配置的 IP/主机名与端口（默认 9000）发送 NDJSON，一行一帧，断线约 1.5 秒自动重连。
- 媒体控制与安卓端个性化（26.12.19.3）：同一 TCP 连接接收安卓端 `{"type":"command","action":"media.previous|media.playPause|media.next"}` 并调用 SMTC；Windows 设置界面提供背景样式（流体动态默认 / 静态）与 SMTC 封面清晰度滑块（64–512px，默认 128），每帧发送 `background`，封面变化自动重发 hash/base64。
- 界面实时预览；设置持久化；关闭/最小化到系统托盘；开机自启（任务计划程序，登录后以最高权限托盘启动并自动开始发送）；程序以管理员权限启动（UAC）。
- 温度与 GPU 传感器来自 LibreHardwareMonitor；程序以管理员权限启动，CPU 温度可直接读取，读取失败时 warnings 中提示。

## 构建与打包

~~~powershell
pwsh -File Windows端\build.ps1
~~~

依赖：.NET 10 SDK（本机 此处为敏感内容,已省略，或 PATH 中的 dotnet）与 Inno Setup（本机 此处为敏感内容,已省略）。

签名：构建脚本复用此处为敏感内容,已省略 此处为敏感内容,已省略 CP 项目的既有自签名证书（叶证书 CN=此处为敏感内容,已省略，签发者 CN=此处为敏感内容,已省略），自动为程序 exe 与安装包签名；PFX、证书与口令均不入库（详见 Windows端/README.md）。

产物：
- Windows端\publish\（自包含运行目录）
- Windows端\Installer\output\ScreenHUD-26.12.19.3-setup.exe

## 安卓端（信息显示端）

- 原生 Java（Android 11 / API 30），横屏锁定 2340×1080，全屏沉浸无边框，打开期间常亮（`FLAG_KEEP_SCREEN_ON`）；仅监听 TCP 9000 接收 [Protocol.md](Protocol.md) 数据。
- 显示主机名/时钟（含秒）/日期、CPU 总与每核使用率/动态频率/温度、内存、GPU 使用率/温度/显存、SMTC 封面/标题/艺术家/专辑/进度/播放状态；封面按 hash 缓存，收到空 base64 时沿用上一张；断线保留末帧并冻结进度，超过 10 秒无帧回到“等待电脑连接”页并继续监听。
- 媒体控件/动效：SMTC 卡片标题栏右侧的 上一首 / 播放·暂停 / 下一首 卡片风格图标（不覆盖封面；状态由图标表达），点按经同一 TCP 连接向 Windows 回传 `{"type":"command","action":"media.previous|media.playPause|media.next"}`；播放中封面呼吸（缩放 + 柔光/描边）；默认流体动态背景，Windows 端通过 telemetry 顶层 `background`（fluid/static）切换。
- 构建无需 Gradle/Android Studio：`pwsh -File 安卓端\build.ps1`（JDK + Android SDK platform android-30 + build-tools 35.0.0）；
  安装并启动：`pwsh -File 安卓端\deploy.ps1`（默认 adb 序列号 `192.168.31.10:42000`）。
- 产物：`安卓端\dist\ScreenHUD-android.apk`（约 0.1 MB，minSdk/targetSdk 30）。

## 本地验证

~~~powershell
python Windows端\tools\receive_ndjson.py --port 9000 --save-covers Windows端\test-output\covers --raw Windows端\test-output\frames.ndjson
~~~

然后在程序里把地址设为 127.0.0.1、端口 9000，点击「开始发送」。

详细字段说明见 [Protocol.md](Protocol.md)，Windows 端使用说明见 [Windows端/README.md](Windows端/README.md)。
