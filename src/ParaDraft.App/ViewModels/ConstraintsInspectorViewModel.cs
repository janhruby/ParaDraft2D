using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Expressions;
using ParaDraft.Solver;
using ParaDraft.Tools;
using ParaDraft.Tools.Modify;

namespace ParaDraft.App.ViewModels;

public sealed partial class ConstraintsInspectorViewModel : ObservableObject, IWorkspacePanel
{
    private readonly IDocumentWorkspaceHost _host;
    private readonly IViewportNotificationHost _viewportHost;
    private readonly ToolHudViewModel _toolHud;
    private bool _isRefreshing;

    internal ConstraintsInspectorViewModel(
        IDocumentWorkspaceHost host,
        IViewportNotificationHost viewportHost,
        ToolHudViewModel toolHud)
    {
        _host = host;
        _viewportHost = viewportHost;
        _toolHud = toolHud;
    }

    public ObservableCollection<ConstraintItemViewModel> ActiveConstraints { get; } = [];
    public IReadOnlyList<ToleranceMode> AllToleranceModes { get; } = Enum.GetValues<ToleranceMode>();
    public IReadOnlyList<string> DimensionUnitOverrideChoices { get; } = ["Inherit", "mm", "cm", "m", "in", "ft"];

    [ObservableProperty] private ConstraintItemViewModel? _selectedConstraint;
    [ObservableProperty] private bool _hasSelectedDimensionalConstraint;
    [ObservableProperty] private string _dimExpression = string.Empty;
    [ObservableProperty] private bool _dimIsDriving = true;
    [ObservableProperty] private string _dimUnitOverride = "Inherit";
    [ObservableProperty] private int _dimDecimalPlaces = 2;
    [ObservableProperty] private bool _dimSuppressTrailingZeros;
    [ObservableProperty] private string _dimPrefix = string.Empty;
    [ObservableProperty] private string _dimSuffix = string.Empty;
    [ObservableProperty] private ToleranceMode _dimToleranceMode = ToleranceMode.None;
    [ObservableProperty] private double _dimUpperTolMm;
    [ObservableProperty] private double _dimLowerTolMm;
    [ObservableProperty] private bool _dimShowExpressionName;

    partial void OnSelectedConstraintChanged(ConstraintItemViewModel? value)
    {
        LoadSelectedConstraint();
        if (_isRefreshing || _host.ActiveTab is null) return;

        _host.ActiveTab.SelectedConstraintIds.Clear();
        if (value is not null)
        {
            _host.ActiveTab.SelectedConstraintIds.Add(value.Id);
        }

        _viewportHost.UpdateRenderOptions();
        _viewportHost.InvalidateViewport();
    }

