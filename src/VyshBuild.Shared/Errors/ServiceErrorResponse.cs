using System.Text.Json.Serialization;

namespace VyshBuild.Shared;

/// <summary>
/// Единый формат ошибки микросервиса или API Gateway.
/// Гарантирует, что при падении любого сервиса клиент получит понятный JSON, а не пустой 500.
/// </summary>
public sealed record ServiceErrorResponse(
    string ErrorCode,
    string FailedService,
    string Message,
    string? Details,
    DateTime TimestampUtc,
    bool CompensatedArtifactDeleted = false)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ArtifactId { get; init; }
}
