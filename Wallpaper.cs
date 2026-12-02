using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace DiskAtlas;

internal enum MainSurfaceStyle { Clear, Airy }
internal enum WallpaperSurface { Ambient, Chrome, Data, Canvas, Card }

// Dialogs can retain the current crop without borrowing MainForm's raster,
// native rendering session, or its window-size-specific cache.
internal interface IWallpaperView
{
    BackgroundView BackgroundCrop { get; }
    bool HasCustomBackground { get; }
    int BackgroundStrength { get; }
}

// Each surface samples the same window-sized image, so panel boundaries do not
// restart the wallpaper. Text and data can use a stronger white wash locally.
internal static class Wallpaper
{
    private static readonly Dictionary<(WallpaperSurface, int, int, int, int), int> protectedAlphas = new();
    private static readonly object alphaGate = new();
    internal static int SurfaceAlpha(Control control, WallpaperSurface surface, int fallback = 42)
    {
        int alpha = surface switch
        {
            WallpaperSurface.Chrome => 142,
            WallpaperSurface.Data => 122,
            WallpaperSurface.Canvas => 44,
            WallpaperSurface.Card => 122,
            _ => fallback
        };
        // A user image may contain a black pixel exactly below a glyph. Keep
        // that worst case readable locally, without bleaching the window or
        // relying on sparse image samples to prove text contrast.
        if (control.FindForm() is IWallpaperView { HasCustomBackground: true } &&
            surface is WallpaperSurface.Chrome or WallpaperSurface.Data or WallpaperSurface.Card)
        {
            var key = (surface, alpha, Theme.Text.ToArgb(), Theme.Muted.ToArgb(), Theme.Accent.ToArgb());
            lock (alphaGate) if (protectedAlphas.TryGetValue(key, out int cached)) return DisplayAlpha(control, cached);
            while (alpha < 255)
            {
                var darkest = Composite(Color.Black, alpha);
                if (Contrast(Theme.Text, darkest) >= 4.5 && Contrast(Theme.Muted, darkest) >= 4.5 &&
                    (surface != WallpaperSurface.Card || Contrast(Theme.Accent, darkest) >= 4.5)) break;
                alpha++;
            }
            lock (alphaGate)
            {
                if (protectedAlphas.Count >= 32) protectedAlphas.Clear();
                protectedAlphas[key] = alpha;
            }
        }
        return DisplayAlpha(control, alpha);
    }

    private static int DisplayAlpha(Control control, int alpha)
    {
        if (control.FindForm() is not IWallpaperView main) return alpha;
        if (main.HasCustomBackground && control is NavigationPanel) alpha = Math.Max(alpha, 235);
        return 255 - (int)Math.Round((255 - alpha) * main.BackgroundStrength / 100d);
    }

    internal static Color SampleSurfaceColor(Control control, Rectangle localArea, WallpaperSurface surface, int fallback = 42)
    {
        Rectangle area = Rectangle.Intersect(control.ClientRectangle, localArea);
        if (area.Width <= 0 || area.Height <= 0) return Theme.Surface;
        var form = control.FindForm();
        var image = form?.BackgroundImage;
        Bitmap? raster = form is MainForm main
            ? main.WallpaperRaster.Get(image, form.ClientSize, main.BackgroundCrop) : null;
        Point offset = WindowOffset(control, form);
        int left = area.Left, right = area.Right - 1, top = area.Top, bottom = area.Bottom - 1;
        Point[] samples = [new(left, top), new(right, top), new(left, bottom), new(right, bottom),
            new(area.Left + area.Width / 2, area.Top + area.Height / 2)];
        int red = 0, green = 0, blue = 0;
        int alpha = SurfaceAlpha(control, surface, fallback);
        foreach (var point in samples)
        {
            Color color = Theme.Background;
            int x = point.X + offset.X, y = point.Y + offset.Y;
            if (raster != null) color = raster.GetPixel(Math.Clamp(x, 0, raster.Width - 1), Math.Clamp(y, 0, raster.Height - 1));
            else if (image is Bitmap bitmap && form != null)
            {
                var cover = CoverBounds(image, form.ClientSize, Point.Empty, (form as IWallpaperView)?.BackgroundCrop);
                if (cover.Width > 0 && cover.Height > 0)
                    color = bitmap.GetPixel(Math.Clamp((int)((x - cover.Left) * bitmap.Width / cover.Width), 0, bitmap.Width - 1),
                        Math.Clamp((int)((y - cover.Top) * bitmap.Height / cover.Height), 0, bitmap.Height - 1));
            }
            color = Composite(color, alpha);
            red += color.R; green += color.G; blue += color.B;
        }
        return Color.FromArgb(red / samples.Length, green / samples.Length, blue / samples.Length);
    }

    private static Color Composite(Color background, int alpha) => Color.FromArgb(
        (Theme.Surface.R * alpha + background.R * (255 - alpha) + 127) / 255,
        (Theme.Surface.G * alpha + background.G * (255 - alpha) + 127) / 255,
        (Theme.Surface.B * alpha + background.B * (255 - alpha) + 127) / 255);

