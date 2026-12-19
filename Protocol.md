# ScreenHUD 数据协议

Windows 端（发送端）→ 安卓端 / 其他显示端（接收端）；接收端可沿同一 TCP 连接回传媒体控制命令（见下文）。

## 传输方式

- **TCP 长连接**：由 Windows 端主动连接接收端配置的 IP/主机名与端口（默认 **9000**）。
- **NDJSON**：每帧是一条 UTF-8 JSON 对象，紧凑单行，以换行符 \n 结束。
- 发送节拍：**每秒一帧**（PeriodicTimer 1 s）。
- 无握手、无鉴权；Windows 端不回复 telemetry（无应答阶段）。接收端按 \n 切分并逐行解码 UTF-8 JSON；需要媒体控制时可沿同一连接回传命令行（见“媒体控制命令”）。
- 每帧带最长边 64–512px（默认 128px，Windows 设置里的“封面清晰度”可调）的缩略封面元数据（含 hash）；`thumbnail.base64` 仅在封面变化或接收端（重）连后的首帧携带，其余帧为空字符串。带封面的单行可达数十 KB；接收端建议按 256 KB 以上的缓冲读取，或按行累积后再解析。
- Windows 端断线后约 1.5 秒自动重连；未连接期间的帧直接丢弃（序号仍递增）。

## 顶层字段

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| schema | number | 协议版本，当前为 1 |
| type | string | 固定为 "telemetry" |
| seq | number | 帧序号，每次点击「开始发送」从 1 递增；即使该帧丢弃也会继续递增 |
| timestampMs | number | 采集时间，Unix 毫秒（UTC） |
| hostname | string | 发送端计算机名 |
| background | string | 安卓端背景样式："fluid"（流体动态，缺省/默认）或 "static"（静态）；由 Windows 端设置，每帧发送 |
| cpu | object | CPU 数据 |
| memory | object | 内存数据 |
| gpus | array | GPU 列表（可能为空） |
| smtc | object | 当前媒体会话 |
| warnings | array<string> | 本帧的采集提示（传感器不可用等），可为空数组 |

### cpu

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| name | string | CPU 型号 |
| physicalCores | number | 物理核心数 |
| logicalCores | number | 逻辑处理器数 |
| usagePercent | number | 总使用率 0–100，保留 1 位小数 |
| perCorePercent | array<number> | 每个逻辑处理器使用率，长度 = logicalCores |
| frequencyMhz | number | 所有处理器的当前平均频率（MHz），由 PDH「% Processor Performance」× 标称频率计算（随负载变化）；读取失败时为 0 |
| temperatureC | number \| null | CPU 温度（CPU Package 优先，其次 Core Max），读取不到时为 null |

### memory

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| totalBytes | number | 物理内存总量 |
| usedBytes | number | 已用内存 |
| availableBytes | number | 可用内存 |
| usagePercent | number | 使用率 0–100 |

### gpus[]

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| name | string | GPU 名称（如 NVIDIA GeForce RTX 4050 Laptop GPU） |
| vendor | string | NVIDIA / AMD / Intel / Unknown |
| usagePercent | number \| null | GPU 核心使用率 0–100（LibreHardwareMonitor 的 GPU Core；缺失时取最忙的 D3D 引擎） |
| temperatureC | number \| null | GPU 核心温度（缺失时用 GPU Hot Spot），摄氏度 |
| vramTotalBytes | number \| null | 显存总量（字节） |
| vramUsedBytes | number \| null | 已用显存（字节） |
| engines | object \| null | 各 D3D 引擎占用百分比，例如 {"3D": 10.6, "Copy": 0.04, "VideoDecode": 30.6}；同名引擎按进程求和 |

### smtc

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| available | boolean | 是否存在当前 SMTC 会话；false 时其余字段可为 null |
| sourceApp | string \| null | 来源应用的 AUMID（如 Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic） |
| title | string \| null | 曲目/视频标题 |
| artist | string \| null | 艺术家 |
| album | string \| null | 专辑 |
| playbackStatus | string \| null | Playing / Paused / Stopped / Closed / Opened / Changing |
| positionMs | number \| null | 当前播放位置（毫秒，播放中已按已过时间估算并夹在 0–durationMs） |
| durationMs | number \| null | 媒体时长（毫秒） |
| thumbnail | object \| null | 当前封面（存在时每帧给出；无封面为 null），见下 |
| error | string \| null | SMTC 读取失败时的错误信息 |

#### smtc.thumbnail

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| mime | string | 固定为 "image/jpeg" |
| width | number | 缩略图宽（最长边不超过 Windows 设置中的封面清晰度（64–512px，默认 128px）；不放大源图，实际以本字段为准） |
| height | number | 缩略图高（同 width） |
| hash | string | JPEG 字节的 SHA-256 前 16 个十六进制字符，便于接收端去重 |
| base64 | string | JPEG 缩略图的 base64；仅在封面变化或接收端（重）连后的首帧携带，其余帧为空字符串（沿用同 hash 的上一次封面） |

