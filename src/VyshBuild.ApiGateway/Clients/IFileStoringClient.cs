using VyshBuild.Shared;

namespace VyshBuild.ApiGateway;

/// <summary>
/// Выходной порт Gateway для взаимодействия с File Storing Service.
/// </summary>
public interface IFileStoringClient
{
    Task<ArtifactDto> UploadArtifactAsync(string fileName, string contentType, Stream content, CancellationToken ct = default);

    Task<ArtifactDto?> GetArtifactMetadataAsync(string artifactId, CancellationToken ct = default);

    Task<(Stream Content, string ContentType, string FileName)?> DownloadArtifactAsync(string artifactId, CancellationToken ct = default);

    Task<bool> DeleteArtifactAsync(string artifactId, CancellationToken ct = default);

    Task<bool> IsHealthyAsync(CancellationToken ct = default);
}
