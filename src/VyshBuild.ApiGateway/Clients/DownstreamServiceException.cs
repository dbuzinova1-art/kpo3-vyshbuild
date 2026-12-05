namespace VyshBuild.ApiGateway;

/// <summary>
/// Исключение при отказе или недоступности одного из внутренних микросервисов.
/// Позволяет Gateway сформировать понятный ответ клиенту (503 Service Unavailable) вместо голого 500.
/// </summary>
public sealed class DownstreamServiceException : Exception
{
    public DownstreamServiceException(
        string serviceName,
        int statusCode,
        string message,
        string? details = null,
        bool analysisDefinitelyFailed = false)
        : base(message)
    {
        ServiceName = serviceName;
        StatusCode = statusCode;
        Details = details;
        AnalysisDefinitelyFailed = analysisDefinitelyFailed;
    }

    public string ServiceName { get; }

    public int StatusCode { get; }

    public string? Details { get; }

    public bool AnalysisDefinitelyFailed { get; }

    public bool CompensatedArtifactDeleted { get; set; }

    public string? ArtifactId { get; set; }
}
