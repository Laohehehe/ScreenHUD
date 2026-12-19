# ScreenHUD Windows 端（发送端）

WinUI 3 + C#（.NET 10）桌面程序：每秒采集一次系统状态与 SMTC 媒体会话，通过 TCP 长连接把 NDJSON 帧发送到界面中配置的接收端 IP/端口。

## 功能

- **每秒一帧**：CPU 总/每逻辑处理器使用率、当前平均频率（PDH「% Processor Performance」× 标称频率，随负载变化）、CPU 温度、内存用量、GPU 型号/使用率/显存/温度（含 D3D 引擎占用）、SMTC（标题/艺术家/专辑/播放状态/进度/时长/来源应用 + 64–512px（默认 128）缩略封面）。封面按媒体缓存，歌词每秒写入 artist 不会触发重编码/重发；`thumbnail.base64` 仅在封面 hash 变化或接收端重连后的首帧携带。
- **接收端可设置**：IP/主机名 + 端口（默认 9000），保存到 %LOCALAPPDATA%\ScreenHUD\settings.json，重启后保留。
- **发送控制**：开始发送 / 停止；连接状态、已发送帧数、丢弃帧数；断线约 1.5 秒自动重连。
- **媒体控制**：同一 TCP 长连接上读取接收端回传的命令行 `{"type":"command","action":"media.previous|media.playPause|media.next"}`，调用 SMTC 的上一首/播放暂停/下一首；无回执，状态由 telemetry 的 `smtc.playbackStatus` 反馈。
- **安卓端个性化**：界面「安卓端个性化」卡片提供背景样式（流体动态默认 / 静态）与 SMTC 封面清晰度滑块（64–512px，默认 128px，步进 16）；更改立即生效并自动保存。`background` 随每帧发送；封面清晰度改变发送缩略图最长边，尺寸变化触发新 hash 与 base64 重发。
- **实时预览**：界面每秒刷新 CPU、内存、GPU、SMTC 与封面。
- **完整桌面体验**：关闭或最小化窗口隐藏到系统托盘（左键显示，右键菜单「显示 / 退出」）；开机自启开关（登录后以托盘形态启动并自动开始发送）；退出按钮。
- **管理员权限**：程序清单声明 requireAdministrator，启动时由 Windows 弹出 UAC；无需再手动「以管理员身份运行」。开机自启改用任务计划程序（任务名 ScreenHUD，登录触发 + 最高权限），登录时不会因提权弹 UAC；旧版 HKCU Run 自启值会在启动/切换开关时自动迁移并清理。
- **温度传感器**：使用 LibreHardwareMonitorLib 0.9.6；以管理员权限运行时可直接读取 CPU 温度；读取失败时对应字段为 null，并在 warnings 中提示。

## 数据协议

见仓库根目录 Protocol.md。默认端口 9000，每行一条 UTF-8 JSON（NDJSON）；协议还包含接收端回传媒体控制命令、顶层 `background` 与封面清晰度说明。

## 构建

需要 .NET 10 SDK（本机位于 此处为敏感内容,已省略）与 Inno Setup（本机位于 此处为敏感内容,已省略）。

~~~powershell
pwsh -File Windows端\build.ps1
~~~

- 发布目录：Windows端\publish\（自包含 win-x64，unpackaged WinUI 3）
- 安装包：Windows端\Installer\output\ScreenHUD-26.12.19.3-setup.exe
- 仅发布不打包：pwsh -File Windows端\build.ps1 -SkipInstaller
- 跳过签名（仅开发调试）：pwsh -File Windows端\build.ps1 -SkipSigning

说明：csproj 里有 CopyXamlArtifactsToPublish 目标，发布后会把 *.xbf 与 ScreenHudSender.pri 补进 publish 目录（缺少它们发布会崩溃）。

## 代码签名

