using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security;
using DiskAtlas.SoftwareAnalysis;

namespace DiskAtlas;

internal sealed partial class MainForm
{
    private readonly ActionButton chooseSoftware = new("＋  选择软件", true) { Dock = DockStyle.Fill };
    private readonly ActionButton softwareBack = new("软件概览") { Dock = DockStyle.Fill, Visible = false };
    private readonly SoftwareOverviewPanel softwarePanel = new();
    private readonly List<string> softwareUserLocations = [];
    private SoftwareWorkspaceHost? workspaceHost;
    private WallpaperTable? scanWorkspace;
    private ColumnStyle? softwareBackColumn;
    private SoftwareOverview? selectedSoftware;
    private SoftwareLocation? activeSoftwareLocation;
    private bool softwareOverviewActive, discoveringSoftware;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool IsSoftwareOverviewVisible => softwareOverviewActive;

    private void ConfigureSoftwareEntry()
    {
        chooseSoftware.Click += async (_, _) => await ChooseSoftware();
        softwareBack.Click += (_, _) => ShowSoftwareOverview();
        softwarePanel.LocationRequested += async location => await AnalyzeSoftwareLocation(location);
        softwarePanel.AddLocationRequested += async () => await AddSoftwareLocation();
        softwarePanel.ChooseSoftwareRequested += async () => await ChooseSoftware();
        softwarePanel.ChooseFolderRequested += async () => await ChooseFolder();
        softwarePanel.BackToFolderRequested += () => ShowScanWorkspace();
    }

