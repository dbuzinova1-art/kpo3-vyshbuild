using VyshBuild.Shared;

namespace VyshBuild.FileAnalysisService;

/// <summary>
/// Порт хранилища сдач и отчётов о проверке сборки.
/// </summary>
public interface IAnalysisRepository
{
    Task<BuildReport> AnalyzeAndSaveAsync(AnalyzeSubmissionRequest request, IBuildAnalyzer analyzer, byte[] content, CancellationToken ct = default);

    Task<BuildReport?> GetReportBySubmissionIdAsync(string submissionId, CancellationToken ct = default);

    Task<BuildReport?> GetReportByArtifactIdAsync(string artifactId, CancellationToken ct = default);

    Task<AssignmentReportsSummaryDto> GetAssignmentSummaryAsync(string assignmentId, bool latestOnly = false, CancellationToken ct = default);
}
