using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using VyshBuild.Shared;

namespace VyshBuild.ApiGateway;

/// <summary>
/// Синхронный HTTP-адаптер к File Analysis Service (Build Service).
/// </summary>
public sealed class HttpFileAnalysisClient : IFileAnalysisClient
{
    private const string ServiceName = "FileAnalysisService";
    private readonly HttpClient _httpClient;

    public HttpFileAnalysisClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<BuildReportDto> AnalyzeSubmissionAsync(AnalyzeSubmissionRequest request, CancellationToken ct = default)
    {
        try
        {
            using var response = await _httpClient.PostAsJsonAsync("/internal/analyze", request, ct);
            if (!response.IsSuccessStatusCode)
            {
                if (response.StatusCode == HttpStatusCode.BadGateway
                    && response.Content.Headers.ContentType?.MediaType == "application/json")
                {
                    var error = await response.Content.ReadFromJsonAsync<ServiceErrorResponse>(cancellationToken: ct);
                    if (error?.ErrorCode == "ARTIFACT_STORAGE_UNAVAILABLE")
                    {
                        throw new DownstreamServiceException(
                            "FileStoringService", StatusCodes.Status503ServiceUnavailable, error.Message,
                            analysisDefinitelyFailed: true);
                    }
                }

                throw new DownstreamServiceException(
                    ServiceName,
                    (int)response.StatusCode >= 500 ? StatusCodes.Status503ServiceUnavailable : (int)response.StatusCode,
                    $"Сервис анализа сборки ({ServiceName}) вернул ошибку {(int)response.StatusCode}.",
                    analysisDefinitelyFailed: response.StatusCode == HttpStatusCode.BadRequest);
            }

            var report = await response.Content.ReadFromJsonAsync<BuildReportDto>(cancellationToken: ct);
            return report ?? throw new DownstreamServiceException(
                ServiceName,
                StatusCodes.Status502BadGateway,
                $"Сервис {ServiceName} вернул пустой ответ после проверки.");
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            // После соединения отмена или обрыв ответа не определяют исход записи.
            var definitelyFailed = ex is HttpRequestException requestError
                && (requestError.HttpRequestError == HttpRequestError.NameResolutionError
                    || (requestError.HttpRequestError == HttpRequestError.ConnectionError
                        && requestError.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionRefused }));
            throw new DownstreamServiceException(
                ServiceName,
                StatusCodes.Status503ServiceUnavailable,
                $"Сервис анализа сборки ({ServiceName}) недоступен. Повторите попытку позже.",
                analysisDefinitelyFailed: definitelyFailed);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            throw new DownstreamServiceException(
                ServiceName,
                StatusCodes.Status502BadGateway,
                $"Сервис {ServiceName} вернул некорректный ответ после проверки.");
        }
    }

    public Task<BuildReportDto?> GetReportBySubmissionIdAsync(string submissionId, CancellationToken ct = default) =>
        GetReportAsync($"/internal/reports/{Uri.EscapeDataString(submissionId)}", ct);

    public Task<BuildReportDto?> GetReportByArtifactIdAsync(string artifactId, CancellationToken ct = default) =>
        GetReportAsync($"/internal/artifacts/{Uri.EscapeDataString(artifactId)}/report", ct);

    private async Task<BuildReportDto?> GetReportAsync(string path, CancellationToken ct)
    {
        try
        {
            using var response = await _httpClient.GetAsync(path, ct);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return null;

            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                throw new DownstreamServiceException(
                    ServiceName,
                    StatusCodes.Status503ServiceUnavailable,
                    $"Не удалось получить отчёт из {ServiceName}.",
                    body);
            }

            return await response.Content.ReadFromJsonAsync<BuildReportDto>(cancellationToken: ct);
        }
        catch (DownstreamServiceException)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new DownstreamServiceException(
                ServiceName,
                StatusCodes.Status503ServiceUnavailable,
                $"Сервис анализа сборки ({ServiceName}) недоступен.",
                ex.Message);
        }
    }

    public async Task<string?> GetBuildCardHtmlAsync(string submissionId, CancellationToken ct = default)
    {
        try
        {
            using var response = await _httpClient.GetAsync($"/internal/reports/{Uri.EscapeDataString(submissionId)}/card", ct);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return null;

            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                throw new DownstreamServiceException(
                    ServiceName,
                    StatusCodes.Status503ServiceUnavailable,
                    $"Не удалось построить карточку билда в {ServiceName}.",
                    body);
            }

            return await response.Content.ReadAsStringAsync(ct);
        }
        catch (DownstreamServiceException)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new DownstreamServiceException(
                ServiceName,
                StatusCodes.Status503ServiceUnavailable,
                $"Сервис анализа сборки ({ServiceName}) недоступен.",
                ex.Message);
        }
    }

    public async Task<AssignmentReportsSummaryDto> GetAssignmentReportsAsync(
        string assignmentId,
        bool latestOnly,
        CancellationToken ct = default)
    {
        try
        {
            var url = $"/internal/assignments/{Uri.EscapeDataString(assignmentId)}/reports?latestOnly={latestOnly.ToString().ToLowerInvariant()}";
            using var response = await _httpClient.GetAsync(url, ct);

            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                throw new DownstreamServiceException(
                    ServiceName,
                    StatusCodes.Status503ServiceUnavailable,
                    $"Не удалось получить аналитику по заданию из {ServiceName}.",
                    body);
            }

            var summary = await response.Content.ReadFromJsonAsync<AssignmentReportsSummaryDto>(cancellationToken: ct);
            return summary ?? throw new DownstreamServiceException(
                ServiceName,
                StatusCodes.Status502BadGateway,
                $"Сервис {ServiceName} вернул пустую сводку.");
        }
        catch (DownstreamServiceException)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new DownstreamServiceException(
                ServiceName,
                StatusCodes.Status503ServiceUnavailable,
                $"Сервис анализа сборки ({ServiceName}) недоступен.",
                ex.Message);
        }
    }

    public async Task<string> GetAssignmentDashboardHtmlAsync(
        string assignmentId,
        bool latestOnly,
        CancellationToken ct = default)
    {
        try
        {
            var url = $"/internal/assignments/{Uri.EscapeDataString(assignmentId)}/dashboard?latestOnly={latestOnly.ToString().ToLowerInvariant()}";
            using var response = await _httpClient.GetAsync(url, ct);

            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                throw new DownstreamServiceException(
                    ServiceName,
                    StatusCodes.Status503ServiceUnavailable,
                    $"Не удалось получить дашборд из {ServiceName}.",
                    body);
            }

            return await response.Content.ReadAsStringAsync(ct);
        }
        catch (DownstreamServiceException)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new DownstreamServiceException(
                ServiceName,
                StatusCodes.Status503ServiceUnavailable,
                $"Сервис анализа сборки ({ServiceName}) недоступен.",
                ex.Message);
        }
    }

    public async Task<bool> IsHealthyAsync(CancellationToken ct = default)
    {
        try
        {
            using var response = await _httpClient.GetAsync("/health", ct);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }
}
