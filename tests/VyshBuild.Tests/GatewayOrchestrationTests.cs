using System.Text;
using VyshBuild.ApiGateway;
using VyshBuild.Shared;
using Xunit;

namespace VyshBuild.Tests;

/// <summary>
/// Тесты оркестратора API Gateway: сквозной сценарий, отказ Store и компенсация при отказе Analysis.
/// </summary>
public class GatewayOrchestrationTests
{
    [Fact]
    public async Task SubmitAsync_HappyPath_CallsStoreThenAnalyzeAndReturnsCombinedResult()
    {
        var store = new FakeFileStoringClient();
        var analyze = new FakeFileAnalysisClient();
        var orchestrator = new SubmissionOrchestrator(store, analyze);

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes("code"));
        var result = await orchestrator.SubmitAsync(
            "ST-1",
            "Иванов Алексей",
            "HW-3",
            "hw3.zip",
            "application/zip",
            stream,
            stream.Length);

        Assert.Equal("SUB-100", result.SubmissionId);
        Assert.Equal("ART-100", result.Artifact.ArtifactId);
        Assert.Equal("Green", result.Report.Status);
        Assert.True(result.Report.IsSuccess);
        Assert.Equal("/api/submissions/SUB-100/card", result.CardUrl);
        Assert.Equal("/api/artifacts/ART-100/download", result.DownloadUrl);
        Assert.Empty(store.DeletedArtifactIds);
    }

    [Fact]
    public async Task SubmitAsync_WhenStoreDown_ThrowsDownstreamServiceException()
    {
        var store = new FakeFileStoringClient { FailOnUpload = true };
        var analyze = new FakeFileAnalysisClient();
        var orchestrator = new SubmissionOrchestrator(store, analyze);

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes("code"));

        var ex = await Assert.ThrowsAsync<DownstreamServiceException>(() =>
            orchestrator.SubmitAsync("ST-1", "Иванов", "HW-3", "hw3.zip", "application/zip", stream, stream.Length));

        Assert.Equal("FileStoringService", ex.ServiceName);
        Assert.Equal(503, ex.StatusCode);
    }

    [Fact]
    public async Task SubmitAsync_WhenAnalysisDown_CompensatesByDeletingUploadedArtifact()
    {
        var store = new FakeFileStoringClient();
        var analyze = new FakeFileAnalysisClient { FailOnAnalyze = true };
        var orchestrator = new SubmissionOrchestrator(store, analyze);

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes("code"));

        var ex = await Assert.ThrowsAsync<DownstreamServiceException>(() =>
            orchestrator.SubmitAsync("ST-1", "Иванов", "HW-3", "hw3.zip", "application/zip", stream, stream.Length));

        Assert.Equal("FileAnalysisService", ex.ServiceName);
        Assert.Equal(503, ex.StatusCode);
        Assert.True(ex.CompensatedArtifactDeleted);
        Assert.Contains("ART-100", store.DeletedArtifactIds);
    }

    [Fact]
    public async Task SubmitAsync_WhenAnalysisOutcomeUnknown_PreservesArtifactAndReturnsItsId()
    {
        var store = new FakeFileStoringClient();
        var analyze = new FakeFileAnalysisClient { FailOnAnalyze = true, AnalysisCouldHaveCommitted = true };
        var orchestrator = new SubmissionOrchestrator(store, analyze);
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes("code"));

        var ex = await Assert.ThrowsAsync<DownstreamServiceException>(() =>
            orchestrator.SubmitAsync("ST-1", "Иванов", "HW-3", "hw3.zip", "application/zip", stream, stream.Length));

        Assert.False(ex.CompensatedArtifactDeleted);
        Assert.Equal("ART-100", ex.ArtifactId);
        Assert.Empty(store.DeletedArtifactIds);
    }

    [Fact]
    public async Task SubmitAsync_WhenFileEmpty_ThrowsArgumentException()
    {
        var orchestrator = new SubmissionOrchestrator(new FakeFileStoringClient(), new FakeFileAnalysisClient());

        await using var empty = new MemoryStream();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            orchestrator.SubmitAsync("ST-1", "Иванов", "HW-3", "empty.zip", "application/zip", empty, 0));
    }

    private sealed class FakeFileStoringClient : IFileStoringClient
    {
        public bool FailOnUpload { get; set; }
        public List<string> DeletedArtifactIds { get; } = new();

        public Task<ArtifactDto> UploadArtifactAsync(string fileName, string contentType, Stream content, CancellationToken ct = default)
        {
            if (FailOnUpload)
                throw new DownstreamServiceException("FileStoringService", 503, "Store недоступен");

            return Task.FromResult(new ArtifactDto("ART-100", fileName, contentType, content.Length, "abc123", DateTime.UtcNow));
        }

        public Task<bool> DeleteArtifactAsync(string artifactId, CancellationToken ct = default)
        {
            DeletedArtifactIds.Add(artifactId);
            return Task.FromResult(true);
        }

        public Task<ArtifactDto?> GetArtifactMetadataAsync(string artifactId, CancellationToken ct = default) =>
            Task.FromResult<ArtifactDto?>(null);

        public Task<(Stream Content, string ContentType, string FileName)?> DownloadArtifactAsync(string artifactId, CancellationToken ct = default) =>
            Task.FromResult<(Stream Content, string ContentType, string FileName)?>(null);

        public Task<bool> IsHealthyAsync(CancellationToken ct = default) => Task.FromResult(true);
    }

    private sealed class FakeFileAnalysisClient : IFileAnalysisClient
    {
        public bool FailOnAnalyze { get; set; }
        public bool AnalysisCouldHaveCommitted { get; set; }

        public Task<BuildReportDto> AnalyzeSubmissionAsync(AnalyzeSubmissionRequest request, CancellationToken ct = default)
        {
            if (FailOnAnalyze)
                throw new DownstreamServiceException("FileAnalysisService", 503, "Analysis недоступен",
                    analysisDefinitelyFailed: !AnalysisCouldHaveCommitted);

            return Task.FromResult(new BuildReportDto(
                "REP-100",
                "SUB-100",
                request.AssignmentId,
                request.StudentId,
                request.StudentName,
                request.ArtifactId,
                request.OriginalFileName,
                1,
                "Green",
                true,
                "OK",
                "C# / .NET",
                Array.Empty<BuildCheckItemDto>(),
                "BUILD SUCCEEDED",
                DateTime.UtcNow));
        }

        public Task<BuildReportDto?> GetReportBySubmissionIdAsync(string submissionId, CancellationToken ct = default) =>
            Task.FromResult<BuildReportDto?>(null);

        public Task<BuildReportDto?> GetReportByArtifactIdAsync(string artifactId, CancellationToken ct = default) =>
            Task.FromResult<BuildReportDto?>(null);

        public Task<string?> GetBuildCardHtmlAsync(string submissionId, CancellationToken ct = default) =>
            Task.FromResult<string?>(null);

        public Task<AssignmentReportsSummaryDto> GetAssignmentReportsAsync(string assignmentId, bool latestOnly, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<string> GetAssignmentDashboardHtmlAsync(string assignmentId, bool latestOnly, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> IsHealthyAsync(CancellationToken ct = default) => Task.FromResult(true);
    }
}
