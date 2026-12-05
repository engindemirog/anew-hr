using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AnewHr.Application.Common.Engine;

/// <summary>
/// Reads an enum of an engine answer only by one of the exact names the answer's schema lists (camel case, as sent to
/// the provider): no other case, no comma-separated combination, no integer, no other JSON token (spec 0013, AC-7,
/// BR-05; review L-1, VERIFY L-3). <see cref="JsonStringEnumConverter"/> matched names without case and read
/// combinations, so <c>"STRONG"</c> passed for a schema listing only <c>"strong"</c>.
/// </summary>
internal sealed class StrictEnumConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(StrictEnumConverter<>).MakeGenericType(typeToConvert))!;

    /// <summary>The names of <paramref name="enumType"/> as an answer carries them, in declaration order.</summary>
    public static IReadOnlyList<string> NamesOf(Type enumType) =>
        [.. Enum.GetNames(enumType).Select(JsonNamingPolicy.CamelCase.ConvertName)];

    private sealed class StrictEnumConverter<T> : JsonConverter<T>
        where T : struct, Enum
    {
        private static readonly FrozenDictionary<string, T> ByName =
            Enum.GetNames<T>().ToFrozenDictionary(JsonNamingPolicy.CamelCase.ConvertName, Enum.Parse<T>, StringComparer.Ordinal);

        private static readonly FrozenDictionary<T, string> NameOf = ByName.GroupBy(p => p.Value).ToFrozenDictionary(g => g.Key, g => g.First().Key);

        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.String)
            {
                throw new JsonException($"An {typeof(T).Name} is one of its names, as a string.");
            }

            return ByName.TryGetValue(reader.GetString()!, out T value)
                ? value
                : throw new JsonException($"Not one of the names of {typeof(T).Name}.");
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            writer.WriteStringValue(NameOf.TryGetValue(value, out string? name) ? name : throw new JsonException($"Not a named {typeof(T).Name}."));
    }
}
