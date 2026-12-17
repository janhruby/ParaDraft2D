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

        vm.CloseTabCommand.Execute(vm.ActiveTab);
        vm.Tabs.Count.ShouldBe(1);
        vm.ActiveTab.ShouldBeSameAs(starter);
    }

    [Fact]
    public void ParametersLayersConstraintsSheetsAnnotations_FullCrudWorks()
    {
        var vm = new MainWindowViewModel();
        vm.NewTabCommand.Execute(null);

        // Parameter Add / Update / Delete
        vm.NewParamName = "len";
        vm.NewParamExpression = "60 mm";
        vm.AddParameterCommand.Execute(null);
        ParameterItemViewModel param = vm.Parameters.Single(p => p.Name == "len");
        param.EvaluatedMm.ShouldBe(60.0, 1e-6);

        param.Expression = "75 mm";
        param.Comment = "Updated";
        vm.UpdateParameterCommand.Execute(param);
        vm.Parameters.Single(p => p.Name == "len").EvaluatedMm.ShouldBe(75.0, 1e-6);

        vm.DeleteParameterCommand.Execute(param);
        vm.Parameters.ShouldBeEmpty();

        // Layer Add / Update / Delete
        int initialLayers = vm.Layers.Count;
        vm.AddLayerCommand.Execute(null);
        vm.Layers.Count.ShouldBe(initialLayers + 1);
        LayerItemViewModel addedLayer = vm.Layers[^1];
        addedLayer.Name = "Cut";
        addedLayer.IsCamExportable = false;
        vm.UpdateLayerCommand.Execute(addedLayer);
        vm.CurrentDocument.Layers.Last().Name.ShouldBe("Cut");
        vm.DeleteLayerCommand.Execute(addedLayer);
        vm.Layers.Count.ShouldBe(initialLayers);

        // Draw a rectangle via entities, constrain, format dimension, hatch, sheet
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
        vm.DimensionExpression = "55 mm";
        vm.ApplyConstraintCommand.Execute("Distance");
        vm.ActiveConstraints.Count.ShouldBe(1);

        vm.SelectedConstraint = vm.ActiveConstraints[0];
        vm.HasSelectedDimensionalConstraint.ShouldBeTrue();
        vm.DimPrefix = "L=";
        vm.DimToleranceMode = ToleranceMode.Symmetric;
        vm.DimUpperTolMm = 0.05;
        vm.ApplyDimensionFormatCommand.Execute(null);
        vm.CurrentDocument.Constraints[0].Format.Prefix.ShouldBe("L=");

        // Hatch
        vm.ActiveTab.SelectedEntityIds.Clear();
        vm.AddHatchCommand.Execute(null);
        vm.Annotations.Count.ShouldBe(1);

        // Paper Sheet & TitleBlock
        vm.AddSheetCommand.Execute(null);
        vm.Sheets.Count.ShouldBe(1);
        vm.SelectedSheet = vm.Sheets[0];
        vm.TbPartNumber = "PD-101";
        vm.ApplySheetEditsCommand.Execute(null);
        vm.CurrentDocument.Sheets[0].TitleBlock.PartNumber.ShouldBe("PD-101");
    }

    [Fact]
    public void SaveOpenAndHudSync_WorkWithoutErrors()
    {
        var vm = new MainWindowViewModel();
        string tempDir = Path.Combine(Path.GetTempPath(), $"paradraft_app_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string p2dPath = Path.Combine(tempDir, "sample.p2d");
            vm.SaveActiveTabToPath(p2dPath);
            File.Exists(p2dPath).ShouldBeTrue();
            vm.ActiveTab.IsDirty.ShouldBeFalse();

            vm.OpenDocumentFromPath(p2dPath);
            vm.Tabs.Count.ShouldBe(2);
            vm.CurrentDocument.Parameters.Count.ShouldBe(2);

            string svgPath = Path.Combine(tempDir, "cam.svg");
            vm.ExportToPath("svg", svgPath, IO.ExportPreset.CamOnly);
            File.Exists(svgPath).ShouldBeTrue();

            vm.ImportSvgFromPath(svgPath);
            vm.Tabs.Count.ShouldBe(3);

            // Switch back to starter bracket tab (which defines plate_w) and verify LineTool HUD sync
            vm.SelectTabCommand.Execute(vm.Tabs[0]);
            vm.ActiveToolId = "line";
            vm.ActiveTab.Tools.OnPointerDown(new ToolPointerEvent(Vec2.Zero, Vec2.Zero, ToolMouseButton.Left, ToolModifiers.None));
            vm.SyncHudFromActiveTab();
            vm.IsHudVisible.ShouldBeTrue();
            vm.HudFields.Count.ShouldBe(2);
            vm.CommitHudFieldText(0, "plate_w / 2");
            vm.ActiveTab.ToolContext.Hud.Fields[0].HasError.ShouldBeFalse();
            int countBefore = vm.CurrentDocument.Constraints.Count;
            vm.CommitHudEnterCommand.Execute(null);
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
}
