using System.Buffers;
using System.IO.Compression;
using System.IO.Hashing;
using System.Text;

namespace VyshBuild.FileAnalysisService;

/// <summary>
/// Эвристический анализатор «на собираемость» для ВышBuild.
/// Проверяет размер файла, целостность ZIP-архива, наличие реального кода (а не одного README),
/// наличие проектных файлов (.csproj/.sln/pom.xml/package.json и др.), точки входа и чистоту от мусора bin/obj.
/// </summary>
public sealed class HeuristicBuildAnalyzer : IBuildAnalyzer
{
    private const int MaxArchiveEntries = 4096;
    private const long MaxExpandedBytes = 64L * 1024 * 1024;
    private static readonly SearchValues<byte> BlankBytes = SearchValues.Create("\0\t\n\v\f\r "u8);

    private static readonly Dictionary<string, string> SourceExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        [".cs"] = "C# / .NET",
        [".fs"] = "F# / .NET",
        [".py"] = "Python",
        [".java"] = "Java",
        [".kt"] = "Kotlin",
        [".cpp"] = "C++",
        [".cc"] = "C++",
        [".c"] = "C",
        [".h"] = "C/C++ Header",
        [".hpp"] = "C++ Header",
        [".js"] = "JavaScript",
        [".ts"] = "TypeScript",
        [".go"] = "Go",
        [".rs"] = "Rust"
    };

    private static readonly HashSet<string> BuildFileExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".sln", ".csproj", ".fsproj", ".vcxproj", ".gradle", ".kts"
    };

    private static readonly HashSet<string> BuildFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "pom.xml", "build.gradle", "build.gradle.kts", "package.json",
        "cargo.toml", "go.mod", "cmakelists.txt", "makefile",
        "pyproject.toml", "requirements.txt", "setup.py"
    };

    private static readonly HashSet<string> EntryPointNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "program.cs", "main.java", "main.kt", "main.py", "app.py",
        "main.cpp", "main.c", "main.go", "main.rs", "index.js", "index.ts", "server.js", "app.js"
    };

    private static readonly HashSet<string> DocExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".md", ".txt", ".rst", ".adoc", ".pdf", ".doc", ".docx"
    };

    private static readonly string[] JunkSegments =
    {
        "bin/", "obj/", ".git/", ".vs/", ".idea/", "__pycache__/", "node_modules/"
    };

    public BuildReport Analyze(Submission submission, byte[] content, CancellationToken ct = default)
    {
        var checks = new List<BuildCheckItem>();
        var log = new StringBuilder();
        var reportId = $"REP-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}";

        AppendLog(log, "STEP", $"Запуск анализа сдачи {submission.SubmissionId} (студент: {submission.StudentId}, задание: {submission.AssignmentId}, попытка #{submission.AttemptNumber})");
        AppendLog(log, "INFO", $"Файл: {submission.OriginalFileName} ({content.Length} байт)");

        // 1. Проверка размера файла (> 0 байт)
        if (content.Length == 0)
        {
            checks.Add(new BuildCheckItem("Размер файла", false, "Error", "Файл пуст (0 байт)."));
            AppendLog(log, "FAIL", "Размер файла равен 0 байт. Сборка невозможна.");
            return BuildFinalReport(reportId, submission, BuildStatus.Red, false, "Файл пуст (0 байт).", "Не определён", checks, log);
        }

        checks.Add(new BuildCheckItem("Размер файла", true, "Info", $"Размер файла корректный: {content.Length} байт."));
        AppendLog(log, "OK", $"Проверка размера пройдена ({content.Length} байт).");

        var extension = Path.GetExtension(submission.OriginalFileName);
        var entries = new List<ArchiveEntryInfo>();
        bool isArchive = string.Equals(extension, ".zip", StringComparison.OrdinalIgnoreCase);
        bool hasJunkFolders = false;

        // 2. Разбор ZIP-архива или одиночного исходного файла
        if (isArchive)
        {
            try
            {
                using var ms = new MemoryStream(content, writable: false);
                using var archive = new ZipArchive(ms, ZipArchiveMode.Read);
                if (archive.Entries.Count > MaxArchiveEntries)
                    throw new InvalidDataException($"В ZIP более {MaxArchiveEntries} записей.");

                var buffer = new byte[8192];
                var remainingBytes = MaxExpandedBytes;
                foreach (var entry in archive.Entries)
                {
                    ct.ThrowIfCancellationRequested();
                    var hasContent = ValidateEntry(entry, buffer, ref remainingBytes, ct);
                    var normalized = entry.FullName.Replace('\\', '/');
                    var name = normalized[(normalized.LastIndexOf('/') + 1)..];
                    if (name.Length == 0)
                        continue;

                    if (IsJunkPath(normalized))
                    {
                        hasJunkFolders = true;
                        continue;
                    }

                    entries.Add(new ArchiveEntryInfo(name, hasContent));
                }

                checks.Add(new BuildCheckItem("Целостность архива", true, "Info", $"ZIP-архив успешно прочитан (полезных файлов: {entries.Count})."));
                AppendLog(log, "OK", $"ZIP-архив открыт успешно. Полезных файлов без мусора: {entries.Count}.");
            }
            catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
            {
                var reason = $"ZIP-архив повреждён, использует неподдерживаемый формат или превышает лимит: {ex.Message}";
                checks.Add(new BuildCheckItem("Целостность архива", false, "Error", reason));
                AppendLog(log, "FAIL", reason);
                return BuildFinalReport(reportId, submission, BuildStatus.Red, false, reason, "Не определён", checks, log);
            }
        }
        else if (SourceExtensions.ContainsKey(extension))
        {
            entries.Add(new ArchiveEntryInfo(submission.OriginalFileName, HasText(content, firstBlock: true)));
            checks.Add(new BuildCheckItem("Формат сдачи", true, "Info", $"Передан одиночный файл с исходным кодом ({extension})."));
            AppendLog(log, "OK", $"Распознан одиночный исходный файл: {submission.OriginalFileName}.");
        }
        else
        {
            checks.Add(new BuildCheckItem("Формат сдачи", false, "Error", $"Неподдерживаемый формат файла '{extension}'. Ожидается .zip или исходный код."));
            AppendLog(log, "FAIL", $"Файл '{submission.OriginalFileName}' не является архивом проекта или исходным кодом.");
            return BuildFinalReport(reportId, submission, BuildStatus.Red, false, $"Неподдерживаемый формат файла '{extension}'.", "Не определён", checks, log);
        }

        // 3. Проверка на «архив из одного README» или пустой архив
        var nonDocFiles = entries
            .Where(e => !DocExtensions.Contains(Path.GetExtension(e.FileName))
                        && !e.FileName.StartsWith(".gitignore", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (entries.Count == 0 || nonDocFiles.Count == 0)
        {
            var reason = entries.Count == 0
                ? "В архиве нет ни одного полезного файла (возможно, внутри только папки bin/obj или пустые каталоги)."
                : "В архиве найдены только текстовые файлы/README без исходного кода.";

            checks.Add(new BuildCheckItem("Содержательность проекта", false, "Error", reason));
            AppendLog(log, "FAIL", reason);
            return BuildFinalReport(reportId, submission, BuildStatus.Red, false, reason, "Документация / Пусто", checks, log);
        }

        checks.Add(new BuildCheckItem("Содержательность проекта", true, "Info", $"Найдены файлы проекта помимо документации ({nonDocFiles.Count} шт.)."));

        // 4. Проверка наличия исходного кода и определение стека
        var detectedStacks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int sourceFilesCount = 0;

        foreach (var file in entries)
        {
            var ext = Path.GetExtension(file.FileName);
            if (file.HasContent && SourceExtensions.TryGetValue(ext, out var stackName))
            {
                sourceFilesCount++;
                detectedStacks.Add(stackName);
            }
        }

        var stackSummary = detectedStacks.Count > 0 ? string.Join(", ", detectedStacks) : "Не определён";

        if (sourceFilesCount == 0)
        {
            checks.Add(new BuildCheckItem("Исходный код", false, "Error", "Не найден ни один непустой файл с исходным кодом (.cs, .py, .java, .cpp, .js и др.)."));
            AppendLog(log, "FAIL", "Файлы с исходным кодом отсутствуют.");
            return BuildFinalReport(reportId, submission, BuildStatus.Red, false, "В сдаче отсутствует исходный код.", stackSummary, checks, log);
        }

        checks.Add(new BuildCheckItem("Исходный код", true, "Info", $"Найдено файлов с кодом: {sourceFilesCount} (стек: {stackSummary})."));
        AppendLog(log, "OK", $"Найдено {sourceFilesCount} файлов с исходным кодом. Определён стек: {stackSummary}.");

        // 5. Проверка наличия проектного / сборочного файла
        bool hasBuildConfig = entries.Any(e => e.HasContent &&
            (BuildFileExtensions.Contains(Path.GetExtension(e.FileName)) || BuildFileNames.Contains(e.FileName)));

        if (hasBuildConfig)
        {
            checks.Add(new BuildCheckItem("Конфигурация сборки", true, "Info", "Найден файл проекта или сборки (.csproj / .sln / pom.xml / package.json и др.)."));
            AppendLog(log, "OK", "Конфигурация сборки найдена.");
        }
        else
        {
            checks.Add(new BuildCheckItem("Конфигурация сборки", true, "Warning", "Файл проекта/сборки не найден (только исходники — компиляция возможна вручную)."));
            AppendLog(log, "WARN", "Файл проекта (.csproj / Makefile / requirements.txt) не найден.");
        }

        // 6. Проверка наличия точки входа
        bool hasEntryPoint = entries.Any(e => e.HasContent && EntryPointNames.Contains(e.FileName));
        if (!hasEntryPoint && !isArchive)
        {
            var text = Encoding.UTF8.GetString(content);
            hasEntryPoint = text.Contains("Main(", StringComparison.Ordinal) || text.Contains("__main__", StringComparison.Ordinal);
        }

        if (hasEntryPoint)
        {
            checks.Add(new BuildCheckItem("Точка входа", true, "Info", "Найдена точка входа приложения (Program.cs / main.*)."));
            AppendLog(log, "OK", "Точка входа приложения обнаружена.");
        }
        else
        {
            checks.Add(new BuildCheckItem("Точка входа", true, "Warning", "Стандартный файл точки входа (Program.cs / main.*) не найден — возможно, это библиотека."));
            AppendLog(log, "WARN", "Явный файл точки входа (Program.cs / main.*) не обнаружен.");
        }

        // 7. Проверка отсутствия мусора сборки (bin/obj)
        if (hasJunkFolders)
        {
            checks.Add(new BuildCheckItem("Чистота архива", true, "Warning", "В архив попали служебные папки (bin/obj/.git). Рекомендуется очищать их перед сдачей."));
            AppendLog(log, "WARN", "Обнаружены служебные папки сборки (bin/obj/.git).");
        }
        else
        {
            checks.Add(new BuildCheckItem("Чистота архива", true, "Info", "Архив чист: папки bin/obj и служебный мусор отсутствуют."));
            AppendLog(log, "OK", "Служебный мусор (bin/obj) не обнаружен.");
        }

        // Итоговый вердикт
        bool hasWarnings = checks.Any(c => string.Equals(c.Severity, "Warning", StringComparison.OrdinalIgnoreCase));
        var finalStatus = hasWarnings ? BuildStatus.Yellow : BuildStatus.Green;
        var summary = finalStatus == BuildStatus.Green
            ? $"Зелёный билд: проект ({stackSummary}) успешно прошёл все проверки на собираемость."
            : $"Жёлтый билд: проект ({stackSummary}) похож на собираемый, но есть замечания по оформлению.";

        return BuildFinalReport(reportId, submission, finalStatus, true, summary, stackSummary, checks, log);
    }

    private static bool ValidateEntry(ZipArchiveEntry entry, byte[] buffer, ref long remainingBytes, CancellationToken ct)
    {
        const string sizeLimitMessage = "Распакованный ZIP превышает лимит 64 МиБ.";
        if (entry.Length > remainingBytes)
            throw new InvalidDataException(sizeLimitMessage);

        using var stream = entry.Open();
        var crc = new Crc32();
        long length = 0;
        var hasContent = false;
        int read = stream.ReadAtLeast(buffer, 4, throwOnEndOfStream: false);
        while (read > 0)
        {
            ct.ThrowIfCancellationRequested();
            remainingBytes -= read;
            if (remainingBytes < 0)
                throw new InvalidDataException(sizeLimitMessage);

            var block = buffer.AsSpan(0, read);
            crc.Append(block);
            hasContent = hasContent || HasText(block, firstBlock: length == 0);
            length += read;
            read = stream.Read(buffer);
        }

        if (length != entry.Length || crc.GetCurrentHashAsUInt32() != entry.Crc32)
            throw new InvalidDataException($"Неверная длина или CRC-32 записи «{entry.FullName}».");

        return hasContent;
    }

    private static bool HasText(ReadOnlySpan<byte> content, bool firstBlock)
    {
        if (firstBlock)
        {
            if (content.StartsWith(Encoding.UTF8.Preamble))
                content = content[Encoding.UTF8.Preamble.Length..];
            else if (content.StartsWith(Encoding.UTF32.Preamble))
                content = content[Encoding.UTF32.Preamble.Length..];
            else if (content.StartsWith(Encoding.Unicode.Preamble))
                content = content[Encoding.Unicode.Preamble.Length..];
            else if (content.StartsWith(Encoding.BigEndianUnicode.Preamble))
                content = content[Encoding.BigEndianUnicode.Preamble.Length..];
        }

        return content.ContainsAnyExcept(BlankBytes);
    }

    private static bool IsJunkPath(string normalizedPath)
    {
        var lower = normalizedPath.ToLowerInvariant();
        if (lower.EndsWith(".ds_store", StringComparison.Ordinal))
            return true;

        foreach (var segment in JunkSegments)
        {
            if (lower.StartsWith(segment, StringComparison.Ordinal) || lower.Contains("/" + segment, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static void AppendLog(StringBuilder sb, string level, string message)
    {
        sb.AppendLine($"[{DateTime.UtcNow:HH:mm:ss.fff}] [{level,-4}] {message}");
    }

    private static BuildReport BuildFinalReport(
        string reportId,
        Submission submission,
        BuildStatus status,
        bool isSuccess,
        string summary,
        string detectedStack,
        IReadOnlyList<BuildCheckItem> checks,
        StringBuilder log)
    {
        var verdictLine = status switch
        {
            BuildStatus.Green => "=== BUILD SUCCEEDED (GREEN) — Можно спать спокойно ===",
            BuildStatus.Yellow => "=== BUILD SUCCEEDED WITH WARNINGS (YELLOW) ===",
            _ => "=== BUILD FAILED (RED) — Требуется исправление ==="
        };
        log.AppendLine(verdictLine);

        return new BuildReport(
            reportId,
            submission.SubmissionId,
            submission.AssignmentId,
            submission.StudentId,
            submission.StudentName,
            submission.ArtifactId,
            submission.OriginalFileName,
            submission.AttemptNumber,
            status,
            isSuccess,
            summary,
            detectedStack,
            checks,
            log.ToString().TrimEnd(),
            DateTime.UtcNow);
    }

    private sealed record ArchiveEntryInfo(string FileName, bool HasContent);
}
