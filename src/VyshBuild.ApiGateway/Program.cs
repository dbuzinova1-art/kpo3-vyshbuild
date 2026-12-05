using Microsoft.AspNetCore.Mvc;
using VyshBuild.ApiGateway;
using VyshBuild.Shared;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new()
    {
        Title = "ВышBuild — API Gateway",
        Version = "v1",
        Description = "Единая точка входа учебного CI-сервиса «ВышBuild». Оркестрирует File Storing Service и File Analysis Service."
    });
});

var storingUrl = builder.Configuration["Services:FileStoringUrl"] ?? "http://localhost:8081";
var analysisUrl = builder.Configuration["Services:FileAnalysisUrl"] ?? "http://localhost:8082";

builder.Services.AddHttpClient<IFileStoringClient, HttpFileStoringClient>(client =>
{
    client.BaseAddress = new Uri(storingUrl);
    client.Timeout = TimeSpan.FromSeconds(10);
});

builder.Services.AddHttpClient<IFileAnalysisClient, HttpFileAnalysisClient>(client =>
{
    client.BaseAddress = new Uri(analysisUrl);
    client.Timeout = TimeSpan.FromSeconds(10);
});

builder.Services.AddScoped<SubmissionOrchestrator>();

var app = builder.Build();

// Глобальный перехватчик ошибок: гарантирует внятный JSON-ответ при падении любого микросервиса или ошибке формы
app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (DownstreamServiceException ex)
    {
        context.Response.StatusCode = ex.StatusCode;
        await context.Response.WriteAsJsonAsync(new ServiceErrorResponse(
            "DOWNSTREAM_SERVICE_UNAVAILABLE",
            ex.ServiceName,
            ex.Message,
            ex.Details,
            DateTime.UtcNow,
            ex.CompensatedArtifactDeleted)
        {
            ArtifactId = ex.ArtifactId
        });
    }
    catch (Exception ex) when (ex is ArgumentException or BadHttpRequestException)
    {
        context.Response.StatusCode = ex is BadHttpRequestException badRequest
            ? badRequest.StatusCode
            : StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new ServiceErrorResponse(
            "VALIDATION_ERROR",
            "ApiGateway",
            "Некорректные параметры запроса: проверьте поля studentId, assignmentId и приложенный файл.",
            ex.Message,
            DateTime.UtcNow));
    }
});

app.UseSwagger();
app.UseSwaggerUI();

app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();

