namespace VyshBuild.FileAnalysisService;

/// <summary>
/// Выходной порт для получения содержимого файла из File Storing Service.
/// </summary>
public interface IArtifactContentClient
{
    Task<byte[]> DownloadBytesAsync(string artifactId, CancellationToken ct = default);
}