> 发送端按媒体缓存封面，歌词等每秒变化的 `artist` 不会触发重新编码。`thumbnail` 对象存在且 `base64` 为空时，接收端应保留同 `hash` 的上一张封面；`thumbnail` 为 `null` 表示当前无封面，应清空。发送端在接收端重连后会补发完整 base64。Windows 设置里的封面清晰度滑块（64–512px，默认 128px，步进 16）改变发送缩略图的最长边；尺寸变化会改变 JPEG 字节与 `hash`，下一帧即以新 `hash` 重发 `base64`。不会放大源图。

## 示例

~~~json
{
  "schema": 1,
  "type": "telemetry",
  "seq": 42,
  "timestampMs": 1766064000123,
  "hostname": "MY-PC",
  "background": "fluid",
  "cpu": {
    "name": "13th Gen Intel(R) Core(TM) i5-13500H",
    "physicalCores": 12,
    "logicalCores": 16,
    "usagePercent": 12.3,
    "perCorePercent": [2.1, 10.4, 37.5, 0.0],
    "frequencyMhz": 3420,
    "temperatureC": 62
  },
  "memory": {
    "totalBytes": 34000000000,
    "usedBytes": 15000000000,
    "availableBytes": 19000000000,
    "usagePercent": 44.1
  },
  "gpus": [
    {
      "name": "NVIDIA GeForce RTX 4050 Laptop GPU",
      "vendor": "NVIDIA",
      "usagePercent": 18,
      "temperatureC": 41,
      "vramTotalBytes": 6439108608,
      "vramUsedBytes": 3289382912,
      "engines": { "3D": 10.6, "VideoDecode": 30.6, "Copy": 0.04 }
    }
  ],
  "smtc": {
    "available": true,
    "sourceApp": "此处为敏感内容,已省略",
    "title": "曲目标题",
    "artist": "艺术家",
    "album": "专辑",
    "playbackStatus": "Playing",
    "positionMs": 12345,
    "durationMs": 234000,
    "thumbnail": {
      "mime": "image/jpeg",
      "width": 128,
      "height": 128,
      "hash": "9F2C4A1B7D0E5C33",
      "base64": "/9j/4AAQSkZJRgABAQ..."
    },
    "error": null
  },
  "warnings": []
}
~~~

说明：示例中的 perCorePercent 只画了 4 个值，实际长度等于 logicalCores；缩略图 base64 已截断。

## 媒体控制命令（接收端 → Windows 端）

接收端可在已建立的同一条 TCP 长连接上回传命令行（NDJSON，一行一条，UTF-8）；Windows 端在连接期间按行读取，只处理 `type` 为 `command` 的行并立即执行：

| action | 说明 |
| --- | --- |
| media.previous | 上一首 |
| media.playPause | 播放 / 暂停切换 |
| media.next | 下一首 |

示例：

~~~json
{"type":"command","action":"media.next"}
~~~

- 命令随时可发，不等待每秒的 telemetry 节拍；无回执，执行结果由后续 telemetry 的 `smtc.playbackStatus` 等字段反映。
- Windows 端会忽略未知的 `type`/`action` 或格式错误的行。
- 命令仅在当前连接有效；断线重连期间发送的命令可能丢失，重连后重新点击即可。

## 接收建议（安卓端）

1. 用 Socket 连到 Windows 配置的 IP 和端口（注意不要连反；Android 端是服务端/监听端，还是由 Android 主动连接 Windows？当前协议为 Windows 主动连接到接收端，因此接收端需在手机/电脑上监听 9000 端口）。
2. 按 \n 分行，每行用 UTF-8 解码后 JSON 解析；忽略未知字段，容忍缺失的可空字段。
3. 缩略封面按 hash 缓存：收到空 `base64` 时沿用上一张；hash 变化且带来新 `base64` 时才重新解码；`thumbnail` 为 `null` 时清空。
4. 建议处理 \n 之外的空行（忽略）和超长行（限制上限防止内存问题）。
5. 需要媒体控制时，可在同一连接回传 `{"type":"command","action":"media.playPause"}` 等命令行；详见“媒体控制命令”。

## 本地 / Windows 接收端的注意事项

- 若接收端也运行在 Windows（例如用本仓库的 `Windows端/tools/receive_ndjson.py` 联调），Windows 端程序是主动连接方；测试脚本默认只监听 127.0.0.1:9000，不会触发 Windows 防火墙弹窗；要允许局域网设备连入需加 `--host 0.0.0.0` 并授权防火墙。
- 手机作为接收端时，需在手机所在网络能访问到 Windows 电脑上配置的 IP:端口（同一局域网，或做端口转发）；本协议没有鉴权，建议只在可信局域网使用。

## 采集说明

- CPU 总使用率来自 GetSystemTimes，每逻辑处理器使用率来自 NtQuerySystemInformation(SystemProcessorPerformanceInformation)。频率由 PDH 计数器计算：\Processor Information(_Total)\% Processor Performance × \Processor Information(_Total)\Processor Frequency ÷ 100（本机 CallNtPowerInformation 只返回标称频率 2250 MHz，仅作失败回退）。
- 温度、GPU 负载、显存来自 LibreHardwareMonitorLib（0.9.6）：CPU 温度与部分 GPU 传感器通常需要以管理员身份运行；非管理员时这些字段为 null 或空数组，warnings 中会给出提示，程序其余功能不受影响。
- SMTC 使用 Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager，读取系统当前媒体会话（播放器需支持 SMTC）。