    private static double Contrast(Color first, Color second)
    {
        double a = Theme.Luminance(first), b = Theme.Luminance(second);
        return (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
    }

    private static Point WindowOffset(Control control, Form? form)
    {
        var offset = Point.Empty;
        for (Control? node = control; node != null && node != form; node = node.Parent) offset.Offset(node.Left, node.Top);
        return offset;
    }

    public static Bitmap Load()
    {
        using var stream = typeof(Wallpaper).Assembly.GetManifestResourceStream("DiskAtlas.Background")
            ?? throw new InvalidOperationException("Missing embedded background image.");
        using var image = Image.FromStream(stream);
        return new Bitmap(image);
    }

    public static void Paint(Control control, Graphics graphics, int wash = 42, WallpaperSurface surface = WallpaperSurface.Ambient, Size? nativeSize = null, bool nativeCopy = true)
    {
        using var resizeWork = ResizeWorkProbe.Measure(ResizeWorkProbe.Work.Wallpaper);
        if (surface == WallpaperSurface.Ambient)
        {
            if (control is ScanProgressControl || control is TreemapControl && wash == 130) surface = WallpaperSurface.Chrome;
            else if (control is TreemapControl && wash == 215) surface = WallpaperSurface.Canvas;
        }
        wash = SurfaceAlpha(control, surface, wash);
        using var wallpaperWork = ResizeWorkProbe.MeasureWallpaper(control, wash);
        if (wash == 255)
        {
            using var solid = new SolidBrush(Theme.Surface);
            graphics.FillRectangle(solid, control.ClientRectangle);
            return;
        }
        var form = control.FindForm();
        Size windowSize = nativeSize ?? form?.ClientSize ?? Size.Empty;
        var offset = WindowOffset(control, form);
        if(nativeCopy && nativeSize == null && form is MainForm root && root.TryPaintCachedRoot(control,graphics,windowSize,offset,wash))return;
        using var background = new SolidBrush(Theme.Background);
        graphics.FillRectangle(background, new Rectangle(Point.Empty, nativeSize ?? control.ClientSize));
        if (form?.BackgroundImage is not { } image || windowSize.Width <= 0 || windowSize.Height <= 0) return;
        if (form is MainForm main && main.WallpaperRaster.Get(image, windowSize, main.BackgroundCrop) is { } raster)
        {
            var source = Rectangle.Intersect(new Rectangle(offset, nativeSize ?? control.ClientSize), new Rectangle(Point.Empty, raster.Size));
            var destination = new Point(source.X - offset.X, source.Y - offset.Y);
            if (!nativeCopy || main.Rendering == null || !main.WallpaperRaster.TryCopy(graphics, source, destination, control))
                // The cache is already sized in window pixels. DrawImageUnscaled
                // uses physical inches and enlarges a 96-DPI cache again on a
                // high-DPI surface. Keep the full image/clip and map pixels 1:1.
                graphics.DrawImage(raster, new Rectangle(-offset.X, -offset.Y, raster.Width, raster.Height),
                    0, 0, raster.Width, raster.Height, GraphicsUnit.Pixel);
        }
        else
            graphics.DrawImage(image, CoverBounds(image, windowSize, offset, (form as IWallpaperView)?.BackgroundCrop));
        if (form is MainForm { HasCustomBackground: true } && control is NavigationPanel)
            wash = Math.Max(wash, 235);
        using var veil = new SolidBrush(Color.FromArgb(wash, Theme.Surface));
        graphics.FillRectangle(veil, new Rectangle(Point.Empty, nativeSize ?? control.ClientSize));
    }

    internal static RectangleF CoverBounds(Image image, Size size, Point offset, BackgroundView? view = null)
    {
        var crop = view ?? BackgroundView.Default;
        float scale = crop.Zoom * Math.Max((float)size.Width / image.Width, (float)size.Height / image.Height);
        float width = image.Width * scale, height = image.Height * scale;
        float left = Math.Clamp(size.Width / 2f - crop.X * width, Math.Min(0, size.Width - width), 0);
        float top = Math.Clamp(size.Height / 2f - crop.Y * height, Math.Min(0, size.Height - height), 0);
        return new RectangleF(left - offset.X, top - offset.Y, width, height);
    }
}

internal sealed class WallpaperRaster : IDisposable
{
    internal const long MaxPixels = 8_000_000;
    private Image? source;
    private Size size;
    private Bitmap? raster;
    private PixelSurface? pixels;
    internal RenderSession? Session { get; set; }
    internal bool TryCopy(Graphics target, Rectangle source, Point destination, Control owner) =>
        pixels?.TryCopy(target, source, destination, owner) == true;
    private BackgroundView? view;

    public Bitmap? Get(Image? image, Size clientSize, BackgroundView? crop = null)
    {
        if (ReferenceEquals(image, source) && clientSize == size && view == crop) return raster;
        ResizeWorkProbe.RasterMiss(clientSize);
        using var resizeWork = ResizeWorkProbe.Measure(ResizeWorkProbe.Work.RasterBuild);
        Dispose();
        source = image;
        size = clientSize;
        view = crop;
        if (image == null || size.Width <= 0 || size.Height <= 0 || (long)size.Width * size.Height > MaxPixels)
            return null;

        PixelSurface? candidate = null;
        try
        {
            candidate = PixelSurface.Create(size, 96, Session);
            if (candidate == null) return null;
            using var graphics = Graphics.FromImage(candidate.Bitmap);
            graphics.Clear(Theme.Background);
            graphics.DrawImage(image, Wallpaper.CoverBounds(image, size, Point.Empty, crop));
            pixels = candidate; raster = candidate.Bitmap;
            candidate = null;
            return raster;
        }
        catch (Exception ex) when (ex is OutOfMemoryException or System.Runtime.InteropServices.ExternalException)
        {
            return null;
        }
        finally { candidate?.Dispose(); }
    }

