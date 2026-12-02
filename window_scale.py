"""Windows window resizer. Python 3, standard library only."""
import ctypes as C
from ctypes import wintypes as W
import sys
import tkinter as tk
from tkinter import ttk, messagebox

if sys.platform != 'win32':
    raise SystemExit('This tool requires Windows.')

u = C.WinDLL('user32', use_last_error=True)
dwm = C.WinDLL('dwmapi')
try:
    u.SetProcessDpiAwarenessContext(C.c_void_p(-4))
except (AttributeError, OSError):
    pass

ENUM = C.WINFUNCTYPE(W.BOOL, W.HWND, W.LPARAM)
u.EnumWindows.argtypes = [ENUM, W.LPARAM]
u.IsWindowVisible.argtypes = [W.HWND]
u.IsWindow.argtypes = [W.HWND]
u.IsIconic.argtypes = [W.HWND]
u.GetWindowTextLengthW.argtypes = [W.HWND]
u.GetWindowTextW.argtypes = [W.HWND, W.LPWSTR, C.c_int]
u.GetWindowRect.argtypes = [W.HWND, C.POINTER(W.RECT)]
u.GetClientRect.argtypes = [W.HWND, C.POINTER(W.RECT)]
u.SetWindowPos.argtypes = [W.HWND, W.HWND, C.c_int, C.c_int, C.c_int, C.c_int, W.UINT]
u.GetAncestor.argtypes = [W.HWND, W.UINT]
u.GetAncestor.restype = W.HWND
get_style = u.GetWindowLongPtrW if C.sizeof(C.c_void_p) == 8 else u.GetWindowLongW
set_style = u.SetWindowLongPtrW if C.sizeof(C.c_void_p) == 8 else u.SetWindowLongW
get_style.argtypes = [W.HWND, C.c_int]
get_style.restype = C.c_ssize_t
set_style.argtypes = [W.HWND, C.c_int, C.c_ssize_t]
set_style.restype = C.c_ssize_t
u.SetLayeredWindowAttributes.argtypes = [W.HWND, W.DWORD, C.c_ubyte, W.DWORD]
u.SetLayeredWindowAttributes.restype = W.BOOL
u.GetLayeredWindowAttributes.argtypes = [W.HWND, C.POINTER(W.DWORD),
                                       C.POINTER(C.c_ubyte), C.POINTER(W.DWORD)]
u.GetLayeredWindowAttributes.restype = W.BOOL
LAYERED = 0x00080000

def change_style(hwnd, style):
    C.set_last_error(0)
    previous = set_style(hwnd, -20, style)
    if previous == 0 and C.get_last_error():
        raise ValueError(f'无法修改窗口透明度（错误 {C.get_last_error()}）。请检查游戏与工具权限是否一致。')

class Properties(C.Structure):
    _fields_ = [('flags', W.DWORD), ('destination', W.RECT),
                ('source', W.RECT), ('opacity', C.c_ubyte),
                ('visible', W.BOOL), ('client_only', W.BOOL)]

dwm.DwmRegisterThumbnail.argtypes = [W.HWND, W.HWND, C.POINTER(W.HANDLE)]
dwm.DwmRegisterThumbnail.restype = C.c_long
dwm.DwmUpdateThumbnailProperties.argtypes = [W.HANDLE, C.POINTER(Properties)]
dwm.DwmUpdateThumbnailProperties.restype = C.c_long
dwm.DwmQueryThumbnailSourceSize.argtypes = [W.HANDLE, C.POINTER(W.SIZE)]
dwm.DwmUnregisterThumbnail.argtypes = [W.HANDLE]

