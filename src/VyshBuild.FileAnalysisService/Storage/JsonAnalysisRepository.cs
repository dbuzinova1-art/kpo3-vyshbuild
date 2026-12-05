using System.Text.Encodings.Web;
using System.Text.Json;
using VyshBuild.Shared;

namespace VyshBuild.FileAnalysisService;

/// <summary>
/// Изолированное хранилище File Analysis Service (в Docker монтируется в отдельный volume).
/// Сохраняет сдачу и отчёт одним атомарным обновлением снимка.
/// </summary>
public sealed class JsonAnalysisRepository : IAnalysisRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly string _submissionsPath;
    private readonly string _reportsPath;
    private readonly string _snapshotPath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public JsonAnalysisRepository(IConfiguration configuration)
    {
        var rootPath = configuration["Storage:RootPath"] ?? "data/analysis";
        Directory.CreateDirectory(rootPath);

        _submissionsPath = Path.Combine(rootPath, "submissions.json");
        _reportsPath = Path.Combine(rootPath, "reports.json");
        _snapshotPath = Path.Combine(rootPath, "analysis.json");
    }

    public async Task<BuildReport> AnalyzeAndSaveAsync(
        AnalyzeSubmissionRequest request, IBuildAnalyzer analyzer, byte[] content, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var snapshot = await LoadSnapshotAsync(ct);
            var artifactId = request.ArtifactId.Trim();
            var existing = snapshot.Reports.FirstOrDefault(r =>
                string.Equals(r.ArtifactId, artifactId, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
                return existing;

            var studentId = request.StudentId.Trim();
            var assignmentId = request.AssignmentId.Trim();
            var lastAttempt = snapshot.Submissions
                .Where(s => string.Equals(s.StudentId, studentId, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(s.AssignmentId, assignmentId, StringComparison.OrdinalIgnoreCase))
                .Select(s => s.AttemptNumber)
                .DefaultIfEmpty(0)
                .Max();
            var now = DateTime.UtcNow;
            var submission = new Submission($"SUB-{now:yyyyMMdd}-{Guid.NewGuid():N}",
                studentId, request.StudentName, assignmentId, artifactId, request.OriginalFileName, lastAttempt + 1, now);
            var report = analyzer.Analyze(submission, content, ct);
            snapshot.Submissions.Add(submission);
            snapshot.Reports.Add(report);
            await SaveSnapshotAsync(snapshot, ct);
            return report;
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<BuildReport?> GetReportBySubmissionIdAsync(string submissionId, CancellationToken ct = default) =>
        FindReportAsync(report => string.Equals(report.SubmissionId, submissionId.Trim(), StringComparison.OrdinalIgnoreCase), ct);

    public Task<BuildReport?> GetReportByArtifactIdAsync(string artifactId, CancellationToken ct = default) =>
        FindReportAsync(report => string.Equals(report.ArtifactId, artifactId.Trim(), StringComparison.OrdinalIgnoreCase), ct);

    private async Task<BuildReport?> FindReportAsync(Func<BuildReport, bool> matches, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var snapshot = await LoadSnapshotAsync(ct);
            return snapshot.Reports.FirstOrDefault(matches);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<AssignmentReportsSummaryDto> GetAssignmentSummaryAsync(
        string assignmentId,
        bool latestOnly = false,
        CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var normalizedAssignment = assignmentId.Trim();
            var snapshot = await LoadSnapshotAsync(ct);

            var matching = snapshot.Reports
                .Where(r => string.Equals(r.AssignmentId, normalizedAssignment, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(r => r.CreatedAtUtc)
                .ToList();

            if (latestOnly)
            {
                matching = matching
                    .GroupBy(r => r.StudentId, StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.OrderByDescending(r => r.AttemptNumber).ThenByDescending(r => r.CreatedAtUtc).First())
                    .OrderBy(r => r.StudentId, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            int total = matching.Count;
            int green = matching.Count(r => r.Status == BuildStatus.Green);
            int yellow = matching.Count(r => r.Status == BuildStatus.Yellow);
            int red = matching.Count(r => r.Status == BuildStatus.Red);
            int passed = matching.Count(r => r.IsSuccess);
            double rate = total == 0 ? 0.0 : Math.Round((double)passed / total * 100.0, 1);

            var items = matching.Select(r => new AssignmentSubmissionReportItemDto(
                r.SubmissionId,
                r.ReportId,
                r.StudentId,
                r.StudentName,
                r.AttemptNumber,
                r.ArtifactId,
                r.OriginalFileName,
                r.Status.ToString(),
                r.IsSuccess,
                r.Summary,
                r.DetectedStack,
                r.CreatedAtUtc)).ToList();

            return new AssignmentReportsSummaryDto(
                normalizedAssignment,
                latestOnly,
                total,
                green,
                yellow,
                red,
                rate,
                items);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<AnalysisSnapshot> LoadSnapshotAsync(CancellationToken ct)
    {
        if (File.Exists(_snapshotPath))
        {
            await using var stream = File.OpenRead(_snapshotPath);
            return await JsonSerializer.DeserializeAsync<AnalysisSnapshot>(stream, JsonOptions, ct)
                ?? throw new InvalidDataException("Снимок хранилища анализа пуст.");
        }

        // Старые тома читаются до первой успешной записи снимка.
        return new AnalysisSnapshot(
            await LoadLegacyListAsync<Submission>(_submissionsPath, ct),
            await LoadLegacyListAsync<BuildReport>(_reportsPath, ct));
    }

    private static async Task<List<T>> LoadLegacyListAsync<T>(string path, CancellationToken ct)
    {
        if (!File.Exists(path))
            return new List<T>();

        var json = await File.ReadAllTextAsync(path, ct);
        return JsonSerializer.Deserialize<List<T>>(json, JsonOptions) ?? new List<T>();
    }

    private async Task SaveSnapshotAsync(AnalysisSnapshot snapshot, CancellationToken ct)
    {
        var temp = _snapshotPath + ".tmp";
        try
        {
            await using (var stream = File.Create(temp))
            {
                await JsonSerializer.SerializeAsync(stream, snapshot, JsonOptions, ct);
                await stream.FlushAsync(ct);
            }

            ct.ThrowIfCancellationRequested();
            File.Move(temp, _snapshotPath, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private sealed record AnalysisSnapshot(List<Submission> Submissions, List<BuildReport> Reports);
}