    public void Dispose()
    {
        pixels?.Dispose(); pixels = null;
        raster = null;
        source = null;
        size = Size.Empty;
    }

}

internal sealed class WallpaperTable : TableLayoutPanel
{
    private bool framed;
    private readonly Dictionary<Control, (Size Size, Rectangle Bounds, int Dpi, bool ChildFrame)> contentClips = [];
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Wash { get; set; } = 42;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public WallpaperSurface Surface { get; set; } = WallpaperSurface.Ambient;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Framed
    {
        get => framed;
        set { if (framed == value) return; framed = value; UpdateFrameRegion(); UpdateContentClips(); Invalidate(); }
    }
    public WallpaperTable()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw, true);
    }
    protected override void OnPaintBackground(PaintEventArgs e) => Wallpaper.Paint(this, e.Graphics, Wash, Surface);
    internal void PaintExposed(Graphics graphics)
    {
        // Keep the exposed-region composition on the same GDI+ clip. This
        // path paints between child windows after layout, not a whole frame.
        Wallpaper.Paint(this, graphics, Wash, Surface, nativeCopy: false);
        using var args = new PaintEventArgs(graphics, ClientRectangle);
        OnPaint(args);
    }
    protected override void WndProc(ref Message message)
    {
        ResizePixelPolicy.Prepare(this, ref message);
        base.WndProc(ref message);
    }
    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        // Moving a native child normally preserves its old pixels. Those
        // pixels sampled a different window position, including descendants
        // whose own local bounds did not change.
        Invalidate(true);
    }
    private void UpdateFrameRegion()
    {
        Region? previous = Region;
        if (framed && Width > 2 && Height > 2)
        {
            using var shape = Theme.Round(new RectangleF(0, 0, Width - 1, Height - 1), Theme.CardRadius * DeviceDpi / 96f);
            Region = new Region(shape);
        }
        else Region = null;
        previous?.Dispose();
        if (Parent is WallpaperTable parent)
        {
            parent.contentClips?.Remove(this);
            parent.UpdateContentClips();
        }
    }
    // Native child windows paint after their parent. Keep their content inside
    // the inner rounded surface so they cannot overpaint its corner strokes.
    private void UpdateContentClips()
    {
        if (contentClips == null || IsDisposed || Disposing) return;
        float scale = DeviceDpi / 96f, inset = 2 * scale;
        foreach (Control child in Controls)
        {
            if (child is not (WallpaperTable or DataGridView or TreemapControl or Label)) continue;
            bool childFrame = child is WallpaperTable { Framed: true };
            var key = (ClientSize, child.Bounds, DeviceDpi, childFrame);
            if (framed && contentClips.TryGetValue(child, out var previousKey) && previousKey == key) continue;
            if (!framed && !contentClips.ContainsKey(child)) continue;
            Region? clip = null;
            if (framed)
            {
                using var inner = Theme.Round(new RectangleF(inset, inset,
                    Math.Max(0, ClientSize.Width - 1 - 2 * inset), Math.Max(0, ClientSize.Height - 1 - 2 * inset)),
                    Math.Max(0, Theme.CardRadius * scale - inset));
                clip = new Region(inner);
                clip.Translate(-child.Left, -child.Top);
                clip.Intersect(child.ClientRectangle);
            }
            if (childFrame)
            {
                using var own = Theme.Round(new RectangleF(0, 0, Math.Max(0, child.Width - 1), Math.Max(0, child.Height - 1)),
                    Theme.CardRadius * child.DeviceDpi / 96f);
                if (clip == null) clip = new Region(own); else clip.Intersect(own);
            }
            var old = child.Region; child.Region = clip; old?.Dispose();
            if (framed) contentClips[child] = key; else contentClips.Remove(child);
        }
    }
    internal void ReconcileContentClips() => UpdateContentClips();
    protected override void OnControlRemoved(ControlEventArgs e)
    {
        if (e.Control is { } child && contentClips != null && contentClips.Remove(child) && !child.IsDisposed && !Disposing)
        {
            if (child is WallpaperTable { Framed: true } table) table.UpdateFrameRegion();
            else { var old = child.Region; child.Region = null; old?.Dispose(); }
        }
        base.OnControlRemoved(e);
    }
    protected override void OnLayout(LayoutEventArgs e)
    {
        using var presentation = (FindForm() as MainForm)?.BeginLayoutPresentation(this);
        base.OnLayout(e);
        UpdateContentClips();
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) contentClips?.Clear();
        base.Dispose(disposing);
    }
    protected override void OnSizeChanged(EventArgs e)
    {
        // base triggers nested layout. Hold through the final Region updates,
        // rather than presenting a layout whose corner clips are still old.
        using var presentation = (FindForm() as MainForm)?.BeginLayoutPresentation(this);
        base.OnSizeChanged(e);
        if (framed) { UpdateFrameRegion(); UpdateContentClips(); }
    }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); if (framed) { UpdateFrameRegion(); UpdateContentClips(); } }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!framed || Width < 3 || Height < 3) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = DeviceDpi / 96f, lineWidth = Math.Max(1, scale), inset = lineWidth / 2;
        using var shape = Theme.Round(new RectangleF(inset, inset, Width - 1 - lineWidth, Height - 1 - lineWidth),
            Math.Max(1, Theme.CardRadius * scale - inset));
        using var edge = new Pen(SystemInformation.HighContrast ? SystemColors.WindowText : Theme.Border, lineWidth);
        e.Graphics.DrawPath(edge, shape);
    }
}

