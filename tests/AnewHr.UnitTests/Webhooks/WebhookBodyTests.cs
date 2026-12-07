using System.Text;
using System.Text.Json;
using AnewHr.Application.Common.Integrations;
using AnewHr.Domain.Integrations;
using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.Webhooks;

/// <summary>Spec 0024, AC-4: the exact bytes of each event type's body, and the 16 KB guard.</summary>
public sealed class WebhookBodyTests
{
    private static readonly Guid Id = Guid.Parse("0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b");
    private static readonly Guid Tenant = Guid.Parse("0193a1b2-0000-7000-8000-000000000001");

    [Fact]
    public void AC4_an_added_application_is_exactly_id_type_version_time_and_its_ids_and_stage()
    {
        var created = WebhookEvent.ApplicationCreated(Id, Tenant, new DateTimeOffset(2026, 12, 7, 12, 0, 5, 789, TimeSpan.FromHours(3)), "POZ-2026-001", "A-0001", ApplicationStage.Screening);

        Encoding.UTF8.GetString(WebhookBody.Compose(created)!).ShouldBe(
            """{"id":"0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b","type":"application.created","version":1,"occurred_at":"2026-12-07T09:00:05Z","data":{"position_business_id":"POZ-2026-001","candidate_business_id":"A-0001","stage":"Screening"}}""");
    }

    [Fact]
    public void AC4_a_stage_change_is_exactly_id_type_version_time_and_its_ids_with_from_and_to()
    {
        var moved = WebhookEvent.StageChanged(Id, Tenant, new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero), "POZ-2026-001", "A-0001", ApplicationStage.Offer, ApplicationStage.Interview);

        Encoding.UTF8.GetString(WebhookBody.Compose(moved)!).ShouldBe(
            """{"id":"0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b","type":"application.stage_changed","version":1,"occurred_at":"2026-12-07T09:00:00Z","data":{"position_business_id":"POZ-2026-001","candidate_business_id":"A-0001","from":"Offer","to":"Interview"}}""");
    }

    [Fact]
    public void AC4_the_same_event_always_gives_the_same_bytes_and_no_organization_id()
    {
        var created = WebhookEvent.ApplicationCreated(Id, Tenant, DateTimeOffset.UnixEpoch, "POZ-2026-001", "A-0001", ApplicationStage.Screening);

        byte[] body = WebhookBody.Compose(created)!;
        WebhookBody.Compose(created).ShouldBe(body);
        Encoding.UTF8.GetString(body).ShouldNotContain(Tenant.ToString());
        JsonDocument.Parse(body).RootElement.EnumerateObject().Select(p => p.Name).ShouldBe(["id", "type", "version", "occurred_at", "data"]);
    }

    [Fact]
    public void AC4_a_body_over_16_KB_is_refused_and_one_of_16_KB_is_kept()
    {
        var small = WebhookEvent.ApplicationCreated(Id, Tenant, DateTimeOffset.UnixEpoch, "P", "A", ApplicationStage.Screening);
        int baseLength = WebhookBody.Compose(small)!.Length;
        string fits = new('x', WebhookBody.MaxBytes - baseLength + 1);

        WebhookBody.Compose(WebhookEvent.ApplicationCreated(Id, Tenant, DateTimeOffset.UnixEpoch, fits, "A", ApplicationStage.Screening))!.Length.ShouldBe(WebhookBody.MaxBytes);
        WebhookBody.Compose(WebhookEvent.ApplicationCreated(Id, Tenant, DateTimeOffset.UnixEpoch, fits + "x", "A", ApplicationStage.Screening)).ShouldBeNull();
    }
}
