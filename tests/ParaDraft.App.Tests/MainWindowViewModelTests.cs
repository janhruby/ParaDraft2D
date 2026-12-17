using ParaDraft.App.ViewModels;
using ParaDraft.Core;
using ParaDraft.Document;
using Shouldly;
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
}