internal sealed class WallpaperGrid : DataGridView
{
    private readonly System.Windows.Forms.Timer locateTimer = new() { Interval = 33 };
    private long locateStarted;
    private int locateRow = -1, containingRow = -1;
    internal bool LocateFlashRunning => locateTimer.Enabled;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool LocateAnimationEnabled { get; set; } = true;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int ContainingRow
    {
        get => containingRow;
        set { int old = containingRow; containingRow = value; DirtyRow(old); DirtyRow(value); }
    }
    internal void FlashLocatedRow(int row)
    {
        StopLocateFlash();
        if (!LocateAnimationEnabled || SystemInformation.HighContrast || row < 0 || row >= RowCount || !Visible) return;
        locateRow = row; locateStarted = System.Diagnostics.Stopwatch.GetTimestamp(); locateTimer.Start(); DirtyRow(row);
    }
    internal void StopLocateFlash()
    {
        locateTimer.Stop(); int old = locateRow; locateRow = -1; DirtyRow(old);
    }
    private void DirtyRow(int row)
    {
        if (!disposed && IsHandleCreated && row >= 0 && row < RowCount) InvalidateRow(row);
    }
    private GridScrollbarSkin? scrollbarSkin;
    internal int SkinnedScrollbarCount => scrollbarSkin?.Count ?? 0;
    internal long ScrollbarBufferedBytes => scrollbarSkin?.BufferedBytes ?? 0;
    internal bool ScrollbarPaintingPaused
    {
        get
        {
            if (disposed || scrollDepth > 0 || redrawHeldHandle != IntPtr.Zero || !IsHandleCreated) return true;
            if (FindForm() is MainForm { IsGeometryPresentationPaused: true }) return true;
            // Resize transactions can hold an ancestor rather than this HWND.
            // Direct scrollbar drawing must obey the same ownership boundary.
            for (Control? current = this; current != null; current = current.Parent)
            {
                if (current.IsDisposed || current.Disposing) return true;
                if (current.IsHandleCreated && GetProp(current.Handle, "SysSetRedraw") != IntPtr.Zero) return true;
            }
            return false;
        }
    }
    internal const long MaxBackdropPixels = 4_000_000;
    internal int BackdropBuilds { get; private set; }
    internal event EventHandler? PresentationResumed;
    internal long BackdropBytes => backdrop == null ? 0 : (long)backdrop.Width * backdrop.Height * 4;
    private Bitmap? backdrop;
    private PixelSurface? backdropPixels;
    private BackdropKey? backdropKey, rejectedBackdropKey;
    private int scrollDepth;
    private bool scrollChanged, scrollPresentationPending;
    private IntPtr redrawHeldHandle;
    private bool disposed;
    private readonly record struct BackdropKey(Size Size, Size WindowSize, Point Offset, Image? Image,
        BackgroundView? Crop, int Dpi, int Wash, int Surface, int Background);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("user32.dll", EntryPoint = "GetPropW", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetProp(IntPtr handle, string name);

    // Native cells/input/accessibility remain intact. The backdrop is composed
    // once per generation, before any cells; cells never sample wallpaper.
    public WallpaperGrid()
    {
        DoubleBuffered = true;
        scrollbarSkin = new GridScrollbarSkin(this);
        ShowCellToolTips = false;
        locateTimer.Tick += (_, _) =>
        {
            if (!LocateAnimationEnabled || !Visible || FindForm()?.WindowState == FormWindowState.Minimized ||
                ScrollbarPaintingPaused || System.Diagnostics.Stopwatch.GetElapsedTime(locateStarted).TotalMilliseconds >= 700)
                StopLocateFlash();
            else DirtyRow(locateRow);
        };
    }

    internal void PaintScrollbarBackdrop(ScrollBar bar, Graphics graphics)
    {
        var saved = graphics.Save();
        try
        {
            graphics.SetClip(bar.ClientRectangle, CombineMode.Intersect);
            if (GetBackdrop() is { } image)
            {
                var area = Rectangle.Intersect(new Rectangle(bar.Location, bar.ClientSize), new Rectangle(Point.Empty, image.Size));
                if (backdropPixels?.TryCopy(graphics, area, new Point(area.X - bar.Left, area.Y - bar.Top), bar) != true)
                    graphics.DrawImageUnscaled(image, -bar.Left, -bar.Top);
            }
            else
            {
                graphics.TranslateTransform(-bar.Left, -bar.Top);
                Wallpaper.Paint(this, graphics, surface: WallpaperSurface.Data, nativeCopy: false);
            }
        }
        finally { graphics.Restore(saved); }
    }

    protected override void OnScroll(ScrollEventArgs e)
    {
        base.OnScroll(e);
        scrollChanged = true;
        Invalidate();
        // Direct native/programmatic scrolling outside a transaction must
        // settle before returning, rather than leaving moved wallpaper queued.
        if (scrollDepth == 0) PresentScroll();
    }

    internal void PerformBufferedScroll(Action operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        bool outermost = scrollDepth++ == 0;
        if (outermost && !disposed && IsHandleCreated && Visible &&
            FindForm()?.WindowState != FormWindowState.Minimized && IsWindowVisible(Handle) &&
            GetProp(Handle, "SysSetRedraw") == IntPtr.Zero)
        {
            redrawHeldHandle = Handle;
            SendMessage(redrawHeldHandle, 0x000B, IntPtr.Zero, IntPtr.Zero);
        }
        try { operation(); }
        finally
        {
            scrollDepth--;
            if (outermost) { RestoreRedraw(); PresentScroll(); }
        }
    }

    private void RestoreRedraw()
    {
        if (redrawHeldHandle == IntPtr.Zero) return;
        if (disposed || !IsHandleCreated || Handle != redrawHeldHandle) { redrawHeldHandle = IntPtr.Zero; return; }
        // WM_SETREDRAW(TRUE) adds WS_VISIBLE. Leave a hidden control held
        // until it is explicitly shown, rather than accidentally revealing it.
        if (!Visible) return;
        IntPtr held = redrawHeldHandle; redrawHeldHandle = IntPtr.Zero;
        SendMessage(held, 0x000B, new IntPtr(1), IntPtr.Zero);
        Invalidate(true);
        scrollPresentationPending = true;
    }

    private void PresentScroll()
    {
        if ((!scrollChanged && !scrollPresentationPending) || ScrollbarPaintingPaused || !Visible ||
            FindForm()?.WindowState == FormWindowState.Minimized) return;
        scrollChanged = scrollPresentationPending = false;
        Update();
        // Publish the fixed viewport first. Native child tracks must not be
        // presented while the grid still contains its previous scroll image.
        if (!disposed && !ScrollbarPaintingPaused) PresentationResumed?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseWheel(MouseEventArgs e) => PerformBufferedScroll(() => base.OnMouseWheel(e));
    private static bool MayScroll(Keys key) => (key & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Left or Keys.Right
        or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End or Keys.Tab or Keys.Enter;
    protected override bool ProcessDataGridViewKey(KeyEventArgs e)
    {
        if (!MayScroll(e.KeyCode)) return base.ProcessDataGridViewKey(e);
        bool handled = false;
        PerformBufferedScroll(() => handled = base.ProcessDataGridViewKey(e));
        return handled;
    }
    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (!MayScroll(keyData)) return base.ProcessDialogKey(keyData);
        bool handled = false;
        PerformBufferedScroll(() => handled = base.ProcessDialogKey(keyData));
        return handled;
    }
    protected override void WndProc(ref Message m)
    {
        ResizePixelPolicy.Prepare(this, ref m);
        // Native child scrollbar messages reach the grid before ScrollWindow.
        // Do not wrap WM_PAINT, ordinary movement or the entire main window.
        if (m.Msg is 0x0114 or 0x0115)
        {
            var message = m;
            PerformBufferedScroll(() => base.WndProc(ref message));
            m = message;
        }
        else base.WndProc(ref m);
    }

    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        ReleaseBackdrop();
        Invalidate();
    }

    protected override void PaintBackground(Graphics graphics, Rectangle clipBounds, Rectangle gridBounds)
    {
        var saved = graphics.Save();
        try
        {
            graphics.SetClip(clipBounds, CombineMode.Intersect);
            if (GetBackdrop() is { } image)
            {
                graphics.CompositingMode = CompositingMode.SourceCopy;
                if (backdropPixels?.TryCopy(graphics, new Rectangle(Point.Empty, image.Size), Point.Empty, this) != true)
                    graphics.DrawImageUnscaled(image, 0, 0);
            }
            else Wallpaper.Paint(this, graphics, surface: WallpaperSurface.Data);
        }
        finally { graphics.Restore(saved); }
    }

    internal Rectangle ScrollbarCornerBounds
    {
        get
        {
            var horizontal = Controls.OfType<HScrollBar>().FirstOrDefault(bar => bar.Visible);
            var vertical = Controls.OfType<VScrollBar>().FirstOrDefault(bar => bar.Visible);
            return horizontal == null || vertical == null ? Rectangle.Empty :
                Rectangle.Intersect(ClientRectangle, Rectangle.FromLTRB(vertical.Left, horizontal.Top, vertical.Right, horizontal.Bottom));
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (disposed || SystemInformation.HighContrast) return;
        // DataGridView paints the two-scrollbar intersection with the system
        // Control brush after PaintBackground. It is not part of either child
        // scrollbar, so restore only that fixed-background corner afterwards.
        var corner = Rectangle.Intersect(ScrollbarCornerBounds, e.ClipRectangle);
        if (!corner.IsEmpty) PaintBackground(e.Graphics, corner, corner);
    }

    private Bitmap? GetBackdrop()
    {
        var form = FindForm();
        var offset = Point.Empty;
        for (Control? node = this; node != null && node != form; node = node.Parent) offset.Offset(node.Left, node.Top);
        var key = new BackdropKey(ClientSize, form?.ClientSize ?? Size.Empty, offset, form?.BackgroundImage,
            (form as IWallpaperView)?.BackgroundCrop, DeviceDpi, Wallpaper.SurfaceAlpha(this, WallpaperSurface.Data),
            Theme.Surface.ToArgb(), Theme.Background.ToArgb());
        if (backdropKey == key) return backdrop;
        if (rejectedBackdropKey == key) return null;
        using var resizeWork = ResizeWorkProbe.Measure(ResizeWorkProbe.Work.GridBuild);
        ReleaseBackdrop();
        if (ClientSize.Width <= 0 || ClientSize.Height <= 0 || (long)ClientSize.Width * ClientSize.Height > MaxBackdropPixels)
        { rejectedBackdropKey = key; return null; }
        PixelSurface? candidate = null;
        try
        {
            candidate = PixelSurface.Create(ClientSize, DeviceDpi, (form as MainForm)?.Rendering);
            if (candidate == null) { rejectedBackdropKey = key; return null; }
            using (var graphics = Graphics.FromImage(candidate.Bitmap))
            {
                graphics.Clear(Theme.Background);
                Wallpaper.Paint(this, graphics, surface: WallpaperSurface.Data, nativeCopy: false);
            }
            backdropPixels = candidate; backdrop = candidate.Bitmap; candidate = null; backdropKey = key; BackdropBuilds++;
            return backdrop;
        }
        catch (Exception error) when (error is OutOfMemoryException or ExternalException)
        { rejectedBackdropKey = key; return null; }
        finally { candidate?.Dispose(); }
    }

    private void ReleaseBackdrop()
    {
        backdropPixels?.Dispose(); backdropPixels = null; backdrop = null; backdropKey = rejectedBackdropKey = null;
    }

    internal void PaintCellSurface(DataGridViewCellPaintingEventArgs e)
    {
        if (e.Graphics == null) return;
        var saved = e.Graphics.Save();
        try
        {
            e.Graphics.SetClip(Rectangle.Intersect(e.CellBounds, e.ClipBounds), CombineMode.Intersect);
            if (e.RowIndex >= 0 && (e.State & DataGridViewElementStates.Selected) != 0)
            {
                using var selection = new SolidBrush(Color.FromArgb(96, Theme.Selection));
                e.Graphics.FillRectangle(selection, e.CellBounds);
            }
            if (!SystemInformation.HighContrast && e.RowIndex >= 0)
            {
                if (e.RowIndex == containingRow)
                {
                    using var context = new SolidBrush(Color.FromArgb(26, Theme.Selection));
                    e.Graphics.FillRectangle(context, e.CellBounds);
                }
                if (e.RowIndex == locateRow && locateTimer.Enabled)
                {
                    double phase = Math.Clamp(System.Diagnostics.Stopwatch.GetElapsedTime(locateStarted).TotalMilliseconds / 700d, 0, 1);
                    using var glow = new SolidBrush(Color.FromArgb((int)(76 * (1 - phase)), Theme.Surface));
                    e.Graphics.FillRectangle(glow, e.CellBounds);
                }
            }
        }
        finally { e.Graphics.Restore(saved); }
    }

    protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
    {
        base.OnCellPainting(e);
        if (e.Handled) return;
        PaintCellSurface(e);
        e.Paint(e.ClipBounds, e.PaintParts & (DataGridViewPaintParts.Border | DataGridViewPaintParts.ContentForeground |
            DataGridViewPaintParts.ErrorIcon | DataGridViewPaintParts.Focus));
        e.Handled = true;
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        // A SizeChanged callback can already paint the new geometry. Retire
        // the previous surface first, so that valid new cache survives base.
        ReleaseBackdrop();
        base.OnSizeChanged(e);
    }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); ReleaseBackdrop(); Invalidate(); }
    protected override void OnParentChanged(EventArgs e) { base.OnParentChanged(e); ReleaseBackdrop(); }
    protected override void OnHandleDestroyed(EventArgs e) { StopLocateFlash(); redrawHeldHandle = IntPtr.Zero; base.OnHandleDestroyed(e); ReleaseBackdrop(); }
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) { StopLocateFlash(); scrollbarSkin?.Pause(); ReleaseBackdrop(); }
        else if (scrollDepth == 0) { RestoreRedraw(); PresentScroll(); }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { StopLocateFlash(); locateTimer.Dispose(); disposed = true; scrollbarSkin?.Dispose(); scrollbarSkin = null; ReleaseBackdrop(); }
        base.Dispose(disposing);
    }
}

