using System.Text.Json;
using System.Text.Json.Serialization;
using AnewHr.Domain.Engine;

namespace AnewHr.Application.Common.Engine;

/// <summary>
/// An organization's provider key in the clear, held only while a request needs it (spec 0013, Clarify, The key; S7):
/// made from an accepted entry (trimmed), or by the key protector from the stored value. Its text form holds nothing
/// of it, and it refuses to be written as JSON, so neither a log line (MVC's Trace log of action arguments included)
/// nor an answer can carry it. Only the key protector and the provider adapter read it (<see cref="Reveal"/>;
/// PromptBoundaryTests pins who calls it).
/// </summary>
[JsonConverter(typeof(RefusingConverter))]
public sealed class ProviderApiKey
{
    private readonly string _value;

    private ProviderApiKey(string value)
    {
        _value = value;
    }

    /// <summary>A key a person entered: trimmed, and acceptable by <see cref="ProviderKeyRules"/> (the validator refuses others first).</summary>
    public static ProviderApiKey FromEntered(string entered)
    {
        if (!ProviderKeyRules.IsAcceptable(entered))
        {
            throw new ArgumentException("The key is not acceptable; the validator refuses it first.", nameof(entered));
        }

        return new ProviderApiKey(ProviderKeyRules.Trim(entered));
    }

    /// <summary>A key the protector decrypted from its stored form.</summary>
    public static ProviderApiKey FromStored(string decrypted)
    {
        ArgumentException.ThrowIfNullOrEmpty(decrypted);
        return new ProviderApiKey(decrypted);
    }

    /// <summary>The last four characters: all the product shows of a key once it is saved.</summary>
    public string LastFour => ProviderKeyRules.LastFourOf(_value);

    /// <summary>The key itself, for the key protector and the provider adapter only.</summary>
    public string Reveal() => _value;

    public override string ToString() => $"{nameof(ProviderApiKey)} {{ *** }}";

    private sealed class RefusingConverter : JsonConverter<ProviderApiKey>
    {
        public override ProviderApiKey Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException("A provider key is never read from JSON.");

        public override void Write(Utf8JsonWriter writer, ProviderApiKey value, JsonSerializerOptions options) =>
            throw new NotSupportedException("A provider key is never written as JSON.");
    }
}
