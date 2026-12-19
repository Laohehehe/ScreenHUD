# ScreenHUD 安卓端（信息显示端）

原生 Java（Android 11 / API 30）横屏信息显示端，不需要 WebView、不需要 Gradle。
监听 TCP 9000 端口，接收 Windows 端发送的 NDJSON 帧（见 [../Protocol.md](../Protocol.md)），以 2340×1080 横屏全屏界面实时显示。

![真机仪表盘截图](docs/dashboard.png)

等待连接时的画面：

![真机等待页截图](docs/waiting.png)

## 界面与行为

- 横屏锁定（`sensorLandscape`），全屏沉浸：隐藏状态栏与导航栏，绘制到刘海区域（`shortEdges`），没有标题栏、按钮或其他多余元素。
- 打开期间常亮：`FLAG_KEEP_SCREEN_ON`（系统息屏超时不会熄屏）。
- 没有数据时显示“等待电脑连接”和本机接收地址（如 `192.168.31.10:9000`）；收到帧后显示：
  - 左侧：主机名、时钟（时:分:秒，超过 516px 宽度时自动缩小字号）、日期；左下角不再显示接收地址（地址只在等待页出现）；
  - CPU：总使用率、频率、温度、每核柱状图（平滑动画，柱数自适应逻辑核数）；
  - 内存、GPU：使用率进度条、温度、显存占用、GPU 型号；
  - 正在播放：SMTC 封面、标题、艺术家、专辑、进度与时间、播放状态（中文）；
  - 媒体控件：嵌入“正在播放”卡片标题栏右侧的 上一首 / 播放·暂停 / 下一首 图标（卡片同风格，无胶囊/浮层，不覆盖封面）；去掉“播放中/已暂停”文字与状态点，播放状态由图标表达。播放中显示暂停图标、其余显示播放图标；SMTC 不可用时隐藏，断线或数据过期时变暗且不响应。触控区约 93×126 逻辑像素。点按后沿同一条 TCP 连接向 Windows 发送一行 NDJSON：`{"type":"command","action":"media.previous"|"media.playPause"|"media.next"}`（无回执，图标随后由每秒 telemetry 的 `smtc.playbackStatus` 更新；命令发给最近一帧的来源连接）。
- 封面呼吸：播放中（SMTC Playing 且数据新鲜）封面在 3.4 秒周期内轻微缩放（最大 2.4%）并带青色柔光/描边；暂停、停止、断线或 SMTC 不可用时平滑停止。
- 背景：默认流体动态——468×216 离屏绘制 6 个缓慢漂移的发光团，再上采样到全屏（连续动画 15fps）；等待页沿用当前背景。Windows 26.12.19.3 起在“安卓端个性化”里切换背景样式（默认流体 / 静态）并每帧在 telemetry 顶层发送 `"background": "fluid"` 或 `"static"`；缺省（旧发送端）按 `fluid`。
- SMTC 封面清晰度：Windows 26.12.19.3 起提供 64–512px 滑块（默认 128px，JPEG 质量不变），改变发送缩略图最长边；尺寸变化会使 hash 改变并在下一帧重发 base64。安卓显示区仍为 500×500，沿用 `thumbnail.width/height/hash/base64`，无需新增字段。
- 断线或超过 3.5 秒没有新帧：保留最后一帧，连接状态点变灰，播放状态点变灰，播放进度冻结。
- 超过 10 秒没有新帧（断连）：清空仪表盘、回到“等待电脑连接”页并继续监听 9000；下一次收到帧自动回到仪表盘。
- SMTC 封面来自 Windows 端缩略图（26.12.19.1 起默认最长边 128px；26.12.19.3 起可调 64–512px），界面封面区域保持 500×500 逻辑像素；26.12.19.2 起发送端仅在封面变化或重连后携带 base64，接收端每条连接按 hash 缓存封面并在 `base64` 为空时沿用上一张（`thumbnail=null` 清空）。
- 没有 GPU / SMTC / 温度数据时显示占位（“未检测到”“暂无播放”“—”）。
- 返回手势/返回键结束显示（没有退出按钮）。
- 启动图标为自适应图标（由 `tools/make_icons.py` 生成）。

设计稿：[design/ui-preview.html](design/ui-preview.html)、[design/preview.png](design/preview.png)（2026-12-19 已同步：标题栏媒体控件、封面呼吸、流体背景演示）。用户已过目并确认采用 Java 原生自绘，**不使用 WebView**。

## 文件

