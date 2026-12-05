namespace VyshBuild.Shared;

/// <summary>
/// Итоговый ответ API Gateway клиенту после синхронного прохождения цепочки:
/// Gateway -> FileStoringService -> FileAnalysisService.
/// </summary>
public sealed record SubmissionResultResponse(
    string SubmissionId,
    string AssignmentId,
    string StudentId,
    string StudentName,
    int AttemptNumber,
    ArtifactDto Artifact,
    BuildReportDto Report,
    string CardUrl,
    string DownloadUrl);
