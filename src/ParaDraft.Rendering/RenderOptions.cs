namespace ParaDraft.Rendering;

public sealed record RenderOptions
{
    public RenderTheme Theme { get; init; } = RenderTheme.Dark;
    public bool IsCamView { get; init; }
    public bool PrintLineweights { get; init; }
    public bool ShowGrid { get; init; } = true;
    public bool ShowConstraintBadges { get; init; } = true;
    public bool ShowPoints { get; init; } = true;
    public IReadOnlySet<Guid> SelectedEntityIds { get; init; } = new HashSet<Guid>();
    public Guid? HoveredEntityId { get; init; }
    public IReadOnlySet<Guid> HighlightedEntityIds { get; init; } = new HashSet<Guid>();
    public IReadOnlySet<Guid> SelectedConstraintIds { get; init; } = new HashSet<Guid>();
    public Guid? HoveredConstraintId { get; init; }
}
