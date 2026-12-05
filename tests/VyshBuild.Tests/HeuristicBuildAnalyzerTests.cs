using System.IO.Compression;
using System.Text;
using VyshBuild.FileAnalysisService;
using Xunit;

namespace VyshBuild.Tests;

/// <summary>
/// Тесты эвристического анализатора сборки (HeuristicBuildAnalyzer).
/// Проверяют зелёный, жёлтый и красный сценарии.
/// </summary>
public class HeuristicBuildAnalyzerTests
{
    private readonly HeuristicBuildAnalyzer _analyzer = new();

    private static Submission CreateSubmission(string fileName = "project.zip", int attempt = 1) =>
        new("SUB-1", "ST-1", "Иванов Алексей", "HW-3", "ART-1", fileName, attempt, DateTime.UtcNow);

    private static byte[] BuildZip(params (string Path, string Content)[] files)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in files)
            {
                var entry = zip.CreateEntry(path);
                using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
                writer.Write(content);
            }
        }

        return ms.ToArray();
    }

    [Fact]
    public void ValidCSharpProjectZip_ReturnsGreenAndSuccess()
    {
        var zip = BuildZip(
            ("App/App.sln", "Microsoft Visual Studio Solution File"),
            ("App/App.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>"),
            ("App/Program.cs", "Console.WriteLine(\"Hi\");"),
            ("App/README.md", "# HW-3"));

        var report = _analyzer.Analyze(CreateSubmission("hw3.zip"), zip);

        Assert.Equal(BuildStatus.Green, report.Status);
        Assert.True(report.IsSuccess);
        Assert.Contains("C# / .NET", report.DetectedStack);
        Assert.Contains("BUILD SUCCEEDED (GREEN)", report.BuildLog);
    }

    [Fact]
    public void ArchiveWithOnlyReadme_ReturnsRedAndFails()
    {
        // Из ТЗ: «у кого архив из одного README»
        var zip = BuildZip(("README.md", "# Я сдал только README"));

        var report = _analyzer.Analyze(CreateSubmission("only-readme.zip"), zip);

        Assert.Equal(BuildStatus.Red, report.Status);
        Assert.False(report.IsSuccess);
        Assert.Contains("README", report.Summary);
        Assert.Contains("BUILD FAILED (RED)", report.BuildLog);
    }

    [Fact]
    public void EmptyFile_ReturnsRedAndFails()
    {
        var report = _analyzer.Analyze(CreateSubmission("empty.zip"), Array.Empty<byte>());

        Assert.Equal(BuildStatus.Red, report.Status);
        Assert.False(report.IsSuccess);
        Assert.Contains("0 байт", report.Summary);
    }

    [Fact]
    public void CorruptedZip_ReturnsRedAndFails()
    {
        var brokenBytes = Encoding.UTF8.GetBytes("это вообще не zip-архив");

        var report = _analyzer.Analyze(CreateSubmission("broken.zip"), brokenBytes);

        Assert.Equal(BuildStatus.Red, report.Status);
        Assert.False(report.IsSuccess);
        Assert.Contains("повреждён", report.Summary);
    }

    [Fact]
    public void ArchiveWithBlankSourceAndConfig_ReturnsRed()
    {
        var zip = BuildZip(("Program.cs", " \r\n\t"), ("App.csproj", ""));

        var report = _analyzer.Analyze(CreateSubmission(), zip);

        Assert.Equal(BuildStatus.Red, report.Status);
        Assert.False(report.IsSuccess);
    }

    [Fact]
    public void ArchiveWithInvalidEntryChecksum_ReturnsRed()
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = zip.CreateEntry("Program.cs", CompressionLevel.NoCompression);
            using var stream = entry.Open();
            stream.Write("Console.WriteLine(123456);"u8);
        }

        var archive = buffer.ToArray();
        var payloadOffset = archive.AsSpan().IndexOf("Console.WriteLine(123456);"u8);
        Assert.True(payloadOffset >= 0);
        archive[payloadOffset] = (byte)'X';

        var report = _analyzer.Analyze(CreateSubmission(), archive);

        Assert.Equal(BuildStatus.Red, report.Status);
        Assert.Contains("CRC-32", report.Summary);
    }

    [Fact]
    public void ArchiveWithOnlyBinAndObj_ReturnsRedAndFails()
    {
        var zip = BuildZip(
            ("bin/Debug/net8.0/App.dll", "binary"),
            ("obj/Debug/net8.0/App.cache", "cache"));

        var report = _analyzer.Analyze(CreateSubmission("junk-only.zip"), zip);

        Assert.Equal(BuildStatus.Red, report.Status);
        Assert.False(report.IsSuccess);
    }

    [Fact]
    public void ValidProjectWithJunkFolders_ReturnsYellowWithWarning()
    {
        var zip = BuildZip(
            ("App/App.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>"),
            ("App/Program.cs", "Console.WriteLine(1);"),
            ("App/bin/Debug/net8.0/App.dll", "junk"));

        var report = _analyzer.Analyze(CreateSubmission("with-bin.zip"), zip);

        Assert.Equal(BuildStatus.Yellow, report.Status);
        Assert.True(report.IsSuccess);
        Assert.Contains(report.Checks, c => c.RuleName == "Чистота архива" && c.Severity == "Warning");
    }

    [Fact]
    public void SinglePythonFileWithoutRequirements_ReturnsYellow()
    {
        var code = Encoding.UTF8.GetBytes("if __name__ == '__main__':\n    print('ok')\n");

        var report = _analyzer.Analyze(CreateSubmission("solution.py"), code);

        Assert.Equal(BuildStatus.Yellow, report.Status);
        Assert.True(report.IsSuccess);
        Assert.Equal("Python", report.DetectedStack);
    }

    [Fact]
    public void ValidPythonProjectZip_ReturnsGreen()
    {
        var zip = BuildZip(
            ("main.py", "print('hello')"),
            ("requirements.txt", "fastapi==0.115.0\n"));

        var report = _analyzer.Analyze(CreateSubmission("bot.zip"), zip);

        Assert.Equal(BuildStatus.Green, report.Status);
        Assert.True(report.IsSuccess);
        Assert.Equal("Python", report.DetectedStack);
    }
}
