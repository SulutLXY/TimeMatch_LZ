#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
视频合并/拆分工具 —— 图形界面版（TimeMatch 配套工具）

用法：
    python gui.py

依赖：
    Python 3.8+（自带 tkinter），ffmpeg.exe / ffprobe.exe 与本脚本放在同一目录
    （TimeMatch 输出目录的 tools/ 下），或在系统 PATH 中。
"""

import csv
import queue
import sys
import threading
import tkinter as tk
from pathlib import Path
from tkinter import filedialog, messagebox, scrolledtext, ttk

from video_merge_split import info, merge, parse_resolution, split


class QueueLogger:
    """把 sys.stdout / stderr 重定向到一个线程安全的队列。"""

    def __init__(self, q: queue.Queue):
        self.q = q

    def write(self, s: str) -> None:
        if s:
            self.q.put(s)

    def flush(self) -> None:
        pass


class App:
    def __init__(self, root: tk.Tk):
        self.root = root
        self.root.title("视频合并 / 拆分工具")
        self.root.geometry("850x650")
        self.root.minsize(700, 500)

        self.log_queue = queue.Queue()
        self.worker_thread: threading.Thread | None = None
        self.worker_error: Exception | None = None
        self.run_buttons: list[ttk.Button] = []

        self._build_ui()

    def _build_ui(self) -> None:
        notebook = ttk.Notebook(self.root)
        notebook.pack(fill=tk.BOTH, expand=True, padx=10, pady=5)

        self.merge_tab = self._build_merge_tab(notebook)
        self.split_tab = self._build_split_tab(notebook)
        self.info_tab = self._build_info_tab(notebook)

        notebook.add(self.merge_tab, text="  合并  ")
        notebook.add(self.split_tab, text="  拆分  ")
        notebook.add(self.info_tab, text="  查看记录表  ")

        progress_frame = ttk.Frame(self.root)
        progress_frame.pack(fill=tk.X, padx=10, pady=2)
        ttk.Label(progress_frame, text="进度：").pack(side=tk.LEFT)
        self.progress = ttk.Progressbar(progress_frame, mode="indeterminate")
        self.progress.pack(side=tk.LEFT, fill=tk.X, expand=True, padx=5)

        log_frame = ttk.LabelFrame(self.root, text="运行日志")
        log_frame.pack(fill=tk.BOTH, expand=True, padx=10, pady=5)
        self.log_text = scrolledtext.ScrolledText(
            log_frame, wrap=tk.WORD, state=tk.DISABLED, height=10,
        )
        self.log_text.pack(fill=tk.BOTH, expand=True, padx=5, pady=5)

    def _path_row(
        self,
        parent: ttk.Frame,
        label: str,
        var: tk.StringVar,
        row: int,
        is_dir: bool = False,
        is_save: bool = False,
        filetypes: list | None = None,
    ) -> None:
        ttk.Label(parent, text=label).grid(row=row, column=0, sticky=tk.E, padx=5, pady=5)
        entry = ttk.Entry(parent, textvariable=var)
        entry.grid(row=row, column=1, sticky=tk.EW, padx=5, pady=5)

        def browse() -> None:
            if is_dir:
                p = filedialog.askdirectory(title=f"选择{label}")
            elif is_save:
                p = filedialog.asksaveasfilename(
                    title=f"选择{label}",
                    defaultextension=".mp4",
                    filetypes=filetypes or [("MP4 视频", "*.mp4"), ("所有文件", "*.*")],
                )
            else:
                p = filedialog.askopenfilename(
                    title=f"选择{label}",
                    filetypes=filetypes or [("所有文件", "*.*")],
                )
            if p:
                var.set(p)

        ttk.Button(parent, text="浏览...", command=browse).grid(row=row, column=2, padx=5, pady=5)

    def _build_merge_tab(self, notebook: ttk.Notebook) -> ttk.Frame:
        frame = ttk.Frame(notebook)
        frame.columnconfigure(1, weight=1)

        self.merge_input_var = tk.StringVar()
        self.merge_output_var = tk.StringVar()
        self.merge_table_var = tk.StringVar()
        self.merge_resolution_var = tk.StringVar(value="1920x1080")
        self.merge_fps_var = tk.StringVar(value="60")
        self.merge_crf_var = tk.StringVar(value="18")
        self.merge_preset_var = tk.StringVar(value="fast")

        self._path_row(frame, "输入文件夹", self.merge_input_var, 0, is_dir=True)
        self._path_row(
            frame, "合并输出视频", self.merge_output_var, 1, is_save=True,
            filetypes=[("MP4 视频", "*.mp4"), ("所有文件", "*.*")],
        )
        self._path_row(
            frame, "记录表路径", self.merge_table_var, 2, is_save=True,
            filetypes=[("CSV 表格", "*.csv"), ("所有文件", "*.*")],
        )

        ttk.Label(frame, text="目标分辨率").grid(row=3, column=0, sticky=tk.E, padx=5, pady=5)
        ttk.Entry(frame, textvariable=self.merge_resolution_var, width=12).grid(
            row=3, column=1, sticky=tk.W, padx=5, pady=5,
        )

        ttk.Label(frame, text="统一帧率 FPS").grid(row=4, column=0, sticky=tk.E, padx=5, pady=5)
        ttk.Entry(frame, textvariable=self.merge_fps_var, width=12).grid(
            row=4, column=1, sticky=tk.W, padx=5, pady=5,
        )

        ttk.Label(frame, text="CRF 质量").grid(row=5, column=0, sticky=tk.E, padx=5, pady=5)
        ttk.Entry(frame, textvariable=self.merge_crf_var, width=12).grid(
            row=5, column=1, sticky=tk.W, padx=5, pady=5,
        )
        ttk.Label(frame, text="越小越清晰，默认 18").grid(row=5, column=2, sticky=tk.W, padx=5, pady=5)

        ttk.Label(frame, text="编码预设").grid(row=6, column=0, sticky=tk.E, padx=5, pady=5)
        preset_cb = ttk.Combobox(
            frame, textvariable=self.merge_preset_var,
            values=["ultrafast", "superfast", "veryfast", "faster", "fast", "medium", "slow"],
            state="readonly", width=12,
        )
        preset_cb.grid(row=6, column=1, sticky=tk.W, padx=5, pady=5)

        ttk.Label(frame, text="留空则自动生成与输出视频同名的 .csv").grid(
            row=7, column=1, sticky=tk.W, padx=5, pady=2,
        )

        btn = ttk.Button(frame, text="开始合并", command=self._on_merge)
        btn.grid(row=8, column=1, pady=20)
        self.run_buttons.append(btn)

        return frame

    def _build_split_tab(self, notebook: ttk.Notebook) -> ttk.Frame:
        frame = ttk.Frame(notebook)
        frame.columnconfigure(1, weight=1)

        self.split_input_var = tk.StringVar()
        self.split_table_var = tk.StringVar()
        self.split_output_var = tk.StringVar()
        self.split_copy_var = tk.BooleanVar(value=False)

        self._path_row(
            frame, "合并视频", self.split_input_var, 0,
            filetypes=[("视频文件", "*.mp4;*.mov;*.mkv;*.avi"), ("所有文件", "*.*")],
        )
        self._path_row(
            frame, "记录表 CSV", self.split_table_var, 1,
            filetypes=[("CSV 表格", "*.csv"), ("所有文件", "*.*")],
        )
        self._path_row(frame, "输出文件夹", self.split_output_var, 2, is_dir=True)

        cb = ttk.Checkbutton(
            frame, text="使用 -c copy（不再重编码，可能有几帧偏差）",
            variable=self.split_copy_var,
        )
        cb.grid(row=3, column=1, sticky=tk.W, padx=5, pady=5)

        btn = ttk.Button(frame, text="开始拆分", command=self._on_split)
        btn.grid(row=4, column=1, pady=20)
        self.run_buttons.append(btn)

        return frame

    def _build_info_tab(self, notebook: ttk.Notebook) -> ttk.Frame:
        frame = ttk.Frame(notebook)
        frame.columnconfigure(1, weight=1)

        self.info_table_var = tk.StringVar()
        self._path_row(
            frame, "记录表 CSV", self.info_table_var, 0,
            filetypes=[("CSV 表格", "*.csv"), ("所有文件", "*.*")],
        )

        btn = ttk.Button(frame, text="加载并查看", command=self._on_info)
        btn.grid(row=1, column=1, pady=10, sticky=tk.W)
        self.run_buttons.append(btn)

        columns = ("index", "filename", "start", "end", "duration", "orig_duration", "orig_res", "orig_fps", "target_res", "target_fps")
        self.info_tree = ttk.Treeview(
            frame, columns=columns, show="headings", height=15,
        )
        self.info_tree.heading("index", text="#")
        self.info_tree.heading("filename", text="原文件名")
        self.info_tree.heading("start", text="开始")
        self.info_tree.heading("end", text="结束")
        self.info_tree.heading("duration", text="时长")
        self.info_tree.heading("orig_duration", text="原始时长")
        self.info_tree.heading("orig_res", text="原分辨率")
        self.info_tree.heading("orig_fps", text="原帧率")
        self.info_tree.heading("target_res", text="目标分辨率")
        self.info_tree.heading("target_fps", text="目标帧率")

        self.info_tree.column("index", width=40, anchor=tk.CENTER)
        self.info_tree.column("filename", width=180)
        self.info_tree.column("start", width=70, anchor=tk.CENTER)
        self.info_tree.column("end", width=70, anchor=tk.CENTER)
        self.info_tree.column("duration", width=70, anchor=tk.CENTER)
        self.info_tree.column("orig_duration", width=80, anchor=tk.CENTER)
        self.info_tree.column("orig_res", width=80, anchor=tk.CENTER)
        self.info_tree.column("orig_fps", width=70, anchor=tk.CENTER)
        self.info_tree.column("target_res", width=80, anchor=tk.CENTER)
        self.info_tree.column("target_fps", width=70, anchor=tk.CENTER)

        vsb = ttk.Scrollbar(frame, orient=tk.VERTICAL, command=self.info_tree.yview)
        hsb = ttk.Scrollbar(frame, orient=tk.HORIZONTAL, command=self.info_tree.xview)
        self.info_tree.configure(yscrollcommand=vsb.set, xscrollcommand=hsb.set)

        self.info_tree.grid(row=2, column=0, columnspan=3, sticky=tk.NSEW, padx=5, pady=5)
        vsb.grid(row=2, column=3, sticky=tk.NS, pady=5)
        hsb.grid(row=3, column=0, columnspan=3, sticky=tk.EW, padx=5)

        frame.rowconfigure(2, weight=1)

        return frame

    def _log(self, msg: str) -> None:
        self.log_text.configure(state=tk.NORMAL)
        self.log_text.insert(tk.END, msg)
        self.log_text.see(tk.END)
        self.log_text.configure(state=tk.DISABLED)

    def _set_running(self, running: bool) -> None:
        for btn in self.run_buttons:
            btn.configure(state=tk.DISABLED if running else tk.NORMAL)
        if running:
            self.progress.start(10)
            self.log_text.configure(state=tk.NORMAL)
            self.log_text.delete("1.0", tk.END)
            self.log_text.configure(state=tk.DISABLED)
        else:
            self.progress.stop()

    def _run_task(self, target, kwargs: dict) -> None:
        self.worker_error = None
        self._set_running(True)

        queue_logger = QueueLogger(self.log_queue)
        old_out, old_err = sys.stdout, sys.stderr
        sys.stdout = queue_logger
        sys.stderr = queue_logger

        def wrapper():
            try:
                target(**kwargs)
            except Exception as e:
                self.worker_error = e
                import traceback
                traceback.print_exc()

        self.worker_thread = threading.Thread(target=wrapper, daemon=True)
        self.worker_thread.start()

        sys.stdout = old_out
        sys.stderr = old_err

        self._poll_log()

    def _poll_log(self) -> None:
        while True:
            try:
                msg = self.log_queue.get_nowait()
                self._log(msg)
            except queue.Empty:
                break

        if self.worker_thread.is_alive():
            self.root.after(100, self._poll_log)
        else:
            self._set_running(False)
            if self.worker_error:
                messagebox.showerror("出错", f"任务失败：\n{self.worker_error}")
            else:
                messagebox.showinfo("完成", "任务已结束。")

    def _validate_merge(self) -> dict | None:
        input_dir = Path(self.merge_input_var.get().strip())
        if not input_dir.is_dir():
            messagebox.showerror("输入错误", "输入文件夹不存在")
            return None

        output = Path(self.merge_output_var.get().strip())
        if not output.name:
            messagebox.showerror("输入错误", "请指定合并输出视频路径")
            return None

        try:
            resolution = parse_resolution(self.merge_resolution_var.get().strip())
        except Exception:
            messagebox.showerror("输入错误", "目标分辨率格式不正确，例如 1920x1080")
            return None

        try:
            fps = float(self.merge_fps_var.get().strip())
        except ValueError:
            messagebox.showerror("输入错误", "帧率必须是数字")
            return None

        try:
            crf = int(self.merge_crf_var.get().strip())
        except ValueError:
            messagebox.showerror("输入错误", "CRF 必须是整数")
            return None

        table_text = self.merge_table_var.get().strip()
        table_path = Path(table_text) if table_text else None

        return {
            "input_dir": input_dir,
            "output": output,
            "resolution": resolution,
            "fps": fps,
            "crf": crf,
            "preset": self.merge_preset_var.get().strip(),
            "table_path": table_path,
            "keep_temp": False,
        }

    def _on_merge(self) -> None:
        kwargs = self._validate_merge()
        if kwargs:
            self._run_task(merge, kwargs)

    def _validate_split(self) -> dict | None:
        merged = Path(self.split_input_var.get().strip())
        if not merged.is_file():
            messagebox.showerror("输入错误", "合并视频不存在")
            return None

        table = Path(self.split_table_var.get().strip())
        if not table.is_file():
            messagebox.showerror("输入错误", "记录表不存在")
            return None

        output_dir = Path(self.split_output_var.get().strip())
        if not output_dir:
            messagebox.showerror("输入错误", "请指定输出文件夹")
            return None

        return {
            "merged_video": merged,
            "table_path": table,
            "output_dir": output_dir,
            "copy_codec": self.split_copy_var.get(),
        }

    def _on_split(self) -> None:
        kwargs = self._validate_split()
        if kwargs:
            self._run_task(split, kwargs)

    def _on_info(self) -> None:
        table = Path(self.info_table_var.get().strip())
        if not table.is_file():
            messagebox.showerror("输入错误", "记录表不存在")
            return

        for item in self.info_tree.get_children():
            self.info_tree.delete(item)

        try:
            with table.open("r", encoding="utf-8-sig") as f:
                reader = csv.DictReader(f)
                for row in reader:
                    duration = float(row["end_time"]) - float(row["start_time"])
                    self.info_tree.insert(
                        "", tk.END,
                        values=(
                            row.get("index", ""),
                            row.get("original_filename", ""),
                            f"{float(row['start_time']):.3f}",
                            f"{float(row['end_time']):.3f}",
                            f"{duration:.3f}",
                            row.get("original_duration", ""),
                            row.get("original_resolution", ""),
                            row.get("original_fps", ""),
                            row.get("target_resolution", ""),
                            row.get("target_fps", ""),
                        ),
                    )
        except Exception as e:
            messagebox.showerror("读取失败", f"无法读取记录表：\n{e}")


def main():
    root = tk.Tk()
    App(root)
    root.mainloop()


if __name__ == "__main__":
    main()
