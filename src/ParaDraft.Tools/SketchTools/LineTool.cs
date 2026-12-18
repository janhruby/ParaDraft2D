using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Expressions;

namespace ParaDraft.Tools.SketchTools;

public sealed class LineTool : ITool
{
    private bool _hasStart;
    private Vec2 _startPos;
    private SnapResult? _startSnap;
    private Guid? _chainedPointId;
    private SnapResult _currentSnap = SnapResult.None(Vec2.Zero);

    public string Id => "line";
    public string DisplayName => "Line";

    public void OnActivate(ToolContext ctx)
    {
        ResetChain(ctx);
    }

    public void OnDeactivate(ToolContext ctx)
    {
        ResetChain(ctx);
    }

    public void OnPointerDown(ToolPointerEvent e, ToolContext ctx)
    {
        if (e.Button == ToolMouseButton.Right)
        {
            ResetChain(ctx);
            ctx.Invalidate();
            return;
        }
        if (e.Button != ToolMouseButton.Left) return;

        bool suppress = e.Modifiers.HasFlag(ToolModifiers.Control);
        if (!_hasStart)
        {
            _startSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, suppressSnaps: suppress);
            _startPos = _startSnap.Position;
            _hasStart = true;
            _chainedPointId = null;
            _currentSnap = _startSnap;

            ctx.Hud.Configure(("Length", ExpressionUnitKind.Length), ("Angle", ExpressionUnitKind.Angle));
            ctx.Invalidate();
            return;
        }

        _currentSnap = ctx.SnapEngine.Evaluate(
            e.WorldPos,
            ctx.Camera,
            ctx.Document,
            anchorPoint: _startPos,
            anchorPointId: _chainedPointId,
            suppressSnaps: suppress);

