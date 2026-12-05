using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace AnewHr.Application.Common.Engine;

/// <summary>
/// Reads an engine answer only if it is exactly the task's shape (spec 0013, Clarify, Answers; BR-05): one JSON object,
/// every field of the record present, no other field, no field twice, no null where none is allowed, an enum only by
/// one of the exact names the schema lists (<see cref="StrictEnumConverterFactory"/>). Anything else — prose, a code fence, a missing or extra field, a value outside its list — is not
/// an answer. Nothing is filled in or defaulted. The same rules give the JSON schema sent to the provider, whose own
/// schema mode is help, not proof: every answer is checked here again.
/// </summary>
public static class StrictAnswerReader
{
    private static readonly ConcurrentDictionary<Type, JsonElement> Schemas = new();

    public static JsonSerializerOptions Options { get; } = CreateOptions();

    /// <summary>The answer's JSON schema: every object closed (<c>additionalProperties: false</c>), every field required.</summary>
    public static JsonElement SchemaOf<T>() => Schemas.GetOrAdd(typeof(T), type =>
    {
        JsonNode schema = Options.GetJsonSchemaAsNode(type, new JsonSchemaExporterOptions
        {
            TreatNullObliviousAsNonNullable = true,
            TransformSchemaNode = (context, node) =>
            {
                // An enum is listed by the exact names StrictEnumConverterFactory reads, and nothing else.
                Type nodeType = context.TypeInfo.Type;
                Type? nullableOf = Nullable.GetUnderlyingType(nodeType);
                if (nodeType.IsEnum || nullableOf is { IsEnum: true })
                {
                    bool nullable = nullableOf is not null;
                    var names = new JsonArray([.. StrictEnumConverterFactory.NamesOf(nullableOf ?? nodeType).Select(n => (JsonNode)n)]);
                    if (nullable)
                    {
                        names.Add(null);
                    }

                    return new JsonObject
                    {
                        ["type"] = nullable ? new JsonArray("string", "null") : "string",
                        ["enum"] = names,
                    };
                }

                if (node is JsonObject obj && obj.TryGetPropertyValue("properties", out JsonNode? properties) && properties is JsonObject props)
                {
                    obj["additionalProperties"] = false;
                    obj["required"] = new JsonArray([.. props.Select(p => (JsonNode)p.Key)]);
                }

                return node;
            },
        });
        return JsonSerializer.SerializeToElement(schema);
    });

    /// <summary>True and the answer as given when <paramref name="text"/> is exactly the shape; false otherwise.</summary>
    public static bool TryRead<T>(string? text, out T? value)
        where T : class
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        try
        {
            value = JsonSerializer.Deserialize<T>(text, Options);
            return value is not null;
        }
        catch (JsonException)
        {
            return false;
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true,
            AllowDuplicateProperties = false,
            NumberHandling = JsonNumberHandling.Strict,
            PropertyNameCaseInsensitive = false,
            TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        };
        options.Converters.Add(new StrictEnumConverterFactory());
        options.MakeReadOnly();
        return options;
    }
}
