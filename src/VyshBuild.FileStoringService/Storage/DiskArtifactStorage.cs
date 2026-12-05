using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace VyshBuild.FileStoringService;

/// <summary>
/// Адаптер хранилища на локальной файловой системе (в Docker монтируется в отдельный volume).
/// Физические файлы лежат в подпапке files/, индекс метаданных — в artifacts.json.
/// </summary>
public sealed class DiskArtifactStorage : IArtifactStorage
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly string _rootPath;
    private readonly string _filesDirectory;
    private readonly string _indexFilePath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public DiskArtifactStorage(IConfiguration configuration)
    {
        _rootPath = configuration["Storage:RootPath"] ?? "data/storing";
        _filesDirectory = Path.Combine(_rootPath, "files");
        _indexFilePath = Path.Combine(_rootPath, "artifacts.json");

        Directory.CreateDirectory(_filesDirectory);
    }

    public async Task<StoredArtifact> SaveAsync(
        string originalFileName,
        string contentType,
        Stream contentStream,
        CancellationToken ct = default)
    {
        var safeName = Path.GetFileName(originalFileName.Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(safeName))
            safeName = "submission.bin";

        var artifactId = $"ART-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}";
        var relativePath = Path.Combine("files", artifactId);
        var fullPath = Path.Combine(_rootPath, relativePath);
        var fileCreated = false;

        try
        {
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long totalBytes = 0;
            await using (var fs = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                fileCreated = true;
                var buffer = new byte[81920];
                int read;
                while ((read = await contentStream.ReadAsync(buffer, ct)) > 0)
                {
                    await fs.WriteAsync(buffer.AsMemory(0, read), ct);
                    sha.AppendData(buffer.AsSpan(0, read));
                    totalBytes += read;
                }
            }

            if (totalBytes == 0)
                throw new InvalidOperationException("Нельзя сохранить пустой файл (0 байт).");

            var artifact = new StoredArtifact(
                artifactId, safeName, relativePath, contentType, totalBytes,
                Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant(), DateTime.UtcNow);

            await _gate.WaitAsync(ct);
            try
            {
                var items = await LoadIndexUnsafeAsync(ct);
                items.Add(artifact.ArtifactId, artifact);
                await SaveIndexUnsafeAsync(items, ct);
            }
            finally
            {
                _gate.Release();
            }

            return artifact;
        }
        catch
        {
            if (fileCreated)
                File.Delete(fullPath);
            throw;
        }
    }

    public async Task<StoredArtifact?> GetMetadataAsync(string artifactId, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var items = await LoadIndexUnsafeAsync(ct);
            return items.GetValueOrDefault(artifactId.Trim());
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(StoredArtifact Metadata, Stream Content)?> OpenReadAsync(string artifactId, CancellationToken ct = default)
    {
        var metadata = await GetMetadataAsync(artifactId, ct);
        if (metadata is null)
            return null;

        var fullPath = Path.Combine(_rootPath, metadata.StoredRelativePath);
        try
        {
            Stream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 81920, useAsync: true);
            return (metadata, stream);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    public async Task<bool> DeleteAsync(string artifactId, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var items = await LoadIndexUnsafeAsync(ct);
            if (!items.Remove(artifactId.Trim(), out var removed))
                return false;

            await SaveIndexUnsafeAsync(items, ct);

            var fullPath = Path.Combine(_rootPath, removed.StoredRelativePath);
            if (File.Exists(fullPath))
                File.Delete(fullPath);

            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<StoredArtifact>> GetAllAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var items = await LoadIndexUnsafeAsync(ct);
            return items.Values.OrderByDescending(a => a.UploadedAtUtc).ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<Dictionary<string, StoredArtifact>> LoadIndexUnsafeAsync(CancellationToken ct)
    {
        if (!File.Exists(_indexFilePath))
            return new Dictionary<string, StoredArtifact>(StringComparer.OrdinalIgnoreCase);

        var json = await File.ReadAllTextAsync(_indexFilePath, ct);
        var list = JsonSerializer.Deserialize<List<StoredArtifact>>(json, JsonOptions) ?? new List<StoredArtifact>();
        return list.ToDictionary(a => a.ArtifactId, StringComparer.OrdinalIgnoreCase);
    }

    private async Task SaveIndexUnsafeAsync(Dictionary<string, StoredArtifact> items, CancellationToken ct)
    {
        var tempPath = _indexFilePath + ".tmp";
        var json = JsonSerializer.Serialize(items.Values.ToList(), JsonOptions);
        try
        {
            await File.WriteAllTextAsync(tempPath, json, ct);
            ct.ThrowIfCancellationRequested();
            File.Move(tempPath, _indexFilePath, overwrite: true);
        }
        finally
        {
            File.Delete(tempPath);
        }
    }
}
