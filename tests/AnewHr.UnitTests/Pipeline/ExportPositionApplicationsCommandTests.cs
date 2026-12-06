using System.Text;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Localization;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Application.Features.Pipeline;
using AnewHr.Application.Features.Pipeline.Commands.ExportPositionApplications;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Localization;
using AnewHr.Domain.Recruiting;
using AnewHr.Infrastructure.Localization;
using AnewHr.UnitTests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace AnewHr.UnitTests.Pipeline;

/// <summary>
/// Spec 0021 at the handler (AC-1, AC-2, AC-4, AC-5, AC-6): the board's set minus ended retention, oldest first, at
/// most 500; the person's language; one entry with its counts saved before the file is answered, none on a refusal or
/// a failed save; the file name and nothing but masked values.
/// </summary>
public sealed class ExportPositionApplicationsCommandTests
{
    private readonly PipelineTestBed _bed = new();

    private string _language = LanguageTag.English;

    private static CancellationToken Ct => PipelineTestBed.Ct;

    private ExportPositionApplicationsCommandHandler Handler()
    {
        var languages = InMemoryLanguageStore.WithBuiltIns(_bed.Candidates.TenantId, _bed.Time.GetUtcNow());
        return new ExportPositionApplicationsCommandHandler(
            _bed.Actor,
            _bed.Candidates.Positions.Visibility,
            _bed.Candidates.Positions.Store,
            _bed.Log,
            new FixedLanguage(() => _language),
            new ProductTexts(new EmbeddedBundledTexts(), languages, languages),
            _bed.Log,
            _bed.Log,
            _bed.Time,
            NullLogger<ExportPositionApplicationsCommandHandler>.Instance);
    }

    private Task<ExportedFile> ExportAsync(Position? position = null, string separator = "Comma") =>
        Handler().Handle(new ExportPositionApplicationsCommand((position ?? _bed.Position).Id, separator), Ct);

    private static string[] Lines(ExportedFile file) => new UTF8Encoding(false).GetString(file.Content, 3, file.Content.Length - 3).Split("\r\n")[..^1];

    private static string[] Cells(string line) => line.Split(',');

    [Fact]
    public async Task AC1_an_HR_Specialist_gets_every_application_of_the_board_oldest_first_with_the_nine_columns()
    {
        _bed.Actor = _bed.As(Role.HrSpecialist);
        JobApplication first = await _bed.ApplyAsync();
        JobApplication second = await _bed.ApplyAsync();
        JobApplication third = await _bed.ApplyAsync();
        await _bed.MoveAsync(second, ApplicationStage.Interview);
        await _bed.ArchiveAsync(third, ArchiveReason.CandidateWithdrew);

        ExportedFile file = await ExportAsync();

        string[] lines = Lines(file);
        lines[0].ShouldBe("Position,Position title,Application,Stage,Status,Archive reason,Applied on (UTC),In stage since (UTC),Archived on (UTC)");
        lines.Length.ShouldBe(4);
        string today = _bed.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        Cells(lines[1]).ShouldBe([_bed.Position.BusinessId, "Backend Developer", BusinessIdOf(first), "Screening", "Active", "", today, today, ""]);
        Cells(lines[2])[2..6].ShouldBe([BusinessIdOf(second), "Interview", "Active", ""]);
        Cells(lines[3])[2..6].ShouldBe([BusinessIdOf(third), "Screening", "Archived", "Candidate withdrew"]);
        Cells(lines[3])[8].ShouldBe(today);
        (file.RowsWritten, file.RowsLeftOut).ShouldBe((3, 0));
    }

    [Fact]
    public async Task AC1_an_HR_Manager_in_Turkish_gets_Turkish_headings_and_values_and_the_semicolon_file()
    {
        _bed.Actor = _bed.As(Role.HrManager);
        _language = LanguageTag.Turkish;
        JobApplication application = await _bed.ApplyAsync();
        await _bed.ArchiveAsync(application, ArchiveReason.OfferDeclined);

        string[] lines = Lines(await ExportAsync(separator: "Semicolon"));

        lines[0].ShouldBe("Pozisyon;Pozisyon başlığı;Başvuru;Aşama;Durum;Arşivleme nedeni;Başvuru tarihi (UTC);Aşamaya giriş tarihi (UTC);Arşivlenme tarihi (UTC)");
        lines[1].Split(';')[3..6].ShouldBe(["Ön değerlendirme", "Arşivlendi", "Teklif reddedildi"]);
    }