| 路径 | 说明 |
| --- | --- |
| `app/src/com/laohehehe/screenhud/MainActivity.java` | 全屏沉浸、常亮、横屏、生命周期、本机 IP |
| `app/src/com/laohehehe/screenhud/HudView.java` | 单个 Canvas 自绘全部界面与动画 |
| `app/src/com/laohehehe/screenhud/TelemetryServer.java` | TCP 9000 监听、按行读取、NDJSON 解析 |
| `app/src/com/laohehehe/screenhud/Frame.java` | 一帧数据结构 |
| `app/AndroidManifest.xml`、`app/res/` | 清单、主题、图标 |
| `build.ps1` | 无 Gradle 构建：aapt2 → javac → d8 → zipalign → apksigner |
| `deploy.ps1` | adb 连接设备、安装并启动 |
| `tools/replay_frames.py` | 回放抓取到的 NDJSON 帧（测试接收端；`--listen` 会打印接收端回传的命令行） |
| `tools/make_icons.py` | 用 Pillow 生成启动图标 |
| `keystore/screenhud-debug.jks` | 调试签名密钥（别名 `screenhud`，口令 `android`；仅供本地安装，不是发布证书） |
| `design/` | 横屏 UI 设计稿（HTML、预览图、示例帧与封面） |
| `docs/` | 真机截图（等待页、仪表盘） |
| `dist/ScreenHUD-android.apk` | 构建产物（不入库） |

## 构建环境

不需要 Android Studio / Gradle，只需要：

1. **JDK**（javac / keytool / java）：本机 `此处为敏感内容,已省略`。
2. **Android SDK**（本机放在 `此处为敏感内容,已省略`，可用 `-Sdk` 或 `ANDROID_HOME` 覆盖）：
   - `platforms/android-30/android.jar`
   - `build-tools/35.0.0`（aapt2、d8、zipalign、apksigner）

两点实测结论：

- **为什么不用 build-tools 30.0.3**：它的 d8 在本机 JDK 22 下内部崩溃（JDK 8 重试同样失败），35.0.0 的 d8 正常。
- **为什么在临时目录构建**：aapt2（30.0.3 与 35.0.0 均实测）无法打开非 ASCII 路径，而本仓库位于中文路径下。`build.ps1` 会把 `app/` 镜像到 `%TEMP%\screenhud-android-work` 编译、签名，再把 APK 复制回 `dist/`。

安装 SDK 的方式（无需 sdkmanager）：从 <https://dl.google.com/android/repository/repository2-3.xml> 查 `platforms;android-30`、`build-tools;35.0.0` 的 Windows 包 URL，下载解压成上面的目录结构（本机已装好）。

## 构建与部署

```powershell
pwsh -File 安卓端\build.ps1        # 产物：安卓端\dist\ScreenHUD-android.apk
pwsh -File 安卓端\deploy.ps1       # 安装 + 启动（默认 adb 序列号 192.168.31.10:42000）
pwsh -File 安卓端\deploy.ps1 -Build -Serial 192.168.31.10:42000
```

`build.ps1` 步骤：`aapt2 compile/link`（清单 + 资源 → 带资源 APK）→ `javac`（`-source 8 -target 8`，classpath 加 `core-lambda-stubs.jar`）→ `d8`（dex）→ 把 `classes.dex` 写入 APK → `zipalign` → `apksigner sign/verify`（`minSdk 30` 下只生成 v3 签名，Android 11 验证通过）。APK 约 0.1 MB，`minSdk 30 / targetSdk 30`。

## 测试

```powershell
# 回放抓取到的真实帧（即 Windows 发送端输出的 NDJSON 文件），每秒一帧
python 安卓端\tools\replay_frames.py --host 192.168.31.10 --port 9000 ^
  --frames Windows端\test-output\frames.ndjson --loop
```

2026-12-18 在真机（此处为敏感内容,已省略，此处为敏感内容,已省略 Android 11，2340×1080 @480dpi）上实测：

- `deploy.ps1` 通过 adb（`192.168.31.10:42000`）安装并启动；等待页显示 `192.168.31.10:9000`。
- 回放 124 帧真实采集数据：仪表盘正常；封面、曲名、进度、CPU/GPU/内存/温度/每核均显示正确，数值平滑过渡。
- 系统息屏超时 30 秒、`stay_on_while_plugged_in=0` 时，应用在前台超过 2 分钟屏幕仍亮；`dumpsys window` 显示 `fl=KEEP_SCREEN_ON`、`vsysui=… HIDE_NAVIGATION FULLSCREEN … IMMERSIVE_STICKY`，状态栏/导航栏 insets `mVisible=false`，窗口 2340×1080。
- 边界帧（无 GPU、无 SMTC、无 CPU 温度）：显示“未检测到”“暂无播放”“—”，logcat 无崩溃。
- 停止回放：状态点变灰（`#64748B`），保留最后一帧，播放进度冻结；重新回放后自动恢复。
- 重绘节流：数值过渡约 20fps、静止约 4fps（让时钟秒位及时刷新）、等待页 10fps；背景与卡片各缓存为一张位图，仅首帧后每帧重绘数值/文字/柱条。真机 `top` 实测应用 CPU 约 13%。

