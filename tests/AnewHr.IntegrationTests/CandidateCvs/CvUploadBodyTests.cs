using System.Net;
using System.Net.Http.Headers;
using System.Text;
using AnewHr.IntegrationTests.Support;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Shouldly;

namespace AnewHr.IntegrationTests.CandidateCvs;

/// <summary>
/// Spec 0015, fix round 1 (VERIFY F1, review L-3, L-4): the upload body is read only after the access check; every body
/// over the request limit answers 400 <c>cvs.too-large</c> — declared by its length or streamed in chunks, on the real
/// Kestrel server with its request size limit, not only on the test server — and a malformed form is damaged, not too large.
/// </summary>
[Trait("Category", "Integration")]
public sealed class CvUploadBodyTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string Boundary = "synthetic-boundary-0015";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Bed(PositionInstall Install, CvApi Cvs, string Sena, string Hilal) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => Install.DisposeAsync();
    }

    private async Task<Bed> InstallAsync(bool kestrel = false)
    {
        PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation(), configure: kestrel ? f => f.UseKestrelServer() : null);
        return new Bed(install, new CvApi(install), await install.TokenAsync("sena@acme.test"), await install.TokenAsync("hilal@acme.test"));
    }

    /// <summary>A multipart body of one part named <c>file</c> holding <paramref name="size"/> bytes, framed by hand.</summary>
    private static byte[] Multipart(long size)
    {
        byte[] head = Encoding.ASCII.GetBytes($"--{Boundary}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"cv.pdf\"\r\nContent-Type: application/octet-stream\r\n\r\n");
        byte[] tail = Encoding.ASCII.GetBytes($"\r\n--{Boundary}--\r\n");
        byte[] body = new byte[head.Length + size + tail.Length];
        head.CopyTo(body, 0);
        Array.Fill(body, (byte)'x', head.Length, (int)size);
        tail.CopyTo(body, head.Length + size);
        return body;
    }

    private static HttpContent Body(byte[] bytes, bool chunked)
    {
        HttpContent content = chunked ? new StreamContent(new NoLengthStream(bytes)) : new ByteArrayContent(bytes);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse($"multipart/form-data; boundary={Boundary}");
        return content;
    }

    private static Task<CvResult> UploadAsync(Bed bed, string? token, Guid candidate, HttpContent content) =>
        bed.Cvs.SendAsync(HttpMethod.Post, CvApi.Url(candidate), content, token);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task F1_on_kestrel_every_body_over_the_limit_answers_too_large_declared_or_streamed_and_nothing_is_stored(bool chunked)
    {
        await using Bed bed = await InstallAsync(kestrel: true);
        Guid candidate = await bed.Cvs.Candidates.RecordedAsync(bed.Sena);

        foreach (long size in new long[] { 5L * 1024 * 1024 + (70 * 1024), 6L * 1024 * 1024, 40L * 1024 * 1024 })
        {
            CvResult refused = await UploadAsync(bed, bed.Sena, candidate, Body(Multipart(size), chunked));
            (refused.Status, refused.Code).ShouldBe((HttpStatusCode.BadRequest, "cvs.too-large"), $"{size} bytes, chunked {chunked}");
        }

        (await bed.Cvs.StoredAsync()).ShouldBeEmpty();
        (await bed.Cvs.RecordsAsync()).ShouldBeEmpty();

        // The server still serves: a file within the limit is read.
        (await bed.Cvs.UploadAsync(bed.Sena, candidate, SyntheticCvs.EnglishPdf())).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task F1_a_file_part_over_5_MB_within_the_request_limit_is_too_large_by_the_extractor_s_rule()
    {
        await using Bed bed = await InstallAsync(kestrel: true);
        Guid candidate = await bed.Cvs.Candidates.RecordedAsync(bed.Sena);

        CvResult refused = await UploadAsync(bed, bed.Sena, candidate, Body(Multipart((5L * 1024 * 1024) + 1), chunked: false));

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.BadRequest, "cvs.too-large"));
    }

    [Fact]
    public async Task L3_a_caller_without_access_is_refused_before_the_body_is_read_with_the_pipeline_s_own_codes()
    {
        await using Bed bed = await InstallAsync();
        Guid candidate = await bed.Cvs.Candidates.RecordedAsync(bed.Sena);
        byte[] oversized = Multipart(6L * 1024 * 1024);
        byte[] malformed = Encoding.ASCII.GetBytes("not a multipart body at all");

        CvResult hiringManager = await UploadAsync(bed, bed.Hilal, candidate, Body(oversized, chunked: false));
        CvResult hiringManagerMalformed = await UploadAsync(bed, bed.Hilal, candidate, Body(malformed, chunked: false));
        CvResult anonymous = await UploadAsync(bed, null, candidate, Body(oversized, chunked: false));
        CvResult replace = await bed.Cvs.SendAsync(HttpMethod.Post, $"{CvApi.Url(candidate)}/{Guid.NewGuid()}/replace", Body(oversized, chunked: false), bed.Hilal);

        (hiringManager.Status, hiringManager.Code).ShouldBe((HttpStatusCode.Forbidden, "auth.forbidden"));
        (hiringManagerMalformed.Status, hiringManagerMalformed.Code).ShouldBe((HttpStatusCode.Forbidden, "auth.forbidden"));
        anonymous.Status.ShouldBe(HttpStatusCode.Unauthorized);
        (replace.Status, replace.Code).ShouldBe((HttpStatusCode.Forbidden, "auth.forbidden"));
    }

    [Theory]
    [InlineData("not a multipart body at all")]
    [InlineData("--synthetic-boundary-0015\r\nContent-Disposition: form-data; name=\"file\"; filename=\"cv.pdf\"\r\n\r\n%PDF-1.4 cut off inside the part")]
    public async Task L4_a_malformed_form_is_damaged_not_too_large(string body)
    {
        await using Bed bed = await InstallAsync();
        Guid candidate = await bed.Cvs.Candidates.RecordedAsync(bed.Sena);

        CvResult refused = await UploadAsync(bed, bed.Sena, candidate, Body(Encoding.ASCII.GetBytes(body), chunked: false));

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.BadRequest, "cvs.damaged"));
        (await bed.Cvs.StoredAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task L4_a_multipart_type_without_a_boundary_is_damaged()
    {
        await using Bed bed = await InstallAsync();
        Guid candidate = await bed.Cvs.Candidates.RecordedAsync(bed.Sena);
        var content = new ByteArrayContent(Encoding.ASCII.GetBytes("anything"));
        content.Headers.ContentType = MediaTypeHeaderValue.Parse("multipart/form-data");

        CvResult refused = await UploadAsync(bed, bed.Sena, candidate, content);

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.BadRequest, "cvs.damaged"));
    }

    /// <summary>A body without a declared length: the client sends it in chunks, so the server meets the limit while streaming.</summary>
    private sealed class NoLengthStream(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        public override bool CanSeek => false;

        public override long Length => throw new NotSupportedException();
    }
}