internal sealed class WallpaperSplitterPanel : Panel
{
    internal WallpaperSplitterPanel() => BackColor = Color.Transparent;
}

// A two-panel splitter owned by the application. WinForms 10 SplitContainer
// paints its splitter synchronously during layout; a transient GDI failure in
// that private paint aborts the rest of the panel layout. This control keeps
// the same geometry and input behavior but paints only through normal WM_PAINT.
internal sealed class WallpaperSplitContainer : Panel
{
    // The experiment is instance-scoped and off in the normal application.
    // Observation deliberately wraps the owned transparent panel message path:
    // the counts below distinguish a parent paint invoked during its erase
    // from an unrelated paint elsewhere in the window.
    internal enum PanelBackgroundMode { Disabled, Observe, DirectWallpaper }
    internal readonly record struct PanelBackgroundCounts(long Erases, long ParentBackgrounds,
        long ParentForegrounds, long DirectPaints, long Fallbacks, long ElapsedTicks);
    private PanelBackgroundMode panelBackgroundMode;
    private PanelBackgroundWindow[]? panelBackgroundWindows;
    private readonly long[,] panelBackgroundCounts = new long[2, 6];
    private int panelEraseSource = -1;
    private int splitterWidth = 4, panel1MinSize = 25, panel2MinSize = 25;
    private int splitterDistance = 50;
    private double splitterRatio = .5;
    private bool arranging, dragging;
    private int dragOffset;
    private Orientation orientation = Orientation.Vertical;
    internal WallpaperSplitterPanel Panel1 { get; } = new();
    internal WallpaperSplitterPanel Panel2 { get; } = new();
    internal Rectangle SplitterRectangle => orientation == Orientation.Vertical
        ? new Rectangle(splitterDistance, 0, splitterWidth, ClientSize.Height)
        : new Rectangle(0, splitterDistance, ClientSize.Width, splitterWidth);
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int SplitterDistance
    {
        get => splitterDistance;
        set
        {
            splitterDistance = ClampDistance(value);
            splitterRatio = AxisLength > 0 ? (double)splitterDistance / AxisLength : .5;
            ArrangePanels();
        }
    }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int SplitterWidth
    {
        get => splitterWidth;
        set { splitterWidth = Math.Max(1, value); ArrangePanels(); }
    }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int Panel1MinSize
    {
        get => panel1MinSize;
        set { panel1MinSize = Math.Max(0, value); ArrangePanels(); }
    }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int Panel2MinSize
    {
        get => panel2MinSize;
        set { panel2MinSize = Math.Max(0, value); ArrangePanels(); }
    }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Orientation Orientation
    {
        get => orientation;
        set
        {
            if (orientation == value) return;
            orientation = value;
            Cursor = value == Orientation.Vertical ? Cursors.VSplit : Cursors.HSplit;
            ArrangePanels();
        }
    }
    private int AxisLength => orientation == Orientation.Vertical ? ClientSize.Width : ClientSize.Height;
    private int ClampDistance(int value)
    {
        int available = Math.Max(0, AxisLength - splitterWidth);
        int minimum = Math.Min(panel1MinSize, available);
        int maximum = Math.Max(minimum, available - panel2MinSize);
        return Math.Clamp(value, minimum, maximum);
    }
    private void ArrangePanels()
    {
        if (arranging || IsDisposed) return;
        arranging = true;
        try
        {
            int length = AxisLength;
            splitterDistance = ClampDistance((int)Math.Round(length * splitterRatio));
            if (orientation == Orientation.Vertical)
            {
                Panel1.Bounds = new Rectangle(0, 0, splitterDistance, ClientSize.Height);
                Panel2.Bounds = new Rectangle(splitterDistance + splitterWidth, 0,
                    Math.Max(0, ClientSize.Width - splitterDistance - splitterWidth), ClientSize.Height);
            }
            else
            {
                Panel1.Bounds = new Rectangle(0, 0, ClientSize.Width, splitterDistance);
                Panel2.Bounds = new Rectangle(0, splitterDistance + splitterWidth,
                    ClientSize.Width, Math.Max(0, ClientSize.Height - splitterDistance - splitterWidth));
            }
            Invalidate(SplitterRectangle);
        }
        finally { arranging = false; }
    }

