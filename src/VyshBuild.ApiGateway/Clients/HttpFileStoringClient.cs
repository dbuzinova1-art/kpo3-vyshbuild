using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using VyshBuild.Shared;

namespace VyshBuild.ApiGateway;

/// <summary>
/// Синхронный HTTP-адаптер к File Storing Service.
/// Перехватывает сетевые сбои, таймауты и 5xx, превращая их в DownstreamServiceException.
/// </summary>
public sealed class HttpFileStoringClient : IFileStoringClient
{
    private const string ServiceName = "FileStoringService";
    private readonly HttpClient _httpClient;

    public HttpFileStoringClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<ArtifactDto> UploadArtifactAsync(
        string fileName,
        string contentType,
        Stream content,
        CancellationToken ct = default)
    {
        try
        {
            using var form = new MultipartFormDataContent();
            var streamContent = new StreamContent(content);
            streamContent.Headers.ContentType = MediaTypeHeaderValue.TryParse(contentType, out var parsed)
                ? parsed
                : new MediaTypeHeaderValue("application/octet-stream");

            form.Add(streamContent, "file", fileName);

            using var response = await _httpClient.PostAsync("/internal/artifacts", form, ct);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                throw new DownstreamServiceException(
                    ServiceName,
                    (int)response.StatusCode >= 500 ? StatusCodes.Status503ServiceUnavailable : (int)response.StatusCode,
                    $"Сервис хранения файлов ({ServiceName}) вернул ошибку {(int)response.StatusCode}.",
                    body);
            }

            var dto = await response.Content.ReadFromJsonAsync<ArtifactDto>(cancellationToken: ct);
            return dto ?? throw new DownstreamServiceException(
                ServiceName,
                StatusCodes.Status502BadGateway,
                $"Сервис {ServiceName} вернул пустой ответ при сохранении файла.");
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
                $"Сервис хранения файлов ({ServiceName}) недоступен. Повторите попытку позже.",
                ex.Message);
        }
    }

    public async Task<ArtifactDto?> GetArtifactMetadataAsync(string artifactId, CancellationToken ct = default)
    {
        try
        {
            using var response = await _httpClient.GetAsync($"/internal/artifacts/{Uri.EscapeDataString(artifactId)}", ct);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return null;

            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                throw new DownstreamServiceException(
                    ServiceName,
                    StatusCodes.Status503ServiceUnavailable,
                    $"Ошибка при обращении к {ServiceName}.",
                    body);
            }

            return await response.Content.ReadFromJsonAsync<ArtifactDto>(cancellationToken: ct);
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
                $"Сервис хранения файлов ({ServiceName}) недоступен.",
                ex.Message);
        }
    }

    public async Task<(Stream Content, string ContentType, string FileName)?> DownloadArtifactAsync(
        string artifactId,
        CancellationToken ct = default)
    {
        try
        {
            var response = await _httpClient.GetAsync(
                $"/internal/artifacts/{Uri.EscapeDataString(artifactId)}/content",
                HttpCompletionOption.ResponseHeadersRead,
                ct);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                response.Dispose();
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                response.Dispose();
                throw new DownstreamServiceException(
                    ServiceName,
                    StatusCodes.Status503ServiceUnavailable,
                    $"Не удалось скачать артефакт из {ServiceName}.",
                    body);
            }

            var contentType = response.Content.Headers.ContentType?.ToString() ?? "application/octet-stream";
            var fileName = response.Content.Headers.ContentDisposition?.FileNameStar
                           ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"')
                           ?? $"{artifactId}.bin";

            var memory = new MemoryStream();
            await using (var networkStream = await response.Content.ReadAsStreamAsync(ct))
            {
                await networkStream.CopyToAsync(memory, ct);
            }
            response.Dispose();
            memory.Position = 0;

            return (memory, contentType, fileName);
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
                $"Сервис хранения файлов ({ServiceName}) недоступен.",
                ex.Message);
        }
    }

    public async Task<bool> DeleteArtifactAsync(string artifactId, CancellationToken ct = default)
    {
        try
        {
            using var response = await _httpClient.DeleteAsync($"/internal/artifacts/{Uri.EscapeDataString(artifactId)}", ct);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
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
