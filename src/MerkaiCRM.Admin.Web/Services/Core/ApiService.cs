using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;

namespace MerkaiCRM.Admin.Web.Services.Core
{
    /// <summary>
    /// Base interface for all API service operations
    /// </summary>
   

    /// <summary>
    /// Base API service with HTTP operations
    /// All modular services (LeadService, UserService, etc.) will use this
    /// </summary>
    public class ApiService : IApiService
    {
        private readonly HttpClient _http;
        private readonly JsonSerializerOptions _json;
        private readonly ILogger<ApiService> _logger;

        public ApiService(HttpClient http, ILogger<ApiService> logger)
        {
            _http = http;
            _logger = logger;
            _json = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            };
        }

        public async Task<T> GetAsync<T>(string url)
        {
            try
            {
                var response = await _http.GetAsync(url);
                var body = await response.Content.ReadAsStringAsync();
                
                if (!response.IsSuccessStatusCode)
                    throw new HttpRequestException($"GET {url} failed: {response.StatusCode} - {body}");

                return await response.Content.ReadFromJsonAsync<T>(_json)
                    ?? throw new InvalidOperationException("Response is null");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "GET {Url} failed", url);
                throw;
            }
        }

        public async Task<T> PostAsync<T>(string url, object? payload)
        {
            try
            {
                var response = await _http.PostAsJsonAsync(url, payload, _json);
                var body = await response.Content.ReadAsStringAsync();
                
                if (!response.IsSuccessStatusCode)
                    throw new HttpRequestException($"POST {url} failed: {response.StatusCode} - {body}");

                return await response.Content.ReadFromJsonAsync<T>(_json)
                    ?? throw new InvalidOperationException("Response is null");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "POST {Url} failed", url);
                throw;
            }
        }

        public async Task<T> PostMultipartAsync<T>(string url, MultipartFormDataContent content)
        {
            var response = await _http.PostAsync(url, content);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync();
            return JsonSerializer.Deserialize<T>(json, _json)!;
        }
        public async Task<T> PutAsync<T>(string url, object? payload)
        {
            try
            {
                var response = await _http.PutAsJsonAsync(url, payload, _json);
                var body = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                    throw new HttpRequestException($"PUT {url} failed: {response.StatusCode} - {body}");

                return await response.Content.ReadFromJsonAsync<T>(_json)
                    ?? throw new InvalidOperationException("Response is null");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "PUT {Url} failed", url);
                throw;
            }
        }
        public async Task PostVoidAsync(string url, object? payload)
        {
            try
            {
                var response = await _http.PostAsJsonAsync(url, payload, _json);
                var body = await response.Content.ReadAsStringAsync();
                
                if (!response.IsSuccessStatusCode)
                    throw new HttpRequestException($"POST {url} failed: {response.StatusCode} - {body}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "POST {Url} failed", url);
                throw;
            }
        }

        public async Task PutVoidAsync(string url, object? payload)
        {
            try
            {
                var response = await _http.PutAsJsonAsync(url, payload, _json);
                var body = await response.Content.ReadAsStringAsync();
                
                if (!response.IsSuccessStatusCode)
                    throw new HttpRequestException($"PUT {url} failed: {response.StatusCode} - {body}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "PUT {Url} failed", url);
                throw;
            }
        }

        public async Task PatchVoidAsync(string url, object? payload)
        {
            try
            {
                var response = await _http.PatchAsJsonAsync(url, payload, _json);
                var body = await response.Content.ReadAsStringAsync();
                
                if (!response.IsSuccessStatusCode)
                    throw new HttpRequestException($"PATCH {url} failed: {response.StatusCode} - {body}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "PATCH {Url} failed", url);
                throw;
            }
        }

        public async Task DeleteAsync(string url)
        {
            try
            {
                var response = await _http.DeleteAsync(url);
                var body = await response.Content.ReadAsStringAsync();
                
                if (!response.IsSuccessStatusCode)
                    throw new HttpRequestException($"DELETE {url} failed: {response.StatusCode} - {body}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "DELETE {Url} failed", url);
                throw;
            }
        }
        public async Task<byte[]> GetBytesAsync(string url)
        {
            var response = await _http.GetAsync(url);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsByteArrayAsync();
        }
    }
}