- build.ps1 默认执行签名：publish 后签 publish\ScreenHudSender.exe，Inno Setup 编译后再用 tools\sign.ps1 签安装包。
- 复用此处为敏感内容,已省略 此处为敏感内容,已省略 的既有自签名证书：叶证书 CN=此处为敏感内容,已省略（签发者 CN=此处为敏感内容,已省略），不把 PFX / 口令复制进本仓库。
- 口令查找顺序：-PfxPass → 环境变量 SCREENHUD_PFX_PASS → 此处为敏感内容,已省略 → Windows端\build.local.props 的 <ScreenHUDPfxPass> → 此处为敏感内容,已省略 build.local.props 的 <此处为敏感内容,已省略>。
- sign.ps1 会把 CA 装进当前用户 Root / TrustedPublisher；若以管理员运行（本机通常如此），还会装进本机 Root / TrustedPublisher，使 UAC 显示发布者。签名用 SHA-256 + DigiCert 时间戳（失败回退无时间戳），随后 Get-AuthenticodeSignature 必须为 Valid，否则构建失败。
- 自签名只对装过该证书的机器有效；安装时生成的卸载程序 unins000.exe 不在签名范围内。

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
- 开机自启：任务计划程序中的 ScreenHUD 任务（登录触发，最高权限，运行 "<exe>" --minimized）；旧版 HKCU Run 值会自动迁移/清理。
- 安装新版或移动 exe 后：任务计划里的路径不会自动更新，在程序里把「开机自启」关掉再打开一次即可指向当前 exe。

## 验证记录（2026-12-19，26.12.19.3，本机 Windows 11）

- 新增功能：Windows 端在同一 TCP 连接上读取接收端回传的 `media.previous` / `media.playPause` / `media.next` 命令并调用 SMTC 执行；设置界面新增「安卓端个性化」卡片（背景样式：流体动态默认 / 静态；SMTC 封面清晰度滑块 64–512px，默认 128px，步进 16，JPEG 质量保持 0.85）；`background` 与设置保存于 settings.json，随每帧发送；缩略图最长边上限进入缓存键，改变后下一帧即重新编码并以新 hash 重发 base64。
- 构建：`pwsh -File Windows端/build.ps1` 成功；`publish\ScreenHudSender.exe` 与 `ScreenHUD-26.12.19.3-setup.exe` 的 Authenticode 均为 Valid（CN=此处为敏感内容,已省略）；安装包 73,443,616 B；csproj/iss 版本 26.12.19.3。
- UI/帧实测（publish 实例 + 临时 host `127.0.0.1:9001` + 本机接收端，UIA 操作）：初始帧 `background=fluid`、thumbnail 128×128、lyrics artist 每秒变化而封面仅首帧带 base64；UIA 选「静态」后帧变为 `background=static`，日志与 settings.json 确认；滑块 128→512 后标签与 Slider=512，封面变为 512×512、hash 由 A3B44EFD3EB096BE 变为 E41819416B595DB6，首帧 base64=83196 字符，后续为空；设置自动保存。
- 媒体命令实测（接收端按帧号回传）：`media.playPause` 两次使 status `Playing→Paused→Playing`；`media.next` 切到下一首（标题/封面/hash 变化）；`media.previous` 切回原曲（标题/封面恢复）；日志均记「媒体控制已执行」。原始帧与截图保存在 `Windows端/test-output/android-personalization/`（未跟踪）。
- 部署：`此处为敏感内容,已省略` 用新 publish 覆盖更新；安装/发布 exe 均为 26.12.19.3 且 Valid；已按 `--minimized` 启动并连接 `192.168.31.10:9000`；settings.json 为 host 192.168.31.10 / port 9000 / background fluid / coverClarityPx 128。测试期间临时设置的 `127.0.0.1:9001` / static / 512 已还原。
- 真机联调（安卓 APK 1.1.0，安卓会话实测）：媒体控件 播放/暂停（12:21:38 手机暂停）、恢复（12:21:42）、下一首（12:21:45 手机切到「マイライフ」）、上一首（12:21:49 回到「Inferno<MODv>」）均与 Windows 日志一致；background 切 static 后手机空白背景 1.2 秒像素变化为 0（fluid 时 68,879px）；fluid 时 2.5 秒间隔 mean_abs 1.4、30 秒 mean_abs 3.6（123,024 像素 >1），已确认缓慢流动；封面清晰度 128→512 时同封面中心 crop 边缘强度 std 23.1→47.8–48.6（约 2 倍），确认 512px 生效；最终设置恢复 fluid+128。截图与原始帧在 `Windows端/test-output/android-personalization/`（未跟踪）。
- 未验证：未重新运行安装包图形安装流程（直接覆盖安装目录）；Windows 界面实时预览本轮未单独目视确认（预览仍使用完整封面对象）。

