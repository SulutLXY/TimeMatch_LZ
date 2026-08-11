#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
TimeMatch 授权配置解码器（随项目打包的调试工具）

将 TimeMatch 二进制授权文件 license-config.bin 还原为 JSON，
方便排查授权配置内容或验证编码是否正确。

二进制格式：
    [0..3]   魔数 "TMLC" (4 bytes)
    [4]      版本 1 (1 byte)
    [5..8]   内容长度 N (4 bytes, little-endian int)
    [9..12]  CRC32 (4 bytes, little-endian uint)
    [13..]   JSON 内容 UTF-8 bytes

用法：
    python license_config_decoder.py [-i input.bin] [-o output.json]

默认：
    input  = 同目录下的 license-config.bin
    output = 不指定时输出到控制台

注意：
    本脚本与 TimeMatch.Wpf 项目一起打包，放置于安装目录的 tools/ 下。
"""

import argparse
import json
import struct
import sys
import zlib
from pathlib import Path


MAGIC = b"TMLC"
EXPECTED_VERSION = 1


def crc32_ieee(data: bytes) -> int:
    """计算标准 CRC32（与 .NET 侧 Crc32 实现一致）。"""
    return zlib.crc32(data) & 0xFFFFFFFF


def decode_license_config(bin_path: Path) -> dict:
    data = bin_path.read_bytes()

    if len(data) < 13:
        raise ValueError("文件过短，可能已损坏")

    if data[0:4] != MAGIC:
        raise ValueError(f"魔数不匹配：{data[0:4]!r}")

    version = data[4]
    if version != EXPECTED_VERSION:
        raise ValueError(f"不支持的版本：{version}")

    content_length = struct.unpack("<I", data[5:9])[0]
    stored_crc = struct.unpack("<I", data[9:13])[0]

    if 13 + content_length > len(data):
        raise ValueError(f"内容长度异常：{content_length}")

    json_bytes = data[13:13 + content_length]
    computed_crc = crc32_ieee(json_bytes)
    if computed_crc != stored_crc:
        raise ValueError(f"CRC32 校验失败：存储 {stored_crc:08X}，计算 {computed_crc:08X}")

    return json.loads(json_bytes.decode("utf-8"))


def main() -> int:
    script_dir = Path(__file__).resolve().parent
    default_bin = script_dir / "license-config.bin"

    parser = argparse.ArgumentParser(description="将 license-config.bin 解码为 JSON")
    parser.add_argument(
        "-i", "--input",
        type=Path,
        default=default_bin,
        help="输入二进制文件路径",
    )
    parser.add_argument(
        "-o", "--output",
        type=Path,
        default=None,
        help="输出 JSON 文件路径（不指定则输出到控制台）",
    )
    parser.add_argument(
        "--compact",
        action="store_true",
        help="输出紧凑格式（不缩进）",
    )

    args = parser.parse_args()

    if not args.input.exists():
        print(f"输入文件不存在：{args.input}", file=sys.stderr)
        return 1

    try:
        config = decode_license_config(args.input)
    except Exception as ex:
        print(f"解码失败：{ex}", file=sys.stderr)
        return 1

    indent = None if args.compact else 2
    json_text = json.dumps(config, ensure_ascii=False, indent=indent)

    if args.output:
        args.output.write_text(json_text, encoding="utf-8")
        print(f"已写入：{args.output}")
    else:
        print(json_text)

    return 0


if __name__ == "__main__":
    sys.exit(main())