    [Fact]
    public async Task AC1_the_file_is_named_after_the_position_and_the_UTC_date()
    {
        _bed.Actor = _bed.As(Role.HrSpecialist);
        _bed.Time.SetUtcNow(new DateTimeOffset(2026, 12, 6, 23, 30, 0, TimeSpan.Zero));

        ExportedFile file = await ExportAsync();

        file.FileName.ShouldBe($"{_bed.Position.BusinessId}_2026-12-06.csv");
        file.ToString().ShouldNotContain("Backend Developer");
    }

    [Fact]
    public async Task AC4_a_candidate_whose_retention_ended_yesterday_is_left_out_and_counted_one_ending_today_is_kept()
    {
        _bed.Actor = _bed.As(Role.HrSpecialist);
        JobApplication endsToday = await _bed.ApplyAsync(retentionEndsOn: _bed.Today.AddDays(1));
        JobApplication endedYesterday = await _bed.ApplyAsync(retentionEndsOn: _bed.Today);
        _bed.Time.SetUtcNow(new DateTimeOffset(_bed.Today.AddDays(1), new TimeOnly(0, 0, 1), TimeSpan.Zero));

        ExportedFile file = await ExportAsync();

        string all = string.Join('\n', Lines(file));
        all.ShouldContain(BusinessIdOf(endsToday));
        all.ShouldNotContain(BusinessIdOf(endedYesterday));
        (file.RowsWritten, file.RowsLeftOut).ShouldBe((1, 1));
        AuditExportDetail detail = _bed.Log.Exports.Single().Detail;
        (detail.RowsWritten, detail.RowsLeftOut).ShouldBe(((short)1, (short)1));
    }

    [Fact]
    public async Task AC4_a_position_with_501_applications_gives_the_500_oldest()
    {
        _bed.Actor = _bed.As(Role.HrSpecialist);
        List<JobApplication> applications = [];
        for (int i = 0; i < 501; i++)
        {
            applications.Add(await _bed.ApplyAsync());
        }

        ExportedFile file = await ExportAsync();

        string[] lines = Lines(file);
        lines.Length.ShouldBe(501);
        Cells(lines[1])[2].ShouldBe(BusinessIdOf(applications[0]));
        Cells(lines[500])[2].ShouldBe(BusinessIdOf(applications[499]));
        string.Join('\n', lines).ShouldNotContain(BusinessIdOf(applications[500]) + ",");
        (file.RowsWritten, file.RowsLeftOut).ShouldBe((500, 0));
    }

    [Fact]
    public async Task AC4_no_applications_or_only_ended_ones_give_the_heading_row_only_and_are_recorded_with_zero_rows()
    {
        _bed.Actor = _bed.As(Role.HrSpecialist);
        Position empty = _bed.Candidates.Positions.Seed(PositionStatus.Closed);
        await _bed.ApplyAsync(retentionEndsOn: _bed.Today);
        _bed.Time.Advance(TimeSpan.FromDays(1));

        ExportedFile none = await ExportAsync(empty);
        ExportedFile allLeftOut = await ExportAsync();

        Lines(none).Length.ShouldBe(1);
        Lines(allLeftOut).Length.ShouldBe(1);
        (none.RowsWritten, none.RowsLeftOut, allLeftOut.RowsWritten, allLeftOut.RowsLeftOut).ShouldBe((0, 0, 0, 1));
        _bed.Log.Exports.Select(e => (e.Entry.PositionId, e.Detail.RowsWritten, e.Detail.RowsLeftOut))
            .ShouldBe([((Guid?)empty.Id, (short)0, (short)0), ((Guid?)_bed.Position.Id, (short)0, (short)1)]);
    }