app.MapGet("/health", async (IFileStoringClient storing, IFileAnalysisClient analysis, CancellationToken ct) =>
{
    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
    deadline.CancelAfter(TimeSpan.FromSeconds(2));
    var storingCheck = storing.IsHealthyAsync(deadline.Token);
    var analysisCheck = analysis.IsHealthyAsync(deadline.Token);
    await Task.WhenAll(storingCheck, analysisCheck);
    var storingOk = await storingCheck;
    var analysisOk = await analysisCheck;
    var ready = storingOk && analysisOk;

    return Results.Json(new
    {
        gateway = ready ? "Healthy" : "Degraded",
        dependencies = new
        {
            fileStoringService = storingOk ? "Healthy" : "Unavailable",
            fileAnalysisService = analysisOk ? "Healthy" : "Unavailable"
        },
        timestampUtc = DateTime.UtcNow
    }, statusCode: ready ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
})
.Produces(StatusCodes.Status200OK)
.Produces(StatusCodes.Status503ServiceUnavailable)
.WithTags("Health")
.WithSummary("Проверка состояния API Gateway и зависимых микросервисов");

app.MapPost("/api/submissions", async (
    [FromForm] string studentId,
    [FromForm] string? studentName,
    [FromForm] string assignmentId,
    IFormFile file,
    SubmissionOrchestrator orchestrator,
    CancellationToken ct) =>
{
    if (file.Length == 0)
    {
        return Results.BadRequest(new ServiceErrorResponse(
            "EMPTY_OR_MISSING_FILE",
            "ApiGateway",
            "Файл с исходниками пуст (0 байт).",
            null,
            DateTime.UtcNow));
    }

    await using var stream = file.OpenReadStream();
    var result = await orchestrator.SubmitAsync(
        studentId,
        studentName,
        assignmentId,
        file.FileName,
        file.ContentType,
        stream,
        file.Length,
        ct);

    return Results.Created($"/api/submissions/{result.SubmissionId}/report", result);
})
.DisableAntiforgery()
.Produces<SubmissionResultResponse>(StatusCodes.Status201Created)
.Produces<ServiceErrorResponse>(StatusCodes.Status400BadRequest)
.Produces<ServiceErrorResponse>(StatusCodes.Status502BadGateway)
.Produces<ServiceErrorResponse>(StatusCodes.Status503ServiceUnavailable)
.WithTags("Submissions (Студент)")
.WithSummary("Отправить домашнюю работу на проверку сборки (синхронный сценарий)");

app.MapGet("/api/submissions/{submissionId}/report", async (
    string submissionId,
    IFileAnalysisClient analysisClient,
    CancellationToken ct) =>
{
    var report = await analysisClient.GetReportBySubmissionIdAsync(submissionId, ct);
    if (report is null)
    {
        return Results.NotFound(new ServiceErrorResponse(
            "REPORT_NOT_FOUND",
            "FileAnalysisService",
            $"Отчёт для сдачи '{submissionId}' не найден.",
            null,
            DateTime.UtcNow));
    }

    return Results.Ok(report);
})
.WithTags("Reports (Отчёты и аналитика)")
.WithSummary("Получить JSON-отчёт о проверке сборки по ID сдачи");

app.MapGet("/api/artifacts/{artifactId}/report", async (
    string artifactId, IFileAnalysisClient analysisClient, CancellationToken ct) =>
{
    var report = await analysisClient.GetReportByArtifactIdAsync(artifactId, ct);
    return report is null
        ? Results.NotFound(new ServiceErrorResponse(
            "REPORT_NOT_FOUND", "FileAnalysisService", $"Отчёт для артефакта '{artifactId}' пока не найден.",
            null, DateTime.UtcNow))
        : Results.Ok(report);
})
.WithTags("Reports (Отчёты и аналитика)")
.WithSummary("Найти отчёт по ID артефакта, если ответ на сдачу потерялся");

app.MapGet("/api/submissions/{submissionId}/card", async (
    string submissionId,
    IFileAnalysisClient analysisClient,
    CancellationToken ct) =>
{
    var html = await analysisClient.GetBuildCardHtmlAsync(submissionId, ct);
    if (html is null)
    {
        return Results.NotFound(new ServiceErrorResponse(
            "REPORT_NOT_FOUND",
            "FileAnalysisService",
            $"Отчёт для сдачи '{submissionId}' не найден.",
            null,
            DateTime.UtcNow));
    }

    return Results.Content(html, "text/html; charset=utf-8");
})
.WithTags("Visualization (Визуализация)")
.WithSummary("Открыть визуальную HTML-карточку билда («Если зелёное — можно спать»)");

app.MapGet("/api/assignments/{assignmentId}/reports", async (
    string assignmentId,
    bool? latestOnly,
    IFileAnalysisClient analysisClient,
    CancellationToken ct) =>
{
    var summary = await analysisClient.GetAssignmentReportsAsync(assignmentId, latestOnly ?? false, ct);
    return Results.Ok(summary);
})
.WithTags("Reports (Отчёты и аналитика)")
.WithSummary("Аналитика преподавателя по заданию: статусы и сводка по всем сдачам");

app.MapGet("/api/assignments/{assignmentId}/dashboard", async (
    string assignmentId,
    bool? latestOnly,
    IFileAnalysisClient analysisClient,
    CancellationToken ct) =>
{
    var html = await analysisClient.GetAssignmentDashboardHtmlAsync(assignmentId, latestOnly ?? false, ct);
    return Results.Content(html, "text/html; charset=utf-8");
})
.WithTags("Visualization (Визуализация)")
.WithSummary("Визуальный HTML-дашборд преподавателя по заданию");

app.MapGet("/api/artifacts/{artifactId}", async (
    string artifactId,
    IFileStoringClient storingClient,
    CancellationToken ct) =>
{
    var artifact = await storingClient.GetArtifactMetadataAsync(artifactId, ct);
    if (artifact is null)
    {
        return Results.NotFound(new ServiceErrorResponse(
            "ARTIFACT_NOT_FOUND",
            "FileStoringService",
            $"Артефакт '{artifactId}' не найден.",
            null,
            DateTime.UtcNow));
    }

    return Results.Ok(artifact);
})
.WithTags("Artifacts (Файлы)")
.WithSummary("Получить метаданные сохранённого файла по ID артефакта");

app.MapGet("/api/artifacts/{artifactId}/download", async (
    string artifactId,
    IFileStoringClient storingClient,
    CancellationToken ct) =>
{
    var downloaded = await storingClient.DownloadArtifactAsync(artifactId, ct);
    if (downloaded is null)
    {
        return Results.NotFound(new ServiceErrorResponse(
            "ARTIFACT_NOT_FOUND",
            "FileStoringService",
            $"Файл артефакта '{artifactId}' не найден.",
            null,
            DateTime.UtcNow));
    }

    var (stream, contentType, fileName) = downloaded.Value;
    return Results.File(stream, contentType, fileName);
})
.WithTags("Artifacts (Файлы)")
.WithSummary("Скачать сохранённый архив домашней работы");

app.Run();
