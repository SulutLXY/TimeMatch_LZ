#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
视频合并 / 拆分工具（TimeMatch 配套命令行工具）

用途：
1. 把文件夹里的所有视频统一高清化并合并成一个文件，生成记录表。
2. 读取记录表，把合并后的视频按原时长切回原来的文件名。

依赖：
    Python 3.8+。
    请将本脚本与 ffmpeg.exe / ffprobe.exe 放在同一目录（TimeMatch 输出目录的 tools/ 下），
    或确保 ffmpeg / ffprobe 在系统 PATH 中。

示例：
    python video_merge_split.py merge -i ./inputs -o ./merged.mp4 -r 1920x1080
    python video_merge_split.py split -i ./merged.mp4 -t ./clip_table.csv -o ./outputs
"""

import argparse
import csv
import json
import math
import os
import re
import subprocess
import sys
import tempfile
from pathlib import Path
from typing import Dict, List, Optional, Tuple

SUPPORTED_EXTS = {
    ".mp4", ".mov", ".avi", ".mkv", ".flv", ".wmv", ".webm", ".m4v", ".ts", ".mts", ".m2ts"
}


def _get_tool_path(name: str) -> Path:
    """优先使用脚本所在目录（tools/）中的 ffmpeg/ffprobe，否则回退到 PATH。"""
    script_dir = Path(__file__).resolve().parent
    candidates = [
        script_dir / f"{name}.exe",
        script_dir / name / f"{name}.exe",
        script_dir / "ffmpeg" / f"{name}.exe",
    ]

    # PyInstaller 打包后：与 exe 同目录
    if getattr(sys, "frozen", False):
        base = Path(sys.executable).parent
        candidates.insert(0, base / f"{name}.exe")
        candidates.insert(1, base / name / f"{name}.exe")
        candidates.insert(2, base / "ffmpeg" / f"{name}.exe")
        meipass = getattr(sys, "_MEIPASS", None)
        if meipass:
            candidates.insert(3, Path(meipass) / f"{name}.exe")
            candidates.insert(4, Path(meipass) / name / f"{name}.exe")
            candidates.insert(5, Path(meipass) / "ffmpeg" / f"{name}.exe")

    for p in candidates:
        if p.exists():
            return p
    return Path(name)


def get_ffmpeg_path() -> Path:
    return _get_tool_path("ffmpeg")


def get_ffprobe_path() -> Path:
    return _get_tool_path("ffprobe")


def run_cmd(cmd: List[str], check: bool = True, quiet: bool = False) -> subprocess.CompletedProcess:
    """运行外部命令，出错时抛出清晰异常。"""
    if not quiet:
        print("  $ " + " ".join(cmd))
    try:
        return subprocess.run(cmd, check=check, capture_output=True, text=True)
    except subprocess.CalledProcessError as e:
        print(f"命令失败：{' '.join(cmd)}", file=sys.stderr)
        if e.stdout:
            print("STDOUT:\n" + e.stdout, file=sys.stderr)
        if e.stderr:
            print("STDERR:\n" + e.stderr, file=sys.stderr)
        raise


def parse_resolution(res: str) -> Tuple[int, int]:
    m = re.match(r"^(\d+)\s*[x:]\s*(\d+)$", res)
    if not m:
        raise argparse.ArgumentTypeError("分辨率格式应为 宽x高，例如 1920x1080")
    return int(m.group(1)), int(m.group(2))


def natural_sort_key(path: Path) -> List:
    """自然排序：1.mp4, 2.mp4, 10.mp4 ..."""
    return [int(t) if t.isdigit() else t.lower() for t in re.split(r"(\d+)", path.name)]


def get_video_info(path: Path) -> Dict:
    """用 ffprobe 取视频基本信息。"""
    cmd = [
        str(get_ffprobe_path()),
        "-v", "error",
        "-select_streams", "v:0",
        "-show_entries", "stream=width,height,r_frame_rate,duration",
        "-show_entries", "format=duration",
        "-of", "json",
        str(path),
    ]
    res = run_cmd(cmd, quiet=True)
    data = json.loads(res.stdout)

    stream = (data.get("streams") or [{}])[0]
    fmt = data.get("format") or {}

    width = int(stream.get("width", 0) or 0)
    height = int(stream.get("height", 0) or 0)

    fps = 0.0
    r_frame_rate = stream.get("r_frame_rate") or ""
    if r_frame_rate and "/" in r_frame_rate:
        num, den = r_frame_rate.split("/")
        if int(den):
            fps = float(num) / float(den)

    duration = 0.0
    for src in (stream.get("duration"), fmt.get("duration")):
        if src:
            try:
                duration = max(duration, float(src))
            except ValueError:
                pass

    # 音频流数量
    a_cmd = [
        str(get_ffprobe_path()), "-v", "error", "-select_streams", "a:0",
        "-show_entries", "stream=codec_type", "-of", "json", str(path),
    ]
    a_res = run_cmd(a_cmd, check=False, quiet=True)
    try:
        a_data = json.loads(a_res.stdout)
        has_audio = bool(a_data.get("streams"))
    except Exception:
        has_audio = False

    return {
        "width": width,
        "height": height,
        "fps": fps,
        "duration": duration,
        "has_audio": has_audio,
    }


def normalize_video(
    src: Path,
    dst: Path,
    width: int,
    height: int,
    fps: float,
    crf: int,
    preset: str,
    has_audio: bool,
    duration: Optional[float] = None,
) -> None:
    """把单个视频重编码成统一的高清格式，并可按指定时长裁剪/补帧，保证后续 concat 不会出错。

    这里用 pcm_s16le 保存音频临时文件，避免每个片段单独 AAC 编码时产生 decoder delay，
    导致合并后视频流整体偏移、切分时出现上一段尾帧。
    """
    # 视频：保持原比例填充到目标分辨率，统一帧率，并按帧数精确截取到目标时长
    vf = (
        f"scale={width}:{height}:force_original_aspect_ratio=decrease:flags=lanczos,"
        f"pad={width}:{height}:(ow-iw)/2:(oh-ih)/2:black,"
        f"setsar=1,fps={fps}"
    )
    if duration is not None:
        frame_count = max(1, round(duration * fps))
        vf += f",trim=end_frame={frame_count},tpad=stop_mode=clone:stop_duration={duration}"

    # 音频：统一采样率和声道，不足时补静音，过长时截断，最终时长与视频完全一致
    af = "aresample=48000,aformat=sample_fmts=s16:channel_layouts=stereo"
    if duration is not None:
        af += f",apad=pad_dur={duration},atrim=end={duration}"

    cmd = [
        str(get_ffmpeg_path()), "-y", "-hide_banner",
        "-i", str(src),
    ]

    if not has_audio:
        cmd += ["-f", "lavfi", "-i", "anullsrc=r=48000:cl=stereo"]
        cmd += ["-map", "0:v:0", "-map", "1:a:0"]

    if duration is not None:
        cmd += ["-t", str(duration)]

    cmd += [
        "-vf", vf,
        "-af", af,
        "-c:v", "libx264", "-preset", preset, "-crf", str(crf),
        "-pix_fmt", "yuv420p",
        "-c:a", "pcm_s16le",
        "-ar", "48000", "-ac", "2",
        str(dst),
    ]
    run_cmd(cmd, quiet=True)


def round_duration(duration: float, fps: float) -> float:
    """按规则四舍五入时长：小数点后 >0.7 向上取整，<=0.7 向下取整。"""
    if duration <= 0:
        return 1.0 / fps
    integer = math.floor(duration)
    frac = duration - integer
    if frac > 0.7:
        rounded = integer + 1.0
    else:
        rounded = float(integer)
    # 避免 0 秒时长，至少保留一帧，但为了对齐秒边界这里统一保证至少 1 秒
    if rounded < 1.0:
        rounded = 1.0
    return rounded


def build_concat_list(files: List[Path], list_path: Path) -> None:
    with list_path.open("w", encoding="utf-8") as f:
        for p in files:
            # concat demuxer 的 file 路径必须按行写入，路径中的特殊字符用单引号包裹
            f.write(f"file '{p.as_posix()}'\n")


def merge(
    input_dir: Path,
    output: Path,
    resolution: Tuple[int, int],
    fps: float,
    crf: int,
    preset: str,
    table_path: Optional[Path],
    keep_temp: bool,
) -> None:
    print(f"扫描目录：{input_dir}")
    videos = sorted(
        [p for p in input_dir.iterdir() if p.is_file() and p.suffix.lower() in SUPPORTED_EXTS],
        key=natural_sort_key,
    )
    if not videos:
        raise RuntimeError(f"目录中没有找到受支持的视频文件：{input_dir}")

    print(f"发现 {len(videos)} 个视频，开始分析并统一参数...")
    clip_infos: List[Dict] = []
    for v in videos:
        info = get_video_info(v)
        original_duration = info["duration"]
        rounded_duration = round_duration(original_duration, fps)
        print(
            f"  [{v.name}] {info['width']}x{info['height']} {info['fps']:.3f}fps "
            f"original={original_duration:.3f}s rounded={rounded_duration:.3f}s "
            f"audio={'yes' if info['has_audio'] else 'no'}"
        )
        clip_infos.append({
            "path": v,
            "original_duration": original_duration,
            "rounded_duration": rounded_duration,
            **info,
        })

    tmpdir = Path(tempfile.mkdtemp(prefix="video_merge_"))
    try:
        normalized_files: List[Path] = []
        for idx, info in enumerate(clip_infos):
            src = info["path"]
            norm = tmpdir / f"{idx:05d}_{src.stem}.mov"
            print(f"[{idx + 1}/{len(clip_infos)}] 标准化：{src.name} -> {info['rounded_duration']:.3f}s")
            normalize_video(
                src, norm, resolution[0], resolution[1], fps, crf, preset,
                info["has_audio"], duration=info["rounded_duration"],
            )
            normalized_files.append(norm)

        # 拼接
        concat_list = tmpdir / "concat_list.txt"
        build_concat_list(normalized_files, concat_list)
        output.parent.mkdir(parents=True, exist_ok=True)

        print(f"拼接 {len(normalized_files)} 个片段到 {output}")
        concat_cmd = [
            str(get_ffmpeg_path()), "-y", "-hide_banner",
            "-f", "concat", "-safe", "0", "-i", str(concat_list),
            "-c:v", "copy",
            "-c:a", "aac", "-b:a", "192k", "-ar", "48000", "-ac", "2",
            "-movflags", "+faststart",
            str(output),
        ]
        run_cmd(concat_cmd, quiet=False)

        # 生成表格
        if table_path is None:
            table_path = output.with_suffix(".csv")
        table_path.parent.mkdir(parents=True, exist_ok=True)

        start = 0.0
        with table_path.open("w", newline="", encoding="utf-8-sig") as f:
            writer = csv.writer(f)
            writer.writerow([
                "index", "original_filename", "start_time", "end_time",
                "duration", "original_duration", "original_resolution", "original_fps",
                "target_resolution", "target_fps",
            ])
            for idx, info in enumerate(clip_infos):
                duration = info["rounded_duration"]
                end = start + duration
                writer.writerow([
                    idx + 1,
                    info["path"].name,
                    f"{start:.6f}",
                    f"{end:.6f}",
                    f"{duration:.6f}",
                    f"{info['original_duration']:.6f}",
                    f"{info['width']}x{info['height']}",
                    f"{info['fps']:.3f}",
                    f"{resolution[0]}x{resolution[1]}",
                    f"{fps:.3f}",
                ])
                start = end

        print(f"记录表已保存：{table_path}")
        print(f"总时长：{start:.3f}s")

    finally:
        if not keep_temp:
            import shutil
            shutil.rmtree(tmpdir, ignore_errors=True)
        else:
            print(f"临时文件保留在：{tmpdir}")


def parse_time(value: str) -> float:
    try:
        return float(value)
    except ValueError:
        # 支持 HH:MM:SS.xxx
        parts = value.split(":")
        seconds = 0.0
        for i, p in enumerate(reversed(parts)):
            seconds += float(p) * (60 ** i)
        return seconds


def get_video_fps(path: Path) -> float:
    """从合并后的视频里读取实际帧率（CSV 里没写 target_fps 时 fallback）。"""
    cmd = [
        str(get_ffprobe_path()), "-v", "error", "-select_streams", "v:0",
        "-show_entries", "stream=r_frame_rate", "-of", "json", str(path),
    ]
    res = run_cmd(cmd, quiet=True)
    data = json.loads(res.stdout)
    rate = (data.get("streams") or [{}])[0].get("r_frame_rate", "")
    if rate and "/" in rate:
        num, den = rate.split("/")
        if int(den):
            return float(num) / float(den)
    return 0.0


def get_audio_sample_rate(path: Path) -> int:
    """从合并后的视频里读取音频采样率。"""
    cmd = [
        str(get_ffprobe_path()), "-v", "error", "-select_streams", "a:0",
        "-show_entries", "stream=sample_rate", "-of", "json", str(path),
    ]
    res = run_cmd(cmd, check=False, quiet=True)
    try:
        data = json.loads(res.stdout)
        return int((data.get("streams") or [{}])[0]["sample_rate"])
    except Exception:
        return 48000


def split(
    merged_video: Path,
    table_path: Path,
    output_dir: Path,
    copy_codec: bool = False,
) -> None:
    if not table_path.exists():
        raise RuntimeError(f"记录表不存在：{table_path}")
    output_dir.mkdir(parents=True, exist_ok=True)

    rows: List[Dict] = []
    with table_path.open("r", encoding="utf-8-sig") as f:
        reader = csv.DictReader(f)
        for row in reader:
            rows.append(row)

    print(f"读取记录表 {table_path}，共 {len(rows)} 个片段")

    # 帧率/采样率 fallback（兼容旧表格）
    merged_fps = get_video_fps(merged_video) if rows else 60.0
    audio_sample_rate = get_audio_sample_rate(merged_video) if rows else 48000

    for idx, row in enumerate(rows):
        original_name = row["original_filename"]
        start = parse_time(row["start_time"])
        end = parse_time(row["end_time"])
        duration = end - start
        if duration <= 0:
            print(f"跳过无效时长片段：{original_name}")
            continue

        # 输出文件名保留原文件名（扩展名尽可能与原文件一致，若不支持则统一用 .mp4）
        orig_path = Path(original_name)
        ext = orig_path.suffix.lower()
        if ext not in SUPPORTED_EXTS or not ext:
            ext = ".mp4"
        out_name = orig_path.stem + ext
        out_path = output_dir / out_name
        if out_path.exists():
            out_path = output_dir / f"{orig_path.stem}_{idx + 1:04d}{ext}"

        target_fps = None
        if row.get("target_fps"):
            try:
                target_fps = float(row["target_fps"])
            except ValueError:
                target_fps = None
        if not target_fps:
            target_fps = merged_fps
        if not target_fps:
            target_fps = 60.0

        print(f"[{idx + 1}/{len(rows)}] 截取 {start:.3f}s ~ {end:.3f}s -> {out_path.name}")

        cmd = [
            str(get_ffmpeg_path()), "-y", "-hide_banner",
            "-i", str(merged_video),
        ]

        if copy_codec:
            # -c copy 只能按时间切，遇到关键帧会包含前后额外帧
            cmd += [
                "-ss", str(start), "-t", str(duration),
                "-c", "copy", "-map", "0",
            ]
        else:
            # 按帧截取视频，避免时间切分落在上一帧的显示区间内导致尾帧被带进来
            start_frame = round(start * target_fps)
            end_frame = round((start + duration) * target_fps)
            vf = f"trim=start_frame={start_frame}:end_frame={end_frame},setpts=PTS-STARTPTS"
            # 音频按时间切，保持内容同步
            af = f"atrim=start={start}:end={end},asetpts=PTS-STARTPTS"
            cmd += [
                "-vf", vf,
                "-af", af,
                "-c:v", "libx264", "-preset", "fast", "-crf", "18",
                "-r", str(target_fps),
                "-c:a", "aac", "-b:a", "192k",
                "-ar", str(audio_sample_rate), "-ac", "2",
            ]
        cmd += [str(out_path)]
        run_cmd(cmd, quiet=False)

    print(f"拆分完成，输出目录：{output_dir}")


def info(table_path: Path) -> None:
    if not table_path.exists():
        raise RuntimeError(f"记录表不存在：{table_path}")
    total = 0.0
    with table_path.open("r", encoding="utf-8-sig") as f:
        reader = csv.DictReader(f)
        print(
            f"{'#':<4} {'文件名':<36} {'开始':<10} {'结束':<10} {'时长':<10} "
            f"{'原始':<10} {'原始分辨率':<12} {'原始帧率':<10} {'目标分辨率':<12} {'目标帧率':<10}"
        )
        for row in reader:
            duration = parse_time(row["end_time"]) - parse_time(row["start_time"])
            total += duration
            print(
                f"{row['index']:<4} {row['original_filename']:<36} "
                f"{parse_time(row['start_time']):<10.3f} {parse_time(row['end_time']):<10.3f} "
                f"{duration:<10.3f} "
                f"{row.get('original_duration', ''):<10} "
                f"{row.get('original_resolution', ''):<12} "
                f"{row.get('original_fps', ''):<10} "
                f"{row.get('target_resolution', ''):<12} "
                f"{row.get('target_fps', ''):<10}"
            )
    print(f"总时长：{total:.3f}s")


def main() -> int:
    parser = argparse.ArgumentParser(
        description="视频合并高清化 + 按记录表拆回",
        formatter_class=argparse.RawDescriptionHelpFormatter,
        epilog="""
