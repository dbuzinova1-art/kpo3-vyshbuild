namespace VyshBuild.FileStoringService;

/// <summary>
/// Порт хранилища файлов (артефактов).
/// </summary>
public interface IArtifactStorage
{
    Task<StoredArtifact> SaveAsync(string originalFileName, string contentType, Stream contentStream, CancellationToken ct = default);

    Task<StoredArtifact?> GetMetadataAsync(string artifactId, CancellationToken ct = default);

    Task<(StoredArtifact Metadata, Stream Content)?> OpenReadAsync(string artifactId, CancellationToken ct = default);

    Task<bool> DeleteAsync(string artifactId, CancellationToken ct = default);

    Task<IReadOnlyList<StoredArtifact>> GetAllAsync(CancellationToken ct = default);
}
