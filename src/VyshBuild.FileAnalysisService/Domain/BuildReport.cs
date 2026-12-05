using VyshBuild.Shared;

namespace VyshBuild.FileAnalysisService;

/// <summary>
/// Entity: отчёт о проверке сдачи на собираемость (Build Report).
/// </summary>
public sealed class BuildReport
{
    public BuildReport(
        string reportId,
        string submissionId,
        string assignmentId,
        string studentId,
        string studentName,
        string artifactId,
        string originalFileName,
        int attemptNumber,
        BuildStatus status,
        bool isSuccess,
        string summary,
        string detectedStack,
        IReadOnlyList<BuildCheckItem> checks,
        string buildLog,
        DateTime createdAtUtc)
    {
        ReportId = reportId;
        SubmissionId = submissionId;
        AssignmentId = assignmentId;
        StudentId = studentId;
        StudentName = studentName;
        ArtifactId = artifactId;
        OriginalFileName = originalFileName;
        AttemptNumber = attemptNumber;
        Status = status;
        IsSuccess = isSuccess;
        Summary = summary;
        DetectedStack = detectedStack;
        Checks = checks;
        BuildLog = buildLog;
        CreatedAtUtc = createdAtUtc;
    }

    public string ReportId { get; }

    public string SubmissionId { get; }

    public string AssignmentId { get; }

    public string StudentId { get; }

    public string StudentName { get; }

    public string ArtifactId { get; }

    public string OriginalFileName { get; }

    public int AttemptNumber { get; }

    public BuildStatus Status { get; }

    public bool IsSuccess { get; }

    public string Summary { get; }

    public string DetectedStack { get; }

    public IReadOnlyList<BuildCheckItem> Checks { get; }

    public string BuildLog { get; }

    public DateTime CreatedAtUtc { get; }

    public BuildReportDto ToDto() => new(
        ReportId,
        SubmissionId,
        AssignmentId,
        StudentId,
        StudentName,
        ArtifactId,
        OriginalFileName,
        AttemptNumber,
        Status.ToString(),
        IsSuccess,
        Summary,
        DetectedStack,
        Checks.Select(c => c.ToDto()).ToList(),
        BuildLog,
        CreatedAtUtc);
}
