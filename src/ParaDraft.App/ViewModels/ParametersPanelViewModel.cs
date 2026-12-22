using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParaDraft.Core;
using ParaDraft.Document;

namespace ParaDraft.App.ViewModels;

public sealed partial class ParametersPanelViewModel : ObservableObject, IWorkspacePanel
{
    private readonly IDocumentWorkspaceHost _host;

    internal ParametersPanelViewModel(IDocumentWorkspaceHost host)
    {
        _host = host;
    }

    public ObservableCollection<ParameterItemViewModel> Parameters { get; } = [];

    [ObservableProperty] private string _newParamName = string.Empty;
    [ObservableProperty] private string _newParamExpression = "25 mm";
    [ObservableProperty] private string _newParamComment = string.Empty;

    public void Refresh()
    {
        CadDocument doc = _host.CurrentDocument;
        DocumentSession session = _host.ActiveTab.Session;
        string unitSym = UnitConverter.GetUnitSymbol(doc.DefaultUnit);

        Parameters.Clear();
        foreach (ParameterDefinition p in doc.Parameters)
        {
            session.ParameterDiagnostics.TryGetValue(p.Id, out var diag);
            double converted = UnitConverter.FromMillimeters(p.EvaluatedMm, doc.DefaultUnit);
            Parameters.Add(new ParameterItemViewModel
            {
                Id = p.Id,
                Name = p.Name,
                Expression = p.Expression,
                EvaluatedMm = p.EvaluatedMm,
                EvaluatedDisplay = $"{converted.ToString("F2", CultureInfo.InvariantCulture)} {unitSym}",
                Comment = p.Comment,
                ErrorMessage = diag is { IsSuccess: false } ? diag.ErrorMessage : null
            });
        }
    }

    [RelayCommand]
    private void AddParameter()
    {
        string name = string.IsNullOrWhiteSpace(NewParamName)
            ? $"param_{_host.CurrentDocument.Parameters.Count + 1}"
            : NewParamName.Trim();
        string expr = string.IsNullOrWhiteSpace(NewParamExpression) ? "25 mm" : NewParamExpression.Trim();

        var param = new ParameterDefinition
        {
            Name = name,
            Expression = expr,
            Comment = NewParamComment.Trim()
        };
        _host.ActiveTab.Session.History.Execute(new AddParameterCommand(param));
        NewParamName = string.Empty;
        NewParamComment = string.Empty;
        _host.NotifyDocumentChanged();
        _host.SetStatus($"Added parameter '{param.Name}'.");
    }

    [RelayCommand]
    private void UpdateParameter(ParameterItemViewModel? item)
    {
        if (item is null) return;
        string name = item.Name.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            _host.SetStatus("Parameter name cannot be empty.");
            return;
        }

        _host.ActiveTab.Session.History.Execute(new UpdateParameterCommand(
            item.Id, name, item.Expression.Trim(), item.Comment.Trim()));
        _host.NotifyDocumentChanged();
        _host.SetStatus($"Updated parameter '{name}'.");
    }

    [RelayCommand]
    private void DeleteParameter(ParameterItemViewModel? item)
    {
        if (item is null) return;
        _host.ActiveTab.Session.History.Execute(new RemoveParameterCommand(item.Id));
        _host.NotifyDocumentChanged();
        _host.SetStatus($"Removed parameter '{item.Name}'.");
    }
}
