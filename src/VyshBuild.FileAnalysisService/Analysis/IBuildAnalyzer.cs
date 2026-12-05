namespace VyshBuild.FileAnalysisService;

/// <summary>
/// Контракт анализатора сдачи на собираемость.
/// Позволяет расширять правила проверки без изменения остального сервиса.
/// </summary>
public interface IBuildAnalyzer
{
    BuildReport Analyze(Submission submission, byte[] content, CancellationToken ct = default);
}
