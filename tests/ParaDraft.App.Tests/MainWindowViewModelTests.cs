using Avalonia.Controls;
using Avalonia.Input;
using CommunityToolkit.Mvvm.Input;
using ParaDraft.App.Controls;
using ParaDraft.App.Services;
using ParaDraft.App.ViewModels;
using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Rendering;
using ParaDraft.Solver;
using ParaDraft.Tools;
using Shouldly;
using SkiaSharp;
using Xunit;

namespace ParaDraft.App.Tests;

public class MainWindowViewModelTests
{
    private sealed class StubAppUpdateService(
        AppUpdateCheckResult checkResult,
        bool isInstalled = false,
        string currentVersion = "0.1.0") : IAppUpdateService
    {
        public string CurrentVersion { get; } = currentVersion;
        public bool IsInstalled { get; } = isInstalled;
        public string RepositoryUrl => "https://github.com/janhruby/ParaDraft2D";
        public int DownloadCallCount { get; private set; }

        public Task<AppUpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(checkResult);

        public Task DownloadAndApplyUpdateAsync(Action<int>? progress = null, CancellationToken cancellationToken = default)
        {
            DownloadCallCount++;
            progress?.Invoke(100);
            return Task.CompletedTask;
        }
    }

    private sealed class StubFileDialogService(string? openPath, string? savePath) : IFileDialogService
    {
        public Task<string?> OpenFileAsync(string title, string filterName, IReadOnlyList<string> patterns) =>
            Task.FromResult(openPath);

        public Task<string?> SaveFileAsync(
            string title,
            string suggestedFileName,
            string defaultExtension,
            string filterName,
            IReadOnlyList<string> patterns) =>
            Task.FromResult(savePath);
    }

    [Fact]
    public void DocumentTabViewModel_InitializesToolContextAndSyncsChanges()
    {
        var doc = CadDocument.CreateDefault("TestTab");

        var tab = new DocumentTabViewModel(doc);

        tab.Title.ShouldBe("TestTab");
        tab.ToolContext.ShouldNotBeNull();
        tab.Tools.ShouldNotBeNull();
        tab.ActiveLayerId.ShouldBe(doc.Layers[0].Id);
        tab.ToolContext.ActiveLayerId.ShouldBe(doc.Layers[0].Id);
        tab.ToolContext.Camera.ShouldBe(tab.Camera);

        var nextLayerId = Guid.NewGuid();
        tab.ActiveLayerId = nextLayerId;
        tab.ToolContext.ActiveLayerId.ShouldBe(nextLayerId);

        var nextCamera = new CameraState(12.5, -4.0, 8.0);
        tab.Camera = nextCamera;
        tab.ToolContext.Camera.ShouldBe(nextCamera);
    }

    [Fact]
    public void MainWindowViewModel_InitializesStarterTabAndNewTabCommand()
    {
        var vm = new MainWindowViewModel();

        vm.ActiveTab.ShouldNotBeNull();
        vm.Tabs.Count.ShouldBe(1);
        vm.LayersPanel.Layers.Count.ShouldBe(1);
        vm.ParametersPanel.Parameters.ShouldBeEmpty();
        vm.ConstraintsInspector.ActiveConstraints.ShouldBeEmpty();
        vm.CurrentDocument.Entities.Count.ShouldBe(1);

        DocumentTabViewModel starter = vm.ActiveTab;
        starter.IsActive.ShouldBeTrue();
        vm.NewTabCommand.Execute(null);

        vm.Tabs.Count.ShouldBe(2);
        vm.ActiveTab.ShouldNotBeSameAs(starter);
        vm.ActiveTab.IsActive.ShouldBeTrue();
        starter.IsActive.ShouldBeFalse();
        vm.ActiveTab.ToolContext.ShouldNotBeNull();

        vm.CloseTabCommand.Execute(vm.ActiveTab);
        vm.Tabs.Count.ShouldBe(1);
        vm.ActiveTab.ShouldBeSameAs(starter);
        starter.IsActive.ShouldBeTrue();
    }

