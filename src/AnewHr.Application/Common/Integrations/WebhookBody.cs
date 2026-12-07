using System.Buffers;
using System.Text.Json;
using AnewHr.Domain.Integrations;

namespace AnewHr.Application.Common.Integrations;

/// <summary>
/// The JSON body of an event (spec 0024, Clarify, What an event carries; AC-4; S2): composed field by field from the
/// event's own columns in a fixed order — <c>id</c>, <c>type</c>, <c>version</c> (1), <c>occurred_at</c> (UTC, to the
/// second) and <c>data</c> with <c>position_business_id</c>, <c>candidate_business_id</c> and <c>stage</c>
/// (<c>application.created</c>) or <c>from</c> and <c>to</c> (<c>application.stage_changed</c>) — so the same event
/// always gives the same bytes, and nothing but these fields can enter it. At most 16 KB.
/// </summary>
public static class WebhookBody
{
    public const int MaxBytes = 16 * 1024;

    public const int Version = 1;

    /// <summary>The body's bytes; none when it would exceed <see cref="MaxBytes"/> (nothing is sent then).</summary>
    public static byte[]? Compose(WebhookEvent webhookEvent)
    {
        ArgumentNullException.ThrowIfNull(webhookEvent);
        var buffer = new ArrayBufferWriter<byte>(512);
        using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = false, SkipValidation = false }))
        {
            json.WriteStartObject();
            json.WriteString("id", webhookEvent.Id.ToString("D"));
            json.WriteString("type", webhookEvent.Type.WireName());
            json.WriteNumber("version", Version);
            json.WriteString("occurred_at", webhookEvent.OccurredAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture));
            json.WriteStartObject("data");
            json.WriteString("position_business_id", webhookEvent.PositionBusinessId);
            json.WriteString("candidate_business_id", webhookEvent.CandidateBusinessId);
            if (webhookEvent.Type == WebhookEventType.ApplicationCreated)
            {
                json.WriteString("stage", webhookEvent.Stage!.Value.ToString());
            }
            else
            {
                json.WriteString("from", webhookEvent.FromStage!.Value.ToString());
                json.WriteString("to", webhookEvent.ToStage!.Value.ToString());
            }

            json.WriteEndObject();
            json.WriteEndObject();
        }

        return buffer.WrittenCount > MaxBytes ? null : buffer.WrittenSpan.ToArray();
    }
}
