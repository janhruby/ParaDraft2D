namespace ParaDraft.Document;

public sealed class ParameterDefinition
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string Expression { get; set; } = "0";
    public double EvaluatedMm { get; set; }
    public string Comment { get; set; } = string.Empty;
}