    [Fact]
    public void ParametersLayersConstraintsAnnotations_FullCrudWorks()
    {
        var vm = new MainWindowViewModel();
        vm.NewTabCommand.Execute(null);

        // Parameter Add / Update / Delete
        vm.ParametersPanel.NewParamName = "len";
        vm.ParametersPanel.NewParamExpression = "60 mm";
        vm.ParametersPanel.AddParameterCommand.Execute(null);
        ParameterItemViewModel param = vm.ParametersPanel.Parameters.Single(p => p.Name == "len");
        param.EvaluatedMm.ShouldBe(60.0, 1e-6);

        param.Expression = "75 mm";
        param.Comment = "Updated";
        vm.ParametersPanel.UpdateParameterCommand.Execute(param);
        vm.ParametersPanel.Parameters.Single(p => p.Name == "len").EvaluatedMm.ShouldBe(75.0, 1e-6);

        vm.ParametersPanel.DeleteParameterCommand.Execute(param);
        vm.ParametersPanel.Parameters.ShouldBeEmpty();

        // Layer Add / Update / Delete
        int initialLayers = vm.LayersPanel.Layers.Count;
        vm.LayersPanel.AddLayerCommand.Execute(null);
        vm.LayersPanel.Layers.Count.ShouldBe(initialLayers + 1);
        LayerItemViewModel addedLayer = vm.LayersPanel.Layers[^1];
        addedLayer.Name = "Cut";
        addedLayer.IsCamExportable = false;
        vm.LayersPanel.UpdateLayerCommand.Execute(addedLayer);
        vm.CurrentDocument.Layers.Last().Name.ShouldBe("Cut");
        vm.LayersPanel.DeleteLayerCommand.Execute(addedLayer);
        vm.LayersPanel.Layers.Count.ShouldBe(initialLayers);

        // Draw rectangle, constrain, format dimension, hatch
        Guid layerId = vm.ActiveTab.ActiveLayerId;
        var p0 = new PointEntity { LayerId = layerId, X = 0, Y = 0 };
        var p1 = new PointEntity { LayerId = layerId, X = 40, Y = 0 };
        var p2 = new PointEntity { LayerId = layerId, X = 40, Y = 20 };
        var p3 = new PointEntity { LayerId = layerId, X = 0, Y = 20 };
        var l0 = new LineEntity { LayerId = layerId, StartPointId = p0.Id, EndPointId = p1.Id };
        var l1 = new LineEntity { LayerId = layerId, StartPointId = p1.Id, EndPointId = p2.Id };
        var l2 = new LineEntity { LayerId = layerId, StartPointId = p2.Id, EndPointId = p3.Id };
        var l3 = new LineEntity { LayerId = layerId, StartPointId = p3.Id, EndPointId = p0.Id };
        vm.ActiveTab.Session.History.Execute(new AddEntitiesCommand([p0, p1, p2, p3, l0, l1, l2, l3]));

        vm.ActiveTab.SelectedEntityIds.Clear();
        vm.ActiveTab.SelectedEntityIds.Add(l0.Id);
        vm.ToolHud.DimensionExpression = "55 mm";
        vm.ConstraintsInspector.ApplyConstraintCommand.Execute("Distance");
        vm.ConstraintsInspector.ActiveConstraints.Count.ShouldBe(1);

        vm.ConstraintsInspector.SelectedConstraint = vm.ConstraintsInspector.ActiveConstraints[0];
        vm.ConstraintsInspector.HasSelectedDimensionalConstraint.ShouldBeTrue();
        vm.ConstraintsInspector.DimPrefix = "L=";
        vm.ConstraintsInspector.DimToleranceMode = ToleranceMode.Symmetric;
        vm.ConstraintsInspector.DimUpperTolMm = 0.05;
        vm.ConstraintsInspector.ApplyDimensionFormatCommand.Execute(null);
        vm.CurrentDocument.Constraints[0].Format.Prefix.ShouldBe("L=");

        // Hatch
        vm.ActiveTab.SelectedEntityIds.Clear();
        vm.AnnotationsInspector.AddHatchCommand.Execute(null);
        vm.AnnotationsInspector.Annotations.Count.ShouldBe(1);
    }