## 历史验证记录（2026-12-19，26.12.19.2，本机 Windows 11）

- 封面节流：`SmtcMonitor` 的封面缓存键移除 `artist`（此处为敏感内容,已省略 把歌词实时写入 artist），并加入 `TrackNumber`；`TelemetryService` 只在封面 hash 变化或接收端重连后的首帧发送 `base64`，其余帧保留 `thumbnail` 的 mime/宽高/hash 但 `base64=""`。预览仍使用完整封面。
- 实测（publish 实例连接本机 127.0.0.1:9001 临时接收端，媒体为 此处为敏感内容,已省略 的歌词 artist）：run1 连续 16 帧，`artist` 在三句歌词间变化（「かき混ぜるみたいに」→「飛ぶ鳥の鳴き声聞こえてた」→「汗ばんだ T シャツ」→「真ん中をつまんで」），`title`/`album`/封面 hash（C3F86772897CE310）不变；仅 seq=1 的 base64=8432 字符，其余 15 帧为空；带封面帧 9455 B，无封面帧约 1027–1033 B。run2（停掉并重启接收端触发重连）：seq 从 16 跳到 20（重连期间 3 帧丢弃），首帧再次带 base64=8432，后续 7 帧为空。原始帧保存在 `Windows端/test-output/cover-throttle/`（未跟踪）。
- 构建：`pwsh -File Windows端/build.ps1` 成功；`publish\ScreenHudSender.exe` 与 `ScreenHUD-26.12.19.2-setup.exe` 的 Authenticode 均为 Valid（CN=此处为敏感内容,已省略）；安装包 73,447,968 B。
- 部署：`此处为敏感内容,已省略` 用新 publish 文件覆盖更新，安装副本与发布副本 exe 均为 26.12.19.2；已按 `--minimized` 启动并连接 `192.168.31.10:9000`。测试期间临时将 `%LOCALAPPDATA%\ScreenHUD\settings.json` 指向 `127.0.0.1:9001`，已还原为 `192.168.31.10:9000`。
- 与安卓端（新版 APK）联调：真机实时显示歌词 artist（每秒变化）与封面；回放首帧带封面 + 后续 30 帧 `base64=""` 时封面保持，显示 `thumbnail=null` 帧时封面清空，恢复实时连接后封面重新出现（详见安卓端/README.md）。
- 自然切歌实测：播放中的《青い春と西の空》结束后切到《ソラゴト》，真机标题/专辑/进度更新、封面变为新曲目图片；期间未重连（日志无新连接记录），证明在线路保持连接时，新封面 hash 触发了 `base64` 重新下发并由安卓端重新解码。相关截图存于 `Windows端/test-output/cover-throttle/`（未跟踪）。
- 未验证：未重新运行安装包安装流程（直接覆盖安装目录）；旧版 ScreenHUD-26.12.19.1-setup.exe 仍保留在 Installer\output。

## 历史验证记录（2026-12-19，26.12.19.1，本机 Windows 11）

- 修复 CPU 频率恒为 2.25 GHz：`CpuMonitor` 改用 PDH 英文计数器 `\Processor Information(_Total)\% Processor Performance` × `\Processor Information(_Total)\Processor Frequency` ÷ 100（标称 2250 MHz × ~150% ≈ 3.3–3.4 GHz）；PDH 失败时回退旧的 CallNtPowerInformation 平均值，CpuMonitor/TelemetryCollector 实现了 IDisposable 释放查询句柄。
- 频率实测：新版发送端连本机临时接收端（端口 9001）11 帧，`frequencyMhz` = 3186/3251/3316/3326/3327/3332/3339/3349/3381/3405/3423（11 个不同值，旧版恒为 2250）；`warnings` 全为 0；带封面的单帧约 9.7 KB。
- SMTC 缩略图 `ThumbnailMaxSize` 256 → 128：临时接收端 11 帧 thumbnail 均为 128×128（保存的 JPEG 亦为 128×128）。
- 构建：`pwsh -File Windows端\build.ps1` 成功；publish\ScreenHudSender.exe 与 ScreenHUD-26.12.19.1-setup.exe 的 Authenticode 均为 Valid（CN=此处为敏感内容,已省略）；安装包 73,448,808 B。
- 安装目录 `此处为敏感内容,已省略` 用新 publish 文件覆盖更新，安装副本与发布副本 exe 均为 26.12.19.1；用 `--minimized` 启动后自动连接 192.168.31.10:9000 发送。
- 与安卓端真实联调（安卓端 2026-12-19 版）：真机显示 3.35 GHz → 3.32 GHz（随帧变化）、时钟含秒、左下角无接收地址；停止 Windows 发送端超过 10 秒后安卓回到“等待电脑连接”，重新启动发送端后自动恢复仪表盘。
- 本轮未重新运行安装包安装流程（已直接更新安装目录）；旧版 ScreenHUD-26.12.18.2-setup.exe 仍保留在 Installer\output。

