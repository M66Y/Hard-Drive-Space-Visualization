using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DiskAtlas;

// One main window owns one budget, including bitmap fallback storage. Cached
// native/managed aliases share pixels; allocation reserves before constructing.
internal sealed class RenderSession
{
    internal const long MaxBytes = 128L * 1024 * 1024;
    internal bool Requested { get; }
    internal bool Active => Requested && failures < 3;
    internal long Bytes { get; private set; }
    internal long PeakBytes { get; private set; }
    internal int Copies { get; private set; }
    internal int Fallbacks { get; private set; }
    internal int BudgetRejected { get; private set; }
    internal Dictionary<NativeResizeFrame.CopyFailure, int> CopyFailureCounts { get; } = [];
    private int failures;
    internal RenderSession(bool enabled) => Requested = enabled;
    internal bool Reserve(long bytes)
    {
        if (bytes <= 0 || bytes > MaxBytes - Bytes) { BudgetRejected++; return false; }
        Bytes += bytes; PeakBytes = Math.Max(PeakBytes, Bytes); return true;
    }
    internal void Release(long bytes) => Bytes -= bytes;
    internal void Copied() { Copies++; failures = 0; }
    internal void RootCopied() { Copies++; }
    internal void Failed(bool unsupported = false) { Fallbacks++; if (!unsupported) failures++; }
    internal void CopyFailed(NativeResizeFrame.CopyFailure code)
    {
        CopyFailureCounts[code] = CopyFailureCounts.GetValueOrDefault(code) + 1;
        Failed(code is NativeResizeFrame.CopyFailure.GraphicsTransform or NativeResizeFrame.CopyFailure.TargetOrigin or
            NativeResizeFrame.CopyFailure.GraphicsUnit);
    }
}

internal sealed class PixelSurface : IDisposable
{
    private NativeResizeFrame? native;
    private Bitmap? bitmap;
    private RenderSession? session;
    private readonly long bytes;
    internal Bitmap Bitmap => bitmap ?? throw new ObjectDisposedException(nameof(PixelSurface));
    internal bool Native => native != null;
    private PixelSurface(Size size, int dpi, RenderSession? owner, bool gdiText)
    {
        // GDI text sealing uses one bounded 4KiB workspace; include its peak
        // reservation rather than temporarily exceeding the window budget.
        bytes = checked((long)size.Width * size.Height * 4 + (gdiText ? Math.Min(size.Width,1024)*4 : 0));
        if (owner != null && !owner.Reserve(bytes)) throw new InvalidOperationException("PixelBudget");
        session = owner;
        try
        {
            if (owner?.Active == true || gdiText)
            {
                try { native = new NativeResizeFrame(size, dpi); bitmap = native.Bitmap; return; }
                catch (Exception e) when (e is ArgumentException or ExternalException or InvalidOperationException or OutOfMemoryException)
                { owner?.Failed(); if(gdiText) throw; }
            }
            bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            bitmap.SetResolution(dpi, dpi);
        }
        catch { owner?.Release(bytes); session = null; throw; }
    }
    internal static PixelSurface? Create(Size size, int dpi, RenderSession? owner, bool gdiText = false)
    {
        if (size.Width <= 0 || size.Height <= 0) return null;
        if (gdiText && owner is { Requested: true, Active: false }) return null;
        try { return new PixelSurface(size, dpi, owner, gdiText); }
        catch (Exception e) when (e is ArgumentException or ExternalException or InvalidOperationException or OutOfMemoryException) { return null; }
    }
    internal void RenderOpaque(Action<Graphics> paint)
    {
        if(native == null)throw new InvalidOperationException("NativeTextSurfaceRequired");
        native.RenderOpaque(paint);
    }
    internal bool TryPublishLayered(IntPtr ownedSource) => native?.TryPublishLayered(ownedSource) == true;

    // Only for a DC acquired directly from the owning HWND. A failed root
    // copy must not trip the child-copy circuit breaker: its managed fallback
    // still has the same complete pixels and the caller owns ReleaseDC.
    internal bool TryCopyToOwnedDc(IntPtr targetDc, Rectangle source)
    {
        if (native == null || session?.Active != true || targetDc == IntPtr.Zero) return false;
        if (!native.TryCopyTo(targetDc, source, Point.Empty, Point.Empty)) return false;
        session.RootCopied();
        return true;
    }

    internal bool TryCopy(Graphics target, Rectangle source, Point destination, Control? paintedControl = null)
    {
        if (native == null || session?.Active != true || source.Width <= 0 || source.Height <= 0) return false;
        // The root's native destination DC can become invalid during a size/show transaction.
        // Keep its DIB source, but draw it through the existing managed fallback; child copies stay native.
        if (paintedControl is MainForm) return false;
        using (var transform = target.Transform)
            if (!transform.IsIdentity)
            { session.CopyFailed(NativeResizeFrame.CopyFailure.GraphicsTransform); return false; }
        Point viewport = Point.Empty;
        IntPtr dc = IntPtr.Zero;
        try
        {
            dc = target.GetHdc();
            // WinForms asks a parent to print its background into a child DC.
            // Accept only a window actually in that parent's owned subtree.
            var child = Control.FromHandle(WindowFromDC(dc));
            if (child != null && paintedControl != null && child != paintedControl && paintedControl.Contains(child))
                for (Control? node = child; node != null && node != paintedControl; node = node.Parent)
                    viewport.Offset(-node.Left, -node.Top);
        }
        catch (Exception e) when (e is ArgumentException or ExternalException or InvalidOperationException)
        { session.Failed(); return false; }
        finally { if (dc != IntPtr.Zero) target.ReleaseHdc(dc); }
        if (native.TryCopyTo(target, source, destination, viewport)) { session.Copied(); return true; }
        session.CopyFailed(native.LastCopyFailure);
        return false;
    }
    internal void Paint(Graphics target, Rectangle source, Point destination, Control? owner = null)
    {
        if (!TryCopy(target, source, destination, owner))
            target.DrawImage(Bitmap, new Rectangle(destination, source.Size), source, GraphicsUnit.Pixel);
    }
    public void Dispose()
    {
        if (bitmap == null) return;
        if (native != null) native.Dispose(); else bitmap.Dispose();
        bitmap = null; native = null; session?.Release(bytes); session = null;
    }
    [DllImport("user32.dll")] private static extern IntPtr WindowFromDC(IntPtr dc);
}
