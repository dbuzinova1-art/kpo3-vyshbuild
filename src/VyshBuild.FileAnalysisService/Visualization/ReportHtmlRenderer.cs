using System.Net;
using System.Text;
using VyshBuild.Shared;

namespace VyshBuild.FileAnalysisService;

/// <summary>
/// Визуализация отчёта/лога: рендерит HTML-карточку билда («Если зелёное — можно спать»)
/// и сводный дашборд преподавателя по заданию.
/// </summary>
public static class ReportHtmlRenderer
{
    public static string RenderBuildCard(BuildReport report)
    {
        var (badgeBg, badgeText, slogan) = report.Status switch
        {
            BuildStatus.Green => ("#16a34a", "GREEN — СБОРКА УСПЕШНА", "Если зелёное — можно спать"),
            BuildStatus.Yellow => ("#d97706", "YELLOW — ЕСТЬ ЗАМЕЧАНИЯ", "Собралось, но стоит поправить предупреждения"),
            _ => ("#dc2626", "RED — СБОРКА ПРОВАЛЕНА", "Требуется доработка и повторная сдача")
        };

        var rows = new StringBuilder();
        foreach (var check in report.Checks)
        {
            var icon = !check.Passed ? "[FAIL]" : check.Severity == "Warning" ? "[WARN]" : "[OK]";
            rows.AppendLine(
                $"<tr><td>{icon} {E(check.RuleName)}</td><td>{E(check.Severity)}</td><td>{E(check.Message)}</td></tr>");
        }

        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang=\"ru\">");
        sb.AppendLine("<head>");
        sb.AppendLine("  <meta charset=\"utf-8\" />");
        sb.AppendLine($"  <title>ВышBuild — Карточка билда {E(report.SubmissionId)}</title>");
        sb.AppendLine("  <style>");
        sb.AppendLine("    body { font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, sans-serif; background: #0f172a; color: #e2e8f0; margin: 0; padding: 32px; }");
        sb.AppendLine("    .card { max-width: 900px; margin: 0 auto; background: #1e293b; border-radius: 14px; padding: 28px; box-shadow: 0 12px 30px rgba(0,0,0,.35); }");
        sb.AppendLine($"    .banner {{ background: {badgeBg}; color: #fff; padding: 16px 20px; border-radius: 10px; display: flex; justify-content: space-between; align-items: center; }}");
        sb.AppendLine("    .banner h1 { margin: 0; font-size: 20px; }");
        sb.AppendLine("    .meta { display: grid; grid-template-columns: repeat(2, 1fr); gap: 10px; margin: 20px 0; background: #0f172a; padding: 16px; border-radius: 10px; font-size: 14px; }");
        sb.AppendLine("    table { width: 100%; border-collapse: collapse; margin-top: 16px; font-size: 14px; }");
        sb.AppendLine("    th, td { text-align: left; padding: 10px 12px; border-bottom: 1px solid #334155; }");
        sb.AppendLine("    th { color: #94a3b8; }");
        sb.AppendLine("    pre { background: #020617; color: #38bdf8; padding: 16px; border-radius: 10px; overflow-x: auto; font-size: 13px; line-height: 1.5; }");
        sb.AppendLine("  </style>");
        sb.AppendLine("</head>");
        sb.AppendLine("<body>");
        sb.AppendLine("  <div class=\"card\">");
        sb.AppendLine("    <div class=\"banner\">");
        sb.AppendLine($"      <h1>ВышBuild · {badgeText}</h1>");
        sb.AppendLine($"      <span>{slogan}</span>");
        sb.AppendLine("    </div>");
        sb.AppendLine("    <div class=\"meta\">");
        sb.AppendLine($"      <div><strong>Сдача:</strong> {E(report.SubmissionId)} (попытка #{report.AttemptNumber})</div>");
        sb.AppendLine($"      <div><strong>Задание:</strong> {E(report.AssignmentId)}</div>");
        sb.AppendLine($"      <div><strong>Студент:</strong> {E(report.StudentName)} ({E(report.StudentId)})</div>");
        sb.AppendLine($"      <div><strong>Стек:</strong> {E(report.DetectedStack)}</div>");
        sb.AppendLine($"      <div><strong>Файл:</strong> {E(report.OriginalFileName)}</div>");
        sb.AppendLine($"      <div><strong>Артефакт:</strong> {E(report.ArtifactId)}</div>");
        sb.AppendLine("    </div>");
        sb.AppendLine($"    <p><strong>Резюме:</strong> {E(report.Summary)}</p>");
        sb.AppendLine("    <h3>Детали проверок</h3>");
        sb.AppendLine("    <table>");
        sb.AppendLine("      <thead><tr><th>Правило</th><th>Уровень</th><th>Результат</th></tr></thead>");
        sb.AppendLine($"      <tbody>{rows}</tbody>");
        sb.AppendLine("    </table>");
        sb.AppendLine("    <h3>Build Log</h3>");
        sb.AppendLine($"    <pre>{E(report.BuildLog)}</pre>");
        sb.AppendLine("  </div>");
        sb.AppendLine("</body>");
        sb.AppendLine("</html>");
        return sb.ToString();
    }

    public static string RenderAssignmentDashboard(AssignmentReportsSummaryDto summary)
    {
        var rows = new StringBuilder();
        foreach (var item in summary.Reports)
        {
            var color = item.Status switch
            {
                "Green" => "#22c55e",
                "Yellow" => "#f59e0b",
                _ => "#ef4444"
            };
            rows.AppendLine("<tr>");
            rows.AppendLine($"  <td>{E(item.StudentName)} ({E(item.StudentId)})</td>");
            rows.AppendLine($"  <td>#{item.AttemptNumber}</td>");
            rows.AppendLine($"  <td>{E(item.OriginalFileName)}</td>");
            rows.AppendLine($"  <td>{E(item.DetectedStack)}</td>");
            rows.AppendLine($"  <td style=\"color:{color};font-weight:bold;\">{E(item.Status)}</td>");
            rows.AppendLine($"  <td>{(item.IsSuccess ? "Да" : "Нет")}</td>");
            rows.AppendLine($"  <td><a href=\"/api/submissions/{Uri.EscapeDataString(item.SubmissionId)}/card\" style=\"color:#38bdf8;\">Карточка билда</a></td>");
            rows.AppendLine("</tr>");
        }

        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang=\"ru\">");
        sb.AppendLine("<head>");
        sb.AppendLine("  <meta charset=\"utf-8\" />");
        sb.AppendLine($"  <title>ВышBuild — Сводка по заданию {E(summary.AssignmentId)}</title>");
        sb.AppendLine("  <style>");
        sb.AppendLine("    body { font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, sans-serif; background: #0f172a; color: #e2e8f0; margin: 0; padding: 32px; }");
        sb.AppendLine("    .wrap { max-width: 1050px; margin: 0 auto; background: #1e293b; border-radius: 14px; padding: 28px; }");
        sb.AppendLine("    .stats { display: flex; gap: 16px; margin: 20px 0; }");
        sb.AppendLine("    .stat { flex: 1; background: #0f172a; padding: 16px; border-radius: 10px; text-align: center; }");
        sb.AppendLine("    .stat b { display: block; font-size: 24px; margin-top: 4px; }");
        sb.AppendLine("    table { width: 100%; border-collapse: collapse; margin-top: 16px; font-size: 14px; }");
        sb.AppendLine("    th, td { text-align: left; padding: 10px 12px; border-bottom: 1px solid #334155; }");
        sb.AppendLine("    th { color: #94a3b8; }");
        sb.AppendLine("  </style>");
        sb.AppendLine("</head>");
        sb.AppendLine("<body>");
        sb.AppendLine("  <div class=\"wrap\">");
        sb.AppendLine($"    <h1>ВышBuild — Аналитика по заданию «{E(summary.AssignmentId)}»</h1>");
        sb.AppendLine("    <div class=\"stats\">");
        sb.AppendLine($"      <div class=\"stat\">Всего сдач<b>{summary.TotalSubmissions}</b></div>");
        sb.AppendLine($"      <div class=\"stat\" style=\"color:#22c55e;\">Green<b>{summary.GreenCount}</b></div>");
        sb.AppendLine($"      <div class=\"stat\" style=\"color:#f59e0b;\">Yellow<b>{summary.YellowCount}</b></div>");
        sb.AppendLine($"      <div class=\"stat\" style=\"color:#ef4444;\">Red<b>{summary.RedCount}</b></div>");
        sb.AppendLine($"      <div class=\"stat\">Успешных<b>{summary.SuccessRatePercent}%</b></div>");
        sb.AppendLine("    </div>");
        sb.AppendLine("    <table>");
        sb.AppendLine("      <thead>");
        sb.AppendLine("        <tr><th>Студент</th><th>Попытка</th><th>Файл</th><th>Стек</th><th>Статус</th><th>Успех</th><th>Отчёт</th></tr>");
        sb.AppendLine("      </thead>");
        sb.AppendLine($"      <tbody>{rows}</tbody>");
        sb.AppendLine("    </table>");
        sb.AppendLine("  </div>");
        sb.AppendLine("</body>");
        sb.AppendLine("</html>");
        return sb.ToString();
    }

    private static string E(string value) => WebUtility.HtmlEncode(value);
}
