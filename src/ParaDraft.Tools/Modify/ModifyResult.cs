namespace ParaDraft.Tools.Modify;

public sealed record ModifyResult(
    bool Succeeded,
    string? ErrorMessage = null,
    IReadOnlyList<Guid>? CreatedEntityIds = null,
    Guid? CreatedFeatureGroupId = null
);