    internal PanelBackgroundMode BackgroundExperimentMode => panelBackgroundMode;
    internal void ConfigurePanelBackgroundExperiment(PanelBackgroundMode mode)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        if (mode == panelBackgroundMode) return;
        if (mode == PanelBackgroundMode.Disabled)
        {
            panelBackgroundMode = mode;
            if (panelBackgroundWindows != null)
                foreach (var window in panelBackgroundWindows) window.Dispose();
            panelBackgroundWindows = null;
        }
        else if (panelBackgroundWindows == null)
        {
            PanelBackgroundWindow? first = null, second = null;
            try
            {
                first = new(this, Panel1, 0);
                second = new(this, Panel2, 1);
                panelBackgroundWindows = [first, second];
                panelBackgroundMode = mode;
            }
            catch
            {
                // Publish neither hook nor mode until both subscriptions
                // succeed; a partially created experiment owns no handles.
                second?.Dispose();
                first?.Dispose();
                throw;
            }
        }
        else panelBackgroundMode = mode;
    }
    internal void ResetPanelBackgroundCounts() => Array.Clear(panelBackgroundCounts);
    internal PanelBackgroundCounts GetPanelBackgroundCounts(int panel)
    {
        if (panel is < 1 or > 2) throw new ArgumentOutOfRangeException(nameof(panel));
        int i = panel - 1;
        return new(panelBackgroundCounts[i, 0], panelBackgroundCounts[i, 1], panelBackgroundCounts[i, 2],
            panelBackgroundCounts[i, 3], panelBackgroundCounts[i, 4], panelBackgroundCounts[i, 5]);
    }
    protected override void WndProc(ref Message message)
    {
        ResizePixelPolicy.Prepare(this, ref message);
        base.WndProc(ref message);
    }
    public WallpaperSplitContainer()
    {
        // Include AllPaintingInWmPaint so native background erases do not
        // redraw the wallpaper before the buffered paint draws it again.
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        AccessibleRole = AccessibleRole.Separator;
        AccessibleName = "调整空间分布和文件列表宽度";
        Cursor = Cursors.VSplit;
        Controls.Add(Panel1);
        Controls.Add(Panel2);
        ArrangePanels();
    }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        ArrangePanels();
    }
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        ArrangePanels();
    }
    protected override void ScaleControl(SizeF factor, BoundsSpecified specified)
    {
        base.ScaleControl(factor, specified);
        float axisScale = orientation == Orientation.Vertical ? factor.Width : factor.Height;
        splitterWidth = Math.Max(1, (int)Math.Round(splitterWidth * axisScale));
        panel1MinSize = Math.Max(0, (int)Math.Round(panel1MinSize * axisScale));
        panel2MinSize = Math.Max(0, (int)Math.Round(panel2MinSize * axisScale));
        ArrangePanels();
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !SplitterRectangle.Contains(e.Location)) return;
        Focus();
        dragOffset = (orientation == Orientation.Vertical ? e.X : e.Y) - splitterDistance;
        dragging = Capture = true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!dragging) return;
        SplitterDistance = (orientation == Orientation.Vertical ? e.X : e.Y) - dragOffset;
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left) StopDrag();
    }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        dragging = false;
    }
    private void StopDrag() { dragging = false; Capture = false; }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        int step = e.Control ? 10 : 1;
        int delta = orientation == Orientation.Vertical
            ? e.KeyCode == Keys.Left ? -step : e.KeyCode == Keys.Right ? step : 0
            : e.KeyCode == Keys.Up ? -step : e.KeyCode == Keys.Down ? step : 0;
        if (delta != 0) { SplitterDistance += delta; e.Handled = true; }
        base.OnKeyDown(e);
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (panelEraseSource >= 0) panelBackgroundCounts[panelEraseSource, 1]++;
        Wallpaper.Paint(this, e.Graphics);
    }
    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        Invalidate(true);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (panelEraseSource >= 0) panelBackgroundCounts[panelEraseSource, 2]++;
        base.OnPaint(e);
        var saved = e.Graphics.Save();
        try
        {
            e.Graphics.SetClip(SplitterRectangle, CombineMode.Intersect);
            Wallpaper.Paint(this, e.Graphics);
        }
        finally { e.Graphics.Restore(saved); }
        if (Focused && ShowFocusCues)
        {
            var focus = SplitterRectangle;
            focus.Inflate(-1, -1);
            if (focus.Width > 0 && focus.Height > 0)
                ControlPaint.DrawFocusRectangle(e.Graphics, focus,
                    SystemInformation.HighContrast ? SystemColors.ControlText : Theme.Text, Color.Transparent);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && panelBackgroundWindows != null)
        {
            foreach (var window in panelBackgroundWindows) window.Dispose();
            panelBackgroundWindows = null;
            panelBackgroundMode = PanelBackgroundMode.Disabled;
        }
        base.Dispose(disposing);
    }

    private sealed class PanelBackgroundWindow : NativeWindow, IDisposable
    {
        private readonly WallpaperSplitContainer owner;
        private readonly Panel panel;
        private readonly int index;
        internal PanelBackgroundWindow(WallpaperSplitContainer owner, Panel panel, int index)
        {
            this.owner = owner; this.panel = panel; this.index = index;
            try
            {
                panel.HandleCreated += Created;
                panel.HandleDestroyed += Destroyed;
                if (panel.IsHandleCreated) AssignHandle(panel.Handle);
            }
            catch { Dispose(); throw; }
        }
        private void Created(object? sender, EventArgs e)
        {
            if (Handle == IntPtr.Zero) AssignHandle(panel.Handle);
        }
        private void Destroyed(object? sender, EventArgs e)
        {
            if (Handle != IntPtr.Zero) ReleaseHandle();
        }
        protected override void WndProc(ref Message message)
        {
            if (message.Msg != 0x0014 || owner.panelBackgroundMode == PanelBackgroundMode.Disabled)
            {
                base.WndProc(ref message);
                return;
            }
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            owner.panelBackgroundCounts[index, 0]++;
            int previousSource = owner.panelEraseSource;
            owner.panelEraseSource = index;
            try
            {
                if (owner.panelBackgroundMode == PanelBackgroundMode.DirectWallpaper &&
                    message.WParam != IntPtr.Zero && owner.FindForm() is MainForm { Rendering.Active: true, IsGeometryPresentationPaused: true })
                {
                    // The outer geometry transaction always settles clips and
                    // repaints these owned panels before it completes. Avoid
                    // composing their intermediate bounds (which can extend
                    // outside the new root); keep redraw ownership unchanged.
                    ResizeWorkProbe.DeferredPanel();
                    message.Result = new IntPtr(1);
                    return;
                }
                if (owner.panelBackgroundMode == PanelBackgroundMode.DirectWallpaper &&
                    message.WParam != IntPtr.Zero && panel.BackColor == Color.Transparent &&
                    panel.BackgroundImage == null && !SystemInformation.HighContrast)
                {
                    // This sealed container's transparent panels only need
                    // its wallpaper, not the split parent's foreground pass.
                    // Paint in the panel's coordinates onto the supplied DC;
                    // its native clip and the existing child Regions remain
                    // authoritative. No cached old geometry is stretched.
                    using var graphics = Graphics.FromHdc(message.WParam);
                    Wallpaper.Paint(panel, graphics);
                    owner.panelBackgroundCounts[index, 3]++;
                    message.Result = new IntPtr(1);
                    return;
                }
                if (owner.panelBackgroundMode == PanelBackgroundMode.DirectWallpaper)
                    owner.panelBackgroundCounts[index, 4]++;
                base.WndProc(ref message);
            }
            finally
            {
                owner.panelEraseSource = previousSource;
                owner.panelBackgroundCounts[index, 5] += System.Diagnostics.Stopwatch.GetTimestamp() - started;
            }
        }
        public void Dispose()
        {
            panel.HandleCreated -= Created;
            panel.HandleDestroyed -= Destroyed;
            if (Handle != IntPtr.Zero) ReleaseHandle();
        }
    }
}