class App:
    def __init__(self, root):
        self.root = root
        self.windows = []
        self.original_opacity = {}
        self.target = None
        self.preview = None
        self.thumb = None
        self.pending = None
        root.title('DNF 窗口缩小工具')
        root.geometry('620x470')
        root.minsize(580, 450)
        body = ttk.Frame(root, padding=16)
        body.pack(fill='both', expand=True)
        ttk.Label(body, text='先将 DNF 设置为窗口模式，再刷新并选择游戏窗口。').pack(anchor='w')
        row = ttk.Frame(body)
        row.pack(fill='x', pady=12)
        self.combo = ttk.Combobox(row, state='readonly')
        self.combo.pack(side='left', fill='x', expand=True)
        ttk.Button(row, text='刷新窗口', command=self.refresh).pack(side='left', padx=(8, 0))
        dims = ttk.Frame(body)
        dims.pack(fill='x')
        self.width = tk.StringVar(value='320')
        self.height = tk.StringVar(value='200')
        for label, value in [('宽度', self.width), ('高度', self.height)]:
            ttk.Label(dims, text=label).pack(side='left', padx=(0, 6))
            ttk.Entry(dims, textvariable=value, width=8).pack(side='left', padx=(0, 16))
        ttk.Label(dims, text='像素（包含窗口边框）').pack(side='left')
        self.keep = tk.BooleanVar()
        ttk.Checkbutton(body, text='持续保持尺寸（每秒一次；异常时取消勾选）',
                        variable=self.keep, command=self.toggle_keep).pack(anchor='w', pady=12)
        buttons = ttk.Frame(body)
        buttons.pack(fill='x')
        ttk.Button(buttons, text='调整游戏窗口', command=self.resize).pack(side='left')
        ttk.Button(buttons, text='恢复 1080 × 675', command=self.restore).pack(side='left', padx=8)
        ttk.Button(buttons, text='打开缩略预览', command=self.open_preview).pack(side='left')
        opacity_row = ttk.Frame(body)
        opacity_row.pack(fill='x', pady=(16, 0))
        ttk.Label(opacity_row, text='不透明度').pack(side='left')
        self.opacity = tk.DoubleVar(value=100)
        self.opacity_text = tk.StringVar(value='100%')
        ttk.Scale(opacity_row, from_=20, to=100, variable=self.opacity,
                  command=lambda value: self.opacity_text.set(f'{float(value):.0f}%')).pack(
                      side='left', fill='x', expand=True, padx=8)
        ttk.Label(opacity_row, textvariable=self.opacity_text, width=5).pack(side='left')
        ttk.Button(opacity_row, text='应用透明度', command=self.apply_opacity).pack(side='left', padx=6)
        ttk.Button(opacity_row, text='恢复原透明度', command=self.restore_opacity).pack(side='left')
        self.status = tk.StringVar(value='就绪。默认尺寸为 320 × 200。')
        ttk.Label(body, textvariable=self.status, wraplength=565).pack(anchor='w', pady=16)
        ttk.Label(body, text='缩略预览只能观看，不能直接操作游戏；拖动预览窗口边缘可缩放。\n'
                  '游戏拒绝调整时不要反复强制；本工具不会绕过游戏保护。',
                  wraplength=565).pack(anchor='w')
        root.protocol('WM_DELETE_WINDOW', self.close)
        self.refresh()

    def refresh(self):
        found = []
        @ENUM
        def visit(hwnd, _):
            if u.IsWindowVisible(hwnd):
                n = u.GetWindowTextLengthW(hwnd)
                if n:
                    text = C.create_unicode_buffer(n + 1)
                    u.GetWindowTextW(hwnd, text, n + 1)
                    if text.value not in ('DNF 窗口缩小工具', '游戏缩略预览（仅观看）'):
                        found.append((hwnd, text.value))
            return True
        u.EnumWindows(visit, 0)
        found.sort(key=lambda item: ('dnf' not in item[1].lower() and '地下城' not in item[1], item[1]))
        self.windows = found
        self.combo['values'] = [f'{title}  [0x{hwnd:X}]' for hwnd, title in found]
        if found:
            self.combo.current(0)

    def selected(self):
        index = self.combo.current()
        if index < 0 or index >= len(self.windows):
            raise ValueError('请先选择游戏窗口。')
        hwnd = self.windows[index][0]
        if not u.IsWindow(hwnd):
            raise ValueError('窗口已关闭，请刷新列表。')
        return hwnd

    def dimensions(self):
        try:
            w, h = int(self.width.get()), int(self.height.get())
        except ValueError:
            raise ValueError('宽度和高度需要填写整数。')
        if not (160 <= w <= 7680 and 120 <= h <= 4320):
            raise ValueError('宽度范围 160–7680，高度范围 120–4320。')
        return w, h

    def resize(self, quiet=False):
        try:
            hwnd = self.selected()
            w, h = self.dimensions()
            if u.IsIconic(hwnd):
                raise ValueError('请先从任务栏还原游戏窗口。')
            rect = W.RECT()
            if not u.GetWindowRect(hwnd, C.byref(rect)):
                raise ValueError('无法读取窗口尺寸。')
            # NOSENDCHANGING avoids WM_WINDOWPOSCHANGING; ASYNC avoids hanging on a busy game.
            if not u.SetWindowPos(hwnd, None, 0, 0, w, h, 0x0002 | 0x0004 | 0x0010 | 0x0400 | 0x4000):
                raise ValueError(f'Windows 拒绝调整窗口（错误 {C.get_last_error()}）。可能是权限不同。')
            self.target = hwnd
            self.root.after(450, lambda: self.check_size(hwnd, w, h))
        except ValueError as error:
            self.keep.set(False)
            self.status.set(str(error))
            if not quiet:
                messagebox.showwarning('无法调整', str(error))

    def check_size(self, hwnd, w, h):
        rect = W.RECT()
        if u.IsWindow(hwnd) and u.GetWindowRect(hwnd, C.byref(rect)):
            actual = (rect.right - rect.left, rect.bottom - rect.top)
            if actual == (w, h):
                self.status.set(f'窗口已调整为 {w} × {h}。若画面裁切，请恢复尺寸或使用缩略预览。')
            else:
                self.keep.set(False)
                self.status.set(f'游戏保留了 {actual[0]} × {actual[1]}，未接受目标尺寸。已停止持续调整，可改用缩略预览。')

    def toggle_keep(self):
        if self.pending:
            self.root.after_cancel(self.pending)
            self.pending = None
        if self.keep.get():
            self.tick()

    def tick(self):
        self.pending = None
        if self.keep.get():
            self.resize(quiet=True)
            if self.keep.get():
                self.pending = self.root.after(1000, self.tick)

    def restore(self):
        self.keep.set(False)
        try:
            hwnd = self.selected()
            w, h = 1080, 675
            if not u.SetWindowPos(hwnd, None, 0, 0, w, h, 0x0002 | 0x0004 | 0x0010 | 0x0400 | 0x4000):
                raise ValueError('恢复失败，请在游戏设置中恢复窗口尺寸。')
            self.status.set(f'已请求恢复到 {w} × {h}。')
            self.root.after(450, lambda: self.check_size(hwnd, w, h))
        except ValueError as error:
            self.status.set(str(error))

    def apply_opacity(self):
        try:
            hwnd = self.selected()
            percent = round(self.opacity.get())
            style = get_style(hwnd, -20)
            if hwnd not in self.original_opacity:
                color, alpha, flags = W.DWORD(), C.c_ubyte(), W.DWORD()
                if style & LAYERED:
                    if not u.GetLayeredWindowAttributes(hwnd, C.byref(color), C.byref(alpha), C.byref(flags)):
                        raise ValueError('该窗口使用特殊分层渲染，无法安全保存透明度设置。')
                self.original_opacity[hwnd] = (bool(style & LAYERED), color.value, alpha.value, flags.value)
            change_style(hwnd, style | LAYERED)
            _, color, _, flags = self.original_opacity[hwnd]
            if not u.SetLayeredWindowAttributes(hwnd, color, round(percent * 255 / 100), (flags & 1) | 2):
                error = C.get_last_error()
                self.reset_opacity(hwnd)
                raise ValueError(f'游戏窗口未接受透明度设置（错误 {error}）。')
            self.status.set(f'已设置不透明度 {percent}%（100% 为完全不透明）。关闭工具时恢复原透明度。')
        except ValueError as error:
            self.status.set(str(error))

    def reset_opacity(self, hwnd):
        saved = self.original_opacity.get(hwnd)
        if saved is None:
            return
        if u.IsWindow(hwnd):
            was_layered, color, alpha, flags = saved
            if was_layered:
                if not u.SetLayeredWindowAttributes(hwnd, color, alpha, flags):
                    raise ValueError('恢复原透明度失败，请保持工具打开并重试。')
            else:
                change_style(hwnd, get_style(hwnd, -20) & ~LAYERED)
        del self.original_opacity[hwnd]

    def restore_opacity(self):
        try:
            self.reset_opacity(self.selected())
            self.opacity.set(100)
            self.opacity_text.set('100%')
            self.status.set('已恢复原透明度。')
        except ValueError as error:
            self.status.set(str(error))

    def open_preview(self):
        try:
            hwnd = self.selected()
            w, h = self.dimensions()
            self.close_preview()
            win = tk.Toplevel(self.root)
            self.preview = win
            win.title('游戏缩略预览（仅观看）')
            win.geometry(f'{w}x{h}')
            win.configure(bg='black')
            win.attributes('-topmost', True)
            win.update_idletasks()
            destination = u.GetAncestor(win.winfo_id(), 2)
            thumb = W.HANDLE()
            hr = dwm.DwmRegisterThumbnail(destination, hwnd, C.byref(thumb))
            if hr != 0:
                self.close_preview()
                raise ValueError(f'无法创建系统缩略预览（HRESULT 0x{hr & 0xffffffff:08X}）。')
            self.thumb = thumb
            win.bind('<Configure>', self.update_preview)
            win.protocol('WM_DELETE_WINDOW', self.close_preview)
            self.update_preview()
            self.status.set('缩略预览已打开。请保持游戏未最小化；若黑屏，说明当前游戏渲染模式不支持系统预览。')
        except ValueError as error:
            self.status.set(str(error))

    def update_preview(self, event=None):
        if not self.thumb or not self.preview:
            return
        source = W.SIZE()
        if dwm.DwmQueryThumbnailSourceSize(self.thumb, C.byref(source)) != 0:
            return
        width, height = self.preview.winfo_width(), self.preview.winfo_height()
        scale = min(width / max(1, source.cx), height / max(1, source.cy))
        w, h = int(source.cx * scale), int(source.cy * scale)
        x, y = (width - w) // 2, (height - h) // 2
        props = Properties()
        props.flags = 1 | 4 | 8 | 16
        props.destination = W.RECT(x, y, x + w, y + h)
        props.opacity, props.visible, props.client_only = 255, True, False
        dwm.DwmUpdateThumbnailProperties(self.thumb, C.byref(props))

    def close_preview(self):
        if self.thumb:
            dwm.DwmUnregisterThumbnail(self.thumb)
            self.thumb = None
        if self.preview:
            self.preview.destroy()
            self.preview = None

    def close(self):
        self.keep.set(False)
        try:
            for hwnd in list(self.original_opacity):
                self.reset_opacity(hwnd)
        except ValueError as error:
            self.status.set(str(error))
            messagebox.showwarning('恢复透明度失败', str(error))
            return
        self.close_preview()
        self.root.destroy()

if __name__ == '__main__':
    root = tk.Tk()
    App(root)
    root.mainloop()
