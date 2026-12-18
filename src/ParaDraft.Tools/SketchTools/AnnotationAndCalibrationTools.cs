using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Expressions;
using ParaDraft.Tools.Modify;

namespace ParaDraft.Tools.SketchTools;

public sealed class TextNoteTool : ITool
{
    private SnapResult _currentSnap = SnapResult.None(Vec2.Zero);

    public string Id => "textnote";
    public string DisplayName => "Text Note";

    public void OnActivate(ToolContext ctx) => ctx.Hud.Clear();
    public void OnDeactivate(ToolContext ctx) => ctx.Hud.Clear();

    public void OnPointerDown(ToolPointerEvent e, ToolContext ctx)
    {
        if (e.Button != ToolMouseButton.Left) return;
        bool suppress = e.Modifiers.HasFlag(ToolModifiers.Control);
        _currentSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, suppressSnaps: suppress);

        var note = new TextNote
        {
            LayerId = ctx.ActiveLayerId,
            X = _currentSnap.Position.X,
            Y = _currentSnap.Position.Y,
            Text = string.IsNullOrWhiteSpace(ctx.Options.AnnotationText) ? "Note" : ctx.Options.AnnotationText,
            FontSizeMm = Math.Clamp(ctx.Options.AnnotationFontSizeMm, 1.0, 50.0),
            HasBorder = ctx.Options.AnnotationHasBorder
        };

        ctx.Session.History.Execute(new AddAnnotationCommand(note, "Add Text Note"));
        ctx.ReportStatus("Placed text note.");
        ctx.DocumentMutated();
        ctx.Invalidate();
    }

    public void OnPointerMove(ToolPointerEvent e, ToolContext ctx)
    {
        bool suppress = e.Modifiers.HasFlag(ToolModifiers.Control);
        _currentSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, suppressSnaps: suppress);
        ctx.Invalidate();
    }

    public void OnPointerUp(ToolPointerEvent e, ToolContext ctx) { }
    public void OnKeyDown(ToolKeyEvent e, ToolContext ctx) { }
    public void RenderOverlay(IRenderOverlay overlay, ToolContext ctx) =>
        overlay.DrawSnapGlyph(_currentSnap.Position, _currentSnap.Kind, _currentSnap.Label);
}

public sealed class LeaderCalloutTool : ITool
{
    private Vec2? _anchor;
    private Guid? _targetEntityId;
    private SnapResult _currentSnap = SnapResult.None(Vec2.Zero);

    public string Id => "leader";
    public string DisplayName => "Leader Callout";

    public void OnActivate(ToolContext ctx) { _anchor = null; _targetEntityId = null; ctx.Hud.Clear(); }
    public void OnDeactivate(ToolContext ctx) { _anchor = null; _targetEntityId = null; ctx.Hud.Clear(); }

    public void OnPointerDown(ToolPointerEvent e, ToolContext ctx)
    {
        if (e.Button == ToolMouseButton.Right)
        {
            _anchor = null;
            ctx.Invalidate();
            return;
        }
        if (e.Button != ToolMouseButton.Left) return;

        bool suppress = e.Modifiers.HasFlag(ToolModifiers.Control);
        _currentSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, suppressSnaps: suppress);

        if (_anchor is null)
        {
            _anchor = _currentSnap.Position;
            _targetEntityId = EntityHitTester.HitTestAll(e.WorldPos, ctx);
            ctx.ReportStatus("Leader: click text landing point.");
            ctx.Invalidate();
            return;
        }

        Vec2 elbow = new((_anchor.Value.X + _currentSnap.Position.X) * 0.5, _currentSnap.Position.Y);
        var leader = new LeaderCallout
        {
            LayerId = ctx.ActiveLayerId,
            TargetEntityId = _targetEntityId,
            Text = string.IsNullOrWhiteSpace(ctx.Options.AnnotationText) ? "Callout" : ctx.Options.AnnotationText,
            FontSizeMm = Math.Clamp(ctx.Options.AnnotationFontSizeMm, 1.0, 50.0),
            UseDotTerminator = ctx.Options.AnnotationUseDot
        };
        leader.Points.Add((_anchor.Value.X, _anchor.Value.Y));
        leader.Points.Add((elbow.X, elbow.Y));
        leader.Points.Add((_currentSnap.Position.X, _currentSnap.Position.Y));

        ctx.Session.History.Execute(new AddAnnotationCommand(leader, "Add Leader Callout"));
        _anchor = null;
        _targetEntityId = null;
        ctx.ReportStatus("Placed leader callout.");
        ctx.DocumentMutated();
        ctx.Invalidate();
    }

    public void OnPointerMove(ToolPointerEvent e, ToolContext ctx)
    {
        bool suppress = e.Modifiers.HasFlag(ToolModifiers.Control);
        _currentSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, suppressSnaps: suppress);
        ctx.Invalidate();
    }

    public void OnPointerUp(ToolPointerEvent e, ToolContext ctx) { }

    public void OnKeyDown(ToolKeyEvent e, ToolContext ctx)
    {
        if (e.Key == "Escape")
        {
            TryHandleEscape(ctx);
            ctx.Invalidate();
        }
    }

    public bool TryHandleEscape(ToolContext ctx)
    {
        if (!_anchor.HasValue) return false;
        _anchor = null;
        _targetEntityId = null;
        ctx.Invalidate();
        return true;
    }

    public void RenderOverlay(IRenderOverlay overlay, ToolContext ctx)
    {
        if (_anchor is { } a)
        {
            Vec2 elbow = new((a.X + _currentSnap.Position.X) * 0.5, _currentSnap.Position.Y);
            overlay.DrawPreviewLine(a, elbow, false);
            overlay.DrawPreviewLine(elbow, _currentSnap.Position, false);
            overlay.DrawPreviewPoint(a);
        }
        overlay.DrawSnapGlyph(_currentSnap.Position, _currentSnap.Kind, _currentSnap.Label);
    }
}

