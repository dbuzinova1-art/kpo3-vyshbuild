namespace VyshBuild.FileAnalysisService;

/// <summary>
/// Итоговый статус проверки сборки:
/// Green — проект готов к сборке без замечаний;
/// Yellow — проект похож на собираемый, но есть предупреждения (например, нет .csproj или есть папки bin/obj);
/// Red — критическая ошибка (пустой файл, битый архив, архив из одного README без кода).
/// </summary>
public enum BuildStatus
{
    Green,
    Yellow,
    Red
}
