using DiskAtlas;
using System.Reflection;

// A visible, owned window regresses the .NET 10 splitter paint failure
// and exercises the replacement's geometry and input contract.
internal static class SplitterLayoutTests
{
    internal static int Run(bool dpi96)
    {
        int checks = 0;
        string? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                Application.SetHighDpiMode(dpi96 ? HighDpiMode.DpiUnaware : HighDpiMode.PerMonitorV2);
                Application.EnableVisualStyles();
                using var form = new Form { ClientSize = new Size(1100, 480), ShowInTaskbar = false };
                var split = new WallpaperSplitContainer
                {
                    Size = new Size(1100, 480), Dock = DockStyle.Fill,
                    SplitterWidth = 14, Panel1MinSize = 300, Panel2MinSize = 290,
                    SplitterDistance = 650
                };
                form.Controls.Add(split);
                form.Show();
                Application.DoEvents();
                Check(split.IsHandleCreated && split.Panel1.IsHandleCreated && split.Panel2.IsHandleCreated, "VisiblePanelsHaveHandles");
                Check(split.Panel1.Bounds == new Rectangle(0, 0, 650, 480), "InitialLeftGeometry");
                Check(split.Panel2.Bounds == new Rectangle(664, 0, 436, 480), "InitialRightGeometry");
                form.ClientSize = new Size(1320, 520);
                Application.DoEvents();
                Check(split.SplitterDistance == 780 && split.Panel2.Left == 794 && split.Panel2.Right == 1320,
                    "ResizePreservesProportionAndCoverage");
                Mouse(split, "OnMouseDown", new(MouseButtons.Left, 1, 782, 20, 0));
                Mouse(split, "OnMouseMove", new(MouseButtons.Left, 0, 862, 20, 0));
                Mouse(split, "OnMouseUp", new(MouseButtons.Left, 1, 862, 20, 0));
                Check(split.SplitterDistance == 860 && split.Panel2.Left == 874, "DragMovesSplitterAndPanels");
                typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(split, [new KeyEventArgs(Keys.Left)]);
                Check(split.SplitterDistance == 859, "KeyboardAdjustsSplitter");
                form.ClientSize = new Size(1320, 800);
                split.Orientation = Orientation.Horizontal;
                split.SplitterDistance = 400;
                Application.DoEvents();
                Check(split.Panel1.Height == 400 && split.Panel2.Top == 414 && split.Panel2.Bottom == 800,
                    "HorizontalGeometryAndCoverage");
                split.SplitterDistance = 1;
                Check(split.SplitterDistance == 300, "FirstPanelMinimumHonored");
                split.SplitterDistance = 999;
                Check(split.SplitterDistance == 496, "SecondPanelMinimumHonored");
                form.Close();
                Check(split.IsDisposed, "OwnedPanelsReleased");
            }
            catch (Exception error)
            {
                failure = error is CheckFailure known ? known.Code : $"Unexpected_{error.GetType().Name}_{error.HResult:X8}";
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(15))) failure = "Deadline";
        Console.WriteLine($"{(failure == null ? "PASS" : "FAIL")} splitter layout checks={checks}; code={failure ?? "None"}; dpi={(dpi96 ? 96 : "current")}");
        return failure == null ? 0 : 1;

        void Check(bool condition, string code) { checks++; if (!condition) throw new CheckFailure(code); }
    }

    private static void Mouse(Control control, string method, MouseEventArgs args) =>
        typeof(Control).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(control, [args]);

    private sealed class CheckFailure(string code) : Exception { internal string Code => code; }
}
