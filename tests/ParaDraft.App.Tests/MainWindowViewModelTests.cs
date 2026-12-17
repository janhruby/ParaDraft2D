using ParaDraft.App.ViewModels;
using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Rendering;
using ParaDraft.Solver;
using Shouldly;
using SkiaSharp;
using Xunit;

namespace ParaDraft.App.Tests;

public class MainWindowViewModelTests
{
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
        vm.Parameters.ShouldNotBeEmpty();
        vm.Layers.ShouldNotBeEmpty();
        vm.ActiveConstraints.ShouldNotBeEmpty();
        vm.FilteredPaletteEntries.ShouldNotBeEmpty();

        DocumentTabViewModel starter = vm.ActiveTab;
        vm.NewTabCommand.Execute(null);

        vm.Tabs.Count.ShouldBe(2);
        vm.ActiveTab.ShouldNotBeSameAs(starter);
        vm.ActiveTab.ToolContext.ShouldNotBeNull();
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
}
