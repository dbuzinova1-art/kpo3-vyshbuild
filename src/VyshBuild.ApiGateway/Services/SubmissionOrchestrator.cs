using VyshBuild.Shared;

namespace VyshBuild.ApiGateway;

/// <summary>
/// Оркестратор сценария сдачи домашней работы в API Gateway.
/// Выполняет синхронную цепочку:
/// 1) Валидация входных данных;
/// 2) Сохранение файла в FileStoringService;
/// 3) Синхронный запуск проверки в FileAnalysisService;
/// 4) Компенсирующее удаление файла, если известно, что отчёт не был записан.
/// </summary>
public sealed class SubmissionOrchestrator
{
    private readonly IFileStoringClient _storingClient;
    private readonly IFileAnalysisClient _analysisClient;

    public SubmissionOrchestrator(IFileStoringClient storingClient, IFileAnalysisClient analysisClient)
    {
        _storingClient = storingClient;
        _analysisClient = analysisClient;
    }

    public async Task<SubmissionResultResponse> SubmitAsync(
        string studentId,
        string? studentName,
        string assignmentId,
        string fileName,
        string contentType,
        Stream fileStream,
        long fileLength,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(studentId))
            throw new ArgumentException("Поле studentId обязательно.", nameof(studentId));
        if (string.IsNullOrWhiteSpace(assignmentId))
            throw new ArgumentException("Поле assignmentId обязательно.", nameof(assignmentId));
        if (fileLength <= 0)
            throw new ArgumentException("Файл не передан или имеет размер 0 байт.", nameof(fileLength));

        var normalizedStudentId = studentId.Trim();
        var normalizedStudentName = string.IsNullOrWhiteSpace(studentName) ? normalizedStudentId : studentName.Trim();
        var normalizedAssignmentId = assignmentId.Trim();

        // Шаг 1. Сохраняем файл в File Storing Service
        var artifact = await _storingClient.UploadArtifactAsync(fileName, contentType, fileStream, ct);

        // Шаг 2. Запускаем синхронный анализ в File Analysis Service
        BuildReportDto report;
        try
        {
            var analyzeRequest = new AnalyzeSubmissionRequest(
                normalizedStudentId,
                normalizedStudentName,
                normalizedAssignmentId,
                artifact.ArtifactId,
                artifact.OriginalFileName,
                artifact.SizeBytes);

            report = await _analysisClient.AnalyzeSubmissionAsync(analyzeRequest, ct);
        }
        catch (DownstreamServiceException ex)
        {
            if (ex.AnalysisDefinitelyFailed)
            {
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                ex.CompensatedArtifactDeleted = await _storingClient.DeleteArtifactAsync(artifact.ArtifactId, cleanup.Token);
            }

            if (!ex.CompensatedArtifactDeleted)
                ex.ArtifactId = artifact.ArtifactId;

            throw;
        }

        return new SubmissionResultResponse(
            report.SubmissionId,
            report.AssignmentId,
            report.StudentId,
            report.StudentName,
            report.AttemptNumber,
            artifact,
            report,
            $"/api/submissions/{report.SubmissionId}/card",
            $"/api/artifacts/{artifact.ArtifactId}/download");
    }
}
