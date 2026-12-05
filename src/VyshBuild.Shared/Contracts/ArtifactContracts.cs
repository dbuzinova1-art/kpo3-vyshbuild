namespace VyshBuild.Shared;

/// <summary>
/// Метаданные сохранённого файла (артефакта), возвращаемые File Storing Service.
/// </summary>
public sealed record ArtifactDto(
    string ArtifactId,
    string OriginalFileName,
    string ContentType,
    long SizeBytes,
    string Sha256,
    DateTime UploadedAtUtc);
