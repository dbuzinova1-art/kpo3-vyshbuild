using Microsoft.Extensions.Configuration;
using System.Text.Json;
using VyshBuild.FileAnalysisService;
using VyshBuild.Shared;
using Xunit;

namespace VyshBuild.Tests;

/// <summary>
/// Тесты хранилища сдач и аналитики преподавателя по заданию (включая повторные попытки).
/// </summary>
public class AnalysisRepositoryTests
{
    private static JsonAnalysisRepository CreateTempRepository(out DirectoryInfo tempDir)
    {
        tempDir = Directory.CreateTempSubdirectory();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Storage:RootPath"] = tempDir.FullName
            })
            .Build();

        return new JsonAnalysisRepository(config);
    }

    private static BuildReport CreateReport(
        string subId,
        string studentId,
        string assignmentId,
        int attempt,
        BuildStatus status,
        bool isSuccess) =>
        new(
            "REP-" + subId,
            subId,
            assignmentId,
            studentId,
            studentId,
            "ART-" + subId,
            "hw.zip",
            attempt,
            status,
            isSuccess,
            "Summary",
            "C# / .NET",
            Array.Empty<BuildCheckItem>(),
            "Log",
            DateTime.UtcNow);

    [Fact]
    public async Task MultipleAttempts_IncrementsAttemptNumber_AndLatestOnlyFiltersCorrectly()
    {
        var repo = CreateTempRepository(out var tempDir);
        try
        {
            var first = await repo.AnalyzeAndSaveAsync(
                new AnalyzeSubmissionRequest("ST-1", "Иванов", "HW-3", "ART-1", "bad.zip", 3),
                new HeuristicBuildAnalyzer(), "bad"u8.ToArray());
            var second = await repo.AnalyzeAndSaveAsync(
                new AnalyzeSubmissionRequest("st-1", "Иванов", "hw-3", "ART-2", "main.py", 8),
                new HeuristicBuildAnalyzer(), "print(1)"u8.ToArray());
            Assert.Equal(1, first.AttemptNumber);
            Assert.Equal(2, second.AttemptNumber);

            var allSummary = await repo.GetAssignmentSummaryAsync("HW-3", latestOnly: false);
            Assert.Equal(2, allSummary.TotalSubmissions);
            Assert.Equal(1, allSummary.YellowCount);
            Assert.Equal(1, allSummary.RedCount);
            Assert.Equal(50.0, allSummary.SuccessRatePercent);

            var latestSummary = await repo.GetAssignmentSummaryAsync("HW-3", latestOnly: true);
            Assert.Equal(1, latestSummary.TotalSubmissions);
            Assert.Equal(1, latestSummary.YellowCount);
            Assert.Equal(0, latestSummary.RedCount);
            Assert.Equal(100.0, latestSummary.SuccessRatePercent);
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ParallelSubmissions_GetUniqueAttempts_AndRepeatedArtifactGetsSameReport()
    {
        var repo = CreateTempRepository(out var tempDir);
        try
        {
            var analyzer = new HeuristicBuildAnalyzer();
            var content = "print(1)"u8.ToArray();
            var requests = Enumerable.Range(1, 12).Select(i =>
                new AnalyzeSubmissionRequest("ST-1", "Иванов", "HW-3", $"ART-{i}", "main.py", content.Length)).ToArray();
            var reports = await Task.WhenAll(requests.Select(request => repo.AnalyzeAndSaveAsync(request, analyzer, content)));
            Assert.Equal(Enumerable.Range(1, 12), reports.Select(report => report.AttemptNumber).Order());

            var repeated = await repo.AnalyzeAndSaveAsync(requests[0], analyzer, content);
            Assert.Equal(reports[0].ReportId, repeated.ReportId);
            Assert.Equal(repeated.SubmissionId, (await repo.GetReportByArtifactIdAsync("ART-1"))?.SubmissionId);
            Assert.Equal(12, (await repo.GetAssignmentSummaryAsync("HW-3")).TotalSubmissions);
            Assert.Equal(12, Assert.Single((await repo.GetAssignmentSummaryAsync("HW-3", true)).Reports).AttemptNumber);
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task LegacyFiles_AreReadAndPreservedWhenNextSubmissionIsSaved()
    {
        var repo = CreateTempRepository(out var tempDir);
        try
        {
            var submission = new Submission("SUB-OLD", "ST-1", "Иванов", "HW-3", "ART-SUB-OLD",
                "hw.zip", 3, DateTime.UtcNow);
            var report = CreateReport("SUB-OLD", "ST-1", "HW-3", 3, BuildStatus.Green, true);
            await File.WriteAllTextAsync(Path.Combine(tempDir.FullName, "submissions.json"), JsonSerializer.Serialize(new[] { submission }));
            await File.WriteAllTextAsync(Path.Combine(tempDir.FullName, "reports.json"), JsonSerializer.Serialize(new[] { report }));

            Assert.Equal(report.ReportId, (await repo.GetReportBySubmissionIdAsync("SUB-OLD"))?.ReportId);
            var next = await repo.AnalyzeAndSaveAsync(
                new AnalyzeSubmissionRequest("ST-1", "Иванов", "HW-3", "ART-NEW", "main.py", 8),
                new HeuristicBuildAnalyzer(), "print(1)"u8.ToArray());

            Assert.Equal(4, next.AttemptNumber);
            Assert.True(File.Exists(Path.Combine(tempDir.FullName, "analysis.json")));
            Assert.Equal(report.ReportId, (await repo.GetReportBySubmissionIdAsync("SUB-OLD"))?.ReportId);
            Assert.Equal(2, (await repo.GetAssignmentSummaryAsync("HW-3")).TotalSubmissions);
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task FailedCommit_LeavesNoSubmissionOrReport_AndDoesNotConsumeAttemptNumber()
    {
        var repo = CreateTempRepository(out var tempDir);
        try
        {
            var snapshotPath = Path.Combine(tempDir.FullName, "analysis.json");
            Directory.CreateDirectory(snapshotPath);
            var request = new AnalyzeSubmissionRequest("ST-1", "Иванов", "HW-3", "ART-1", "main.py", 8);
            var analyzer = new HeuristicBuildAnalyzer();
            var content = "print(1)"u8.ToArray();

            var failure = await Record.ExceptionAsync(() => repo.AnalyzeAndSaveAsync(request, analyzer, content));
            Assert.True(failure is IOException or UnauthorizedAccessException, failure?.ToString());
            Directory.Delete(snapshotPath);
            Assert.Null(await repo.GetReportByArtifactIdAsync(request.ArtifactId));
            Assert.Equal(0, (await repo.GetAssignmentSummaryAsync("HW-3")).TotalSubmissions);
            Assert.False(File.Exists(snapshotPath + ".tmp"));

            var report = await repo.AnalyzeAndSaveAsync(request, analyzer, content);
            Assert.Equal(1, report.AttemptNumber);
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }
}
