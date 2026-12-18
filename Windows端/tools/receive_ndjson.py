#!/usr/bin/env python3
"""ScreenHUD 本地测试接收端：监听 TCP，按行解析 NDJSON 并打印摘要。

用法:
  python receive_ndjson.py [--host 0.0.0.0] [--port 9000]
                           [--save-covers DIR] [--raw FILE]

按 Ctrl+C 退出。仅使用 Python 标准库。
"""
from __future__ import annotations

import argparse
import base64
import json
import os
import socket
import sys
import time

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")


def ts() -> str:
    return time.strftime("%H:%M:%S")


def summarize(obj: dict) -> str:
    cpu = obj.get("cpu") or {}
    mem = obj.get("memory") or {}
    gpus = obj.get("gpus") or []
    smtc = obj.get("smtc") or {}
    if gpus:
        g = gpus[0]
        gpu_text = "GPU {}% {}C {}".format(
            g.get("usagePercent"), g.get("temperatureC"), g.get("name", "")
        )
    else:
        gpu_text = "GPU -"
    if smtc.get("available"):
        track = "{} - {}".format(smtc.get("title", ""), smtc.get("artist", ""))
        thumb = smtc.get("thumbnail")
        if thumb:
            # 26.12.19.2 起 base64 可能为空（沿用接收端缓存）
            state = "new" if thumb.get("base64") else "cached"
            thumb_text = "{}({}x{})".format(state, thumb.get("width"), thumb.get("height"))
        else:
            thumb_text = "no"
    else:
        track = "(no session)"
        thumb_text = "-"
    return (
        "seq={} {} CPU={}% ({}T, {}MHz, {}C) MEM={}% {} "
        "SMTC=[{}] {} thumb={} warnings={}"
    ).format(
        obj.get("seq"),
        obj.get("hostname"),
        cpu.get("usagePercent"),
        cpu.get("logicalCores"),
        cpu.get("frequencyMhz"),
        cpu.get("temperatureC"),
        mem.get("usagePercent"),
        gpu_text,
        smtc.get("playbackStatus", "-"),
        track,
        thumb_text,
        len(obj.get("warnings") or []),
    )


def main() -> int:
    parser = argparse.ArgumentParser(description="ScreenHUD NDJSON test receiver")
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=9000)
    parser.add_argument("--save-covers", default=None, help="save thumbnails into this directory")
    parser.add_argument("--raw", default=None, help="append raw JSON lines to this file")
    parser.add_argument("--quiet", action="store_true", help="do not print per-frame summary")
    args = parser.parse_args()

    if args.save_covers:
        os.makedirs(args.save_covers, exist_ok=True)
    raw = open(args.raw, "a", encoding="utf-8") if args.raw else None

    server = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    server.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    server.bind((args.host, args.port))
    server.listen(4)
    print("[{}] listening on {}:{} (Ctrl+C to stop)".format(ts(), args.host, args.port), flush=True)
    try:
        while True:
            conn, addr = server.accept()
            print("[{}] client connected: {}:{}".format(ts(), addr[0], addr[1]), flush=True)
            buf = b""
            last_frame_at = None
            try:
                with conn:
                    while True:
                        chunk = conn.recv(1 << 16)
                        if not chunk:
                            break
                        buf += chunk
                        while b"\n" in buf:
                            line, buf = buf.split(b"\n", 1)
                            line = line.strip()
                            if not line:
                                continue
                            now = time.monotonic()
                            interval = "" if last_frame_at is None else " dt={:.3f}s".format(now - last_frame_at)
                            last_frame_at = now
                            try:
                                obj = json.loads(line.decode("utf-8"))
                            except Exception as exc:  # noqa: BLE001
                                print("[{}] invalid json ({} bytes): {}".format(ts(), len(line), exc), flush=True)
                                continue
                            if not args.quiet:
                                print("[{}]{} {}".format(ts(), interval, summarize(obj)), flush=True)
                            if raw:
                                raw.write(line.decode("utf-8") + "\n")
                                raw.flush()
                            if args.save_covers:
                                thumb = (obj.get("smtc") or {}).get("thumbnail") or {}
                                data = thumb.get("base64")
                                name = thumb.get("hash") or "cover"
                                if data:
                                    path = os.path.join(args.save_covers, "{}.jpg".format(name))
                                    if not os.path.exists(path):
                                        with open(path, "wb") as handle:
                                            handle.write(base64.b64decode(data))
                                        print(
                                            "[{}] saved cover {} ({}x{})".format(
                                                ts(), path, thumb.get("width"), thumb.get("height")
                                            ),
                                            flush=True,
                                        )
            except (ConnectionError, OSError) as exc:
                print("[{}] connection error: {}".format(ts(), exc), flush=True)
            finally:
                print("[{}] client disconnected".format(ts()), flush=True)
    except KeyboardInterrupt:
        print("stopped", flush=True)
    finally:
        server.close()
        if raw:
            raw.close()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
