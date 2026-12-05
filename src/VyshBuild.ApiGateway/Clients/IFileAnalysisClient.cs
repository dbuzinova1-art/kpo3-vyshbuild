using VyshBuild.Shared;

namespace VyshBuild.ApiGateway;

/// <summary>
/// Выходной порт Gateway для взаимодействия с File Analysis Service (Build Service).
/// </summary>
public interface IFileAnalysisClient
{
    Task<BuildReportDto> AnalyzeSubmissionAsync(AnalyzeSubmissionRequest request, CancellationToken ct = default);

    Task<BuildReportDto?> GetReportBySubmissionIdAsync(string submissionId, CancellationToken ct = default);

    Task<BuildReportDto?> GetReportByArtifactIdAsync(string artifactId, CancellationToken ct = default);

    Task<string?> GetBuildCardHtmlAsync(string submissionId, CancellationToken ct = default);

    Task<AssignmentReportsSummaryDto> GetAssignmentReportsAsync(string assignmentId, bool latestOnly, CancellationToken ct = default);

    Task<string> GetAssignmentDashboardHtmlAsync(string assignmentId, bool latestOnly, CancellationToken ct = default);

    Task<bool> IsHealthyAsync(CancellationToken ct = default);
}
