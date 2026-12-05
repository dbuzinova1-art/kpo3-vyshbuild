using VyshBuild.Shared;

namespace VyshBuild.FileStoringService;

/// <summary>
/// Доменная модель сохранённого артефакта внутри File Storing Service.
/// </summary>
public sealed class StoredArtifact
{
    public StoredArtifact(
        string artifactId,
        string originalFileName,
        string storedRelativePath,
        string contentType,
        long sizeBytes,
        string sha256,
        DateTime uploadedAtUtc)
    {
        if (string.IsNullOrWhiteSpace(artifactId))
            throw new ArgumentException("ID артефакта не может быть пустым.", nameof(artifactId));
        if (string.IsNullOrWhiteSpace(originalFileName))
            throw new ArgumentException("Имя файла не может быть пустым.", nameof(originalFileName));
        if (sizeBytes <= 0)
            throw new ArgumentException("Размер файла должен быть больше 0 байт.", nameof(sizeBytes));

        ArtifactId = artifactId;
        OriginalFileName = originalFileName;
        StoredRelativePath = storedRelativePath;
        ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType;
        SizeBytes = sizeBytes;
        Sha256 = sha256;
        UploadedAtUtc = uploadedAtUtc;
    }

    public string ArtifactId { get; }

    public string OriginalFileName { get; }

    public string StoredRelativePath { get; }

    public string ContentType { get; }

    public long SizeBytes { get; }

    public string Sha256 { get; }

    public DateTime UploadedAtUtc { get; }

    public ArtifactDto ToDto() =>
        new(ArtifactId, OriginalFileName, ContentType, SizeBytes, Sha256, UploadedAtUtc);
}