## 历史验证记录（2026-12-18，26.12.18.2，本机 Windows 11）

已实测通过：

- 构建：Release 0 警告 0 错误；build.ps1 的 publish（自包含 win-x64）与 Inno Setup 编译成功；输出 ScreenHUD-26.12.18.2-setup.exe（约 70 MB）。
- 管理员权限：从 publish\ScreenHudSender.exe 的内嵌资源提取的清单含 requestedExecutionLevel level="requireAdministrator"。
- 签名：publish\ScreenHudSender.exe 与安装包的 Get-AuthenticodeSignature 均为 Valid，签名者 CN=此处为敏感内容,已省略，签发者 CN=此处为敏感内容,已省略，有效期至 2100-06-17；本机已信任其 CA 与叶证书（LocalMachine / CurrentUser 的 Root、TrustedPublisher）。安装包带 DigiCert 时间戳；exe 的首次时间戳请求失败后按设计回退为无时间戳（仍 Valid）。
- 数据链路：签名版发布 exe 启动正常；点击「开始发送」后接收端约每秒收到一帧（999–1001 ms），单帧约 37 KB；CPU 16 逻辑处理器/每核占用与频率、CPU 温度、内存、GPU 负载/显存/温度/引擎、SMTC 中文元数据与 256×256 JPEG 封面均正确；warnings 为空。
- 设置：界面把 host 从 192.168.31.10 改为 127.0.0.1 再改回并保存到 settings.json，重启后自动载入；127.0.0.1 连接约 25 ms，首帧不丢。
- 停止/断线重连：停止按钮正常；停掉接收端显示「正在重连…」，重启接收端约 2 秒自动恢复（断线帧计入丢弃数）。
- 托盘隐藏：关闭/最小化按钮隐藏窗口到托盘，进程存活、继续每秒发送；退出按钮正常退出。
- 开机自启（任务计划程序）：开关关闭会删除 ScreenHUD 任务，开启会重建；任务 XML = LogonTrigger + InteractiveToken + HighestAvailable + 当前用户 + "<exe>" --minimized；旧版 HKCU Run 值自动迁移并清理。手动 schtasks /Run 触发：进程为已提权管理员（elevated=1 / elevType=Full / appContainer=0）、Session 1、用户 此处为敏感内容,已省略、hwnd=0，并读取用户 settings.json（临时把端口改成 9001 后确实连到 9001；测后已还原 host=192.168.31.10、port=9000）。

未验证 / 限制（如实说明）：

- UAC 对话框的实际点击：测试 shell 本身已是管理员，只核验了内嵌 requireAdministrator 清单；真实注销/重启后的登录触发也未执行（用同一任务手动触发验证了提权、隐藏启动与自动发送）。
- 托盘图标左键恢复主窗口、右键菜单点击未能自动化（本机任务栏不可见、Windows computer-use MCP 关闭）；托盘图标创建日志正常，菜单沿用与 HeartRateMonitor 相同的 H.NotifyIcon.WinUI 2.4.1 + ContextMenuMode=SecondWindow 模式。
- 安装包未实际安装/卸载；unins000.exe 由安装时生成，未签名。
- 任务计划触发的实例在本测试环境中对用户目录（Temp / AppData / 用户主目录）的写入会被系统拒绝（UnauthorizedAccessException；同一任务下直接运行 cmd 可写、可见启动可写，原因未定位；进程令牌确为已提权管理员，读取设置与 TCP 发送正常）。因此任务启动时的日志写入未生效，也未验证。
- 自签名证书只对安装过该证书的机器有效；本机已安装信任。