示例：
  合并并生成记录表：
    python video_merge_split.py merge -i ./low_res_clips -o ./merged_hd.mp4 -r 1920x1080

  查看记录表：
    python video_merge_split.py info -t ./merged_hd.csv

  按记录表拆回（默认重编码，精确切分）：
    python video_merge_split.py split -i ./merged_hd.mp4 -t ./merged_hd.csv -o ./restored_clips

  使用 -c copy 快速拆分（可能有几帧偏差）：
    python video_merge_split.py split -i ./merged_hd.mp4 -t ./merged_hd.csv -o ./restored_clips --copy
        """,
    )
    sub = parser.add_subparsers(dest="command", required=True)

    # merge
    p_merge = sub.add_parser("merge", help="把文件夹视频统一高清化并合并")
    p_merge.add_argument("-i", "--input", required=True, type=Path, help="输入文件夹")
    p_merge.add_argument("-o", "--output", required=True, type=Path, help="合并后的视频路径")
    p_merge.add_argument("-r", "--resolution", default="1920x1080", type=parse_resolution,
                         help="目标分辨率，默认 1920x1080")
    p_merge.add_argument("--fps", type=float, default=60.0, help="统一帧率，默认 60")
    p_merge.add_argument("--crf", type=int, default=18, help="x264 质量，默认 18（越小越清晰）")
    p_merge.add_argument("--preset", default="fast", help="x264 编码速度，默认 fast")
    p_merge.add_argument("-t", "--table", type=Path, default=None,
                         help="记录表输出路径，默认与合并视频同名 .csv")
    p_merge.add_argument("--keep-temp", action="store_true", help="保留临时标准化文件")

    # split
    p_split = sub.add_parser("split", help="读取记录表把合并视频拆回去")
    p_split.add_argument("-i", "--input", required=True, type=Path, help="合并后的视频路径")
    p_split.add_argument("-t", "--table", required=True, type=Path, help="记录表 CSV 路径")
    p_split.add_argument("-o", "--output", required=True, type=Path, help="输出文件夹")
    p_split.add_argument("--copy", action="store_true", help="拆分时使用 -c copy 不再重编码（可能因关键帧导致起止时间有几帧偏差）")

    # info
    p_info = sub.add_parser("info", help="查看记录表信息")
    p_info.add_argument("-t", "--table", required=True, type=Path, help="记录表 CSV 路径")

    args = parser.parse_args()

    try:
        if args.command == "merge":
            merge(
                args.input, args.output, args.resolution, args.fps,
                args.crf, args.preset, args.table, args.keep_temp,
            )
        elif args.command == "split":
            split(args.input, args.table, args.output, copy_codec=args.copy)
        elif args.command == "info":
            info(args.table)
    except RuntimeError as e:
        print(e, file=sys.stderr)
        return 1

    return 0


if __name__ == "__main__":
    sys.exit(main())