    [Fact]
    public async Task AC5_each_export_appends_one_entry_with_the_actor_time_position_and_counts_saved_before_the_file_is_answered()
    {
        FakeCurrentUser specialist = _bed.As(Role.HrSpecialist);
        _bed.Actor = specialist;
        await _bed.ApplyAsync();
        int decisions = _bed.Log.Entries.Count;
        DateTimeOffset now = _bed.Time.GetUtcNow();

        await ExportAsync();
        await ExportAsync(separator: "Semicolon");

        _bed.Log.Exports.Count.ShouldBe(2);
        _bed.Log.Entries.Count.ShouldBe(decisions, "an export is not a decision");
        (AuditLogEntry entry, AuditExportDetail detail) = _bed.Log.Exports[0];
        (entry.Action, entry.ActorUserId, entry.TenantId, entry.PositionId, entry.At).ShouldBe((AuditAction.ApplicationsExported, specialist.UserId!.Value, _bed.Position.TenantId, (Guid?)_bed.Position.Id, now));
        (entry.ApplicationId, entry.CandidateBusinessId).ShouldBe((null, null));
        (detail.AuditEntryId, detail.RowsWritten, detail.RowsLeftOut).ShouldBe((entry.Id, (short)1, (short)0));
        _bed.Log.Calls.Where(c => c is "append-export" or "save").ShouldBe(["append-export", "save", "append-export", "save"]);
    }

    [Fact]
    public async Task AC5_when_the_entry_cannot_be_saved_the_export_fails_and_answers_no_file()
    {
        _bed.Actor = _bed.As(Role.HrSpecialist);
        await _bed.ApplyAsync();
        _bed.Log.FailOnNextSave = new InvalidOperationException("database unavailable");

        await Should.ThrowAsync<InvalidOperationException>(ExportAsync());

        _bed.Log.Exports.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC6_another_organizations_or_an_unknown_position_is_not_found_and_appends_nothing()
    {
        _bed.Actor = _bed.As(Role.HrManager);

        await Should.ThrowAsync<NotFoundException>(Handler().Handle(new ExportPositionApplicationsCommand(Guid.NewGuid(), "Comma"), Ct));

        _bed.Log.Exports.ShouldBeEmpty();
    }

    [Fact]
    public void AC6_only_HR_Specialists_and_HR_Managers_may_export()
    {
        new ExportPositionApplicationsCommand(Guid.NewGuid(), "Comma").Roles.ShouldBe(["HrSpecialist", "HrManager"], ignoreOrder: true);
    }

    [Theory]
    [InlineData("Comma", true)]
    [InlineData("Semicolon", true)]
    [InlineData("comma", false)]
    [InlineData("Tab", false)]
    [InlineData(",", false)]
    [InlineData("", false)]
    [InlineData("0", false)]
    public void AC6_the_separator_is_exactly_comma_or_semicolon(string separator, bool valid)
    {
        new ExportPositionApplicationsCommandValidator().Validate(new ExportPositionApplicationsCommand(Guid.NewGuid(), separator)).IsValid.ShouldBe(valid);
    }

    [Fact]
    public async Task AC2_the_file_holds_no_name_or_contact_data_of_the_candidate()
    {
        _bed.Actor = _bed.As(Role.HrSpecialist);
        await _bed.ApplyAsync();
        Candidate candidate = _bed.Candidates.Store.Candidates.Single();

        string all = Encoding.UTF8.GetString((await ExportAsync()).Content);

        all.ShouldNotContain(candidate.FullName);
        all.ShouldNotContain(candidate.Email!);
        all.ShouldNotContain("Yılmaz");
    }

    [Fact]
    public void AC2_the_row_the_export_reads_holds_no_text_but_the_candidates_business_id()
    {
        typeof(PipelineCardView).GetProperties().Where(p => p.PropertyType == typeof(string)).Select(p => p.Name)
            .ShouldBe([nameof(PipelineCardView.CandidateBusinessId)]);
    }

    private string BusinessIdOf(JobApplication application) => _bed.Candidates.Store.Candidates.Single(c => c.Id == application.CandidateId).BusinessId;

    private sealed class FixedLanguage(Func<string> tag) : IAskerLanguage
    {
        public Task<string> TagAsync(CancellationToken cancellationToken) => Task.FromResult(tag());
    }
}
