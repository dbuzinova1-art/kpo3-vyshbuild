using VyshBuild.FileStoringService;
using VyshBuild.Shared;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new()
    {
        Title = "ВышBuild — File Storing Service",
        Version = "v1",
        Description = "Микросервис хранения и выдачи артефактов (файлов домашних работ)."
    });
});

builder.Services.AddSingleton<IArtifactStorage, DiskArtifactStorage>();

var app = builder.Build();

app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (BadHttpRequestException ex)
    {
        context.Response.StatusCode = ex.StatusCode;
        await context.Response.WriteAsJsonAsync(new ServiceErrorResponse(
            "INVALID_FORM_REQUEST",
            "FileStoringService",
            "Ожидается запрос multipart/form-data с файлом file.",
            ex.Message,
            DateTime.UtcNow));
    }
});

app.UseSwagger();
app.UseSwaggerUI();

app.MapGet("/health", (IArtifactStorage _) => Results.Ok(new
{
    service = "FileStoringService",
    status = "Healthy",
    timestampUtc = DateTime.UtcNow
}))
.WithTags("Health")
.WithSummary("Проверка доступности сервиса хранения");

app.MapPost("/internal/artifacts", async (IFormFile file, IArtifactStorage storage, CancellationToken ct) =>
{
    if (file.Length == 0)
    {
        return Results.BadRequest(new ServiceErrorResponse(
            "EMPTY_FILE",
            "FileStoringService",
            "Файл не передан или имеет размер 0 байт.",
            null,
            DateTime.UtcNow));
    }

    await using var stream = file.OpenReadStream();
    var stored = await storage.SaveAsync(file.FileName, file.ContentType, stream, ct);
    return Results.Created($"/internal/artifacts/{stored.ArtifactId}", stored.ToDto());
})
.DisableAntiforgery()
.WithTags("Artifacts")
.WithSummary("Сохранить файл на диск и зарегистрировать артефакт");

app.MapGet("/internal/artifacts", async (IArtifactStorage storage, CancellationToken ct) =>
{
    var list = await storage.GetAllAsync(ct);
    return Results.Ok(list.Select(a => a.ToDto()));
})
.WithTags("Artifacts")
.WithSummary("Получить список всех сохранённых артефактов");

app.MapGet("/internal/artifacts/{artifactId}", async (string artifactId, IArtifactStorage storage, CancellationToken ct) =>
{
    var artifact = await storage.GetMetadataAsync(artifactId, ct);
    if (artifact is null)
    {
        return Results.NotFound(new ServiceErrorResponse(
            "ARTIFACT_NOT_FOUND",
            "FileStoringService",
            $"Артефакт '{artifactId}' не найден.",
            null,
            DateTime.UtcNow));
    }

    return Results.Ok(artifact.ToDto());
})
.WithTags("Artifacts")
.WithSummary("Получить метаданные артефакта по ID");

app.MapGet("/internal/artifacts/{artifactId}/content", async (string artifactId, IArtifactStorage storage, CancellationToken ct) =>
{
    var opened = await storage.OpenReadAsync(artifactId, ct);
    if (opened is null)
    {
        return Results.NotFound(new ServiceErrorResponse(
            "ARTIFACT_NOT_FOUND",
            "FileStoringService",
            $"Файл артефакта '{artifactId}' не найден в хранилище.",
            null,
            DateTime.UtcNow));
    }

    var (metadata, stream) = opened.Value;
    return Results.File(stream, metadata.ContentType, metadata.OriginalFileName);
})
.WithTags("Artifacts")
.WithSummary("Скачать содержимое артефакта");

app.MapDelete("/internal/artifacts/{artifactId}", async (string artifactId, IArtifactStorage storage, CancellationToken ct) =>
{
    var deleted = await storage.DeleteAsync(artifactId, ct);
    if (!deleted)
    {
        return Results.NotFound(new ServiceErrorResponse(
            "ARTIFACT_NOT_FOUND",
            "FileStoringService",
            $"Артефакт '{artifactId}' не найден для удаления.",
            null,
            DateTime.UtcNow));
    }

    return Results.NoContent();
})
.WithTags("Artifacts")
.WithSummary("Удалить артефакт (используется для компенсации при сбое анализа)");

app.Run();