/// <summary>
/// Two-point world scale calibration tool for ReferenceImage underlays (SPEC 9.5).
/// </summary>
public sealed class CalibrateImageTool : ITool
{
    private Vec2? _pointA;
    private Vec2 _cursorWorld;

    public string Id => "calibrate_image";
    public string DisplayName => "Calibrate Image";

    public void OnActivate(ToolContext ctx)
    {
        _pointA = null;
        ctx.Hud.Configure(("Real Distance", ExpressionUnitKind.Length));
        ctx.Hud.SetFieldText(0, ctx.Options.CalibrateDistanceExpr, ctx.Document);
        ctx.ReportStatus("Calibrate Image: click 1st point on reference image.");
    }

    public void OnDeactivate(ToolContext ctx)
    {
        _pointA = null;
        ctx.Hud.Clear();
    }

    public void OnPointerDown(ToolPointerEvent e, ToolContext ctx)
    {
        if (e.Button == ToolMouseButton.Right)
        {
            _pointA = null;
            ctx.Invalidate();
            return;
        }
        if (e.Button != ToolMouseButton.Left) return;

        if (_pointA is null)
        {
            _pointA = e.WorldPos;
            ctx.ReportStatus("Calibrate Image: click 2nd point for known real distance.");
            ctx.Invalidate();
            return;
        }

        double currentDist = _pointA.Value.DistanceTo(e.WorldPos);
        if (currentDist <= Tolerances.GeoEps)
        {
            ctx.ReportStatus("Calibration points must be distinct.");
            return;
        }

        ReferenceImage? img = (ctx.Options.CalibrateImageId is { } id
                ? ctx.Document.ReferenceImages.FirstOrDefault(r => r.Id == id)
                : null)
            ?? ctx.Document.ReferenceImages.FirstOrDefault();

        if (img is null)
        {
            ctx.ReportStatus("No reference image found to calibrate.");
            _pointA = null;
            return;
        }

        string expr = !string.IsNullOrWhiteSpace(ctx.Hud.Fields[0].RawText)
            ? ctx.Hud.Fields[0].RawText
            : ctx.Options.CalibrateDistanceExpr;

        double realDistanceMm;
        try
        {
            realDistanceMm = OffsetOperation.EvaluateLength(ctx.Session, expr);
        }
        catch (Exception ex) when (ex is ExpressionParseException or ExpressionEvaluationException)
        {
            ctx.ReportStatus($"Invalid calibration distance: {ex.Message}");
            return;
        }

        if (realDistanceMm <= Tolerances.GeoEps)
        {
            ctx.ReportStatus("Calibration distance must be positive.");
            return;
        }

        double factor = realDistanceMm / currentDist;
        ctx.Session.History.Execute(new UpdateReferenceImageCommand(
            img.Id,
            r =>
            {
                r.WidthMm *= factor;
                r.HeightMm *= factor;
            },
            "Calibrate Reference Image"));

        _pointA = null;
        ctx.ReportStatus($"Calibrated reference image (scale factor {factor:F4}).");
        ctx.DocumentMutated();
        ctx.Invalidate();
    }

    public void OnPointerMove(ToolPointerEvent e, ToolContext ctx)
    {
        _cursorWorld = e.WorldPos;
        if (_pointA is { } a && ctx.Hud.Fields.Count > 0)
        {
            ctx.Hud.Fields[0].LiveValueCanonical = a.DistanceTo(e.WorldPos);
        }
        ctx.Invalidate();
    }

    public void OnPointerUp(ToolPointerEvent e, ToolContext ctx) { }

    public void OnKeyDown(ToolKeyEvent e, ToolContext ctx)
    {
        if (e.Key == "Escape")
        {
            TryHandleEscape(ctx);
            ctx.Invalidate();
            return;
        }
        if (ctx.Hud.HandleKey(e, ctx.Document, out _))
        {
            if (!ctx.Hud.Fields[0].HasError && !string.IsNullOrWhiteSpace(ctx.Hud.Fields[0].RawText))
            {
                ctx.Options.CalibrateDistanceExpr = ctx.Hud.Fields[0].RawText;
            }
            ctx.Invalidate();
        }
    }

    public bool TryHandleEscape(ToolContext ctx)
    {
        if (!_pointA.HasValue) return false;
        _pointA = null;
        ctx.Invalidate();
        return true;
    }

    public void RenderOverlay(IRenderOverlay overlay, ToolContext ctx)
    {
        if (_pointA is not { } a) return;

        overlay.DrawPreviewLine(a, _cursorWorld, true);
        overlay.DrawPreviewPoint(a);
        overlay.DrawPreviewPoint(_cursorWorld);
        if (ctx.Hud.IsActive)
        {
            overlay.DrawHudBadge(_cursorWorld, ctx.Hud.Fields[0].FormatBadge(ctx.Document.DefaultUnit), true);
        }
    }
}
