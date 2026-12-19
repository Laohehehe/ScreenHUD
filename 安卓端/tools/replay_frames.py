#!/usr/bin/env python3
"""Replay captured ScreenHUD NDJSON frames to a receiver (for testing the Android display).

Example:
  python replay_frames.py --host 192.168.31.10 --port 9000 ^
      --frames "Windows端/test-output/frames.ndjson" --loop
"""
import argparse
import json
import select
import socket
import sys
import time


def drain_commands(sock, buf):
    while True:
        ready, _, _ = select.select([sock], [], [], 0)
        if not ready:
            break
        chunk = sock.recv(4096)
        if not chunk:
            break
        buf += chunk
        while b"\n" in buf:
            line, buf = buf.split(b"\n", 1)
            print("<-", line.decode("utf-8", "replace"), flush=True)
    return buf


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--host", required=True)
    ap.add_argument("--port", type=int, default=9000)
    ap.add_argument("--frames", required=True, help="NDJSON file captured from the Windows sender")
    ap.add_argument("--interval", type=float, default=1.0)
    ap.add_argument("--loop", action="store_true")
    ap.add_argument("--limit", type=int, default=0, help="stop after N frames (0 = no limit)")
    ap.add_argument("--listen", action="store_true", help="print command lines sent back by the receiver")
    args = ap.parse_args()

    with open(args.frames, "rb") as f:
        lines = [line.strip() for line in f if line.strip()]
    if not lines:
        sys.exit("no frames in " + args.frames)
    seqs = []
    for raw in lines[:3]:
        try:
            seqs.append(json.loads(raw.decode("utf-8")).get("seq"))
        except Exception:
            seqs.append("?")
    print("frames: {} first seqs: {} -> {}:{}".format(len(lines), seqs, args.host, args.port), flush=True)

    sent = 0
    while True:
        try:
            with socket.create_connection((args.host, args.port), timeout=5) as sock:
                sock.settimeout(5)
                recv_buf = b""
                while True:
                    for raw in lines:
                        if args.listen:
                            recv_buf = drain_commands(sock, recv_buf)
                        sock.sendall(raw + b"\n")
                        sent += 1
                        if sent == 1 or sent % 10 == 0:
                            print("sent", sent, flush=True)
                        if args.limit and sent >= args.limit:
                            return
                        time.sleep(args.interval)
                    if not args.loop:
                        return
        except (ConnectionError, socket.timeout) as exc:
            print("connection lost: {}".format(exc), flush=True)
            if not args.loop:
                return
            time.sleep(1.5)


if __name__ == "__main__":
    main()