    private async Task ChooseSoftware()
    {
        if (scanCancellation != null || discoveringSoftware) return;
        using var dialog = new OpenFileDialog
        {
            Title = "选择要分析的软件入口",
            Filter = "程序或快捷方式 (*.exe;*.lnk)|*.exe;*.lnk|程序 (*.exe)|*.exe|快捷方式 (*.lnk)|*.lnk",
            CheckFileExists = true,
            Multiselect = false,
            DereferenceLinks = false
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        await DiscoverSoftware(dialog.FileName, []);
    }

    private async Task AddSoftwareLocation()
    {
        if (scanCancellation != null || discoveringSoftware || selectedSoftware == null) return;
        if (softwareUserLocations.Count >= 16)
        {
            MessageBox.Show(this, "每次最多补充 16 个位置。", "软件占用", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using var dialog = new FolderBrowserDialog { Description = "补充与这款软件有关的位置", UseDescriptionForTitle = true, ShowNewFolderButton = false };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (selectedSoftware.Locations.Any(location => SameLocation(location.Path, dialog.SelectedPath))) return;
        var updated = softwareUserLocations.Append(dialog.SelectedPath).ToArray();
        await DiscoverSoftware(selectedSoftware.ExecutablePath, updated);
    }

    private async Task DiscoverSoftware(string selection, IReadOnlyList<string> userLocations)
    {
        if (discoveringSoftware || scanCancellation != null) return;
        discoveringSoftware = true;
        chooseSoftware.Enabled = false;
        try
        {
            // Shell shortcut COM objects need an STA apartment. Registry and file
            // queries also stay off the UI thread while the prior result remains usable.
            SoftwareOverview overview = await DiscoverSoftwareOnSta(selection, userLocations);
            if (IsDisposed || Disposing) return;
            softwareUserLocations.Clear();
            softwareUserLocations.AddRange(userLocations);
            selectedSoftware = overview;
            activeSoftwareLocation = null;
            softwarePanel.SetOverview(overview);
            ShowSoftwareOverview();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
            NotSupportedException or InvalidOperationException or COMException or SecurityException or Win32Exception)
        {
            if (!IsDisposed && !Disposing)
                MessageBox.Show(this, SoftwareDiscoveryErrorText(error),
                    "软件占用", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        finally
        {
            discoveringSoftware = false;
            if (!IsDisposed && !Disposing && scanCancellation == null) chooseSoftware.Enabled = true;
        }
    }

    internal static string SoftwareDiscoveryErrorText(Exception error)
    {
        if (error is ArgumentException && error.Message.StartsWith("选择的程序或快捷方式不可访问。", StringComparison.Ordinal))
            return "所选程序或快捷方式不可访问。请确认文件仍存在，并选择可直接访问的本地入口。";
        if (error is ArgumentException && (error.Message.StartsWith("快捷方式的本地 EXE 目标不可访问。", StringComparison.Ordinal) ||
            error.Message.StartsWith("快捷方式没有可用的本地程序目标。", StringComparison.Ordinal)))
            return "快捷方式目标不可访问。请直接选择软件的主程序 EXE，或更新快捷方式后重试。";
        if (error is ArgumentException && error.Message.StartsWith("无法读取快捷方式的程序目标。", StringComparison.Ordinal))
            return "无法读取这个快捷方式。请直接选择软件的主程序 EXE，或重新创建快捷方式后重试。";
        if (error is ArgumentException && error.Message.StartsWith("请选择 EXE 程序或指向 EXE 的快捷方式。", StringComparison.Ordinal))
            return "请选择本地 EXE，或指向本地 EXE 的快捷方式。";
        if (error is ArgumentException && error.Message.StartsWith("所选 EXE 位于下载、桌面等公共目录。", StringComparison.Ordinal))
            return "所选 EXE 直接位于下载、桌面等公共目录。这里可能还有其他文件，不能把整个目录算成这款软件的占用。安装包请选安装后的主程序；便携版请放进独立文件夹后再选择。";
        if (error is ArgumentException && error.Message.StartsWith("选择的程序目录不可安全扫描", StringComparison.Ordinal))
            return "所选程序位于范围过大的目录或经由链接定位。请将便携软件放进独立文件夹后重试；你仍可使用文件夹扫描。";
        return "无法识别该软件入口或位置。请检查所选 EXE、快捷方式及补充目录。";
    }

    private static Task<SoftwareOverview> DiscoverSoftwareOnSta(string selection, IReadOnlyList<string> userLocations)
    {
        var completion = new TaskCompletionSource<SoftwareOverview>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() =>
        {
            try { completion.SetResult(SoftwareLocationDiscovery.Discover(selection, userLocations)); }
            catch (Exception error) { completion.SetException(error); }
        }) { IsBackground = true, Name = "AsukaLens software location discovery" };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        return completion.Task;
    }

    private async Task AnalyzeSoftwareLocation(SoftwareLocation location)
    {
        if (scanCancellation != null || discoveringSoftware || selectedSoftware == null || !location.CanScan ||
            !selectedSoftware.Locations.Contains(location)) return;
        if (!SoftwarePathSafety.IsSafeExistingDirectory(location.Path))
        {
            softwarePanel.SetLocationScanState(location.Path, "失败");
            MessageBox.Show(this, "此位置已不可访问或不适合扫描，请重新选择。", "软件占用",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        activeSoftwareLocation = location;
        softwarePanel.SetLocationScanState(location.Path, "扫描中");
        ShowScanWorkspace();
        ScanResult? before = scan;
        await ScanFolder(location.Path);
        if (IsDisposed || Disposing) return;
        if (ReferenceEquals(scan, before) || scan == null || !SameLocation(scan.Root.Path, location.Path))
            ShowSoftwareOverview();
    }

    private static bool SameLocation(string left, string right) => string.Equals(
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)), StringComparison.OrdinalIgnoreCase);

    private void RecordSoftwareLocationResult(ScanResult result)
    {
        if (activeSoftwareLocation != null && SameLocation(activeSoftwareLocation.Path, result.Root.Path))
            softwarePanel.SetLocationResult(activeSoftwareLocation.Path, result);
    }

    private void RecordSoftwareLocationInterrupted(string path, string state)
    {
        if (activeSoftwareLocation != null && SameLocation(activeSoftwareLocation.Path, path))
            softwarePanel.SetLocationScanState(path, state);
    }

    private void ShowSoftwareOverview()
    {
        if (selectedSoftware == null || scanCancellation != null || workspaceHost == null || scanWorkspace == null) return;
        softwareOverviewActive = true;
        softwarePanel.HasFolderResult = scan != null;
        scanWorkspace.Visible = false;
        softwarePanel.Visible = true;
        softwarePanel.BringToFront();
        navigation.SelectedIndex = -1;
        navigation.WorkspaceEnabled = false;
        navigation.RootName = selectedSoftware.DisplayName;
        navigation.RootPath = "软件占用概览";
        navigation.Invalidate();
        workspaceHost.Invalidate(true);
    }

    private void ShowScanWorkspace()
    {
        if (workspaceHost == null || scanWorkspace == null) return;
        softwareOverviewActive = false;
        softwarePanel.Visible = false;
        scanWorkspace.Visible = true;
        scanWorkspace.BringToFront();
        navigation.WorkspaceEnabled = true;
        navigation.SelectedIndex = mode;
        navigation.RootName = scan?.Root.Name ?? "尚未选择文件夹";
        navigation.RootPath = scan?.Root.Path ?? "从一个文件夹开始探索";
        navigation.Invalidate();
        softwareBack.Visible = selectedSoftware != null;
        if (softwareBackColumn != null) softwareBackColumn.Width = selectedSoftware == null ? 0 : 116 * DeviceDpi / 96f;
        workspaceHost.Invalidate(true);
    }

    private void ExitSoftwareAnalysis()
    {
        if (selectedSoftware == null && !softwareOverviewActive) return;
        selectedSoftware = null;
        activeSoftwareLocation = null;
        softwareUserLocations.Clear();
        softwarePanel.ClearOverview();
        ShowScanWorkspace();
    }

    // A new host paints the same whole-window wallpaper coordinates while only
    // one of the ordinary scan view and the software overview is visible.
    private sealed class SoftwareWorkspaceHost : Panel
    {
        public SoftwareWorkspaceHost()
        {
            BackColor = Color.Transparent;
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw, true);
        }
        protected override void OnPaintBackground(PaintEventArgs e) =>
            Wallpaper.Paint(this, e.Graphics, 42, WallpaperSurface.Ambient);
    }
}
