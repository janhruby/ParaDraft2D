using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Expressions;

namespace ParaDraft.Tools;

public sealed class HudField
{
    public HudField(string name, ExpressionUnitKind unitKind)
    {
        Name = name;
        UnitKind = unitKind;
    }

    public string Name { get; }
    public ExpressionUnitKind UnitKind { get; }
    public string RawText { get; set; } = string.Empty;
    public double LiveValueCanonical { get; set; }
    public bool IsLocked { get; set; }
    public bool HasError { get; set; }

    public double EffectiveCanonicalValue => IsLocked && !HasError ? LockedValueCanonical : LiveValueCanonical;
    public double LockedValueCanonical { get; set; }

    public string FormatBadge(DisplayUnit unit)
    {
        if (HasError)
        {
            return $"!{Name}: {RawText}";
        }
        if (IsLocked)
        {
            return $"{Name}: {RawText}";
        }
        return UnitKind == ExpressionUnitKind.Angle
            ? $"{Name}: {UnitConverter.RadiansToDegrees(LiveValueCanonical):F1}°"
            : $"{Name}: {UnitConverter.FromMillimeters(LiveValueCanonical, unit):F2} {UnitConverter.GetUnitSymbol(unit)}";
    }
}

/// <summary>
/// Fusion-style inline numeric entry HUD supporting Tab cycling and unit-aware parameter formulas (SPEC 7.3).
/// </summary>
public sealed class InlineHudState
{
    private readonly List<HudField> _fields = [];

    public IReadOnlyList<HudField> Fields => _fields;
    public int ActiveIndex { get; private set; }
    public bool IsActive => _fields.Count > 0;
    public bool HasAnyLocked => _fields.Any(f => f.IsLocked && !f.HasError);

    public void Configure(params (string Name, ExpressionUnitKind UnitKind)[] fields)
    {
        _fields.Clear();
        foreach (var (name, kind) in fields)
        {
            _fields.Add(new HudField(name, kind));
        }
        ActiveIndex = 0;
    }

    public void Clear()
    {
        _fields.Clear();
        ActiveIndex = 0;
    }

    public void ResetLocks()
    {
        foreach (HudField f in _fields)
        {
            f.RawText = string.Empty;
            f.IsLocked = false;
            f.HasError = false;
        }
        ActiveIndex = 0;
    }

    public void SelectField(int index)
    {
        if (index >= 0 && index < _fields.Count)
        {
            ActiveIndex = index;
        }
    }

    public void SetFieldText(int index, string text, CadDocument document)
    {
        if (index < 0 || index >= _fields.Count) return;
        ActiveIndex = index;
        HudField field = _fields[index];
        field.RawText = text;
        if (string.IsNullOrWhiteSpace(text))
        {
            field.IsLocked = false;
            field.HasError = false;
            return;
        }
        field.IsLocked = true;
        EvaluateField(field, document);
    }

    public bool HandleKey(ToolKeyEvent keyEvent, CadDocument document, out bool commitRequested)
    {
        commitRequested = false;
        if (_fields.Count == 0)
        {
            return false;
        }

        if (keyEvent.Key == "Tab")
        {
            ActiveIndex = (ActiveIndex + 1) % _fields.Count;
            return true;
        }

        if (keyEvent.Key is "Enter" or "Return")
        {
            if (HasAnyLocked)
            {
                commitRequested = true;
                return true;
            }
            return false;
        }

        HudField active = _fields[ActiveIndex];
        if (keyEvent.Key is "Back" or "Backspace")
        {
            if (active.RawText.Length > 0)
            {
                active.RawText = active.RawText[..^1];
                if (active.RawText.Length == 0)
                {
                    active.IsLocked = false;
                    active.HasError = false;
                }
                else
                {
                    EvaluateField(active, document);
                }
                return true;
            }
            return false;
        }

        string? ch = !string.IsNullOrEmpty(keyEvent.Text)
            ? keyEvent.Text
            : MapKeyToText(keyEvent.Key);

        if (!string.IsNullOrEmpty(ch) && IsExpressionChar(ch[0]))
        {
            active.RawText += ch;
            active.IsLocked = true;
            EvaluateField(active, document);
            return true;
        }

        return false;
    }

    private static void EvaluateField(HudField field, CadDocument document)
    {
        try
        {
            var vars = new Dictionary<string, ExpressionValue>(StringComparer.Ordinal);
            foreach (ParameterDefinition p in document.Parameters)
            {
                vars[p.Name] = new ExpressionValue(p.EvaluatedMm, UnitDimension.Length);
            }
            var ctx = new ExpressionEvaluationContext(document.DefaultUnit, field.UnitKind, vars);
            ExpressionValue val = ExpressionEvaluator.Evaluate(field.RawText, ctx);
            field.LockedValueCanonical = val.CanonicalValue;
            field.HasError = false;
        }
        catch (Exception ex) when (ex is ExpressionParseException or ExpressionEvaluationException)
        {
            field.HasError = true;
        }
    }

    private static bool IsExpressionChar(char c) =>
        char.IsLetterOrDigit(c) || c is '.' or '+' or '-' or '*' or '/' or '^' or '(' or ')' or '_' or ',' or ' ';

    private static string? MapKeyToText(string key) => key.Length == 1 ? key : key switch
    {
        "Space" => " ",
        "OemPeriod" or "Decimal" => ".",
        "OemPlus" or "Add" => "+",
        "OemMinus" or "Subtract" => "-",
        "Multiply" => "*",
        "Divide" or "OemQuestion" => "/",
        _ when key.StartsWith('D') && key.Length == 2 && char.IsDigit(key[1]) => key[1].ToString(),
        _ when key.StartsWith("NumPad", StringComparison.Ordinal) && key.Length == 7 && char.IsDigit(key[6]) => key[6].ToString(),
        _ => null
    };
}
