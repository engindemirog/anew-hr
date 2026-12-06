using System.Security.Cryptography;
using AnewHr.Application.Common.Documents;
using AnewHr.Application.Features.CandidateCvs;
using AnewHr.Application.Features.CandidateCvs.Commands.RemoveCv;
using AnewHr.Application.Features.CandidateCvs.Commands.ReplaceCv;
using AnewHr.Application.Features.CandidateCvs.Commands.UploadCv;
using AnewHr.Application.Features.CandidateCvs.Queries.GetCv;
using AnewHr.Application.Features.CandidateCvs.Queries.GetCvEvidenceText;
using AnewHr.Application.Features.CandidateCvs.Queries.GetCvOriginal;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.Infrastructure.Documents;
using AnewHr.Infrastructure.Security;
using AnewHr.UnitTests.Candidates;
using AnewHr.UnitTests.Support;
using Microsoft.Extensions.Logging;

namespace AnewHr.UnitTests.CandidateCvs;

/// <summary>
/// Spec 0015's handlers over the spec 0010 candidate stand-in, an in-memory CV store, the real extractor and the real
/// sealer (both pure), and a log that keeps every line written.
/// </summary>
public sealed class CvTestBed
{
    public CvTestBed()
    {
        Candidates = new CandidateTestBed();
        Sealer = new AesGcmCvSealer(AesGcmCvSealerTests.Settings(RandomNumberGenerator.GetBytes(AuthSettings.SecretKeyBytes)));
    }

    public CandidateTestBed Candidates { get; }

    public InMemoryCandidateCvStore Store { get; } = new();

    public AesGcmCvSealer Sealer { get; }

    public CapturedLog Log { get; } = new();

    public CvLimits Limits { get; set; } = CvLimits.Default;

    public static CancellationToken Ct => CandidateTestBed.Ct;

    public DateOnly Today => Candidates.Today;

    public void ActAs(Role role) => Candidates.Actor = Candidates.As(role);

    public CvAttachment Attachment => new(
        Candidates.Actor, Candidates.Store, Store, Store, new CvTextExtractor(Limits, Candidates.Time), Sealer, Store, Candidates.Time, Limits, Log.For<CvAttachment>());

    public CvReading Reading => new(Candidates.Store, Store, Sealer, Candidates.Positions.Store, Candidates.Time, Log.For<CvReading>());

    public Candidate Seed(ConsentStatus consent = ConsentStatus.Given, DateOnly? retentionEndsOn = null, string fullName = "Ayşe Nur Yılmaz") =>
        Candidates.Seed(consent, retentionEndsOn, fullName);

    public Task<CandidateCvView> UploadAsync(Guid candidateId, byte[] file) =>
        new UploadCvCommandHandler(Attachment, Reading).Handle(new UploadCvCommand(candidateId, file), Ct);

    public Task<CandidateCvView> ReplaceAsync(Guid candidateId, Guid cvId, byte[] file) =>
        new ReplaceCvCommandHandler(Attachment, Reading).Handle(new ReplaceCvCommand(candidateId, cvId, file), Ct);

    public Task<CandidateCvView> RemoveAsync(Guid candidateId, Guid cvId) =>
        new RemoveCvCommandHandler(Attachment, Reading).Handle(new RemoveCvCommand(candidateId, cvId), Ct);

    public Task<CandidateCvView> ViewAsync(Guid candidateId) => new GetCvQueryHandler(Reading).Handle(new GetCvQuery(candidateId), Ct);

    public Task<CvOriginal> OriginalAsync(Guid candidateId, Guid cvId) => new GetCvOriginalQueryHandler(Reading).Handle(new GetCvOriginalQuery(candidateId, cvId), Ct);

    public Task<CvEvidenceTextView> EvidenceAsync(Guid candidateId, Guid cvId) =>
        new GetCvEvidenceTextQueryHandler(Reading).Handle(new GetCvEvidenceTextQuery(candidateId, cvId), Ct);

    /// <summary>Every line any logger of the bed wrote, formatted, with its exception's message.</summary>
    public sealed class CapturedLog
    {
        public List<string> Lines { get; } = [];

        public ILogger<T> For<T>() => new Logger<T>(this);

        private sealed class Logger<T>(CapturedLog log) : ILogger<T>
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                log.Lines.Add($"{logLevel}: {formatter(state, exception)} {exception?.Message}");
        }
    }
}