    [Fact]
    public async Task MvvmFileDialogService_AndHudSync_WorkWithoutUiCodeBehind()
    {
        var vm = new MainWindowViewModel();
        string tempDir = Path.Combine(Path.GetTempPath(), $"paradraft_mvvm_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string p2dPath = Path.Combine(tempDir, "sample.p2d");
            string svgPath = Path.Combine(tempDir, "cam.svg");

            vm.ParametersPanel.NewParamName = "plate_w";
            vm.ParametersPanel.NewParamExpression = "80 mm";
            vm.ParametersPanel.AddParameterCommand.Execute(null);

            vm.AttachServices(new StubFileDialogService(p2dPath, p2dPath), null);
            await vm.SaveAsCommand.ExecuteAsync(null);
            File.Exists(p2dPath).ShouldBeTrue();
            vm.ActiveTab.IsDirty.ShouldBeFalse();

            await vm.OpenCommand.ExecuteAsync(null);
            vm.Tabs.Count.ShouldBe(2);
            vm.CurrentDocument.Parameters.Count.ShouldBe(1);

            vm.AttachServices(new StubFileDialogService(svgPath, svgPath), null);
            await vm.ExportCommand.ExecuteAsync("svg|cam");
            File.Exists(svgPath).ShouldBeTrue();

            await vm.ImportSvgCommand.ExecuteAsync(null);
            vm.Tabs.Count.ShouldBe(3);

            // HUD sync test on starter bracket tab
            vm.SelectTabCommand.Execute(vm.Tabs[0]);
            vm.ActiveToolId = "line";
            vm.ActiveTab.Tools.OnPointerDown(new ToolPointerEvent(Vec2.Zero, Vec2.Zero, ToolMouseButton.Left, ToolModifiers.None));
            vm.ToolHud.SyncHudFromActiveTab();
            vm.ToolHud.IsHudVisible.ShouldBeTrue();
            vm.ToolHud.HudFields.Count.ShouldBe(2);
            vm.ToolHud.CommitHudFieldText(0, "plate_w / 2");
            vm.ActiveTab.ToolContext.Hud.Fields[0].HasError.ShouldBeFalse();
            int countBefore = vm.CurrentDocument.Constraints.Count;
            vm.ToolHud.CommitHudEnterCommand.Execute(null);
            vm.CurrentDocument.Constraints.Count.ShouldBeGreaterThan(countBefore);
            vm.CurrentDocument.Constraints.Any(c => c.Expression == "plate_w / 2").ShouldBeTrue();
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task RenderWithToolOverlay_OnBackgroundThread_DoesNotThrow()
    {
        var vm = new MainWindowViewModel();
        CadDocument doc = vm.CurrentDocument;
        SolveResult? solveResult = vm.CurrentSolveResult;
        CameraState camera = vm.ActiveTab.Camera;
        RenderOptions options = vm.CurrentRenderOptions;
        Action<IRenderOverlay> overlay = vm.ActiveTab.Tools.RenderOverlay;

        await Task.Run(() =>
        {
            using SKSurface surface = SKSurface.Create(new SKImageInfo(800, 600));
            SkiaViewportRenderer.Render(
                surface.Canvas,
                800f,
                600f,
                doc,
                solveResult,
                camera,
                options,
                overlay);
        });
    }

    [Fact]
    public void BidirectionalConstraintSelection_AndSteppedEscape_WorkEndToEnd()
    {
        var vm = new MainWindowViewModel();
        Guid layerId = vm.ActiveTab.ActiveLayerId;

        var p0 = new PointEntity { LayerId = layerId, X = 0, Y = 0 };
        var p1 = new PointEntity { LayerId = layerId, X = 60, Y = 0 };
        var line = new LineEntity { LayerId = layerId, StartPointId = p0.Id, EndPointId = p1.Id };
        vm.ActiveTab.Session.History.Execute(new AddEntitiesCommand([p0, p1, line]));

        vm.ActiveTab.SelectedEntityIds.Add(line.Id);
        vm.ToolHud.DimensionExpression = "60 mm";
        vm.ConstraintsInspector.ApplyConstraintCommand.Execute("Distance");
        ConstraintItemViewModel dimItem = vm.ConstraintsInspector.ActiveConstraints.Single();

        // List -> Drawing highlight sync
        vm.ConstraintsInspector.SelectedConstraint = dimItem;
        vm.ActiveTab.SelectedConstraintIds.ShouldContain(dimItem.Id);
        vm.CurrentRenderOptions.SelectedConstraintIds.ShouldContain(dimItem.Id);
        vm.CurrentRenderOptions.HighlightedEntityIds.ShouldContain(p0.Id);
        vm.CurrentRenderOptions.HighlightedEntityIds.ShouldContain(p1.Id);

        // Stepped Esc #1 clears constraint selection on SelectTool
        vm.HandleEscapeCommand.Execute(null);
        vm.ActiveTab.SelectedConstraintIds.ShouldBeEmpty();
        vm.ConstraintsInspector.SelectedConstraint.ShouldBeNull();

        // Drawing click -> Inspector list sync
        DimensionVisualLayout dimLayout = ConstraintVisualLayout
            .ComputeDimensionLayouts(
                vm.CurrentDocument,
                vm.CurrentSolveResult,
                vm.ActiveTab.Camera,
                vm.ActiveTab.ToolContext.ViewportWidth,
                vm.ActiveTab.ToolContext.ViewportHeight)
            .Single(d => d.Constraint.Id == dimItem.Id);
        var clickScreen = new Vec2(dimLayout.LabelLeft + dimLayout.LabelWidth * 0.5, dimLayout.LabelTop + dimLayout.LabelHeight * 0.5);
        vm.ActiveTab.Tools.OnPointerDown(new ToolPointerEvent(clickScreen, Vec2.Zero, ToolMouseButton.Left, ToolModifiers.None));
        vm.RefreshFromActiveTab();
        vm.ConstraintsInspector.SelectedConstraint?.Id.ShouldBe(dimItem.Id);

        // Stepped Esc on LineTool: QuickMenu -> Cancel Line Segment -> Exit to Select
        vm.SelectToolCommand.Execute("line");
        vm.ActiveTab.Tools.OnPointerDown(new ToolPointerEvent(Vec2.Zero, Vec2.Zero, ToolMouseButton.Left, ToolModifiers.Control));
        vm.ToggleQuickMenuCommand.Execute(null);
        vm.IsQuickMenuOpen.ShouldBeTrue();

        vm.HandleEscapeCommand.Execute(null);
        vm.IsQuickMenuOpen.ShouldBeFalse();
        vm.ActiveToolId.ShouldBe("line");

        vm.HandleEscapeCommand.Execute(null);
        vm.ActiveTab.ToolContext.Hud.IsActive.ShouldBeFalse();
        vm.ActiveToolId.ShouldBe("line");

        vm.HandleEscapeCommand.Execute(null);
        vm.ActiveToolId.ShouldBe("select");
    }

    [Fact]
    public async Task AppUpdateViewModel_CheckBackgroundAndApplyWorkWithStubService()
    {
        var vm = new MainWindowViewModel();
        var stubAvailable = new StubAppUpdateService(
            new AppUpdateCheckResult(AppUpdateStatus.UpdateAvailable, "0.2.0", ReleaseUrl: "https://github.com/janhruby/ParaDraft2D/releases/tag/v0.2.0"),
            isInstalled: true,
            currentVersion: "0.1.0");

        vm.AttachServices(NullFileDialogService.Instance, null, stubAvailable);
        vm.Updates.VersionDisplay.ShouldBe("ParaDraft2D v0.1.0");

        // Startup background check shows banner when enabled
        vm.Updates.CheckForUpdatesOnStartup = true;
        await vm.Updates.CheckForUpdatesInBackgroundAsync();
        vm.Updates.IsUpdateBannerVisible.ShouldBeTrue();
        vm.Updates.UpdateBannerMessage.ShouldContain("0.2.0");
        vm.Updates.UpdateBannerActionText.ShouldBe("Update & Restart");

        // Apply banner downloads and installs when Velopack-installed
        await vm.Updates.ApplyBannerUpdateCommand.ExecuteAsync(null);
        stubAvailable.DownloadCallCount.ShouldBe(1);

        vm.Updates.DismissUpdateBannerCommand.Execute(null);
        vm.Updates.IsUpdateBannerVisible.ShouldBeFalse();

        // Explicit check when up to date
        var stubUpToDate = new StubAppUpdateService(new AppUpdateCheckResult(AppUpdateStatus.UpToDate));
        vm.AttachServices(NullFileDialogService.Instance, null, stubUpToDate);
        await vm.Updates.CheckForUpdatesCommand.ExecuteAsync(null);
        vm.StatusMessage.ShouldContain("up to date");
    }

    private sealed class InMemorySettingsStore(AppSettings initial) : IAppSettingsStore
    {
        private readonly AppSettings _initial = initial;
        public int SaveCount { get; private set; }
        public AppSettings LastSaved { get; private set; } = initial;
        public AppSettings Load() => _initial;
        public void Save(AppSettings settings)
        {
            SaveCount++;
            LastSaved = settings;
        }
    }

    [Fact]
    public void MainWindowViewModel_PersistsSettingsThroughInjectedStore()
    {
        var store = new InMemorySettingsStore(new AppSettings { PrintLineweights = false, CheckForUpdatesOnStartup = true });
        var vm = new MainWindowViewModel(settingsStore: store);

        vm.PrintLineweights = true;
        store.SaveCount.ShouldBe(1);
        store.LastSaved.PrintLineweights.ShouldBeTrue();

        vm.Updates.CheckForUpdatesOnStartup = false;
        store.SaveCount.ShouldBe(2);
        store.LastSaved.CheckForUpdatesOnStartup.ShouldBeFalse();
    }

    private sealed class StubViewportController : IViewportController
    {
        public int InvalidateCount { get; private set; }
        public int FocusCount { get; private set; }
        public void InvalidateViewport() => InvalidateCount++;
        public void FocusViewport() => FocusCount++;
        public void ZoomToFit() { }
        public void ZoomToEntities(IEnumerable<Guid> entityIds) { }
    }

    [Fact]
    public void TextBoxCommitBehavior_EnterExecutesCommandAndRespectsGuards()
    {
        object? receivedParam = null;
        int callCount = 0;
        var command = new RelayCommand<object?>(param =>
        {
            callCount++;
            receivedParam = param;
        });

        var textBox = new TextBox();
        TextBoxCommitBehavior.SetEnterCommand(textBox, command);
        TextBoxCommitBehavior.SetEnterCommandParameter(textBox, "dim_1");

        // Enter executes command and marks event handled
        var enterArgs = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, KeyModifiers = KeyModifiers.None };
        textBox.RaiseEvent(enterArgs);
        callCount.ShouldBe(1);
        receivedParam.ShouldBe("dim_1");
        enterArgs.Handled.ShouldBeTrue();

        // Return also executes command
        var returnArgs = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Return, KeyModifiers = KeyModifiers.None };
        textBox.RaiseEvent(returnArgs);
        callCount.ShouldBe(2);
        returnArgs.Handled.ShouldBeTrue();

        // Shift+Enter does not trigger
        var shiftEnterArgs = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, KeyModifiers = KeyModifiers.Shift };
        textBox.RaiseEvent(shiftEnterArgs);
        callCount.ShouldBe(2);

