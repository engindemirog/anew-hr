using System.Text;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Candidates.Commands.ImportCandidates;
using AnewHr.Application.Features.Candidates.Import;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace AnewHr.UnitTests.Candidates;

/// <summary>
/// Spec 0022 in the handler: AC-1 (rows become candidates and applications, consecutive numbers), AC-4 (confirmation,
/// position status, capacity 500 / 501), AC-5 (all or nothing: a refused last row or a failing save leaves nothing and
/// takes no number; the 100-line cap), AC-7 (one entry with its count, records naming it) and the order of checks and
/// locks of the plan.
/// </summary>
public sealed class ImportCandidatesCommandTests
{
    private const string Heading = CandidateCsvReaderTests.Heading;

    private static string Iso(DateOnly date) => CandidateTestBed.Iso(date);

    private static string Line(CandidateTestBed bed, int i, string? name = null, string? email = null) =>
        $"{name ?? $"Aday {i}"},{email ?? $"aday{i}@example.test"},,Email,Given,{Iso(bed.Today.AddDays(-1))},{Iso(bed.Today.AddYears(1))}";

    private static byte[] File(CandidateTestBed bed, int rows, Func<int, string>? line = null) =>
        Encoding.UTF8.GetBytes(Heading + "\r\n" + string.Join("\r\n", Enumerable.Range(1, rows).Select(i => line?.Invoke(i) ?? Line(bed, i))));

    private static ImportCandidatesCommandHandler Handler(CandidateTestBed bed) =>
        new(bed.Management, bed.Store, bed.Store, bed.Store, bed.Store, bed.Store, bed.Store, bed.Store, bed.Webhooks, bed.Time, NullLogger<ImportCandidatesCommandHandler>.Instance);

    private static Task<ImportResult> ImportAsync(CandidateTestBed bed, Guid positionId, byte[] file, bool confirmed = true) =>
        Handler(bed).Handle(new ImportCandidatesCommand(positionId, confirmed, file), CandidateTestBed.Ct);

