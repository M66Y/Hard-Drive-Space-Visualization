using DiskAtlas;
using DiskAtlas.SoftwareAnalysis;
using System.ComponentModel;
using System.Reflection;

internal static class SoftwareOverviewPanelTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static int Run(bool dpi96)
    {
        int checks = 0;
        string? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                Application.SetHighDpiMode(dpi96 ? HighDpiMode.DpiUnaware : HighDpiMode.PerMonitorV2);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using var image = Wallpaper.Load();
                using var form = new Form
                {
                    Text = "AsukaLens · 软件概览合成测试", ShowInTaskbar = false,
                    StartPosition = FormStartPosition.Manual, Location = new Point(10, 10),
                    ClientSize = new Size(1100, 780), BackgroundImage = image, BackColor = Theme.Background
                };
                using var overviewPanel = new SoftwareOverviewPanel { Dock = DockStyle.Fill };
                form.Controls.Add(overviewPanel);
                form.Shown += (_, _) =>
                {
                    try
                    {
                        void Check(bool condition, string name)
                        {
                            if (!condition) throw new InvalidOperationException(name);
                            checks++;
                        }
                        T Field<T>(string name) => (T)typeof(SoftwareOverviewPanel).GetField(name, Hidden)!.GetValue(overviewPanel)!;

                        SoftwareLocation? requested = null;
                        int requestCount = 0;
                        overviewPanel.LocationRequested += value => { requested = value; requestCount++; };

                        const string exe = @"X:\DemoApps\DemoEditor\DemoEditor.exe";
                        const string install = @"X:\DemoApps\DemoEditor";
                        const string data = @"X:\DemoData\Editor";
                        var installLocation = new SoftwareLocation(install, "安装位置", SoftwareLocationKind.InstallDirectory,
                            SoftwareLocationStatus.Verified, "安装记录中的位置包含所选程序。", true);
                        var dataLocation = new SoftwareLocation(data, "用户数据", SoftwareLocationKind.UserAdded,
                            SoftwareLocationStatus.UserProvided, "由用户主动补充。", true);
                        var candidate = new SoftwareLocation(@"X:\PotentialCache", "缓存候选", SoftwareLocationKind.Candidate,
                            SoftwareLocationStatus.NeedsConfirmation, "只有线索，未证明归属。", false);
                        var shared = new SoftwareLocation(@"X:\Shared", "共享组件", SoftwareLocationKind.Shared,
                            SoftwareLocationStatus.Shared, "其他软件也引用此位置。", false);
                        var first = new SoftwareOverview("DemoEditor", exe,
                            [installLocation, candidate, shared]);
                        overviewPanel.SetOverview(first);
                        form.PerformLayout(); overviewPanel.PerformLayout(); Application.DoEvents();
                        var grid = Field<WallpaperGrid>("locations");
                        var menu = grid.ContextMenuStrip!;
                        var remove = menu.Items.OfType<ToolStripMenuItem>().Single();
                        SoftwareLocation? removalRequested = null;
                        int removalCount = 0;
                        overviewPanel.RemoveLocationRequested += value => { removalRequested = value; removalCount++; };
                        void Mouse(string method, MouseButtons button, int row) =>
                            typeof(DataGridView).GetMethod(method, Hidden, binder: null,
                                types: [typeof(DataGridViewCellMouseEventArgs)], modifiers: null)!.Invoke(grid,
                                [new DataGridViewCellMouseEventArgs(0, row, 8, 8, new MouseEventArgs(button, 1, 8, 8, 0))]);
                        void OpenMenu() => typeof(ContextMenuStrip).GetMethod("OnOpening", Hidden)!.Invoke(menu, [new CancelEventArgs()]);
                        var enter = Field<ActionButton>("enterLocation");
                        var logical = Field<StatCard>("logicalCard");
                        var allocated = Field<StatCard>("allocatedCard");
                        var included = Field<StatCard>("includedCard");
                        var pending = Field<StatCard>("pendingCard");
                        var evidence = Field<NoHoverLabel>("evidence");
                        Check(included.Value == "1" && pending.Value == "2" && grid.RowCount == 3,
                            "UnscannedOverviewSeparatesIncludedAndUnincluded");
                        Check(logical.Value == "—" && allocated.Value == "—" && logical.Caption == "未扫描" && enter.Enabled,
                            "UnscannedLocationDoesNotInventSizes");
                        Check(overviewPanel.SelectedLocation?.Path == install &&
                            overviewPanel.SelectedLocation.Status == SoftwareLocationStatus.Verified,
                            "VerifiedEntrySelectedWithoutClaimingWholeSoftware");

                        Check(requestCount == 0, "SelectingSoftwareDoesNotStartLocationScan");
                        var tile = Field<List<SoftwareLocationTile>>("tileControls")[0];
                        Check(tile.AccessibleName == "DemoEditor，安装位置，未扫描" &&
                            tile.AccessibleDescription!.Contains(install, StringComparison.Ordinal),
                            "TileNamesItsDirectoryAndKeepsOwnershipAndPathAccessible");
                        typeof(SoftwareLocationTile).GetMethod("OnClick", Hidden)!.Invoke(tile, [EventArgs.Empty]);
                        Check(requestCount == 1 && ReferenceEquals(requested, installLocation),
                            "ClickingIncludedTileRequestsOnlyThatLocation");

                        int addRequests = 0, backRequests = 0, folderRequests = 0, softwareRequests = 0;
                        overviewPanel.AddLocationRequested += () => addRequests++;
                        overviewPanel.BackToFolderRequested += () => backRequests++;
                        overviewPanel.ChooseFolderRequested += () => folderRequests++;
                        overviewPanel.ChooseSoftwareRequested += () => softwareRequests++;
                        enter.PerformClick();
                        Check(requestCount == 2 && ReferenceEquals(requested, installLocation),
                            "EnterUsesOnlySelectedEligibleLocation");
                        Field<ActionButton>("addLocation").PerformClick();
                        Field<ActionButton>("chooseFolder").PerformClick();
                        Field<ActionButton>("chooseSoftware").PerformClick();
                        Check(addRequests == 1 && folderRequests == 1 && softwareRequests == 1,
                            "ExplicitEntryActionsStayIndependent");

                        grid.CurrentCell = grid.Rows[1].Cells[0];
                        Application.DoEvents();
                        Check(overviewPanel.SelectedLocation?.Path == candidate.Path && !enter.Enabled &&
                            logical.Value == "—" && allocated.Value == "—", "CandidateCannotScanOrBorrowPriorSizes");
                        Check(requestCount == 2, "ProgrammaticSelectionDoesNotStartLocationScan");
                        Mouse("OnCellMouseClick", MouseButtons.Left, 1);
                        Check(requestCount == 2, "ClickingUnconfirmedCandidateDoesNotStartScan");
                        enter.PerformClick();
                        Check(requestCount == 2 && evidence.Text.Contains("未纳入") && Field<NoHoverLabel>("evidenceTitle").Text.Contains("待确认"),
                            "CandidateIsInformationalOnly");
                        grid.CurrentCell = grid.Rows[2].Cells[0];
                        Application.DoEvents();
                        Check(overviewPanel.SelectedLocation?.Path == shared.Path && !enter.Enabled,
                            "SharedLocationCannotScan");
                        Mouse("OnCellMouseClick", MouseButtons.Left, 2);
                        Check(requestCount == 2, "ClickingSharedLocationDoesNotStartScan");
                        grid.Focus();
                        typeof(DataGridView).GetMethod("OnKeyDown", Hidden)!.Invoke(grid, [new KeyEventArgs(Keys.Up)]);
                        Application.DoEvents();
                        Check(requestCount == 2, "KeyboardSelectionDoesNotStartLocationScan");
                        Mouse("OnCellMouseClick", MouseButtons.Left, 0);
                        Check(requestCount == 3 && ReferenceEquals(requested, installLocation),
                            "ClickingIncludedListRowRequestsOnlyThatLocation");

                        overviewPanel.HasFolderResult = true;
                        Field<ActionButton>("backToFolder").PerformClick();
                        Check(backRequests == 1 && Field<ActionButton>("backToFolder").Visible,
                            "PriorFolderResultHasReturnAction");
                        overviewPanel.HasFolderResult = false;
                        Check(!Field<ActionButton>("backToFolder").Visible,
                            "NoPriorFolderResultHidesReturnAction");

                        grid.CurrentCell = grid.Rows[0].Cells[0];
                        var root = new DiskEntry(install, true)
                        {
                            Size = 2L * 1024 * 1024,
                            AllocatedSize = 1024 * 1024,
                            FileCount = 8,
                            FolderCount = 2
                        };
                        overviewPanel.SetLocationScanState(install, "扫描中");
                        Check(evidence.Text.Contains("扫描中") && logical.Value == "—", "PendingScanDoesNotPretendComplete");
                        overviewPanel.SetLocationResult(install, new ScanResult(root, TimeSpan.FromMilliseconds(30), 0, []));
                        Check(logical.Value == SizeFormat.Bytes(root.Size) && allocated.Value == SizeFormat.Bytes(root.AllocatedSize),
                            "OneLocationShowsBothIndependentSizeMetrics");
                        Check(logical.Caption.Contains("上次扫描") && !evidence.Text.Contains("扫描中"),
                            "CompletedLocationIsLabelledHistoricalSummary");

                        overviewPanel.SetLocationScanState(install, "已取消");
                        Check(evidence.Text.Contains("已取消") && evidence.Text.Contains("上次结果") &&
                            logical.Value == SizeFormat.Bytes(root.Size), "CancellationKeepsOldNumbersWithoutClaimingNewCompletion");
                        overviewPanel.SetLocationScanState(install, "失败");
                        Check(evidence.Text.Contains("失败") && logical.Caption.Contains("上次扫描"),
                            "FailureKeepsOldNumbersClearlyHistorical");

                        var partial = new DiskEntry(install, true)
                        {
                            Size = 3L * 1024 * 1024,
                            AllocatedSize = 2L * 1024 * 1024,
                            FileCount = 10,
                            UnknownAllocationFiles = 1,
                            Incomplete = true
                        };
                        overviewPanel.SetLocationResult(install, new ScanResult(partial, TimeSpan.FromMilliseconds(40), 2, []));
                        Check(logical.Caption.Contains("部分结果") && allocated.Caption.Contains("占用未知") &&
                            allocated.Value == $"已知 {SizeFormat.Bytes(partial.AllocatedSize)}＋未知", "PartialAndUnknownAllocationRemainExplicit");

                        var expanded = new SoftwareOverview("DemoEditor", exe,
                            [installLocation, dataLocation, candidate, shared]);
                        overviewPanel.SetOverview(expanded);
                        Check(Field<List<SoftwareLocationTile>>("tileControls")[1].AccessibleName == "Editor，用户数据，未扫描",
                            "AddedLocationTileIdentifiesDirectoryInsteadOfOnlyGenericRole");
                        Check(logical.Value == SizeFormat.Bytes(partial.Size) && allocated.Value == $"已知 {SizeFormat.Bytes(partial.AllocatedSize)}＋未知" &&
                            included.Value == "2" && grid.RowCount == 4, "SameExecutableAddedLocationKeepsNumericSummary");
                        grid.CurrentCell = grid.Rows[1].Cells[0];
                        Check(overviewPanel.SelectedLocation?.Path == data && logical.Value == "—" && allocated.Value == "—",
                            "UserAddedPositionStartsUnscanned");

                        overviewPanel.SetRemovableLocations([data.ToLowerInvariant() + "\\", candidate.Path]);
                        grid.CurrentCell = grid.Rows[0].Cells[0];
                        OpenMenu();
                        Check(!remove.Enabled && remove.Text == "移除关联",
                            "AutomaticInstallRootHasNoRemovalPermission");
                        remove.PerformClick();
                        Check(removalCount == 0, "DisabledRootRemovalDoesNotRequestAction");
                        int beforeRightClick = requestCount;
                        Mouse("OnCellMouseDown", MouseButtons.Right, 1);
                        Mouse("OnCellMouseClick", MouseButtons.Right, 1);
                        OpenMenu();
                        Check(overviewPanel.SelectedLocation?.Path == data && requestCount == beforeRightClick && remove.Enabled,
                            "RightClickSelectsUserLocationWithoutScanning");
                        remove.PerformClick();
                        Check(removalCount == 1 && ReferenceEquals(removalRequested, dataLocation) && grid.RowCount == 4,
                            "EligibleUserLocationRequestsOnlyAssociationRemoval");
                        grid.CurrentCell = grid.Rows[2].Cells[0];
                        OpenMenu();
                        Check(remove.Enabled && !enter.Enabled && requestCount == beforeRightClick,
                            "SelectedIneligibleSupplementStillHasMenuRemovalPermission");
                        remove.PerformClick();
                        Check(removalCount == 2 && ReferenceEquals(removalRequested, candidate),
                            "IneligibleUserSupplementCanRequestAssociationRemoval");
                        grid.CurrentCell = grid.Rows[1].Cells[0];
                        overviewPanel.SetDiscoveryBusy(true);
                        OpenMenu();
                        remove.PerformClick();
                        Check(!remove.Enabled && removalCount == 2 && overviewPanel.SelectedLocation?.Path == data,
                            "DiscoveryDisablesRemovalAndKeepsSelection");
                        overviewPanel.SetDiscoveryBusy(false);
                        OpenMenu();
                        Check(remove.Enabled, "DiscoveryCompletionRestoresRemovalPermission");
                        overviewPanel.SetRemovableLocations([]);
                        OpenMenu();
                        Check(!remove.Enabled, "UpdatedPermissionSetRemovesStaleMenuAction");
                        overviewPanel.SetRemovableLocations([data, candidate.Path]);
                        Mouse("OnCellMouseClick", MouseButtons.Left, 1);
                        Check(requestCount == beforeRightClick + 1 && ReferenceEquals(requested, dataLocation),
                            "LeftClickStillRequestsSelectedEligibleLocation");
                        var changed = new SoftwareOverview("AnotherEditor", @"X:\Other\AnotherEditor.exe", [
                            new SoftwareLocation(@"X:\Other", "入口目录", SoftwareLocationKind.EntryDirectory,
                                SoftwareLocationStatus.Verified, "由选中程序定位。", true)]);
                        overviewPanel.SetOverview(changed);
                        Check(logical.Value == "—" && allocated.Value == "—" && included.Caption.Contains("0 处") &&
                            overviewPanel.SelectedLocation?.Path == @"X:\Other", "DifferentExecutableClearsPriorSummary");

                        overviewPanel.ClearOverview();
                        Check(overviewPanel.SelectedLocation == null && grid.RowCount == 0 && !enter.Enabled &&
                            !Field<ActionButton>("addLocation").Enabled && logical.Value == "—", "LeavingSoftwareFlowClearsPrivateModelAndSummary");
                        overviewPanel.SetOverview(expanded);
                        grid.CurrentCell = grid.Rows[1].Cells[0];
                        OpenMenu();
                        Check(!remove.Enabled, "LeavingSoftwareFlowClearsRemovalPermissions");
                        overviewPanel.ClearOverview();

                        var populatedLayout = expanded with
                        {
                            Locations = Enumerable.Range(1, 6).Select(index => new SoftwareLocation(
                                @"X:\LayoutRoots\Position-" + index, "用户补充", SoftwareLocationKind.UserAdded,
                                SoftwareLocationStatus.UserProvided, "合成布局位置", true)).ToArray()
                        };
                        overviewPanel.SetOverview(populatedLayout);
                        overviewPanel.HasFolderResult = true;
                        overviewPanel.EnableReviewEntry(true);
                        overviewPanel.SetReviewState(populatedLayout.Locations[0].Path, false);
                        int requestsBeforeLayout = requestCount;
                        Size large = form.ClientSize;
                        foreach (Size target in new[] { new Size(880, 680), new Size(1100, 780), new Size(880, 680) })
                        {
                            form.ClientSize = target;
                            form.PerformLayout(); overviewPanel.PerformLayout(); Application.DoEvents();
                            var map = Field<WallpaperTable>("tiles");
                            var footer = enter.Parent!;
                            Check(map.Width > 200 && map.Height > 100 && grid.Width > 200 && grid.Height > 100 &&
                                footer.Bottom <= overviewPanel.ClientSize.Height && enter.Right <= footer.ClientSize.Width,
                                "MinimumAndNormalWindowKeepOverviewPanelsInsideBounds");
                            var visibleTiles = Field<List<SoftwareLocationTile>>("tileControls");
                            Check(visibleTiles.Count == 4 && visibleTiles.All(tile =>
                                map.ClientRectangle.Contains(map.RectangleToClient(tile.RectangleToScreen(tile.ClientRectangle)))),
                                "PopulatedSmallLayoutKeepsAllFourLocationTilesInsideCanvas");
                            Control[] commands = [Field<ActionButton>("chooseFolder"), Field<ActionButton>("chooseSoftware"),
                                Field<ActionButton>("addLocation"), Field<ActionButton>("backToFolder"),
                                overviewPanel.BackgroundSettings, overviewPanel.Diagnostics, enter,
                                Field<ActionButton>("reviewLocation")];
                            Check(commands.All(command => command.Visible && command.Width > 0 && command.Height > 0 &&
                                overviewPanel.ClientRectangle.Contains(overviewPanel.RectangleToClient(command.RectangleToScreen(command.ClientRectangle)))),
                                "PopulatedSmallLayoutKeepsToolbarAndBothFooterActionsVisible");
                            grid.CurrentCell = grid.Rows[5].Cells[0];
                            // Resizing can leave the same current row partly visible;
                            // explicitly scroll as a user would instead of expecting
                            // a repeated CurrentCell assignment to move the viewport.
                            grid.FirstDisplayedScrollingRowIndex = 5;
                            Application.DoEvents();
                            Rectangle lastRow = grid.GetRowDisplayRectangle(5, true);
                            Check(lastRow.Height == grid.Rows[5].Height && lastRow.Bottom <= grid.ClientSize.Height &&
                                overviewPanel.SelectedLocation?.Path == populatedLayout.Locations[5].Path && requestCount == requestsBeforeLayout,
                                $"SmallLayoutCanSelectAndFullyDisplayLastLocationWithoutScanning: row={lastRow.Y}/{lastRow.Height}; expected={grid.Rows[5].Height}; viewport={grid.ClientSize.Height}; first={grid.FirstDisplayedScrollingRowIndex}; selected={overviewPanel.SelectedLocation?.Path == populatedLayout.Locations[5].Path}; no_scan={requestCount == requestsBeforeLayout}");
                        }
                        var renderLocation = installLocation with { Path = @"X:\DemoApps\Short" };
                        overviewPanel.SetOverview(new SoftwareOverview("DemoEditor", exe, [renderLocation]));
                        form.PerformLayout(); overviewPanel.PerformLayout(); Application.DoEvents();
                        using var shortFrame = new Bitmap(grid.Width, grid.Height);
                        grid.DrawToBitmap(shortFrame, grid.ClientRectangle);
                        var longLocation = renderLocation with
                        {
                            Path = @"X:\DemoApps\" + string.Join("\\", Enumerable.Repeat("目录&long-name", 12))
                        };
                        overviewPanel.SetOverview(new SoftwareOverview("DemoEditor", exe, [longLocation]));
                        form.PerformLayout(); overviewPanel.PerformLayout(); Application.DoEvents();
                        using var longFrame = new Bitmap(grid.Width, grid.Height);
                        grid.DrawToBitmap(longFrame, grid.ClientRectangle);
                        Rectangle nameCell = grid.GetCellDisplayRectangle(0, 0, true);
                        int metadataLeft = grid.GetColumnDisplayRectangle(1, true).Left;
                        int changedName = 0, changedMetadata = 0;
                        for (int y = Math.Max(0, nameCell.Top + 2); y < Math.Min(grid.Height, nameCell.Bottom - 2); y++)
                            for (int x = 2; x < grid.Width - 2; x++)
                                if (shortFrame.GetPixel(x, y) != longFrame.GetPixel(x, y))
                                {
                                    if (x < metadataLeft - 2) changedName++;
                                    else if (x > metadataLeft + 2) changedMetadata++;
                                }
                        Check(changedName > 0 && changedMetadata == 0,
                            "LongUnicodePathChangesOnlyNameCellAndCannotCoverSizeOrOwnership");
                        Check(grid.Rows[0].Cells[0].Value!.ToString()!.Contains(longLocation.Path) &&
                            ReferenceEquals(grid.Rows[0].Tag, longLocation),
                            "ClippedPathRetainsCompleteAccessibleValueAndExactLocationIdentity");
                        overviewPanel.Dispose();
                        Check(menu.IsDisposed, "OverviewDisposesItsOwnedLocationMenu");
                    }
                    catch (Exception error) { failure = error.Message; }
                    finally { form.Close(); }
                };
                Application.Run(form);
            }
            catch (Exception error) { failure = error.Message; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(40)))
        {
            Console.Error.WriteLine("FAIL software overview UI: timed out");
            return 1;
        }
        if (failure != null)
        {
            Console.Error.WriteLine($"FAIL software overview UI: {failure}; checks={checks}; dpi96={dpi96}");
            return 1;
        }
        Console.WriteLine($"PASS software overview UI: checks={checks}; dpi96={dpi96}; synthetic=True");
        return 0;
    }
}