    public void Refresh()
    {
        _isRefreshing = true;
        try
        {
            CadDocument doc = _host.CurrentDocument;
            SolveResult? res = _host.ActiveTab.Session.LastSolveResult;
            Guid? activeSelectedId = _host.ActiveTab.SelectedConstraintIds.Count > 0
                ? _host.ActiveTab.SelectedConstraintIds.First()
                : null;

            var conflictIds = res?.ConflictingConstraintIds.ToHashSet() ?? [];
            var redundantIds = res?.RedundantConstraintIds.ToHashSet() ?? [];
            ActiveConstraints.Clear();
            foreach (ConstraintDefinition c in doc.Constraints)
            {
                string formatted = c.IsDimensional
                    ? DimensionFormatter.Format(c, doc, res)
                    : c.Kind.ToString();
                string summary = c.IsDimensional
                    ? $"{c.Kind}: {formatted}{(c.IsDriving ? "" : " (Ref)")}"
                    : $"{c.Kind} ({c.EntityIds.Count})";

                ActiveConstraints.Add(new ConstraintItemViewModel
                {
                    Id = c.Id,
                    Kind = c.Kind.ToString(),
                    Summary = summary,
                    Expression = c.Expression,
                    MeasuredDisplay = formatted,
                    IsDimensional = c.IsDimensional,
                    IsDriving = c.IsDriving,
                    IsConflicting = conflictIds.Contains(c.Id),
                    IsRedundant = redundantIds.Contains(c.Id)
                });
            }

            SelectedConstraint = activeSelectedId is { } id
                ? ActiveConstraints.FirstOrDefault(c => c.Id == id)
                : null;
            LoadSelectedConstraint();
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    [RelayCommand]
    public void ApplyConstraint(string kindName)
    {
        if (!Enum.TryParse<ConstraintKind>(kindName, ignoreCase: true, out ConstraintKind kind))
        {
            _host.SetStatus($"Unknown constraint '{kindName}'.");
            return;
        }

        string? expr = kind.ToString().Contains("Distance", StringComparison.Ordinal) ||
                       kind is ConstraintKind.Angle or ConstraintKind.Radius or ConstraintKind.Diameter
            ? (string.IsNullOrWhiteSpace(_toolHud.DimensionExpression) ? null : _toolHud.DimensionExpression)
            : null;

        ModifyResult res = ConstraintHelper.ApplyConstraint(
            _host.ActiveTab.Session,
            _host.ActiveTab.SelectedEntityIds,
            kind,
            expr,
            _toolHud.DimensionIsDriving);

        if (res.Succeeded)
        {
            _host.NotifyDocumentChanged();
            _host.SetStatus($"Applied {kind}.");
        }
        else
        {
            _host.SetStatus(res.ErrorMessage ?? $"Could not apply {kind}.");
        }
    }

    [RelayCommand]
    private void DeleteConstraint(ConstraintItemViewModel? item)
    {
        Guid? targetId = item?.Id ?? SelectedConstraint?.Id;
        if (targetId is not { } id) return;
        _host.ActiveTab.Session.History.Execute(new RemoveConstraintCommand(id));
        _host.NotifyDocumentChanged();
        _host.SetStatus("Removed constraint.");
    }

    [RelayCommand]
    private void ApplySelectedDimension()
    {
        if (SelectedConstraint is null || !SelectedConstraint.IsDimensional) return;
        ConstraintDefinition? c = _host.CurrentDocument.Constraints.FirstOrDefault(x => x.Id == SelectedConstraint.Id);
        if (c is null) return;

        string? expr = string.IsNullOrWhiteSpace(DimExpression) ? null : DimExpression.Trim();
        double val = c.Value;
        if (expr is not null)
        {
            try
            {
                ExpressionUnitKind expected = c.Kind == ConstraintKind.Angle
                    ? ExpressionUnitKind.Angle
                    : ExpressionUnitKind.Length;
                var evalCtx = new ExpressionEvaluationContext(
                    _host.CurrentDocument.DefaultUnit, expected, _host.ActiveTab.Session.ResolvedVariables);
                val = ExpressionEvaluator.Evaluate(expr, evalCtx).CanonicalValue;
            }
            catch (Exception ex) when (ex is ExpressionParseException or ExpressionEvaluationException)
            {
                _host.SetStatus($"Invalid expression: {ex.Message}");
                return;
            }
        }

        _host.ActiveTab.Session.History.Execute(new UpdateConstraintCommand(c.Id, expr, val, DimIsDriving));
        _host.NotifyDocumentChanged();
        _host.SetStatus("Updated dimension.");
    }

    [RelayCommand]
    private void ApplyDimensionFormat()
    {
        if (SelectedConstraint is null || !SelectedConstraint.IsDimensional) return;
        DisplayUnit? unitOverride = DimUnitOverride switch
        {
            "mm" => DisplayUnit.Millimeters,
            "cm" => DisplayUnit.Centimeters,
            "m" => DisplayUnit.Meters,
            "in" => DisplayUnit.Inches,
            "ft" => DisplayUnit.Feet,
            _ => null
        };

        _host.ActiveTab.Session.History.Execute(new UpdateConstraintFormatCommand(SelectedConstraint.Id, f =>
        {
            f.DisplayUnitOverride = unitOverride;
            f.DecimalPlaces = Math.Clamp(DimDecimalPlaces, 0, 6);
            f.SuppressTrailingZeros = DimSuppressTrailingZeros;
            f.Prefix = DimPrefix ?? string.Empty;
            f.Suffix = DimSuffix ?? string.Empty;
            f.ToleranceMode = DimToleranceMode;
            f.UpperToleranceMm = DimUpperTolMm;
            f.LowerToleranceMm = DimLowerTolMm;
            f.ShowExpressionName = DimShowExpressionName;
        }));
        _host.NotifyDocumentChanged();
        _host.SetStatus("Updated dimension formatting.");
    }

    private void LoadSelectedConstraint()
    {
        if (SelectedConstraint is null || !SelectedConstraint.IsDimensional)
        {
            HasSelectedDimensionalConstraint = false;
            return;
        }

        ConstraintDefinition? c = _host.CurrentDocument.Constraints.FirstOrDefault(x => x.Id == SelectedConstraint.Id);
        if (c is null)
        {
            HasSelectedDimensionalConstraint = false;
            return;
        }

        HasSelectedDimensionalConstraint = true;
        DimExpression = c.Expression ?? string.Empty;
        DimIsDriving = c.IsDriving;
        DimUnitOverride = c.Format.DisplayUnitOverride switch
        {
            DisplayUnit.Millimeters => "mm",
            DisplayUnit.Centimeters => "cm",
            DisplayUnit.Meters => "m",
            DisplayUnit.Inches => "in",
            DisplayUnit.Feet => "ft",
            _ => "Inherit"
        };
        DimDecimalPlaces = c.Format.DecimalPlaces;
        DimSuppressTrailingZeros = c.Format.SuppressTrailingZeros;
        DimPrefix = c.Format.Prefix;
        DimSuffix = c.Format.Suffix;
        DimToleranceMode = c.Format.ToleranceMode;
        DimUpperTolMm = c.Format.UpperToleranceMm;
        DimLowerTolMm = c.Format.LowerToleranceMm;
        DimShowExpressionName = c.Format.ShowExpressionName;
    }
}
