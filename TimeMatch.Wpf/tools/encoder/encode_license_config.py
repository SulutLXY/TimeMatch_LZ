#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
TimeMatch 授权配置编码器

将明文的 license-config.json 转换为二进制授权文件 license-config.bin。
二进制格式与 TimeMatch.Wpf 项目中的 LicenseService 保持一致：

    [0..3]   魔数 "TMLC" (4 bytes)
    [4]      版本 1 (1 byte)
    [5..8]   内容长度 N (4 bytes, little-endian int)
    [9..12]  CRC32 (4 bytes, little-endian uint)
    [13..]   JSON 内容 UTF-8 bytes

用法：
    python encode_license_config.py [-i input.json] [-o output.bin]

默认：
    input  = ../../../TimeMatch.Wpf/Assets/license-config.json
    output = ../../../TimeMatch.Wpf/Assets/license-config.bin

注意：
    本工具为开发辅助工具，不参与 TimeMatch 项目打包。
"""

import argparse
import json
import struct
import sys
import zlib
from pathlib import Path


MAGIC = b"TMLC"
VERSION = 1


def crc32_ieee(data: bytes) -> int:
    """计算标准 CRC32（与 .NET 侧 Crc32 实现一致）。"""
    return zlib.crc32(data) & 0xFFFFFFFF


def encode_license_config(json_path: Path, bin_path: Path) -> None:
    json_text = json_path.read_text(encoding="utf-8")

    # 先解析再序列化，确保 JSON 合法且格式统一
    config = json.loads(json_text)
    json_bytes = json.dumps(config, ensure_ascii=False, separators=(",", ":")).encode("utf-8")

    content_length = len(json_bytes)
    if content_length > 0x7FFFFFFF:
        raise ValueError("JSON 内容过大")

    crc = crc32_ieee(json_bytes)

    with bin_path.open("wb") as f:
        f.write(MAGIC)
        f.write(struct.pack("<B", VERSION))
        f.write(struct.pack("<I", content_length))
        f.write(struct.pack("<I", crc))
        f.write(json_bytes)

    print(f"已生成：{bin_path}")
    print(f"  JSON 长度：{content_length} bytes")
    print(f"  CRC32：{crc:08X}")


def get_default_paths():
    """以脚本所在目录为基准，返回默认输入/输出路径。"""
    encoder_dir = Path(__file__).resolve().parent
    assets_dir = encoder_dir.parent.parent / "Assets"
    return assets_dir / "license-config.json", assets_dir / "license-config.bin"


def main() -> int:
    default_json, default_bin = get_default_paths()

    parser = argparse.ArgumentParser(description="将 license-config.json 编码为 license-config.bin")
    parser.add_argument(
        "-i", "--input",
        type=Path,
        default=default_json,
        help="输入 JSON 文件路径",
    )
    parser.add_argument(
        "-o", "--output",
        type=Path,
        default=default_bin,
        help="输出二进制文件路径",
    )

    args = parser.parse_args()

    if not args.input.exists():
        print(f"输入文件不存在：{args.input}", file=sys.stderr)
        return 1

    args.output.parent.mkdir(parents=True, exist_ok=True)
    encode_license_config(args.input, args.output)
    return 0


if __name__ == "__main__":
    sys.exit(main())
