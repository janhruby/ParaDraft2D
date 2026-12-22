using ParaDraft.Document;
using ParaDraft.Rendering;
using ParaDraft.Solver;

namespace ParaDraft.App.ViewModels;

internal static class WorkspaceRenderStateMapper
{
    internal static RenderOptions BuildRenderOptions(
        DocumentTabViewModel activeTab,
        CadDocument currentDocument,
        bool isCamView,
        bool printLineweights,
        bool showGrid,
        bool showConstraintBadges)
    {
        var highlighted = new HashSet<Guid>(activeTab.HighlightedEntityIds);
        if (activeTab.SelectedConstraintIds.Count > 0)
        {
            foreach (ConstraintDefinition c in currentDocument.Constraints)
            {
                if (activeTab.SelectedConstraintIds.Contains(c.Id))
                {
                    foreach (Guid eid in c.EntityIds)
                    {
                        highlighted.Add(eid);
                    }
                }
            }
        }

        return new RenderOptions
        {
            Theme = RenderTheme.Dark,
            IsCamView = isCamView,
            PrintLineweights = printLineweights,
            ShowGrid = showGrid,
            ShowConstraintBadges = !isCamView && showConstraintBadges,
            ShowPoints = !isCamView,
            SelectedEntityIds = new HashSet<Guid>(activeTab.SelectedEntityIds),
            HoveredEntityId = activeTab.ToolContext.HoveredEntityId,
            HighlightedEntityIds = highlighted,
            SelectedConstraintIds = new HashSet<Guid>(activeTab.SelectedConstraintIds),
            HoveredConstraintId = activeTab.ToolContext.HoveredConstraintId
        };
    }

    internal static (string Text, string Color) FormatDofBadge(SolveResult? solveResult)
    {
        if (solveResult is null)
        {
            return ("DOF: --", "#94A3B8");
        }

        return solveResult.Status switch
        {
            SolveStatus.FullyConstrained => ("DOF: Fully Constrained (0) ✓", "#22C55E"),
            SolveStatus.UnderConstrained => ($"DOF: Under Constrained ({solveResult.DegreesOfFreedom})", "#60A5FA"),
            SolveStatus.OverConstrainedRedundant => ($"Redundant ({solveResult.RedundantConstraintIds.Count}) | DOF: {solveResult.DegreesOfFreedom}", "#F59E0B"),
            SolveStatus.Conflicting => ($"Conflicting ({solveResult.ConflictingConstraintIds.Count})", "#EF4444"),
            _ => ($"{solveResult.Status} ({solveResult.DegreesOfFreedom})", "#F59E0B")
        };
    }
}
