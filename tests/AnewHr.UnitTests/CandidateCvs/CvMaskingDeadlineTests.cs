using System.Text.RegularExpressions;
using AnewHr.Application.Common.Documents;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.CandidateCvs;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using AnewHr.Infrastructure.Documents;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.UnitTests.CandidateCvs;

/// <summary>
/// Spec 0015, AC-2, fix round 3 (review L-2): masking runs under the reading's time limit on the one write path — time
/// passing while the text is masked, or a pattern's match timeout, refuses the file as too slow, and nothing is stored
/// or recorded, for a first upload and for a replacement.
/// </summary>
public sealed class CvMaskingDeadlineTests
{
    private readonly CvTestBed _bed = new();

    /// <summary>The write path with a clock that starts moving (or failing) once the file has been read: only masking sees it.</summary>
    private (CvAttachment Attachment, MaskingClock Clock) Attachment()
    {
        var clock = new MaskingClock(_bed.Candidates.Time);
        var extractor = new ReadThenStart(new CvTextExtractor(_bed.Limits, _bed.Candidates.Time), clock);
        return (new CvAttachment(_bed.Candidates.Actor, _bed.Candidates.Store, _bed.Store, _bed.Store, extractor, _bed.Sealer, _bed.Store, clock, _bed.Limits, _bed.Log.For<CvAttachment>()), clock);
    }

    [Theory]
    [InlineData(MaskingClock.Mode.Advancing)]
    [InlineData(MaskingClock.Mode.MatchTimeout)]
    public async Task AC2_L2_time_passing_while_a_first_cv_is_masked_refuses_it_as_too_slow_and_keeps_nothing(MaskingClock.Mode mode)
    {
        Candidate candidate = _bed.Seed();
        (CvAttachment attachment, MaskingClock clock) = Attachment();
        clock.OnceRead = mode;

        FileRefusedException refusal = await Should.ThrowAsync<FileRefusedException>(() => attachment.AttachAsync(candidate.Id, SyntheticCvs.EnglishPdf(), CvArrival.Upload, CvTestBed.Ct));

        refusal.Code.ShouldBe(FileRefusedException.TooSlow);
        clock.MaskingChecks.ShouldBeGreaterThan(0, "the refusal came from masking, after the file was read");
        _bed.Store.Cvs.ShouldBeEmpty();
        _bed.Store.Records.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(MaskingClock.Mode.Advancing)]
    [InlineData(MaskingClock.Mode.MatchTimeout)]
    public async Task AC2_L2_time_passing_while_a_replacement_is_masked_refuses_it_and_keeps_the_cv_the_screen_showed(MaskingClock.Mode mode)
    {
        Candidate candidate = _bed.Seed();
        CandidateCvView shown = await _bed.UploadAsync(candidate.Id, SyntheticCvs.TurkishPdf());
        (CvAttachment attachment, MaskingClock clock) = Attachment();
        clock.OnceRead = mode;

        FileRefusedException refusal = await Should.ThrowAsync<FileRefusedException>(() => attachment.ReplaceAsync(candidate.Id, shown.CvId!.Value, SyntheticCvs.EnglishPdf(), CvTestBed.Ct));

        refusal.Code.ShouldBe(FileRefusedException.TooSlow);
        clock.MaskingChecks.ShouldBeGreaterThan(0);
        _bed.Store.Cvs.Select(cv => cv.Id).ShouldBe([shown.CvId!.Value]);
        _bed.Store.Records.Select(r => r.Kind).ShouldBe([CandidateCvRecordKind.Uploaded]);
    }

    [Fact]
    public async Task AC1_L2_a_clock_that_does_not_move_lets_the_same_cv_through()
    {
        Candidate candidate = _bed.Seed();
        (CvAttachment attachment, MaskingClock clock) = Attachment();
        clock.OnceRead = MaskingClock.Mode.Still;

        await attachment.AttachAsync(candidate.Id, SyntheticCvs.EnglishPdf(), CvArrival.Upload, CvTestBed.Ct);

        clock.MaskingChecks.ShouldBeGreaterThan(0);
        _bed.Store.Cvs.Count.ShouldBe(1);
    }

    [Fact]
    public void AC2_L2_a_match_timeout_inside_masking_is_the_too_slow_refusal()
    {
        // The seam: the deadline callback runs inside the redactor's mapping, as every pattern does.
        Action timedOut = () => throw new RegexMatchTimeoutException("synthetic input", "synthetic pattern", TimeSpan.FromSeconds(1));

        Should.Throw<FileRefusedException>(() => EvidenceRedactor.Redact([new CvSection(1, "Synthetic evidence line")], new CvIdentity("Ayşe Nur Yılmaz", null, null), timedOut))
            .Code.ShouldBe(FileRefusedException.TooSlow);
    }

    /// <summary>Reads the file with the real extractor, then sets the clock going.</summary>
    private sealed class ReadThenStart(ICvTextExtractor inner, MaskingClock clock) : ICvTextExtractor
    {
        public CvExtraction Extract(byte[] file)
        {
            CvExtraction extraction = inner.Extract(file);
            clock.Started = true;
            return extraction;
        }
    }

    /// <summary>The bed's fake clock; once the file is read every timestamp asked for moves it on, or fails as a pattern's timeout.</summary>
    public sealed class MaskingClock(FakeTimeProvider inner) : TimeProvider
    {
        public enum Mode
        {
            Still,
            Advancing,
            MatchTimeout,
        }

        public Mode OnceRead { get; set; }

        public bool Started { get; set; }

        public int MaskingChecks { get; private set; }

        public override DateTimeOffset GetUtcNow() => inner.GetUtcNow();

        public override TimeZoneInfo LocalTimeZone => inner.LocalTimeZone;

        public override long TimestampFrequency => inner.TimestampFrequency;

        public override long GetTimestamp()
        {
            if (Started)
            {
                MaskingChecks++;
                switch (OnceRead)
                {
                    case Mode.Advancing:
                        inner.Advance(TimeSpan.FromSeconds(3));
                        break;
                    case Mode.MatchTimeout:
                        throw new RegexMatchTimeoutException("synthetic input", "synthetic pattern", TimeSpan.FromSeconds(1));
                    case Mode.Still:
                        break;
                }
            }

            return inner.GetTimestamp();
        }
    }
}
