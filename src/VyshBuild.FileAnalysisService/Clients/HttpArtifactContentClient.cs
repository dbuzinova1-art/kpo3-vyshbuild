namespace VyshBuild.FileAnalysisService;

/// <summary>
/// HTTP-адаптер для скачивания байтов артефакта из File Storing Service.
/// </summary>
public sealed class HttpArtifactContentClient : IArtifactContentClient
{
    private readonly HttpClient _httpClient;

    public HttpArtifactContentClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<byte[]> DownloadBytesAsync(string artifactId, CancellationToken ct = default)
    {
        using var response = await _httpClient.GetAsync($"/internal/artifacts/{Uri.EscapeDataString(artifactId)}/content", ct);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            throw new ArtifactFetchException(
                $"FileStoringService вернул статус {(int)response.StatusCode} при запросе артефакта '{artifactId}'.",
                body);
        }

        return await response.Content.ReadAsByteArrayAsync(ct);
    }
}

public sealed class ArtifactFetchException : Exception
{
    public ArtifactFetchException(string message, string? details = null) : base(message)
    {
        Details = details;
    }

    public string? Details { get; }
}
