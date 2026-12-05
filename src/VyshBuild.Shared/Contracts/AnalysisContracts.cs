namespace VyshBuild.Shared;

/// <summary>
/// Запрос от API Gateway в File Analysis Service на запуск проверки сдачи.
/// </summary>
public sealed record AnalyzeSubmissionRequest(
    string StudentId,
    string StudentName,
    string AssignmentId,
    string ArtifactId,
    string OriginalFileName,
    long SizeBytes);

/// <summary>
/// Результат отдельного шага эвристической проверки сборки.
/// </summary>
public sealed record BuildCheckItemDto(
    string RuleName,
    bool Passed,
    string Severity,
    string Message);

/// <summary>
/// Отчёт о проверке сборки (Build Report).
/// </summary>
public sealed record BuildReportDto(
    string ReportId,
    string SubmissionId,
    string AssignmentId,
    string StudentId,
    string StudentName,
    string ArtifactId,
    string OriginalFileName,
    int AttemptNumber,
    string Status,
    bool IsSuccess,
    string Summary,
    string DetectedStack,
    IReadOnlyList<BuildCheckItemDto> Checks,
    string BuildLog,
    DateTime CreatedAtUtc);

/// <summary>
/// Краткая карточка сдачи в аналитике преподавателя по заданию.
/// </summary>
public sealed record AssignmentSubmissionReportItemDto(
    string SubmissionId,
    string ReportId,
    string StudentId,
    string StudentName,
    int AttemptNumber,
    string ArtifactId,
    string OriginalFileName,
    string Status,
    bool IsSuccess,
    string Summary,
    string DetectedStack,
    DateTime SubmittedAtUtc);

/// <summary>
/// Аналитика преподавателя по заданию (GET /api/assignments/{assignmentId}/reports).
/// </summary>
public sealed record AssignmentReportsSummaryDto(
    string AssignmentId,
    bool LatestAttemptOnly,
    int TotalSubmissions,
    int GreenCount,
    int YellowCount,
    int RedCount,
    double SuccessRatePercent,
    IReadOnlyList<AssignmentSubmissionReportItemDto> Reports);