2026-12-19 真机实测（与 Windows 端 26.12.19.1 真实联调）：

- 动态频率：Windows 端临时接收端抓到 11 帧 `frequencyMhz` = 3186–3423（旧版恒为 2250）；真机显示 3.35 GHz → 3.32 GHz，随帧变化。
- 时钟秒位：连续截图 02:37:15 → 02:37:19；仪表盘左下角“接收地址”与地址已移除。
- 断连 10 秒：停止 Windows 发送端超过 10 秒后，真机从仪表盘回到“等待电脑连接”页；重新启动发送端后 1–2 秒内自动恢复仪表盘。
- SMTC 缩略图：Windows 端 11 帧均为 128×128（界面封面仍为 500×500 逻辑像素）。
- 真机 `top` 采样应用 CPU 约 13%（静止 4fps）。

2026-12-19 真机实测（26.12.19.2，封面缓存）：

- `deploy.ps1` 安装新 APK 成功；与 Windows 端 26.12.19.2 实时联调，状态点青色，歌词 artist 每秒更新、封面保持显示；《青い春と西の空》自然切到《ソラゴト》后封面更新为新曲目图片（期间未重连）。
- 向手机回放 31 帧（首帧带封面，其后 30 帧 `base64=""`、artist 改名为「歌词帧 NN」）：显示「歌词帧 02」时封面仍保持；随后回放 `thumbnail=null` 帧，封面清空为占位；恢复 Windows 实时连接后封面重新出现。

2026-12-19 真机实测（媒体控件 / 呼吸 / 流体背景；与 Windows 端 26.12.19.2 及 26.12.19.3 真实联调 + 回放测试帧）：

- 媒体控件：按用户反馈改为嵌入 SMTC 卡片标题栏右侧（不再悬浮在封面上）；真机点按 上一首/播放·暂停/下一首，`replay_frames.py --listen` 测试发送端依次收到 `{"type":"command","action":"media.previous"}`、`media.playPause`、`media.next`；点按原胶囊位置/封面不再发送命令；按钮图标按 `playbackStatus` 显示暂停/播放；SMTC 不可用时隐藏。
- 与 Windows 26.12.19.3 真实联调媒体控制：12:21:38 点 播放/暂停 → 手机 01:32 暂停（图标变播放）；12:21:42 再点 → 恢复（01:35）；12:21:45 点 下一首 → 手机切到《マイライフ》00:01 并更新封面；12:21:49 点 上一首 → 回到《Inferno<MODv>》00:02。Windows 日志依次显示“媒体控制已执行: media.playPause / media.playPause / media.next / media.previous”。
- 封面呼吸：`background=static` + Playing 时相隔 0.9 秒的两张截图，封面区域 215,434 像素变化、空白背景区域 0；改为 Paused 后封面区域与背景区域均 0 变化（只有时钟秒数在变）。
- 流体背景：`background=fluid` + Playing 时相隔 1.2 秒截图，空白背景区域 68,879 像素变化；`static` 时该区域 0 变化。旧发送端不发 `background` 时默认 fluid。
- 与 Windows 26.12.19.3 真实联调背景/清晰度：Windows“安卓端个性化”切 static 后，手机空白背景区域两次截图 0 变化；切回 fluid 后约 30 秒间隔 123,024 像素 >1 变化（mean_abs 3.6、max 9），确认流体在缓慢流动。封面清晰度 128→512 后手机同一封面中心边缘强度 std 23.1 → 47.8–48.6（约 2 倍，明显更锐利），测试后已切回 128px；最终设置 fluid + 128px。
- 性能（真机 `top`）：fluid+playing 约 17–32%，static+playing 约 18%，static+paused 约 9%；连续动画 15fps、数值过渡 20fps、静止 4fps。

**未验证**：其他分辨率/核数设备（界面按 2340×1080 逻辑坐标等比缩放，仅本机实测）；多个发送端同时连接时的行为；Windows 端在其他播放器/非本机环境下的 SMTC 控制行为（本机 Windows 26.12.19.3 的媒体控制、背景样式与封面清晰度已完成真机联调）。

## 设备连接信息

见 `此处为敏感内容,已省略`：

- ADB：`adb connect 192.168.31.10:42000`（`persist.adb.tcp.port=42000`，重启保留）
- SSH：`ssh -i .ssh\此处为敏感内容,已省略 -p 2222 root@192.168.31.10`
- 设备档案：同目录 `此处为敏感内容,已省略`
