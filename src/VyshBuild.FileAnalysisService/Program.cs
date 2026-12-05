using VyshBuild.FileAnalysisService;
using VyshBuild.Shared;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new()
    {
        Title = "ВышBuild — File Analysis Service (Build Service)",
        Version = "v1",
        Description = "Микросервис эвристической проверки сдач «на сборку», хранения отчётов и аналитики по заданиям."
    });
});

builder.Services.AddSingleton<IBuildAnalyzer, HeuristicBuildAnalyzer>();
builder.Services.AddSingleton<IAnalysisRepository, JsonAnalysisRepository>();

var storingBaseUrl = builder.Configuration["Services:FileStoringUrl"] ?? "http://localhost:8081";
builder.Services.AddHttpClient<IArtifactContentClient, HttpArtifactContentClient>(client =>
{
    client.BaseAddress = new Uri(storingBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(10);
});

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();

app.MapGet("/health", (IAnalysisRepository _) => Results.Ok(new
{
    service = "FileAnalysisService",
    status = "Healthy",
    timestampUtc = DateTime.UtcNow
}))
.WithTags("Health")
.WithSummary("Проверка доступности сервиса анализа");

app.MapPost("/internal/analyze", async (
    AnalyzeSubmissionRequest request,
    IArtifactContentClient artifactClient,
    IBuildAnalyzer analyzer,
    IAnalysisRepository repository,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.StudentId)
        || string.IsNullOrWhiteSpace(request.AssignmentId)
        || string.IsNullOrWhiteSpace(request.ArtifactId))
    {
        return Results.BadRequest(new ServiceErrorResponse(
            "INVALID_ANALYZE_REQUEST",
            "FileAnalysisService",
            "Поля studentId, assignmentId и artifactId обязательны.",
            null,
            DateTime.UtcNow));
    }

    var existingReport = await repository.GetReportByArtifactIdAsync(request.ArtifactId, ct);
    if (existingReport is not null)
        return Results.Created($"/internal/reports/{existingReport.SubmissionId}", existingReport.ToDto());

    byte[] bytes;
    try
    {
        bytes = await artifactClient.DownloadBytesAsync(request.ArtifactId, ct);
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ArtifactFetchException)
    {
        return Results.Json(
            new ServiceErrorResponse(
                "ARTIFACT_STORAGE_UNAVAILABLE",
                "FileStoringService",
                "Не удалось получить файл из FileStoringService для проведения анализа сборки.",
                ex.Message,
                DateTime.UtcNow),
            statusCode: StatusCodes.Status502BadGateway);
    }

    var report = await repository.AnalyzeAndSaveAsync(request, analyzer, bytes, ct);
    return Results.Created($"/internal/reports/{report.SubmissionId}", report.ToDto());
})
.WithTags("Analysis")
.WithSummary("Провести синхронный анализ сдачи и сохранить BuildReport");

app.MapGet("/internal/reports/{submissionId}", async (string submissionId, IAnalysisRepository repository, CancellationToken ct) =>
{
    var report = await repository.GetReportBySubmissionIdAsync(submissionId, ct);
    if (report is null)
    {
        return Results.NotFound(new ServiceErrorResponse(
            "REPORT_NOT_FOUND",
            "FileAnalysisService",
            $"Отчёт для сдачи '{submissionId}' не найден.",
            null,
            DateTime.UtcNow));
    }

    return Results.Ok(report.ToDto());
})
.WithTags("Reports")
.WithSummary("Получить отчёт о проверке сборки по ID сдачи");

app.MapGet("/internal/artifacts/{artifactId}/report", async (string artifactId, IAnalysisRepository repository, CancellationToken ct) =>
{
    var report = await repository.GetReportByArtifactIdAsync(artifactId, ct);
    return report is null ? Results.NotFound() : Results.Ok(report.ToDto());
})
.WithTags("Reports")
.WithSummary("Найти сохранённый отчёт по ID артефакта");

app.MapGet("/internal/reports/{submissionId}/card", async (string submissionId, IAnalysisRepository repository, CancellationToken ct) =>
{
    var report = await repository.GetReportBySubmissionIdAsync(submissionId, ct);
    if (report is null)
    {
        return Results.NotFound(new ServiceErrorResponse(
            "REPORT_NOT_FOUND",
            "FileAnalysisService",
            $"Отчёт для сдачи '{submissionId}' не найден.",
            null,
            DateTime.UtcNow));
    }

    return Results.Content(ReportHtmlRenderer.RenderBuildCard(report), "text/html; charset=utf-8");
})
.WithTags("Visualization")
.WithSummary("Визуальная HTML-карточка билда по сдаче");

app.MapGet("/internal/assignments/{assignmentId}/reports", async (
    string assignmentId,
    bool? latestOnly,
    IAnalysisRepository repository,
    CancellationToken ct) =>
{
    var summary = await repository.GetAssignmentSummaryAsync(assignmentId, latestOnly ?? false, ct);
    return Results.Ok(summary);
})
.WithTags("Reports")
.WithSummary("Получить сводку и все отчёты по заданию (для преподавателя)");

app.MapGet("/internal/assignments/{assignmentId}/dashboard", async (
    string assignmentId,
    bool? latestOnly,
    IAnalysisRepository repository,
    CancellationToken ct) =>
{
    var summary = await repository.GetAssignmentSummaryAsync(assignmentId, latestOnly ?? false, ct);
    return Results.Content(ReportHtmlRenderer.RenderAssignmentDashboard(summary), "text/html; charset=utf-8");
})
.WithTags("Visualization")
.WithSummary("Визуальный HTML-дашборд преподавателя по заданию");

app.Run();
