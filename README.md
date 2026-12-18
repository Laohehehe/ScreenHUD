# ScreenHUD

屏幕信息显示（ScreenHUD）：Windows 端负责采集并发送电脑状态，安卓端负责显示（待定）。

## 目录

| 路径 | 说明 |
| --- | --- |
| `Windows端/` | Windows 信息获取端（WinUI 3 + C#，Inno Setup 打包） |
| `安卓端/` | 安卓信息显示端（待定） |

## 与其他端的协议

Windows 端通过 TCP 长连接向配置的主机/端口（默认 `9000`）每秒发送一行 UTF-8 JSON（NDJSON）。字段定义见协议文档（开发中，稍后补充）。

## 开发状态

开发中。