    private static void NothingWritten(CandidateTestBed bed)
    {
        bed.Store.Candidates.ShouldBeEmpty();
        bed.Store.Applications.ShouldBeEmpty();
        bed.Store.CandidateRecords.ShouldBeEmpty();
        bed.Store.ApplicationRecords.ShouldBeEmpty();
        bed.Store.Imports.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC1_every_row_becomes_a_candidate_with_an_application_in_screening_numbered_in_row_order()
    {
        var bed = new CandidateTestBed();
        bed.Seed();
        Position position = bed.Positions.Seed(PositionStatus.Open);

        ImportResult result = await ImportAsync(bed, position.Id, File(bed, 3));

        result.Created.ShouldBe(3);
        Candidate[] created = [.. bed.Store.Candidates.Skip(1)];
        created.Select(c => c.BusinessId).ShouldBe(["A-0002", "A-0003", "A-0004"]);
        created.Select(c => c.FullName).ShouldBe(["Aday 1", "Aday 2", "Aday 3"]);
        created.ShouldAllBe(c => c.ConsentStatus == ConsentStatus.Given && c.CreatedAt == CandidateTestBed.Start && c.CreatedByUserId == bed.Actor.UserId);
        bed.Store.Applications.Select(a => a.CandidateId).ShouldBe(created.Select(c => c.Id));
        bed.Store.Applications.ShouldAllBe(a => a.PositionId == position.Id && a.Stage == ApplicationStage.Screening && a.Masked);
    }

    [Fact]
    public async Task AC7_one_entry_with_its_count_and_one_record_per_candidate_and_application_each_naming_it()
    {
        var bed = new CandidateTestBed();
        Position position = bed.Positions.Seed(PositionStatus.Open);

        await ImportAsync(bed, position.Id, File(bed, 2));

        (AuditLogEntry entry, AuditImportDetail detail) = bed.Store.Imports.ShouldHaveSingleItem();
        (entry.Action, entry.PositionId, entry.ActorUserId, entry.At).ShouldBe((AuditAction.CandidatesImported, (Guid?)position.Id, bed.Actor.UserId!.Value, CandidateTestBed.Start));
        detail.CandidatesCreated.ShouldBe((short)2);
        bed.Store.CandidateRecords.Count.ShouldBe(2);
        bed.Store.CandidateRecords.ShouldAllBe(r => r.Kind == CandidateChangeKind.Created && r.ImportEntryId == entry.Id && r.NewConsentStatus == ConsentStatus.Given && r.OldConsentStatus == null);
        bed.Store.ApplicationRecords.Count.ShouldBe(2);
        bed.Store.ApplicationRecords.ShouldAllBe(r => r.Kind == ApplicationChangeKind.Created && r.ImportEntryId == entry.Id && r.NewStage == ApplicationStage.Screening);
        (await bed.Store.CreatedByImportAsync(bed.Store.Candidates[0].Id, CandidateTestBed.Ct)).ShouldBeTrue();
    }

    [Fact]
    public async Task Order_position_share_lock_then_numbers_then_capacity_then_the_match_then_one_save()
    {
        var bed = new CandidateTestBed();
        Position position = bed.Positions.Seed(PositionStatus.Open);

        await ImportAsync(bed, position.Id, File(bed, 2));

        bed.Store.Calls.ShouldBe([$"share-lock:{position.Id}", "reserve:2", $"count:{position.Id}", "match", "append-import", "save"]);
        bed.Store.Transactions.ShouldBe(1);
    }

    [Fact]
    public async Task AC4_an_import_without_the_confirmation_is_refused_before_anything_is_read()
    {
        var bed = new CandidateTestBed();
        Position position = bed.Positions.Seed(PositionStatus.Open);

        (await Should.ThrowAsync<ImportRefusedException>(() => ImportAsync(bed, position.Id, File(bed, 1), confirmed: false))).Code.ShouldBe(ImportRefusedException.NotConfirmed);

        bed.Store.Calls.ShouldBeEmpty();
        NothingWritten(bed);
    }

    [Theory]
    [InlineData(PositionStatus.Draft)]
    [InlineData(PositionStatus.Closed)]
    public async Task AC4_a_draft_or_closed_position_is_refused_as_not_open_before_the_file_is_read(PositionStatus status)
    {
        var bed = new CandidateTestBed();
        Position position = bed.Positions.Seed(status);

        (await Should.ThrowAsync<ConflictException>(() => ImportAsync(bed, position.Id, File(bed, 1)))).Code.ShouldBe(ConflictException.PositionNotOpen);

        bed.Store.Calls.ShouldBe([$"share-lock:{position.Id}"]);
        NothingWritten(bed);
    }

    [Fact]
    public async Task AC8_an_unknown_position_is_not_found()
    {
        var bed = new CandidateTestBed();

        await Should.ThrowAsync<NotFoundException>(() => ImportAsync(bed, Guid.NewGuid(), File(bed, 1)));

        NothingWritten(bed);
    }

    [Fact]
    public async Task AC4_a_file_refusal_names_its_code_and_row_and_writes_nothing()
    {
        var bed = new CandidateTestBed();
        Position position = bed.Positions.Seed(PositionStatus.Open);

        ImportRefusedException refused = await Should.ThrowAsync<ImportRefusedException>(() =>
            ImportAsync(bed, position.Id, Encoding.UTF8.GetBytes(Heading + "\n" + Line(bed, 1) + "\n\"" + Line(bed, 2))));

        (refused.Code, refused.Row).ShouldBe((CsvFileRefusal.Damaged, (int?)3));
        refused.Refused.ShouldBeEmpty();
        NothingWritten(bed);
    }

    [Fact]
    public async Task AC4_exactly_500_applications_after_the_import_are_accepted_and_501_refused_with_the_places_left()
    {
        var bed = new CandidateTestBed();
        Position position = bed.Positions.Seed(PositionStatus.Open);
        for (int i = 0; i < 498; i++)
        {
            Candidate held = bed.Seed();
            bed.Store.Applications.Add(JobApplication.Create(Guid.NewGuid(), bed.TenantId, held.Id, position.Id, bed.Positions.Specialist.Id, CandidateTestBed.Start));
        }

        ImportRefusedException refused = await Should.ThrowAsync<ImportRefusedException>(() => ImportAsync(bed, position.Id, File(bed, 3)));
        (refused.Code, refused.PlacesLeft).ShouldBe((ImportRefusedException.TooManyApplications, (int?)2));
        bed.Store.Candidates.Count.ShouldBe(498);
        bed.Store.Counters.GetValueOrDefault(bed.TenantId).ShouldBeLessThanOrEqualTo(498, "the numbers reserved before the count went back with the rollback");

        (await ImportAsync(bed, position.Id, File(bed, 2))).Created.ShouldBe(2);
        bed.Store.Applications.Count(a => a.PositionId == position.Id).ShouldBe(500);
    }

    [Fact]
    public async Task AC5_a_500_row_file_whose_last_row_is_refused_creates_nothing_and_takes_no_number()
    {
        var bed = new CandidateTestBed();
        bed.Seed();
        Position position = bed.Positions.Seed(PositionStatus.Open);

        ImportRefusedException refused = await Should.ThrowAsync<ImportRefusedException>(() =>
            ImportAsync(bed, position.Id, File(bed, 500, i => i == 500 ? Line(bed, i, name: "=HYPERLINK(1)") : Line(bed, i))));

        refused.Code.ShouldBe(ImportRefusedException.RowsRefused);
        refused.Refused.ShouldBe([new ImportRefusal(501, ImportColumn.FullName, ImportReason.Formula)]);
        bed.Store.Candidates.Count.ShouldBe(1);
        bed.Store.Applications.ShouldBeEmpty();
        bed.Store.Imports.ShouldBeEmpty();
        bed.Store.Counters[bed.TenantId].ShouldBe(1, "the reserved numbers went back with the rollback");
        (await bed.RecordAsync(bed.Command(email: "next@example.test"))).BusinessId.ShouldBe("A-0002");
    }

    [Fact]
    public async Task AC5_a_failure_during_the_save_leaves_nothing_and_takes_no_number()
    {
        var bed = new CandidateTestBed();
        Position position = bed.Positions.Seed(PositionStatus.Open);
        bed.Store.FailOnNextSave = new InvalidOperationException("The database went away.");

        await Should.ThrowAsync<InvalidOperationException>(() => ImportAsync(bed, position.Id, File(bed, 3)));

        NothingWritten(bed);
        bed.Store.Counters.GetValueOrDefault(bed.TenantId).ShouldBe(0);
    }

    [Fact]
    public async Task AC5_the_refusal_list_holds_the_first_100_lines_and_the_count_of_the_rest()
    {
        var bed = new CandidateTestBed();
        Position position = bed.Positions.Seed(PositionStatus.Open);

        // 120 rows, each with two refusals (name and source): 240 lines.
        ImportRefusedException refused = await Should.ThrowAsync<ImportRefusedException>(() =>
            ImportAsync(bed, position.Id, File(bed, 120, i => $",aday{i}@example.test,,Nowhere,Given,{Iso(bed.Today)},{Iso(bed.Today.AddYears(1))}")));

        refused.Refused.Count.ShouldBe(100);
        refused.More.ShouldBe(140);
        refused.Lines.ShouldBe(240);
        refused.Refused[0].ShouldBe(new ImportRefusal(2, ImportColumn.FullName, ImportReason.Required));
        refused.Refused[1].ShouldBe(new ImportRefusal(2, ImportColumn.Source, ImportReason.Source));
        refused.Refused[^1].ShouldBe(new ImportRefusal(51, ImportColumn.Source, ImportReason.Source));
    }

    [Fact]
    public async Task AC3_a_row_matching_a_candidate_on_file_is_refused_with_no_business_id_and_a_second_import_creates_nothing()
    {
        var bed = new CandidateTestBed();
        Candidate onFile = bed.Seed();
        Position position = bed.Positions.Seed(PositionStatus.Open);

        ImportRefusedException refused = await Should.ThrowAsync<ImportRefusedException>(() =>
            ImportAsync(bed, position.Id, File(bed, 2, i => i == 2 ? Line(bed, i, email: onFile.Email!.ToUpperInvariant()) : Line(bed, i))));
        refused.Refused.ShouldBe([new ImportRefusal(3, ImportColumn.Email, ImportReason.OnFile)]);

        byte[] file = File(bed, 2);
        await ImportAsync(bed, position.Id, file);
        ImportRefusedException again = await Should.ThrowAsync<ImportRefusedException>(() => ImportAsync(bed, position.Id, file));
        again.Refused.Select(r => (r.Row, r.Reason)).ShouldBe([(2, ImportReason.OnFile), (3, ImportReason.OnFile)]);
        bed.Store.Candidates.Count.ShouldBe(3);
    }

    [Fact]
    public void The_command_s_text_form_names_no_value_of_the_file()
    {
        var command = new ImportCandidatesCommand(Guid.NewGuid(), true, Encoding.UTF8.GetBytes(Heading + "\nDistinctive Name,unique@example.test,,Email,Given,2026-12-01,2027-12-01"));

        command.ToString().ShouldNotContain("Distinctive");
        command.ToString().ShouldNotContain("unique@");
        command.ToString().ShouldContain("Bytes = ");
    }
}
