using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class RawKeyboard {
    internal const int InputMessage = 0x00FF;
    const uint ReadInput = 0x10000003, KeyboardType = 1, InputSink = 0x100, Remove = 1;

    [StructLayout(LayoutKind.Sequential)]
    struct Device {
        internal ushort UsagePage, Usage;
        internal uint Flags;
        internal IntPtr Window;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Header {
        internal uint Type, Size;
        internal IntPtr Device, Parameter;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Input {
        internal Header Header;
        internal ushort MakeCode, Flags, Reserved, VirtualKey;
        internal uint Message, ExtraInformation;
    }

    static readonly uint DeviceSize = (uint)Marshal.SizeOf(typeof(Device));
    static readonly uint HeaderSize = (uint)Marshal.SizeOf(typeof(Header));
    static readonly uint InputSize = (uint)Marshal.SizeOf(typeof(Input));

    [DllImport("user32.dll", SetLastError=true)]
    static extern bool RegisterRawInputDevices(ref Device device, uint count, uint size);
    [DllImport("user32.dll")]
    static extern uint GetRawInputData(IntPtr handle, uint command, out Input input, ref uint size, uint headerSize);

    internal static bool SetTarget(IntPtr hwnd) {
        Device device = new Device {
            UsagePage = 1, Usage = 6, Flags = hwnd == IntPtr.Zero ? Remove : InputSink, Window = hwnd
        };
        return RegisterRawInputDevices(ref device, 1, DeviceSize);
    }

    internal static bool TryReadKey(IntPtr handle, out Keys key, out bool released) {
        Input input;
        uint size = InputSize;
        bool valid = GetRawInputData(handle, ReadInput, out input, ref size, HeaderSize) == InputSize &&
            input.Header.Type == KeyboardType;
        key = valid ? (Keys)input.VirtualKey : Keys.None;
        released = valid && (input.Flags & 1) != 0;
        return valid;
    }

    internal static bool IsTypingKey(int key) {
        if (key <= 0 || key >= 255) return false;
        switch ((Keys)key) {
            case Keys.ShiftKey: case Keys.LShiftKey: case Keys.RShiftKey:
            case Keys.ControlKey: case Keys.LControlKey: case Keys.RControlKey:
            case Keys.Menu: case Keys.LMenu: case Keys.RMenu:
            case Keys.LWin: case Keys.RWin: case Keys.Capital: case Keys.NumLock: case Keys.Scroll:
                return false;
            default:
                return true;
        }
    }
}

sealed class TypingDraft {
    internal const int MinSpeed = 30, MaxSpeed = 200, DefaultSpeed = 35;
    const int MaxLength = 125;
    static readonly string[] Phrases = {
        "我先把这几项按顺序过一遍，等细节都确认以后再统一整理。",
        "前面记下来的内容里还有两处可以合并，留一个例子就够了。",
        "刚才想到的那个点可以放到后面，先把主要的问题说清楚。",
        "这部分我再看一下，如果有合适的说法就补在这里。",
        "有些细节目前还没定下来，可以先按手头的信息继续往下写。",
        "我大概梳理了一下，顺序调一下会更容易读，结尾也可以再短一点。",
        "等我把剩下的几条核对完，再把重复的地方删一删。",
        "这样安排差不多可以，回头再确认一下时间和具体的分工。",
        "我先把记下来的想法补全，过一会儿再一起看哪些地方需要改。",
        "这里可以多留一点余地，等拿到完整信息以后再作决定。",
        "我把前后两段都看了，放在一起读的时候这几个词有点重复。",
        "这个地方可以沿用之前那种写法，前面加一句过渡就顺了。"
    };
    readonly Random random;
    int phrase = -1, phrasePosition, editAt, deleteRemaining;
    uint? lastKeyEdit;
    int editDelayPercent;
    internal string Text { get; private set; }

    internal TypingDraft(Random random) {
        this.random = random;
        Reset();
    }

    internal void Reset() {
        Text = "";
        deleteRemaining = 0;
        lastKeyEdit = null;
        editAt = random.Next(40, 69);
        ChoosePhrase();
    }

    void ChoosePhrase() {
        int next = random.Next(Phrases.Length - (phrase < 0 ? 0 : 1));
        phrase = phrase >= 0 && next >= phrase ? next + 1 : next;
        phrasePosition = 0;
    }

    internal bool Advance(uint now,int speed = DefaultSpeed) {
        if (lastKeyEdit.HasValue && unchecked(now - lastKeyEdit.Value) < 600u * editDelayPercent / speed) return false;
        EditText();
        lastKeyEdit = now;
        editDelayPercent = random.Next(86,115);
        return true;
    }

    void EditText() {
        if (Text.Length >= editAt) {
            if (Text.Length >= MaxLength || random.Next(4) == 0) {
                Reset();
                return;
            }
            deleteRemaining = Math.Min(phrasePosition, random.Next(3, 10));
            editAt = Math.Min(MaxLength, Text.Length + random.Next(12, 25));
        }
        if (deleteRemaining > 0) {
            Text = Text.Substring(0, Text.Length - 1);
            phrasePosition--;
            deleteRemaining--;
            return;
        }
        if (phrasePosition == Phrases[phrase].Length) ChoosePhrase();
        Text += Phrases[phrase][phrasePosition++];
    }
}

sealed class TypingOverlay : Form {
    internal const int DefaultWidth = 720, DefaultHeight = 120, DefaultBottomGap = 18;
    internal const int MinWidth = 260, MinHeight = 94, MaxWidth = 7680, MaxHeight = 4320;
    const int CornerRadius = 21, PaddingX = 16, PaddingTop = 10, FooterHeight = 41, Grip = 13;
    const int NoActivate = 0x08000000, Layered = 0x80000, ToolWindow = 0x80, Transparent = 0x20;
    const int RunStyle = NoActivate | Transparent;
    const uint KeepBoundsAndFocus = 0x0013, KeepZOrder = 0x0004, ShowWindow = 0x0040, HideWindow = 0x0080;
    static readonly IntPtr TopmostWindow = new IntPtr(-1);
    const TextFormatFlags TextFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
    static readonly Color Ink = Color.FromArgb(232, 235, 240), Muted = Color.FromArgb(166, 173, 184);
    readonly TypingDraft draft = new TypingDraft(new Random());
    readonly Font inputFont = new Font("Microsoft YaHei UI", 11F);
    readonly Font footerFont = new Font("Microsoft YaHei UI", 9F);
    bool editing, dragging;
    Point dragStart;
    Rectangle startBounds;
    DragEdge dragEdge;
    internal Rectangle WorkingArea { get; set; }
    internal bool Dragging { get { return dragging; } }
    internal bool Displayed { get { return IsHandleCreated && Native.IsWindowVisible(Handle); } }
    internal event EventHandler LayoutDragged;

    [Flags]
    internal enum DragEdge { Move = 0, Left = 1, Right = 2, Top = 4, Bottom = 8 }

    internal TypingOverlay() {
        Text = "模拟打字框";
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Color.FromArgb(43, 46, 53);
        Size = new Size(DefaultWidth, DefaultHeight);
    }

    protected override CreateParams CreateParams {
        get {
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= Layered | ToolWindow;
            if (!editing) parameters.ExStyle |= RunStyle;
            return parameters;
        }
    }

    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        Native.SetLayeredWindowAttributes(Handle, 0, 255, 2);
    }

    internal void SetDisplayed(bool show) {
        if (Displayed == show) return;
        // Apply topmost and show together so creating the WinForms handle doesn't activate it.
        IntPtr zOrder = show ? TopmostWindow : IntPtr.Zero;
        uint flags = KeepBoundsAndFocus | (show ? ShowWindow : HideWindow | KeepZOrder);
        Native.SetWindowPos(Handle, zOrder, 0, 0, 0, 0, flags);
    }

    internal void SetLayoutEditing(bool enabled) {
        if (editing == enabled) return;
        editing = enabled;
        if (!editing) {
            Capture = false;
            Cursor = Cursors.Default;
        }
        if (IsHandleCreated) {
            int style = Native.GetStyle(Handle, -20);
            Native.SetStyle(Handle, -20, editing ? style & ~RunStyle : style | RunStyle);
        }
        Invalidate();
    }

    internal static Rectangle CalculateBounds(Rectangle area, int width, int height, int offset, int bottomGap) {
        int w = Math.Min(width, area.Width), h = Math.Min(height, area.Height);
        int x = area.Left + (area.Width - w) / 2 + offset;
        int y = area.Bottom - h - bottomGap;
        return new Rectangle(Math.Max(area.Left, Math.Min(x, area.Right - w)),
            Math.Max(area.Top, y), w, h);
    }

    internal void Advance(int speed) {
        if (draft.Advance(unchecked((uint)Environment.TickCount),speed)) Invalidate(DraftArea);
    }

    internal void ResetDraft() {
        draft.Reset();
        Invalidate(DraftArea);
    }

    Rectangle DraftArea {
        get { return new Rectangle(PaddingX, PaddingTop, Math.Max(0, ClientSize.Width - PaddingX * 2),
            Math.Max(0, ClientSize.Height - FooterHeight - PaddingTop)); }
    }

    DragEdge EdgeAt(Point point) {
        DragEdge edge = DragEdge.Move;
        if (point.X < Grip) edge |= DragEdge.Left;
        else if (point.X >= ClientSize.Width - Grip) edge |= DragEdge.Right;
        if (point.Y < Grip) edge |= DragEdge.Top;
        else if (point.Y >= ClientSize.Height - Grip) edge |= DragEdge.Bottom;
        return edge;
    }

    static Cursor DragCursor(DragEdge edge) {
        switch (edge) {
            case DragEdge.Left | DragEdge.Top: case DragEdge.Right | DragEdge.Bottom: return Cursors.SizeNWSE;
            case DragEdge.Right | DragEdge.Top: case DragEdge.Left | DragEdge.Bottom: return Cursors.SizeNESW;
            case DragEdge.Left: case DragEdge.Right: return Cursors.SizeWE;
            case DragEdge.Top: case DragEdge.Bottom: return Cursors.SizeNS;
            default: return Cursors.SizeAll;
        }
    }

    static int Clamp(int value, int minimum, int maximum) {
        return Math.Max(minimum, Math.Min(value, maximum));
    }

    internal static Rectangle DragBounds(Rectangle area, Rectangle start, Point change, DragEdge edge) {
        if (edge == DragEdge.Move)
            return new Rectangle(Clamp(start.X + change.X, area.Left, area.Right - start.Width),
                Clamp(start.Y + change.Y, area.Top, area.Bottom - start.Height), start.Width, start.Height);

        int left = start.Left, top = start.Top, right = start.Right, bottom = start.Bottom;
        int minWidth = Math.Min(MinWidth, area.Width), minHeight = Math.Min(MinHeight, area.Height);
        if ((edge & DragEdge.Left) != 0)
            left = Clamp(left + change.X, Math.Max(area.Left, right - MaxWidth), right - minWidth);
        if ((edge & DragEdge.Right) != 0)
            right = Clamp(right + change.X, left + minWidth, Math.Min(area.Right, left + MaxWidth));
        if ((edge & DragEdge.Top) != 0)
            top = Clamp(top + change.Y, Math.Max(area.Top, bottom - MaxHeight), bottom - minHeight);
        if ((edge & DragEdge.Bottom) != 0)
            bottom = Clamp(bottom + change.Y, top + minHeight, Math.Min(area.Bottom, top + MaxHeight));
        return Rectangle.FromLTRB(left, top, right, bottom);
    }

    protected override void OnMouseDown(MouseEventArgs e) {
        base.OnMouseDown(e);
        if (!editing || e.Button != MouseButtons.Left) return;
        dragStart = PointToScreen(e.Location);
        startBounds = Bounds;
        dragEdge = EdgeAt(e.Location);
        dragging = true;
        Capture = true;
        if (!Capture) dragging = false;
    }

    protected override void OnMouseMove(MouseEventArgs e) {
        base.OnMouseMove(e);
        if (!editing) return;
        if (!dragging) {
            Cursor = DragCursor(EdgeAt(e.Location));
            return;
        }
        Point mouse = Cursor.Position;
        Rectangle bounds = DragBounds(WorkingArea, startBounds, new Point(mouse.X - dragStart.X, mouse.Y - dragStart.Y), dragEdge);
        if (Bounds != bounds) Bounds = bounds;
    }

    protected override void OnMouseUp(MouseEventArgs e) {
        base.OnMouseUp(e);
        if (dragging && e.Button == MouseButtons.Left) Capture = false;
    }

    protected override void OnMouseCaptureChanged(EventArgs e) {
        base.OnMouseCaptureChanged(e);
        if (!dragging || Capture) return;
        dragging = false;
        if (Bounds != startBounds && LayoutDragged != null) LayoutDragged(this, EventArgs.Empty);
    }

    static GraphicsPath RoundedRectangle(Rectangle bounds, int radius) {
        GraphicsPath path = new GraphicsPath();
        int diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void OnSizeChanged(EventArgs e) {
        base.OnSizeChanged(e);
        if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
        using (GraphicsPath path = RoundedRectangle(ClientRectangle, CornerRadius))
            Region = new Region(path);
    }

    int Measure(Graphics graphics, string text) {
        return TextRenderer.MeasureText(graphics, text, inputFont, Size.Empty, TextFlags).Width;
    }

    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        using (Brush background = new SolidBrush(BackColor)) e.Graphics.FillRectangle(background, e.ClipRectangle);
        if (ClientSize.Width < 2 || ClientSize.Height < 2) return;

        Rectangle textArea = DraftArea;
        if (e.ClipRectangle.IntersectsWith(textArea)) PaintDraft(e.Graphics, textArea);
        if (textArea.Contains(e.ClipRectangle)) return;
        if (e.ClipRectangle.Bottom > textArea.Bottom) PaintFooter(e.Graphics);

        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath path = RoundedRectangle(new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1), CornerRadius))
        using (Pen outline = new Pen(editing ? Color.FromArgb(119, 170, 239) : Color.FromArgb(84, 90, 101)))
            e.Graphics.DrawPath(outline, path);
    }

    void PaintDraft(Graphics graphics, Rectangle area) {
        int availableWidth = area.Width - 3;
        if (availableWidth <= 0) return;
        int lineHeight = TextRenderer.MeasureText(graphics, "字", inputFont, Size.Empty, TextFlags).Height + 4;
        int visibleLines = Math.Max(1, area.Height / lineHeight);
        bool empty = draft.Text.Length == 0;
        List<string> lines = new List<string>();
        string line = "";
        foreach (char letter in draft.Text) {
            if (line.Length > 0 && Measure(graphics, line + letter) > availableWidth) {
                lines.Add(line);
                line = "";
            }
            line += letter;
        }
        lines.Add(line);

        int y = area.Top;
        if (empty)
            TextRenderer.DrawText(graphics, "写点什么…", inputFont, new Point(area.Left + 5, y), Muted, TextFlags);
        else {
            for (int i = Math.Max(0, lines.Count - visibleLines); i < lines.Count; i++, y += lineHeight)
                TextRenderer.DrawText(graphics, lines[i], inputFont, new Point(area.Left, y), Ink, TextFlags);
            y -= lineHeight;
        }
        int x = area.Left + (empty ? 0 : Measure(graphics, line) + 1);
        using (Pen caret = new Pen(Ink)) graphics.DrawLine(caret, x, y + 2, x, y + Math.Min(lineHeight - 5, area.Bottom - y - 1));
    }

    void PaintFooter(Graphics graphics) {
        int y = ClientSize.Height - FooterHeight + 6;
        Rectangle send = new Rectangle(ClientSize.Width - PaddingX - 31, y, 31, 28);
        if (y < 0 || send.Left < PaddingX + 31) return;
        int center = y + 14;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (Brush soft = new SolidBrush(Color.FromArgb(57, 63, 73)))
        using (GraphicsPath plusButton = RoundedRectangle(new Rectangle(PaddingX, y, 29, 28), 8))
            graphics.FillPath(soft, plusButton);
        using (Pen plus = new Pen(Ink, 1.5F)) {
            graphics.DrawLine(plus, PaddingX + 9, center, PaddingX + 20, center);
            graphics.DrawLine(plus, PaddingX + 14.5F, center - 5.5F, PaddingX + 14.5F, center + 5.5F);
        }
        TextRenderer.DrawText(graphics, "草稿工具", footerFont, new Rectangle(PaddingX + 38, y, 90, 28), Muted,
            TextFlags | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

        int modeWidth = TextRenderer.MeasureText(graphics, "本地草稿", footerFont, Size.Empty, TextFlags).Width;
        int chevron = send.Left - 16;
        int modeLeft = chevron - modeWidth - 10;
        if (modeLeft > PaddingX + 110) {
            TextRenderer.DrawText(graphics, "本地草稿", footerFont, new Rectangle(modeLeft, y, modeWidth, 28), Muted,
                TextFlags | TextFormatFlags.VerticalCenter);
            using (Pen arrow = new Pen(Muted, 1.3F))
                graphics.DrawLines(arrow, new[] { new Point(chevron - 3, center - 1), new Point(chevron, center + 2), new Point(chevron + 3, center - 1) });
        }
        using (Brush blue = new SolidBrush(Color.FromArgb(66, 122, 187)))
        using (GraphicsPath button = RoundedRectangle(send, 9)) graphics.FillPath(blue, button);
        using (Pen arrow = new Pen(Color.White, 1.7F)) {
            int x = send.Left + send.Width / 2;
            graphics.DrawLine(arrow, x, center + 6, x, center - 6);
            graphics.DrawLines(arrow, new[] { new Point(x - 5, center - 1), new Point(x, center - 6), new Point(x + 5, center - 1) });
        }
    }

    protected override void Dispose(bool disposing) {
        if (disposing) { inputFont.Dispose(); footerFont.Dispose(); }
        base.Dispose(disposing);
    }
}