        // Non-Enter key does not trigger
        var tabArgs = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Tab, KeyModifiers = KeyModifiers.None };
        textBox.RaiseEvent(tabArgs);
        callCount.ShouldBe(2);

        // ReadOnly guard
        textBox.IsReadOnly = true;
        textBox.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, KeyModifiers = KeyModifiers.None });
        callCount.ShouldBe(2);
        textBox.IsReadOnly = false;

        // AcceptsReturn guard
        textBox.AcceptsReturn = true;
        textBox.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, KeyModifiers = KeyModifiers.None });
        callCount.ShouldBe(2);
    }

    [Fact]
    public void ToolHudViewModel_CommitToolOption_SyncsOptionsAndFocusesViewport()
    {
        var vm = new MainWindowViewModel();
        var viewport = new StubViewportController();
        vm.AttachServices(NullFileDialogService.Instance, viewport);

        vm.ToolHud.FilletRadiusExpr = "12 mm";
        vm.ToolHud.PolygonSides = 8;
        vm.ToolHud.CommitToolOptionCommand.Execute(null);

        vm.ActiveTab.ToolContext.Options.FilletRadiusExpr.ShouldBe("12 mm");
        vm.ActiveTab.ToolContext.Options.PolygonSides.ShouldBe(8);
        viewport.InvalidateCount.ShouldBe(1);
        viewport.FocusCount.ShouldBe(1);
    }
}
