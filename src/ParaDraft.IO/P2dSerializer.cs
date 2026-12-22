using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ParaDraft.Document;

namespace ParaDraft.IO;

/// <summary>
/// Deterministic UTF-8 JSON serializer/deserializer for native .p2d (v1) CAD documents.
/// </summary>
public static class P2dSerializer
{
    public const int SupportedSchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string Serialize(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var dto = P2dDocumentMapper.ToDto(document);
        JsonNode? rootNode = JsonSerializer.SerializeToNode(dto, JsonOptions);
        if (rootNode is null)
        {
            throw new InvalidOperationException("Failed to serialize document.");
        }

        SortKeysRecursively(rootNode);

        using var ms = new MemoryStream();
        using (var writer = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
        {
            rootNode.WriteTo(writer);
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    public static CadDocument Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new FormatException("Document JSON is empty.");
        }

        using var doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException("Root JSON value must be an object.");
        }

        if (!root.TryGetProperty("schemaVersion", out JsonElement verEl) ||
            verEl.ValueKind != JsonValueKind.Number ||
            !verEl.TryGetInt32(out int schemaVersion))
        {
            throw new FormatException("Missing or invalid 'schemaVersion' property.");
        }

        if (schemaVersion != SupportedSchemaVersion)
        {
            throw new FormatException(
                $"Unsupported .p2d schemaVersion {schemaVersion}. Expected {SupportedSchemaVersion}.");
        }

        var dto = root.Deserialize<DocumentDto>(JsonOptions)
            ?? throw new FormatException("Failed to parse .p2d document.");

        return P2dDocumentMapper.FromDto(dto);
    }

    public static void SaveToFile(CadDocument document, string filePath)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        string json = Serialize(document);
        File.WriteAllText(filePath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public static CadDocument LoadFromFile(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        string json = File.ReadAllText(filePath, Encoding.UTF8);
        return Deserialize(json);
    }

    private static void SortKeysRecursively(JsonNode node)
    {
        if (node is JsonObject obj)
        {
            var sorted = obj
                .Select(kvp => new KeyValuePair<string, JsonNode?>(kvp.Key, kvp.Value))
                .OrderBy(kvp => kvp.Key, StringComparer.Ordinal)
                .ToList();

            obj.Clear();
            foreach (var (key, val) in sorted)
            {
                if (val is not null)
                {
                    SortKeysRecursively(val);
                }
                obj[key] = val;
            }
        }
        else if (node is JsonArray arr)
        {
            foreach (JsonNode? item in arr)
            {
                if (item is not null)
                {
                    SortKeysRecursively(item);
                }
            }
        }
    }

}
