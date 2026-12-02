using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Xml.Serialization;

static class Native {
    internal delegate bool EnumProc(IntPtr hwnd, IntPtr data);
    [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumProc callback, IntPtr data);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern uint GetMessageTime();
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] internal static extern int GetWindowText(IntPtr hwnd, System.Text.StringBuilder text, int size);
    [DllImport("user32.dll", SetLastError=true)] internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll", SetLastError=true)] internal static extern bool GetWindowPlacement(IntPtr hwnd, ref Placement placement);
    [DllImport("user32.dll", SetLastError=true)] internal static extern bool SetWindowPlacement(IntPtr hwnd, ref Placement placement);
    [DllImport("user32.dll", EntryPoint="GetWindowLongW")] internal static extern int GetStyle(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint="SetWindowLongW", SetLastError=true)] internal static extern int SetStyle(IntPtr hwnd, int index, int value);
    [DllImport("kernel32.dll")] internal static extern void SetLastError(uint error);
    [DllImport("user32.dll", SetLastError=true)] internal static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint color, byte alpha, uint flags);
    [DllImport("user32.dll")] internal static extern bool GetLayeredWindowAttributes(IntPtr hwnd, out uint color, out byte alpha, out uint flags);
    [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();
    [StructLayout(LayoutKind.Sequential)] internal struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] internal struct Size { public int Width, Height; }
    [StructLayout(LayoutKind.Sequential)] internal struct Placement {
        public int Length, Flags, ShowCommand;
        public Point MinPosition, MaxPosition;
        public Rect NormalPosition;
    }
    [StructLayout(LayoutKind.Sequential)] internal struct Props {
        public uint Flags; public Rect Destination, Source; public byte Opacity;
        [MarshalAs(UnmanagedType.Bool)] public bool Visible;
        [MarshalAs(UnmanagedType.Bool)] public bool ClientOnly;
    }
    [DllImport("dwmapi.dll")] internal static extern int DwmRegisterThumbnail(IntPtr destination, IntPtr source, out IntPtr thumbnail);
    [DllImport("dwmapi.dll")] internal static extern int DwmUnregisterThumbnail(IntPtr thumbnail);
    [DllImport("dwmapi.dll")] internal static extern int DwmQueryThumbnailSourceSize(IntPtr thumbnail, out Size size);
    [DllImport("dwmapi.dll")] internal static extern int DwmUpdateThumbnailProperties(IntPtr thumbnail, ref Props props);
}
class WindowItem {
    internal IntPtr Handle; internal string Title;
    public override string ToString() { return Title + " [0x" + Handle.ToInt64().ToString("X") + "]"; }
}
class OpacityState { internal bool Layered; internal uint Color, Flags; internal byte Alpha; }
struct WindowGeometry { internal Native.Placement Placement; internal Rectangle Bounds; }
public sealed class DisguiseSettings {
    public int Width = 320, Height = 200, Opacity = 20;
    public bool KeepSize, ShowPreview, ShowTyping;
    public int TypingWidth = TypingOverlay.DefaultWidth, TypingHeight = TypingOverlay.DefaultHeight;
    public int TypingOffset, TypingBottomGap = TypingOverlay.DefaultBottomGap;
    public int TypingSpeed = TypingDraft.DefaultSpeed;

