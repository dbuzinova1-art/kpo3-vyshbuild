using VyshBuild.Shared;

namespace VyshBuild.FileAnalysisService;

/// <summary>
/// Value Object: результат одного правила проверки сборки.
/// </summary>
public sealed record BuildCheckItem(
    string RuleName,
    bool Passed,
    string Severity,
    string Message)
{
    public BuildCheckItemDto ToDto() => new(RuleName, Passed, Severity, Message);
}
