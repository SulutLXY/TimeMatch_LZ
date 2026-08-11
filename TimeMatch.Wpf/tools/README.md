# 视频合并 / 拆分工具

本目录下的两个 Python 脚本是 TimeMatch 的配套视频处理工具，从 CutAndOut 项目移植而来。

## 文件

| 文件 | 说明 |
|---|---|
| `video_merge_split.py` | 命令行版核心脚本：合并、拆分、查看记录表 |
| `gui.py` | 图形界面版（tkinter），功能与命令行版一致 |
| `ffmpeg.exe` / `ffprobe.exe` | 视频处理依赖（已由 TimeMatch 项目自带） |

## 依赖

- Python 3.8+
- ffmpeg / ffprobe（本目录已自带）

无需安装第三方 Python 库。

## 命令行用法

### 1. 合并并生成记录表

```bash
python video_merge_split.py merge -i ./原始素材 -o ./merged_hd.mp4 -r 1920x1080
```

参数：

| 参数 | 说明 | 默认值 |
|---|---|---|
| `-i` | 输入文件夹 | 必填 |
| `-o` | 合并输出视频 | 必填 |
| `-r` | 目标分辨率，如 `1920x1080` | `1920x1080` |
| `--fps` | 统一帧率 | `60` |
| `--crf` | x264 质量，越小越清晰 | `18` |
| `--preset` | x264 编码速度预设 | `fast` |
| `-t` | 记录表输出路径 | 与输出视频同名 `.csv` |
| `--keep-temp` | 保留临时标准化文件 | 默认删除 |

### 2. 查看记录表

```bash
python video_merge_split.py info -t ./merged_hd.csv
```

### 3. 拆分回原始片段

```bash
python video_merge_split.py split -i ./merged_hd.mp4 -t ./merged_hd.csv -o ./拆分结果
```

加 `--copy` 可快速拆分不再重编码（可能有几帧偏差）。

## 图形界面用法

```bash
python gui.py
```

界面包含三个标签页：合并、拆分、查看记录表。

## 合并时的工作流程

1. 按规则把每个视频时长取整到整数秒：
   - 小数点后 **> 0.7s** 向上取整（2.8s → 3s）
   - 小数点后 **<= 0.7s** 向下取整（2.3s → 2s）
   - 不足 1 秒补到 1 秒
2. 统一帧率和分辨率，用 `trim`/`tpad` 精确到帧数。
3. 临时片段使用 H.264 + PCM 音频（`.mov`），避免 AAC decoder delay 导致合并偏移。
4. 最终合并时统一编码为 AAC 音频。
5. 生成 `clip_table.csv` 记录每个片段的起止时间、原文件名、原始分辨率等信息。

拆分时默认按帧号截取，避免把上一段尾帧带进来。