        Vec2 endPos = ComputeTargetEndPoint(ctx, _currentSnap.Position);
        CommitSegment(ctx, endPos, _currentSnap);
    }

    public void OnPointerMove(ToolPointerEvent e, ToolContext ctx)
    {
        bool suppress = e.Modifiers.HasFlag(ToolModifiers.Control);
        _currentSnap = ctx.SnapEngine.Evaluate(
            e.WorldPos,
            ctx.Camera,
            ctx.Document,
            anchorPoint: _hasStart ? _startPos : null,
            anchorPointId: _chainedPointId,
            suppressSnaps: suppress);

        if (_hasStart)
        {
            Vec2 d = _currentSnap.Position - _startPos;
            ctx.Hud.Fields[0].LiveValueCanonical = d.Length;
            ctx.Hud.Fields[1].LiveValueCanonical = d.Length > Tolerances.GeoEps ? d.Angle() : 0.0;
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

        if (_hasStart && ctx.Hud.HandleKey(e, ctx.Document, out bool commitRequested))
        {
            if (commitRequested)
            {
                Vec2 endPos = ComputeTargetEndPoint(ctx, _currentSnap.Position);
                CommitSegment(ctx, endPos, _currentSnap);
            }
            ctx.Invalidate();
        }
    }

    public bool TryHandleEscape(ToolContext ctx)
    {
        if (!_hasStart) return false;
        ResetChain(ctx);
        ctx.Invalidate();
        return true;
    }

    public void RenderOverlay(IRenderOverlay overlay, ToolContext ctx)
    {
        if (_hasStart)
        {
            Vec2 endPos = ComputeTargetEndPoint(ctx, _currentSnap.Position);
            overlay.DrawPreviewLine(_startPos, endPos, ctx.IsConstructionMode);
            overlay.DrawPreviewPoint(_startPos);
            overlay.DrawPreviewPoint(endPos);

            if (ctx.Hud.IsActive)
            {
                Vec2 mid = Vec2.Lerp(_startPos, endPos, 0.5);
                for (int i = 0; i < ctx.Hud.Fields.Count; i++)
                {
                    Vec2 badgePos = new(mid.X, mid.Y - i * ctx.Camera.ScreenLengthToWorld(26));
                    overlay.DrawHudBadge(badgePos, ctx.Hud.Fields[i].FormatBadge(ctx.Document.DefaultUnit), i == ctx.Hud.ActiveIndex);
                }
            }
        }

        if (_currentSnap.GuideStart is { } gs && _currentSnap.GuideEnd is { } ge)
        {
            overlay.DrawGuideLine(gs, ge);
        }
        overlay.DrawSnapGlyph(_currentSnap.Position, _currentSnap.Kind, _currentSnap.Label);
    }

    private Vec2 ComputeTargetEndPoint(ToolContext ctx, Vec2 pointerPos)
    {
        if (!ctx.Hud.IsActive) return pointerPos;

        HudField lenField = ctx.Hud.Fields[0];
        HudField angField = ctx.Hud.Fields[1];

        double len = lenField.IsLocked && !lenField.HasError
            ? lenField.LockedValueCanonical
            : _startPos.DistanceTo(pointerPos);

        double ang = angField.IsLocked && !angField.HasError
            ? angField.LockedValueCanonical
            : (pointerPos - _startPos).Length > Tolerances.GeoEps
                ? (pointerPos - _startPos).Angle()
                : 0.0;

        if (!lenField.IsLocked && !angField.IsLocked)
        {
            return pointerPos;
        }

        return _startPos + Vec2.FromPolar(len, ang);
    }

    private void CommitSegment(ToolContext ctx, Vec2 endPos, SnapResult endSnap)
    {
        if (_startPos.DistanceTo(endPos) <= Tolerances.GeoEps)
        {
            return;
        }

        ctx.Session.History.BeginTransaction("Draw Line");

        PointEntity startPt;
        bool createdStart = false;
        if (_chainedPointId is { } existingId && ctx.Document.GetPoint(existingId) is { } existingPt)
        {
            startPt = existingPt;
        }
        else
        {
            startPt = new PointEntity
            {
                LayerId = ctx.ActiveLayerId,
                X = _startPos.X,
                Y = _startPos.Y
            };
            createdStart = true;
        }

        var endPt = new PointEntity
        {
            LayerId = ctx.ActiveLayerId,
            X = endPos.X,
            Y = endPos.Y
        };
        var line = new LineEntity
        {
            LayerId = ctx.ActiveLayerId,
            StartPointId = startPt.Id,
            EndPointId = endPt.Id,
            IsConstruction = ctx.IsConstructionMode
        };

        var newEntities = new List<SketchEntity>();
        if (createdStart) newEntities.Add(startPt);
        newEntities.Add(endPt);
        newEntities.Add(line);
        ctx.Session.History.Execute(new AddEntitiesCommand(newEntities, "Add Line"));

        if (createdStart && _startSnap is not null)
        {
            SnapEngine.EmitSnapAutoConstraints(ctx.Session, startPt.Id, _startSnap);
        }

        SnapEngine.EmitSnapAutoConstraints(ctx.Session, endPt.Id, endSnap, line.Id, startPt.Id);

        // If end aligned H/V via non-snap HUD angle or alignment when HUD length locked
        HudField lenField = ctx.Hud.Fields[0];
        HudField angField = ctx.Hud.Fields[1];

        if (lenField.IsLocked && !lenField.HasError)
        {
            ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
            {
                Kind = ConstraintKind.Distance,
                EntityIds = { startPt.Id, endPt.Id },
                Expression = lenField.RawText,
                IsDriving = true
            }));
        }

        if (angField.IsLocked && !angField.HasError)
        {
            double deg = UnitConverter.RadiansToDegrees(angField.LockedValueCanonical);
            if (Math.Abs(deg % 180.0) < 1e-6)
            {
                ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
                {
                    Kind = ConstraintKind.Horizontal,
                    EntityIds = { line.Id }
                }));
            }
            else if (Math.Abs(Math.Abs(deg % 180.0) - 90.0) < 1e-6)
            {
                ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
                {
                    Kind = ConstraintKind.Vertical,
                    EntityIds = { line.Id }
                }));
            }
        }

        ctx.Session.History.Commit();
        ctx.DocumentMutated();

        // If snapped onto an existing endpoint, stop chaining (closed profile or junction)
        if (endSnap.Kind == SnapGlyphKind.Endpoint)
        {
            ResetChain(ctx);
        }
        else
        {
            _chainedPointId = endPt.Id;
            _startPos = new Vec2(endPt.X, endPt.Y);
            _startSnap = null;
            ctx.Hud.ResetLocks();
        }
        ctx.Invalidate();
    }

    private void ResetChain(ToolContext ctx)
    {
        _hasStart = false;
        _chainedPointId = null;
        _startSnap = null;
        ctx.Hud.Clear();
    }
}
