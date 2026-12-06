using System.Globalization;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Localization;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Candidates;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using FluentValidation;
using Microsoft.Extensions.Logging;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Pipeline.Commands.ExportPositionApplications;

/// <summary>
/// HR exports one position's applications as a CSV file (spec 0021, Requirements 1–7): the board's set, masked, minus
/// the applications whose candidate's retention end has passed, in the person's language, with the chosen separator.
/// A command, not a query: it appends one audit log entry (S6). Only HR Specialists and HR Managers — the Hiring
/// Manager, Administrators and Employees are refused before any lookup (S5, AC-6).
/// </summary>
public sealed record ExportPositionApplicationsCommand(Guid PositionId, string Separator) : IRequest<ExportedFile>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    public override string ToString() => $"{nameof(ExportPositionApplicationsCommand)} {{ PositionId = {PositionId}, Separator = {Separator} }}";
}

/// <summary>
/// The file and what the person is told (spec 0021, Requirement 7): rows written and rows left out for retention.
/// The name is <c>&lt;position business id&gt;_&lt;UTC date&gt;.csv</c>: no title, no person.
/// </summary>
public sealed record ExportedFile(byte[] Content, string FileName, int RowsWritten, int RowsLeftOut)
{
    /// <summary>The content holds the position's title: the text form leaves the bytes out.</summary>
    public override string ToString() => $"{nameof(ExportedFile)} {{ FileName = {FileName}, RowsWritten = {RowsWritten}, RowsLeftOut = {RowsLeftOut} }}";
}

/// <summary>The separator is exactly one of the two offered (spec 0021, AC-6: anything else is a 400).</summary>
public sealed class ExportPositionApplicationsCommandValidator : AbstractValidator<ExportPositionApplicationsCommand>
{
    public const string SeparatorInvalid = "export.separator-invalid";

    public ExportPositionApplicationsCommandValidator()
    {
        RuleFor(c => c.Separator).Cascade(CascadeMode.Stop)
            .Must(s => !CandidateContentRules.IsBlank(s)).WithMessage("validation.required")
            .Must(s => CandidateContentRules.TryParse<CsvSeparator>(s, out _)).WithMessage(SeparatorInvalid);
    }
}

/// <summary>
/// In order (spec 0021, Clarify, Recorded; plan 0021, Risks):
/// <list type="number">
/// <item>the position through the row rule (another organization's, or an unknown one, is not found);</item>
/// <item>the clock once: the export's time, its file name's date and the retention day (plan amendment A-1);</item>
/// <item>the board's read, masked (ids, stages, reasons, dates and a retention flag only), minus ended retention;</item>
/// <item>the texts of the person's language with the product's fallback, and the file built in memory;</item>
/// <item>the entry and its counts appended and saved — only then the file is answered, so an export that cannot be
/// recorded sends nothing (AC-5).</item>
/// </list>
/// Nothing is locked: an export reads a moment of the board (plan 0021, Risks, Concurrency).
/// </summary>
public sealed partial class ExportPositionApplicationsCommandHandler(
    ICurrentUser currentUser,
    PositionVisibility visibility,
    IPositionRepository positions,
    IPipelineRepository pipeline,
    IAskerLanguage askerLanguage,
    IProductTexts productTexts,
    IAuditLog auditLog,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<ExportPositionApplicationsCommandHandler> logger)
    : IRequestHandler<ExportPositionApplicationsCommand, ExportedFile>
{
    public async Task<ExportedFile> Handle(ExportPositionApplicationsCommand request, CancellationToken cancellationToken)
    {
        Guid actor = currentUser.UserId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);
        CsvSeparator separator = CandidateContentRules.Parse<CsvSeparator>(request.Separator);
        Position position = await positions.FindAsync(request.PositionId, visibility.Scope, cancellationToken) ?? throw new NotFoundException();

        DateTimeOffset now = timeProvider.GetUtcNow();
        DateOnly today = DateOnly.FromDateTime(now.UtcDateTime);
        IReadOnlyList<PipelineCardView> board = await pipeline.ListForPositionAsync(position.Id, today, cancellationToken);
        PipelineCardView[] kept = [.. board.Where(card => !card.RetentionEnded)];
        int leftOut = board.Count - kept.Length;

        Func<string, string> text = await productTexts.ForAsync(await askerLanguage.TagAsync(cancellationToken), cancellationToken);
        byte[] content = PipelineCsv.Write(separator, text, position.BusinessId, position.Title, kept);

        AuditLogEntry entry = AuditLogEntry.ForExport(Guid.CreateVersion7(now), position.TenantId, actor, position.Id, now);
        auditLog.Append(entry, new AuditExportDetail(entry, kept.Length, leftOut));
        await unitOfWork.SaveChangesAsync(cancellationToken);

        LogExported(logger, position.BusinessId, kept.Length, leftOut);
        return new ExportedFile(content, FileNameOf(position.BusinessId, today), kept.Length, leftOut);
    }

    /// <summary><c>POZ-2026-001_2026-12-06.csv</c> (spec 0021, Clarify, File name).</summary>
    public static string FileNameOf(string positionBusinessId, DateOnly day) =>
        $"{positionBusinessId}_{day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.csv";

    // The position by business id only: no title, no candidate (docs/security.md, Logs; AC-2).
    [LoggerMessage(Level = LogLevel.Information, Message = "Applications of position {PositionBusinessId} exported: {RowsWritten} rows, {RowsLeftOut} left out for retention")]
    private static partial void LogExported(ILogger logger, string positionBusinessId, int rowsWritten, int rowsLeftOut);
}