    internal static string DefaultPath {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DNFWindowScale", "defaults.xml"); }
    }
    internal static DisguiseSettings Load(string path) {
        using (FileStream file = File.OpenRead(path))
            return (DisguiseSettings)new XmlSerializer(typeof(DisguiseSettings)).Deserialize(file);
    }
    internal void Save(string path) {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            using (FileStream file = File.Create(temporary))
                new XmlSerializer(typeof(DisguiseSettings)).Serialize(file, this);
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        } finally { File.Delete(temporary); }
    }
}
class Preview : Form {
    IntPtr thumbnail;
    bool restoringVisibility;
    internal IntPtr Source { get; private set; }
    internal Preview(IntPtr source, int width, int height) {
        Source = source;
        Text = "游戏缩略预览（仅观看）"; BackColor = Color.Black; TopMost = true;
        ClientSize = new System.Drawing.Size(width, height);
        int hr = Native.DwmRegisterThumbnail(Handle, source, out thumbnail);
        if (hr != 0) { Dispose(); throw new Exception("无法创建缩略预览：0x" + hr.ToString("X8")); }
        Resize += delegate { UpdatePreview(); };
        Shown += delegate { UpdatePreview(); };
    }
    protected override bool ShowWithoutActivation { get { return restoringVisibility; } }
    internal void RestoreVisibility() {
        restoringVisibility = true;
        try { Show(); }
        finally { restoringVisibility = false; }
    }
    void UpdatePreview() {
        Native.Size size;
        if (thumbnail == IntPtr.Zero || Native.DwmQueryThumbnailSourceSize(thumbnail, out size) != 0) return;
        double scale = Math.Min((double)ClientSize.Width / Math.Max(1, size.Width), (double)ClientSize.Height / Math.Max(1, size.Height));
        int w = (int)(size.Width * scale), h = (int)(size.Height * scale);
        int x = (ClientSize.Width-w)/2, y = (ClientSize.Height-h)/2;
        Native.Props p = new Native.Props(); p.Flags = 1|4|8|16;
        p.Destination = new Native.Rect { Left=x, Top=y, Right=x+w, Bottom=y+h };
        p.Opacity=255; p.Visible=true; p.ClientOnly=false;
        Native.DwmUpdateThumbnailProperties(thumbnail, ref p);
    }
    protected override void Dispose(bool disposing) {
        if (thumbnail != IntPtr.Zero) { Native.DwmUnregisterThumbnail(thumbnail); thumbnail=IntPtr.Zero; }
        base.Dispose(disposing);
    }
}
class MainForm : Form {
    const int LayeredStyle = 0x80000;
    const uint RestorePressInterval = 500;
    const string EmergencyHint = "F12 紧急隐藏。隐藏后在 0.5 秒内连按两次 F12 恢复。";
    ComboBox windows = new ComboBox();
    NumericUpDown width = new NumericUpDown(), height = new NumericUpDown();
    CheckBox keep = new CheckBox(), previewEnabled = new CheckBox();
    TrackBar opacity = new TrackBar(), typingSpeed = new TrackBar();
    CheckBox typingEnabled = new CheckBox(), typingEditing = new CheckBox();
    NumericUpDown typingWidth = new NumericUpDown(), typingHeight = new NumericUpDown();
    NumericUpDown typingOffset = new NumericUpDown(), typingBottomGap = new NumericUpDown();
    Label percent = new Label(), status = new Label();
    Label emergencyHint;
    Timer timer = new Timer(), verify = new Timer();
    Timer typingTimer = new Timer();
    TypingOverlay typingOverlay;
    IntPtr typingTarget;
    uint? typingAwaySince;
    bool syncingTypingLayout, refreshingWindows, loadingSettings;
    IntPtr keepTarget;
    bool keepFitsWorkArea;
    IntPtr verifyWindow; int verifyWidth, verifyHeight;
    string verifyExtra = "";
    Dictionary<IntPtr, OpacityState> originals = new Dictionary<IntPtr, OpacityState>();
    Dictionary<IntPtr, WindowGeometry> originalGeometries = new Dictionary<IntPtr, WindowGeometry>();
    readonly string settingsPath;
    bool keyboardAvailable, f12Down;
    IntPtr emergencyWindow;
    OpacityState emergencyOpacity;
    uint? firstRestorePress;
    Preview preview;
    internal MainForm(string settingsPath = null) {
        this.settingsPath = settingsPath ?? DisguiseSettings.DefaultPath;
        Text="DNF 窗口缩小工具"; ClientSize=new System.Drawing.Size(650, 610);
        FormBorderStyle=FormBorderStyle.FixedSingle; MaximizeBox=false;
        Font=new Font("Microsoft YaHei UI", 9F); StartPosition=FormStartPosition.CenterScreen;
        AddLabel("先将 DNF 切换为窗口模式，再刷新并选择游戏窗口。", 16,16,615,25);
        windows.SetBounds(16,49,510,28); windows.DropDownStyle=ComboBoxStyle.DropDownList; Controls.Add(windows);
        Button("刷新窗口",538,48,95,30,RefreshWindows);
        AddLabel("宽度",16,98,40,25); width.SetBounds(60,94,85,28); width.Minimum=160; width.Maximum=7680; width.Value=320; Controls.Add(width);
        AddLabel("高度",165,98,40,25); height.SetBounds(210,94,85,28); height.Minimum=120; height.Maximum=4320; height.Value=200; Controls.Add(height);
        AddLabel("像素（包含窗口边框）",315,98,300,25);
        keep.Text="持续保持尺寸（每秒一次，游戏拒绝时自动停止）"; keep.SetBounds(16,134,365,28); Controls.Add(keep);
        keep.CheckedChanged += delegate {
            if (loadingSettings) return;
            if (keep.Checked) StartManualKeeping();
            else StopKeeping();
        };
        previewEnabled.Text="随一键应用打开缩略预览"; previewEnabled.SetBounds(386,134,245,28); Controls.Add(previewEnabled);
        Button("调整游戏窗口",16,174,135,32,ResizeGame);
        Button("恢复 1080 × 675",162,174,155,32,RestoreSize);
        Button("打开缩略预览",328,174,135,32,OpenPreview);
        AddLabel("不透明度",16,230,75,26);
        opacity.SetBounds(90,220,225,45); opacity.Minimum=20; opacity.Maximum=100; opacity.Value=20; opacity.TickFrequency=20; Controls.Add(opacity);
        percent=AddLabel("20%",318,230,48,26); opacity.ValueChanged += delegate { percent.Text=opacity.Value+"%"; };
        Button("应用透明度",372,223,120,32,ApplyOpacity);
        Button("恢复原透明度",502,223,130,32,RestoreOpacity);
        AddTypingControls();
        Button("一键应用",16,437,198,34,ApplyAll);
        Button("一键复原",225,437,198,34,RestoreAll);
        Button("保存默认配置",434,437,198,34,SaveSettings);
        status=AddLabel("选择窗口后，可一键应用当前配置。",16,481,615,55);
        emergencyHint=AddLabel(EmergencyHint,16,539,615,20);
        AddLabel("一键应用将窗口移至屏幕右下角；一键复原还原本次运行中调整过的所有窗口。\n缩略预览仅供观看。关闭工具会恢复透明度，窗口尺寸保持不变。",16,564,615,42);
        timer.Interval=1000; timer.Tick += delegate { KeepGameSize(); };
        verify.Interval=450; verify.Tick += delegate { VerifySize(); };
        typingTimer.Interval=80; typingTimer.Tick += delegate { UpdateTypingOverlay(); };
        windows.SelectedIndexChanged += delegate { if (!refreshingWindows) UpdateSelectedTarget(); };
        FormClosing += OnClosing;
        RefreshWindows();
        LoadDefaults();
    }
    protected override void OnShown(EventArgs e) {
        keyboardAvailable = RawKeyboard.SetTarget(Handle);
        if (!keyboardAvailable)
            emergencyHint.Text = "无法启用 F12 和模拟打字框，键盘输入注册失败（Windows 错误 " + Marshal.GetLastWin32Error() + "）。";
        base.OnShown(e);
    }
    void AddTypingControls() {
        GroupBox group = new GroupBox { Text = "模拟打字框" };
        group.SetBounds(16,270,616,154);
        Controls.Add(group);
        typingEnabled.Text = "启用独立打字框";
        typingEnabled.SetBounds(12,21,220,25);
        typingEnabled.CheckedChanged += delegate { if (!loadingSettings) Run(ToggleTypingOverlay); };
        group.Controls.Add(typingEnabled);
        typingEditing.Text = "调整布局";
        typingEditing.SetBounds(241,21,155,25);
        typingEditing.Enabled = false;
        typingEditing.CheckedChanged += delegate {
            if (typingOverlay != null) typingOverlay.SetLayoutEditing(typingEditing.Checked);
        };
        group.Controls.Add(typingEditing);

        AddTypingSetting(group,"宽",typingWidth,12,25,TypingOverlay.MinWidth,TypingOverlay.MaxWidth,TypingOverlay.DefaultWidth);
        AddTypingSetting(group,"高",typingHeight,109,25,TypingOverlay.MinHeight,TypingOverlay.MaxHeight,TypingOverlay.DefaultHeight);
        AddTypingSetting(group,"横向偏移",typingOffset,206,78,-TypingOverlay.MaxWidth,TypingOverlay.MaxWidth,0);
        AddTypingSetting(group,"底部间距",typingBottomGap,350,78,0,TypingOverlay.MaxHeight,TypingOverlay.DefaultBottomGap);
        Button reset = new Button { Text = "默认布局" };
        reset.SetBounds(498,49,104,29);
        reset.Click += delegate {
            SetTypingLayout(TypingOverlay.DefaultWidth, TypingOverlay.DefaultHeight, 0, TypingOverlay.DefaultBottomGap);
        };
        group.Controls.Add(reset);
        Label speedLabel = new Label { Text = "打字速度" };
        speedLabel.SetBounds(12,91,70,23); group.Controls.Add(speedLabel);
        typingSpeed.SetBounds(86,83,340,40);
        typingSpeed.Minimum = TypingDraft.MinSpeed; typingSpeed.Maximum = TypingDraft.MaxSpeed;
        typingSpeed.Value = TypingDraft.DefaultSpeed; typingSpeed.TickFrequency = 20;
        typingSpeed.AccessibleName = "打字速度（字/分钟）";
        group.Controls.Add(typingSpeed);
        Label speedValue = new Label { Text = typingSpeed.Value + " 字/分钟" };
        speedValue.SetBounds(434,91,160,23); group.Controls.Add(speedValue);
        typingSpeed.ValueChanged += delegate { speedValue.Text = typingSpeed.Value + " 字/分钟"; };
        Label hint = new Label { Text = "拖窗口移动，拖边框缩放。切回游戏自动锁定，鼠标可穿过。" };
        hint.SetBounds(12,124,590,23);
        group.Controls.Add(hint);
    }
    void AddTypingSetting(GroupBox group, string name, NumericUpDown setting, int x, int labelWidth,
        int min, int max, int initial) {
        Label label = new Label { Text = name };
        label.SetBounds(x,54,labelWidth,24);
        setting.SetBounds(x+labelWidth,50,60,27);
        setting.Minimum = min; setting.Maximum = max; setting.Value = initial;
        setting.AccessibleName = name;
        setting.ValueChanged += delegate { if (!syncingTypingLayout) UpdateTypingOverlay(); };
        group.Controls.Add(label);
        group.Controls.Add(setting);
    }
    void ToggleTypingOverlay() {
        if (!typingEnabled.Checked) {
            typingTimer.Stop();
            typingEditing.Checked = false;
            typingEditing.Enabled = false;
            if (typingOverlay != null) {
                typingOverlay.Dispose();
                typingOverlay = null;
            }
            typingTarget = IntPtr.Zero;
            typingAwaySince = null;
            return;
        }
        if (typingOverlay != null) { UpdateTypingTarget(); return; }
        if (!keyboardAvailable) throw new Exception("键盘输入不可用，无法启用模拟打字框。");
        typingOverlay = new TypingOverlay();
        typingOverlay.LayoutDragged += TypingLayoutDragged;
        typingEditing.Enabled = true;
        UpdateTypingTarget();
        typingTimer.Start();
    }
    void SetTypingLayout(int width, int height, int offset, int bottomGap) {
        syncingTypingLayout = true;
        try {
            SetValue(typingWidth,width); SetValue(typingHeight,height);
            SetValue(typingOffset,offset); SetValue(typingBottomGap,bottomGap);
        } finally { syncingTypingLayout = false; }
        UpdateTypingOverlay();
    }
    void TypingLayoutDragged(object sender, EventArgs e) {
        Rectangle area = typingOverlay.WorkingArea, bounds = typingOverlay.Bounds;
        SetTypingLayout(bounds.Width, bounds.Height,
            bounds.Left - area.Left - (area.Width - bounds.Width) / 2, area.Bottom - bounds.Bottom);
    }
    void UpdateTypingTarget() {
        if (typingOverlay == null) return;
        WindowItem item = windows.SelectedItem as WindowItem;
        IntPtr target = item == null ? IntPtr.Zero : item.Handle;
        if (target != typingTarget) {
            typingTarget = target;
            typingOverlay.ResetDraft();
        }
        UpdateTypingOverlay();
    }
    void UpdateTypingOverlay() {
        if (typingOverlay == null) return;
        IntPtr foreground = Native.GetForegroundWindow();
        if (typingTarget == emergencyWindow || !Native.IsWindow(typingTarget) || Native.IsIconic(typingTarget)) {
            typingAwaySince = null;
            typingOverlay.SetDisplayed(false);
            return;
        }
        if (foreground == typingTarget && typingEditing.Checked) typingEditing.Checked = false;
        bool overlayActive = typingEditing.Checked && typingOverlay.IsHandleCreated && foreground == typingOverlay.Handle;
        if (!typingOverlay.Dragging) {
            Rectangle area = Screen.FromHandle(typingTarget).WorkingArea;
            typingOverlay.WorkingArea = area;
            Rectangle bounds = TypingOverlay.CalculateBounds(area,
                (int)typingWidth.Value,(int)typingHeight.Value,(int)typingOffset.Value,(int)typingBottomGap.Value);
            if (typingOverlay.Bounds != bounds) typingOverlay.Bounds = bounds;
        }
        bool previewActive = preview != null && preview.Source == typingTarget && foreground == preview.Handle;
        if (foreground != Handle && foreground != typingTarget && !overlayActive && !previewActive) {
            uint now = unchecked((uint)Environment.TickCount);
            if (!typingAwaySince.HasValue) typingAwaySince = now;
            if (unchecked(now - typingAwaySince.Value) >= 220) typingOverlay.SetDisplayed(false);
            return;
        }
        typingAwaySince = null;
        typingOverlay.SetDisplayed(true);
    }
    protected override void WndProc(ref Message message) {
        Keys key;
        bool released;
        if (message.Msg == RawKeyboard.InputMessage && RawKeyboard.TryReadKey(message.LParam, out key, out released)) {
            if (key == Keys.F12) {
                HandleF12Key(released, Native.GetMessageTime());
            } else if (!released && typingOverlay != null && typingTarget != emergencyWindow &&
                Native.GetForegroundWindow() == typingTarget && RawKeyboard.IsTypingKey((int)key)) {
                typingOverlay.Advance(typingSpeed.Value);
            }
        }
        base.WndProc(ref message);
    }
    Label AddLabel(string text,int x,int y,int w,int h) { Label l=new Label { Text=text }; l.SetBounds(x,y,w,h); Controls.Add(l); return l; }
    void Button(string text,int x,int y,int w,int h,Action action) {
        Button b=new Button { Text=text }; b.SetBounds(x,y,w,h); b.Click += delegate { Run(action); }; Controls.Add(b);
    }
    void Run(Action action) { try { action(); } catch(Exception e) { status.Text=e.Message; } }
    static void SetValue(NumericUpDown control, int value) {
        control.Value = Math.Max(control.Minimum, Math.Min(control.Maximum, value));
    }
    static void SetValue(TrackBar control, int value) {
        control.Value = Math.Max(control.Minimum, Math.Min(control.Maximum, value));
    }
    void ShowSettings(DisguiseSettings settings) {
        loadingSettings = true;
        try {
            SetValue(width,settings.Width); SetValue(height,settings.Height); SetValue(opacity,settings.Opacity);
            keep.Checked = settings.KeepSize;
            previewEnabled.Checked = settings.ShowPreview;
            typingEnabled.Checked = settings.ShowTyping;
            SetTypingLayout(settings.TypingWidth,settings.TypingHeight,settings.TypingOffset,settings.TypingBottomGap);
            SetValue(typingSpeed,settings.TypingSpeed);
        } finally { loadingSettings = false; }
    }
    void LoadDefaults() {
        try {
            ShowSettings(DisguiseSettings.Load(settingsPath));
            status.Text = "已载入默认配置。选择窗口后点击“一键应用”。";
        } catch (FileNotFoundException) {
        } catch (DirectoryNotFoundException) {
        } catch (Exception error) { status.Text = "无法载入默认配置。" + error.Message; }
    }
    void SaveSettings() {
        DisguiseSettings settings = new DisguiseSettings {
            Width = (int)width.Value, Height = (int)height.Value, Opacity = opacity.Value,
            KeepSize = keep.Checked, ShowPreview = previewEnabled.Checked, ShowTyping = typingEnabled.Checked,
            TypingWidth = (int)typingWidth.Value, TypingHeight = (int)typingHeight.Value,
            TypingOffset = (int)typingOffset.Value, TypingBottomGap = (int)typingBottomGap.Value,
            TypingSpeed = typingSpeed.Value
        };
        settings.Save(settingsPath);
        status.Text = "已保存当前设置为默认配置，下次启动时会载入。";
    }
    IntPtr Selected() {
        WindowItem item=windows.SelectedItem as WindowItem;
        if(item==null || !Native.IsWindow(item.Handle)) throw new Exception("请刷新并选择有效的游戏窗口。");
        return item.Handle;
    }
    void UpdateSelectedTarget() {
        WindowItem item = windows.SelectedItem as WindowItem;
        if (item == null || item.Handle != keepTarget) StopKeeping();
        UpdateTypingTarget();
    }
    void RefreshWindows() {
        List<WindowItem> items=new List<WindowItem>();
        Native.EnumWindows(delegate(IntPtr hwnd,IntPtr data) {
            if(Native.IsWindowVisible(hwnd) && hwnd!=Handle && (preview==null || hwnd!=preview.Handle) &&
                (typingOverlay==null || !typingOverlay.IsHandleCreated || hwnd!=typingOverlay.Handle)) {
                System.Text.StringBuilder title=new System.Text.StringBuilder(1024);
                Native.GetWindowText(hwnd,title,title.Capacity);
                if(title.Length>0) items.Add(new WindowItem { Handle=hwnd,Title=title.ToString() });
            } return true;
        },IntPtr.Zero);
        items.Sort(delegate(WindowItem a,WindowItem b) {
            bool ad=a.Title.ToLowerInvariant().Contains("dnf") || a.Title.Contains("地下城");
            bool bd=b.Title.ToLowerInvariant().Contains("dnf") || b.Title.Contains("地下城");
            return ad==bd ? string.Compare(a.Title,b.Title,StringComparison.CurrentCulture) : (ad ? -1 : 1);
        });
        WindowItem selected = windows.SelectedItem as WindowItem;
        refreshingWindows=true;
        windows.BeginUpdate();
        try {
            windows.Items.Clear();
            foreach(WindowItem item in items) windows.Items.Add(item);
            int previous = selected == null ? -1 : items.FindIndex(item => item.Handle == selected.Handle);
            if(items.Count>0) windows.SelectedIndex = previous >= 0 ? previous : 0;
        } finally {
            windows.EndUpdate();
            refreshingWindows=false;
        }
        UpdateSelectedTarget();
    }
    void RequestSize(IntPtr hwnd,int w,int h,bool restoreTopRight=false,bool bottomRight=false) {
        if(Native.IsIconic(hwnd)) throw new Exception("请先从任务栏还原游戏窗口。");
        int x=0, y=0;
        uint flags=0x2|0x4|0x10|0x400|0x4000;
        if(restoreTopRight) {
            Rectangle bounds=CalculateRestoreBounds(Screen.FromHandle(hwnd).WorkingArea);
            x=bounds.X; y=bounds.Y; w=bounds.Width; h=bounds.Height;
            flags &= ~0x2u;
        }
        else if(bottomRight) {
            Rectangle bounds=CalculateBottomRightBounds(Screen.FromHandle(hwnd).WorkingArea,w,h);
            x=bounds.X; y=bounds.Y; w=bounds.Width; h=bounds.Height;
            flags &= ~0x2u;
        }
        bool firstResize = !originalGeometries.ContainsKey(hwnd);
        WindowGeometry original = new WindowGeometry();
        if (firstResize) original = new WindowGeometry { Placement = ReadPlacement(hwnd), Bounds = ReadBounds(hwnd) };
        if(!Native.SetWindowPos(hwnd,IntPtr.Zero,x,y,w,h,flags))
            throw new Exception("Windows 拒绝调整窗口，错误 "+Marshal.GetLastWin32Error()+"。请检查工具与游戏权限是否一致。");
        if (firstResize) originalGeometries.Add(hwnd,original);
        verifyExtra=restoreTopRight ? " 已请求移至当前屏幕工作区右上角。" : bottomRight ? " 已请求移至当前屏幕工作区右下角。" : "";
        verifyWindow=hwnd; verifyWidth=w; verifyHeight=h; verify.Stop(); verify.Start();
        status.Text="已请求调整为 "+w+" × "+h+"，正在检查。";
    }
    static Native.Placement ReadPlacement(IntPtr hwnd) {
        Native.Placement placement = new Native.Placement { Length = Marshal.SizeOf(typeof(Native.Placement)) };
        if (!Native.GetWindowPlacement(hwnd,ref placement))
            throw new Exception("无法读取窗口布局，Windows 错误 " + Marshal.GetLastWin32Error() + "。");
        return placement;
    }
    static Rectangle ReadBounds(IntPtr hwnd) {
        Native.Rect rect;
        if (!Native.GetWindowRect(hwnd,out rect)) throw new Exception("无法读取窗口大小和位置。");
        return Rectangle.FromLTRB(rect.Left,rect.Top,rect.Right,rect.Bottom);
    }
    static void WritePlacement(IntPtr hwnd,Native.Placement placement) {
        if (!Native.SetWindowPlacement(hwnd,ref placement))
            throw new Exception("无法恢复窗口布局，Windows 错误 " + Marshal.GetLastWin32Error() + "。");
    }
    static void RestoreGeometry(IntPtr hwnd,WindowGeometry geometry) {
        Native.Placement original = geometry.Placement;
        Native.Placement restore = original;
        bool leavingMinimizedOrMaximized = original.ShowCommand == 1 && ReadPlacement(hwnd).ShowCommand != 1;
        if (original.ShowCommand == 1) restore.ShowCommand = leavingMinimizedOrMaximized ? 9 : 4;
        WritePlacement(hwnd,restore);
        Native.Placement current = ReadPlacement(hwnd);
        if (leavingMinimizedOrMaximized && current.ShowCommand == 1 && !current.NormalPosition.Equals(original.NormalPosition)) {
            // Some windows apply their last normal bounds when leaving the minimized or maximized state.
            restore.ShowCommand = 4;
            WritePlacement(hwnd,restore);
            current = ReadPlacement(hwnd);
        }
        // Maximized or arranged windows can have different visible bounds from their normal placement.
        Rectangle bounds = geometry.Bounds;
        if (current.ShowCommand == original.ShowCommand && ReadBounds(hwnd) != bounds &&
            Array.Exists(Screen.AllScreens,screen => screen.Bounds.IntersectsWith(bounds))) {
            const uint NoZOrder = 0x4, NoActivate = 0x10, NoOwnerZOrder = 0x200;
            if (!Native.SetWindowPos(hwnd,IntPtr.Zero,bounds.X,bounds.Y,bounds.Width,bounds.Height,NoZOrder|NoActivate|NoOwnerZOrder))
                throw new Exception("无法恢复窗口大小和位置，Windows 错误 " + Marshal.GetLastWin32Error() + "。");
            current = ReadPlacement(hwnd);
        }
        if (current.ShowCommand != original.ShowCommand || ReadBounds(hwnd) != bounds ||
            (original.ShowCommand != 1 && !current.NormalPosition.Equals(original.NormalPosition)))
            throw new Exception("窗口未接受原始布局。");
    }
    void ResizeGame() { RequestSize(Selected(),(int)width.Value,(int)height.Value); }
    void StartManualKeeping() {
        try {
            IntPtr hwnd = Selected();
            RequestSize(hwnd,(int)width.Value,(int)height.Value);
            StartKeeping(hwnd,false);
        } catch (Exception error) { keep.Checked = false; status.Text = error.Message; }
    }
    void StartKeeping(IntPtr hwnd, bool fitWorkArea) {
        keepTarget = hwnd;
        keepFitsWorkArea = fitWorkArea;
        timer.Start();
    }
    void StopKeeping() {
        timer.Stop();
        keepTarget = IntPtr.Zero;
    }
    void KeepGameSize() {
        try {
            IntPtr hwnd = keepTarget;
            if (hwnd == IntPtr.Zero) return;
            if (!Native.IsWindow(hwnd)) throw new Exception("目标窗口已关闭。");
            int w = (int)width.Value, h = (int)height.Value;
            if (keepFitsWorkArea) {
                Rectangle area = Screen.FromHandle(hwnd).WorkingArea;
                w = Math.Min(w,area.Width); h = Math.Min(h,area.Height);
            }
            Native.Rect bounds;
            if (Native.IsIconic(hwnd) || !Native.GetWindowRect(hwnd, out bounds) ||
                bounds.Right - bounds.Left != w || bounds.Bottom - bounds.Top != h)
                RequestSize(hwnd,w,h);
        } catch (Exception error) { keep.Checked = false; status.Text = error.Message; }
    }
    void ApplyAll() {
        IntPtr hwnd = Selected();
        StopKeeping();
        verify.Stop();
        List<string> results = new List<string>();
        try {
            RequestSize(hwnd,(int)width.Value,(int)height.Value,false,true);
            results.Add(verifyExtra.TrimStart());
            if (keep.Checked) StartKeeping(hwnd,true);
        } catch (Exception error) { results.Add("尺寸调整失败。" + error.Message); }
        try {
            ApplyWindowOpacity(hwnd);
            results.Add("不透明度已设为 " + opacity.Value + "%。");
        } catch (Exception error) { results.Add("透明度设置失败。" + error.Message); }
        try { ToggleTypingOverlay(); }
        catch (Exception error) { results.Add(error.Message); }
        try {
            if (previewEnabled.Checked) ShowPreview(hwnd);
            else ClosePreview();
        } catch (Exception error) { results.Add(error.Message); }
        UpdateTypingOverlay();
        verifyExtra = " " + string.Join(" ",results);
        status.Text = verify.Enabled ? "正在检查 " + verifyWidth + " × " + verifyHeight + " 的尺寸调整。" + verifyExtra
            : verifyExtra.TrimStart();
    }
    static Rectangle CalculateRestoreBounds(Rectangle area) {
        int w=Math.Min(1080,area.Width), h=Math.Min(675,area.Height);
        return new Rectangle(area.Right-w,area.Top,w,h);
    }
    static Rectangle CalculateBottomRightBounds(Rectangle area,int width,int height) {
        int w=Math.Min(width,area.Width), h=Math.Min(height,area.Height);
        return new Rectangle(area.Right-w,area.Bottom-h,w,h);
    }
    void RestoreSize() { keep.Checked=false; RequestSize(Selected(),1080,675,true); }
    void RestoreAll() {
        StopKeeping();
        verify.Stop();
        ClosePreview();
        ShowSettings(new DisguiseSettings { Opacity = 100 });
        ToggleTypingOverlay();
        List<string> errors = new List<string>();
        HashSet<IntPtr> opacityWindows = new HashSet<IntPtr>(originals.Keys);
        if (emergencyWindow != IntPtr.Zero) opacityWindows.Add(emergencyWindow);
        foreach (IntPtr hwnd in opacityWindows) {
            try { ResetOpacity(hwnd,false); }
            catch (Exception error) { errors.Add(error.Message); }
        }
        foreach (IntPtr hwnd in new List<IntPtr>(originalGeometries.Keys)) {
            try {
                if (Native.IsWindow(hwnd)) RestoreGeometry(hwnd,originalGeometries[hwnd]);
                originalGeometries.Remove(hwnd);
            } catch (Exception error) { errors.Add(error.Message); }
        }
        status.Text = errors.Count == 0 ? "已复原所有调整过的窗口，并关闭持续调整、缩略预览和模拟打字框。"
            : "部分窗口未完全复原，可再次点击“一键复原”。" + string.Join(" ",errors);
    }
    void VerifySize() {
        verify.Stop(); Native.Rect r;
        if(!Native.IsWindow(verifyWindow) || !Native.GetWindowRect(verifyWindow,out r)) { if (keepTarget == verifyWindow) keep.Checked=false; status.Text="窗口已关闭或无法读取尺寸。"+verifyExtra; return; }
        if(r.Right-r.Left==verifyWidth && r.Bottom-r.Top==verifyHeight)
            status.Text="窗口已调整为 "+verifyWidth+" × "+verifyHeight+"。画面异常时请恢复到 1080 × 675。";
        else {
            status.Text="游戏未接受目标尺寸，当前为 "+(r.Right-r.Left)+" × "+(r.Bottom-r.Top)+"。";
            if (keepTarget == verifyWindow) { keep.Checked=false; status.Text+="已停止持续调整。"; }
        }
        status.Text+=verifyExtra;
    }
    void ChangeStyle(IntPtr hwnd,int value) {
        Native.SetLastError(0);
        if(Native.SetStyle(hwnd,-20,value)==0 && Marshal.GetLastWin32Error()!=0) throw new Exception("无法修改窗口透明度，请检查工具与游戏权限是否一致。");
    }
    OpacityState ReadOpacity(IntPtr hwnd, int style) {
        OpacityState state = new OpacityState { Layered = (style & LayeredStyle) != 0 };
        if (state.Layered && !Native.GetLayeredWindowAttributes(hwnd,out state.Color,out state.Alpha,out state.Flags))
            throw new Exception("窗口使用特殊分层渲染，无法安全保存原透明度。");
        return state;
    }
    void SetOpacity(IntPtr hwnd, int style, OpacityState state, byte alpha) {
        bool addedLayeredStyle = (style & LayeredStyle) == 0;
        if (addedLayeredStyle) ChangeStyle(hwnd,style|LayeredStyle);
        if (Native.SetLayeredWindowAttributes(hwnd,state.Color,alpha,(state.Flags&1)|2)) return;
        if (addedLayeredStyle && Native.IsWindow(hwnd))
            ChangeStyle(hwnd,Native.GetStyle(hwnd,-20)&~LayeredStyle);
        throw new Exception("游戏未接受透明度设置。");
    }
    void ApplyOpacity() {
        ApplyWindowOpacity(Selected());
        status.Text="已设置不透明度 "+opacity.Value+"%。数值越小越透明；关闭工具会恢复。";
    }
    void ApplyWindowOpacity(IntPtr hwnd) {
        if (hwnd == emergencyWindow) RestoreEmergencyOpacity();
        int style=Native.GetStyle(hwnd,-20);
        OpacityState saved;
        if (!originals.TryGetValue(hwnd,out saved)) {
            saved = ReadOpacity(hwnd,style);
            originals.Add(hwnd,saved);
        }
        SetOpacity(hwnd,style,saved,(byte)Math.Round(opacity.Value*255.0/100));
    }
    void RestoreWindowOpacity(IntPtr hwnd, OpacityState saved) {
        if (!Native.IsWindow(hwnd)) return;
        int style = Native.GetStyle(hwnd,-20);
        if (!saved.Layered) {
            if ((style & LayeredStyle) != 0) ChangeStyle(hwnd,style&~LayeredStyle);
            return;
        }
        bool addedLayeredStyle = (style & LayeredStyle) == 0;
        if (addedLayeredStyle) ChangeStyle(hwnd,style|LayeredStyle);
        if (Native.SetLayeredWindowAttributes(hwnd,saved.Color,saved.Alpha,saved.Flags)) return;
        if (addedLayeredStyle && Native.IsWindow(hwnd))
            ChangeStyle(hwnd,Native.GetStyle(hwnd,-20)&~LayeredStyle);
        throw new Exception("恢复原透明度失败，请保持工具打开并重试。");
    }
    void HandleF12Key(bool released, uint now) {
        bool pressed = !released && !f12Down;
        f12Down = !released;
        if (!pressed) return;
        try { HandleEmergencyPress(now); }
        catch (Exception error) { status.Text = error.Message; }
    }
    void HandleEmergencyPress(uint now) {
        if (emergencyWindow != IntPtr.Zero && !Native.IsWindow(emergencyWindow))
            RestoreEmergencyOpacity();

        if (emergencyWindow == IntPtr.Zero) {
            IntPtr hwnd = Selected();
            int style = Native.GetStyle(hwnd,-20);
            OpacityState saved = ReadOpacity(hwnd,style);
            SetOpacity(hwnd,style,saved,0);
            emergencyWindow = hwnd;
            emergencyOpacity = saved;
            if (preview != null && preview.Source == hwnd) preview.Hide();
            UpdateTypingOverlay();
            status.Text = "已隐藏选中的窗口。请在 0.5 秒内连按两次 F12 恢复。";
        } else if (firstRestorePress.HasValue && unchecked(now - firstRestorePress.Value) <= RestorePressInterval) {
            RestoreEmergencyOpacity();
            status.Text = "已恢复隐藏前的不透明度。";
        } else {
            firstRestorePress = now;
        }
    }
    void RestoreEmergencyOpacity() {
        IntPtr hwnd = emergencyWindow;
        if (hwnd == IntPtr.Zero) return;
        RestoreWindowOpacity(hwnd,emergencyOpacity);
        ClearEmergencyState(hwnd,true);
    }
    void ClearEmergencyState(IntPtr hwnd,bool showCompanionWindows) {
        emergencyWindow = IntPtr.Zero;
        emergencyOpacity = null;
        firstRestorePress = null;
        if (preview != null && preview.Source == hwnd) {
            if (!Native.IsWindow(hwnd)) preview.Close();
            else if (showCompanionWindows) preview.RestoreVisibility();
        }
        if (showCompanionWindows) UpdateTypingOverlay();
    }
    void ResetOpacity(IntPtr hwnd,bool showCompanionWindows = true) {
        bool hidden = hwnd == emergencyWindow;
        OpacityState saved;
        if (!originals.TryGetValue(hwnd,out saved)) {
            if (!hidden) return;
            saved = emergencyOpacity;
        }
        RestoreWindowOpacity(hwnd,saved);
        originals.Remove(hwnd);
        if (hidden) ClearEmergencyState(hwnd,showCompanionWindows);
    }
    void RestoreOpacity() { ResetOpacity(Selected()); opacity.Value=100; status.Text="已恢复原透明度。"; }
    void OpenPreview() {
        ShowPreview(Selected());
        previewEnabled.Checked = true;
        status.Text="缩略预览已打开（仅观看）。若黑屏，当前渲染模式可能不支持系统预览。";
    }
    void ShowPreview(IntPtr hwnd) {
        if (hwnd == emergencyWindow) throw new Exception("请先连按两次 F12 恢复窗口，再打开缩略预览。");
        if (preview != null && preview.Source == hwnd) return;
        ClosePreview();
        Preview opened = new Preview(hwnd,(int)width.Value,(int)height.Value);
        preview = opened;
        opened.FormClosed += delegate {
            if (preview != opened) return;
            preview = null;
            previewEnabled.Checked = false;
        };
        opened.Show(this);
    }
    void ClosePreview() {
        if (preview == null) return;
        Preview closing = preview;
        preview = null;
        closing.Dispose();
    }
    void OnClosing(object sender,FormClosingEventArgs e) {
        StopKeeping(); verify.Stop();
        try {
            if (emergencyWindow != IntPtr.Zero) ResetOpacity(emergencyWindow,false);
            foreach(IntPtr hwnd in new List<IntPtr>(originals.Keys)) ResetOpacity(hwnd,false);
        }
        catch(Exception error) { e.Cancel=true; status.Text=error.Message; return; }
        if (keyboardAvailable) RawKeyboard.SetTarget(IntPtr.Zero);
        typingEnabled.Checked=false;
        ClosePreview(); timer.Dispose(); verify.Dispose(); typingTimer.Dispose();
    }
    static void VerifyTypingDraft() {
        if (!RawKeyboard.IsTypingKey((int)Keys.Left) || !RawKeyboard.IsTypingKey((int)Keys.Up) ||
            !RawKeyboard.IsTypingKey((int)Keys.Right) || !RawKeyboard.IsTypingKey((int)Keys.Down) ||
            RawKeyboard.IsTypingKey((int)Keys.ControlKey)) throw new Exception("Typing key filter failed");
        Rectangle area = new Rectangle(-1920,-100,1920,1040);
        if (TypingOverlay.CalculateBounds(area,640,108,0,18) != new Rectangle(-1280,814,640,108) ||
            TypingOverlay.CalculateBounds(area,640,108,100,50) != new Rectangle(-1180,782,640,108) ||
            TypingOverlay.CalculateBounds(new Rectangle(0,0,320,200),640,108,-1000,500) != new Rectangle(0,0,320,108))
            throw new Exception("Typing overlay placement failed");
        Rectangle start = new Rectangle(-1320,800,720,120);
        if (TypingOverlay.DragBounds(area,start,new Point(100,-500),TypingOverlay.DragEdge.Right | TypingOverlay.DragEdge.Bottom) !=
                new Rectangle(-1320,800,820,TypingOverlay.MinHeight) ||
            TypingOverlay.DragBounds(area,start,new Point(-1000,500),TypingOverlay.DragEdge.Move) !=
                new Rectangle(-1920,820,720,120) ||
            TypingOverlay.DragBounds(area,start,new Point(800,-1000),TypingOverlay.DragEdge.Left | TypingOverlay.DragEdge.Top) !=
                new Rectangle(-860,-100,TypingOverlay.MinWidth,1020)) throw new Exception("Typing overlay drag constraints failed");

        TypingDraft held = new TypingDraft(new Random(23));
        int accepted = 0;
        for (uint now = 0; now < 60000; now += 30) {
            if (held.Advance(now)) accepted++;
        }
        if (accepted < 30 || accepted > 40 || held.Text.Length != accepted)
            throw new Exception("Typing speed under held key failed");
        held.Reset();
        if (!held.Advance(uint.MaxValue - 10) || held.Advance(10) || !held.Advance(2010))
            throw new Exception("Typing speed across tick wrap failed");
        foreach (int speed in new[] { TypingDraft.MinSpeed, TypingDraft.MaxSpeed }) {
            held.Reset();
            accepted = 0;
            for (uint now = 0; now < 60000; now += 5) {
                if (held.Advance(now,speed)) accepted++;
            }
            if (Math.Abs(accepted-speed) > speed / 10)
                throw new Exception("Typing speed slider limit failed: " + speed + ", actual " + accepted);
        }

        TypingDraft draft = new TypingDraft(new Random(14));
        bool deleted = false, cleared = false, resumed = false;
        for (int i=0; i<1500; i++) {
            int before = draft.Text.Length;
            if (!draft.Advance((uint)i * 2000)) throw new Exception("A paced key event was skipped");
            int after = draft.Text.Length;
            if (after == 0 && before > 1) cleared = true;
            else if (after == before-1) deleted = true;
            else if (after != before+1 || after > 125) throw new Exception("Invalid draft length after key event");
            if (cleared && after == 1) resumed = true;
        }
        if (!deleted || !cleared || !resumed) throw new Exception("Typing draft edit cycle failed");
    }
    static Button FindButton(MainForm form,string label) {
        foreach (Control control in form.Controls) {
            Button button = control as Button;
            if (button != null && button.Text == label) return button;
        }
        throw new Exception("Missing button: " + label);
    }
    static void ClickButton(MainForm form,string label) { FindButton(form,label).PerformClick(); }
    static void VerifyWindowBounds(IntPtr hwnd,Rectangle expected) {
        if (ReadBounds(hwnd) != expected)
            throw new Exception("Window bounds differ from expected " + expected);
    }
    static void VerifyGlobalRestore(MainForm form,WindowItem first,Rectangle firstBounds) {
        using (Form second = new Form()) {
            second.Text = "第二个验证窗口";
            second.Opacity = 0.8;
            second.Show(); Application.DoEvents();
            Rectangle secondBounds = second.Bounds;
            WindowItem item = new WindowItem { Handle = second.Handle, Title = second.Text };
            form.windows.Items.Add(item); form.windows.SelectedItem = item;
            ClickButton(form,"一键应用");
            if (form.keepTarget != second.Handle) throw new Exception("Keep target did not follow global application");
            form.HandleEmergencyPress(1000);
            second.WindowState = FormWindowState.Minimized;
            form.windows.SelectedItem = first;
            Preview opened = form.preview;
            ClickButton(form,"一键复原");
            Application.DoEvents();
            if (form.originalGeometries.Count != 0) throw new Exception(form.status.Text);
            VerifyWindowBounds(first.Handle,firstBounds);
            VerifyWindowBounds(second.Handle,secondBounds);
            uint color, flags; byte alpha;
            if (!Native.GetLayeredWindowAttributes(second.Handle,out color,out alpha,out flags) || alpha != 204 ||
                form.emergencyWindow != IntPtr.Zero || form.originals.Count != 0)
                throw new Exception("Global restore did not clear tracked windows and emergency opacity");
            if (opened == null || !opened.IsDisposed || form.preview != null || form.previewEnabled.Checked || form.timer.Enabled)
                throw new Exception("Global restore did not stop the preview and size timer");

            second.WindowState = FormWindowState.Maximized;
            Application.DoEvents();
            secondBounds = second.Bounds;
            form.windows.SelectedItem = item;
            ClickButton(form,"一键应用");
            ClickButton(form,"一键复原");
            Application.DoEvents();
            if (form.originalGeometries.Count != 0) throw new Exception(form.status.Text);
            VerifyWindowBounds(second.Handle,secondBounds);
            form.windows.SelectedItem = first;
        }
    }
    [STAThread] static void Main(string[] args) {
        Native.SetProcessDPIAware(); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        if(args.Length>0 && args[0]=="--smoke-test") {
            string testSettings = Path.Combine(Path.GetTempPath(),"DNFWindowScale-test-" + Guid.NewGuid().ToString("N") + ".xml");
            try {
                VerifyTypingDraft();
                VerifyWindowTool(testSettings);
            } catch (Exception error) {
                Console.Error.WriteLine(error.Message);
                Environment.ExitCode = 1;
            }
            finally { File.Delete(testSettings); }
            return;
        }
        Application.Run(new MainForm());
    }
    static void VerifyWindowTool(string testSettings) {
        using(MainForm form=new MainForm(testSettings)) {
            form.Show(); Application.DoEvents();
            Button apply = FindButton(form,"一键应用"), restore = FindButton(form,"一键复原"), save = FindButton(form,"保存默认配置");
            if (apply.Top != restore.Top || restore.Top != save.Top || apply.Right >= restore.Left || restore.Right >= save.Left ||
                form.typingSpeed.Parent.Bottom >= apply.Top || save.Bottom >= form.status.Top)
                throw new Exception("Global button row is out of order or outside its place below the settings");
            if(form.width.Value!=320 || form.height.Value!=200 || form.opacity.Value!=20 || form.percent.Text!="20%") throw new Exception("Invalid defaults");
            if(form.typingEnabled.Checked || form.typingOverlay!=null || form.typingTimer.Enabled)
                throw new Exception("Typing overlay should start disabled");
            using(Form target=new Form()) {
                target.Text="窗口工具验证窗口"; target.Show(); Application.DoEvents();
                Rectangle originalBounds = target.Bounds;
                WindowItem item=new WindowItem { Handle=target.Handle, Title=target.Text };
                form.windows.Items.Add(item); form.windows.SelectedItem=item;
                form.RequestSize(target.Handle,320,200); Application.DoEvents();
                Native.Rect rect; Native.GetWindowRect(target.Handle,out rect);
                if(rect.Right-rect.Left!=320 || rect.Bottom-rect.Top!=200) throw new Exception("Resize failed");
                Rectangle area=Screen.FromHandle(target.Handle).WorkingArea;
                target.Location=new Point(area.Right-100,area.Bottom-100); Application.DoEvents();
                Rectangle expected=CalculateRestoreBounds(Screen.FromHandle(target.Handle).WorkingArea);
                form.RestoreSize(); Application.DoEvents(); Native.GetWindowRect(target.Handle,out rect);
                if(rect.Right-rect.Left!=expected.Width || rect.Bottom-rect.Top!=expected.Height || rect.Left!=expected.Left || rect.Top!=expected.Top)
                    throw new Exception("Top right restore failed");
                if(CalculateRestoreBounds(new Rectangle(-1920,-100,1920,1040))!=new Rectangle(-1080,-100,1080,675))
                    throw new Exception("Negative monitor coordinates failed");
                if(CalculateRestoreBounds(new Rectangle(0,0,800,600))!=new Rectangle(0,0,800,600))
                    throw new Exception("Small work area failed");
                expected=CalculateBottomRightBounds(Screen.FromHandle(target.Handle).WorkingArea,320,200);
                if(CalculateBottomRightBounds(new Rectangle(-1920,-100,1920,1040),320,200)!=new Rectangle(-320,740,320,200))
                    throw new Exception("Negative bottom right coordinates failed");
                if(CalculateBottomRightBounds(new Rectangle(0,0,800,600),1080,675)!=new Rectangle(0,0,800,600))
                    throw new Exception("Bottom right small work area failed");
                form.ShowSettings(new DisguiseSettings { KeepSize = true, ShowPreview = true, ShowTyping = true,
                    TypingWidth = 480, TypingOffset = 25, TypingSpeed = 120 });
                ClickButton(form,"保存默认配置");
                form.typingSpeed.Value = 150;
                ClickButton(form,"保存默认配置");
                using (MainForm restarted = new MainForm(testSettings)) {
                    if (!restarted.keep.Checked || !restarted.previewEnabled.Checked || !restarted.typingEnabled.Checked ||
                        restarted.typingSpeed.Value != 150 || restarted.typingWidth.Value != 480 || restarted.typingOffset.Value != 25 ||
                        restarted.timer.Enabled || restarted.preview != null || restarted.typingOverlay != null)
                        throw new Exception("Saved settings did not load passively");
                }
                ClickButton(form,"一键应用");
                Application.DoEvents(); Native.GetWindowRect(target.Handle,out rect);
                if(rect.Right-rect.Left!=320 || rect.Bottom-rect.Top!=200 || rect.Left!=expected.Left || rect.Top!=expected.Top)
                    throw new Exception("Apply all bottom right resize failed");
                uint combinedColor, combinedFlags; byte combinedAlpha;
                if(!Native.GetLayeredWindowAttributes(target.Handle,out combinedColor,out combinedAlpha,out combinedFlags) || combinedAlpha!=51)
                    throw new Exception("Apply all opacity failed");
                form.VerifySize();
                if(!form.status.Text.Contains("20%") || !form.status.Text.Contains("右下角")) throw new Exception("Apply all status failed");
                TypingOverlay overlay=form.typingOverlay;
                if(overlay==null || overlay.Owner!=null || overlay.ShowInTaskbar ||
                    form.typingTarget!=target.Handle || !form.typingTimer.Enabled || !form.timer.Enabled ||
                    form.preview==null || form.preview.Source!=target.Handle)
                    throw new Exception("Independent typing overlay setup failed");
                if(overlay.Displayed) {
                    form.typingOffset.Value=25;
                    form.typingWidth.Value=480;
                    Rectangle overlayBounds=TypingOverlay.CalculateBounds(area,480,TypingOverlay.DefaultHeight,25,18);
                    if(overlay.Bounds!=overlayBounds)
                        throw new Exception("Overlay layout expected " + overlayBounds + " but got " + overlay.Bounds);
                    if(Native.GetForegroundWindow()==overlay.Handle)
                        throw new Exception("Locked typing overlay took foreground focus");
                    int style=Native.GetStyle(overlay.Handle,-20);
                    if((style & 0x08080028)!=0x08080028)
                        throw new Exception("Overlay must be topmost, layered, click-through and non-activating");
                    IntPtr overlayHandle=overlay.Handle;
                    form.typingEditing.Checked=true;
                    if(overlay.Handle!=overlayHandle || (Native.GetStyle(overlayHandle,-20)&0x08080020)!=0x00080000)
                        throw new Exception("Overlay must become interactive without recreating its window");
                    form.typingEditing.Checked=false;
                    if(overlay.Handle!=overlayHandle || (Native.GetStyle(overlayHandle,-20)&0x08080020)!=0x08080020)
                        throw new Exception("Overlay must restore click-through without recreating its window");
                }
                VerifyGlobalRestore(form,item,originalBounds);
                if((Native.GetStyle(target.Handle,-20)&0x80000)!=0 || form.keep.Checked)
                    throw new Exception("Restore all opacity or timer failed");
                if(form.typingEnabled.Checked || form.typingOverlay!=null || form.typingTimer.Enabled || !overlay.IsDisposed)
                    throw new Exception("Restore all typing overlay cleanup failed");
                if (form.typingSpeed.Value != TypingDraft.DefaultSpeed || DisguiseSettings.Load(testSettings).TypingSpeed != 150)
                    throw new Exception("Global restore changed saved defaults or kept the current speed");
                form.opacity.Value=60; form.ApplyOpacity();
                uint color, flags; byte alpha;
                if(!Native.GetLayeredWindowAttributes(target.Handle,out color,out alpha,out flags) || alpha!=153)
                    throw new Exception("Opacity failed");
                form.RestoreOpacity();
                if((Native.GetStyle(target.Handle,-20)&0x80000)!=0) throw new Exception("Opacity restore failed");
                form.OpenPreview(); Application.DoEvents();
                form.preview.Close();
                form.opacity.Value=70; form.ApplyOpacity();
                form.Close();
                if((Native.GetStyle(target.Handle,-20)&0x80000)!=0) throw new Exception("Exit cleanup failed");
            }
        }
    }
}

