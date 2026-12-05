using System.Text;
using Microsoft.Extensions.Configuration;
using VyshBuild.FileStoringService;
using Xunit;

namespace VyshBuild.Tests;

/// <summary>
/// Тесты файлового хранилища File Storing Service: сохранение, SHA-256, чтение и компенсационное удаление.
/// </summary>
public class DiskArtifactStorageTests
{
    private static DiskArtifactStorage CreateTempStorage(out DirectoryInfo tempDir)
    {
        tempDir = Directory.CreateTempSubdirectory();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Storage:RootPath"] = tempDir.FullName
            })
            .Build();

        return new DiskArtifactStorage(config);
    }

    [Fact]
    public async Task SaveOpenAndDelete_WorksEndToEnd()
    {
        var storage = CreateTempStorage(out var tempDir);
        try
        {
            var payload = Encoding.UTF8.GetBytes("Console.WriteLine(\"VyshBuild\");");
            await using var input = new MemoryStream(payload);

            var saved = await storage.SaveAsync("Program.cs", "text/plain", input);

            Assert.StartsWith("ART-", saved.ArtifactId);
            Assert.Equal("Program.cs", saved.OriginalFileName);
            Assert.Equal(payload.Length, saved.SizeBytes);
            Assert.Equal(64, saved.Sha256.Length);

            var opened = await storage.OpenReadAsync(saved.ArtifactId);
            Assert.NotNull(opened);
            await using (opened!.Value.Content)
            {
                using var reader = new StreamReader(opened.Value.Content, Encoding.UTF8);
                var readBack = await reader.ReadToEndAsync();
                Assert.Equal("Console.WriteLine(\"VyshBuild\");", readBack);
            }

            var deleted = await storage.DeleteAsync(saved.ArtifactId);
            Assert.True(deleted);
            Assert.Null(await storage.GetMetadataAsync(saved.ArtifactId));
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task LongOriginalName_IsPreservedWithoutBecomingPartOfDiskPath()
    {
        var storage = CreateTempStorage(out var tempDir);
        try
        {
            var fileName = new string('a', 240) + ".zip";
            await using var input = new MemoryStream(new byte[] { 1, 2, 3 });
            var saved = await storage.SaveAsync(fileName, "application/zip", input);

            Assert.Equal(fileName, saved.OriginalFileName);
            Assert.Equal(saved.ArtifactId, Path.GetFileName(saved.StoredRelativePath));
            Assert.True(File.Exists(Path.Combine(tempDir.FullName, saved.StoredRelativePath)));
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }
}
