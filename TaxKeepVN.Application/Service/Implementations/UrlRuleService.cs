using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TaxKeepVN.Application.DTOs.TaxAI;
using TaxKeepVN.Application.Service.Interfaces;

namespace TaxKeepVN.Application.Service.Implementations
{
    public class UrlRuleService : IUrlRuleService
    {
        private const string CachePrefix = "taxkeep:url_rules:";
        private const string CacheKeyAll = CachePrefix + "all";
        private const string CacheKeyActive = CachePrefix + "active";
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly HttpClient _httpClient;
        private readonly ILogger<UrlRuleService> _logger;
        private readonly IRedisCacheService? _redisCache;

        public UrlRuleService(
            IHttpClientFactory httpClientFactory,
            ILogger<UrlRuleService> logger,
            IRedisCacheService? redisCache = null)
        {
            _httpClient = httpClientFactory.CreateClient("TaxAIService");
            _logger = logger;
            _redisCache = redisCache;
        }

        // 1. GET /api/url-rules
        public async Task<List<UrlRuleResponse>> GetUrlRulesAsync(bool activeOnly = false)
        {
            var cacheKey = activeOnly ? CacheKeyActive : CacheKeyAll;
            if (_redisCache != null)
            {
                var cached = await _redisCache.GetAsync<List<UrlRuleResponse>>(cacheKey);
                if (cached != null && cached.Count > 0)
                    return cached;
            }

            var url = $"/api/url-rules?active_only={activeOnly.ToString().ToLower()}";
            var response = await _httpClient.GetAsync(url);
            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync();
                _logger.LogError("Lỗi khi lấy danh sách UrlRules: {StatusCode} - {Error}", response.StatusCode, error);
                throw new HttpRequestException($"AI Service error: {response.StatusCode} - {error}");
            }

            var rawJson = await response.Content.ReadAsStringAsync();
            var result = await FilterSoftDeletedRulesAsync(rawJson, activeOnly);

            if (_redisCache != null && result.Count > 0)
            {
                await _redisCache.SetAsync(cacheKey, result, TimeSpan.FromHours(24));
            }

            return result;
        }

        // 2. GET /api/url-rules/{id}
        public async Task<UrlRuleResponse?> GetUrlRuleByIdAsync(Guid id)
        {
            var response = await _httpClient.GetAsync($"/api/url-rules/{id}");
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync();
                _logger.LogError("Lỗi khi lấy chi tiết UrlRule {Id}: {StatusCode} - {Error}", id, response.StatusCode, error);
                throw new HttpRequestException($"AI Service error: {response.StatusCode} - {error}");
            }

            return await response.Content.ReadFromJsonAsync<UrlRuleResponse>();
        }

        // 3. POST /api/url-rules
        public async Task<UrlRuleResponse> CreateUrlRuleAsync(UrlRuleCreateRequest request, Guid adminId)
        {
            var payload = new
            {
                name = request.Name,
                domain = request.Domain,
                description = request.Description,
                isActive = request.IsActive,
                is_active = request.IsActive,
                createdBy = adminId,
                created_by = adminId,
                updatedBy = adminId,
                updated_by = adminId
            };

            var response = await _httpClient.PostAsJsonAsync("/api/url-rules", payload);
            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync();
                _logger.LogError("Lỗi khi tạo UrlRule: {StatusCode} - {Error}", response.StatusCode, error);
                throw new HttpRequestException($"AI Service error: {response.StatusCode} - {error}");
            }

            await InvalidateCacheAsync();

            var result = await response.Content.ReadFromJsonAsync<UrlRuleResponse>();
            return result!;
        }

        // 4. PUT /api/url-rules/{id}
        public async Task<UrlRuleResponse?> UpdateUrlRuleAsync(Guid id, UrlRuleUpdateRequest request, Guid adminId)
        {
            var payload = new Dictionary<string, object?>();
            if (request.Name != null) payload["name"] = request.Name;
            if (!string.IsNullOrWhiteSpace(request.Domain)) payload["domain"] = request.Domain;
            if (request.Description != null) payload["description"] = request.Description;
            if (request.IsActive.HasValue)
            {
                payload["is_active"] = request.IsActive.Value;
                payload["isActive"] = request.IsActive.Value;
            }
            payload["updated_by"] = adminId;
            payload["updatedBy"] = adminId;

            var response = await _httpClient.PutAsJsonAsync($"/api/url-rules/{id}", payload);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync();
                _logger.LogError("Lỗi khi cập nhật UrlRule {Id}: {StatusCode} - {Error}", id, response.StatusCode, error);
                throw new HttpRequestException($"AI Service error: {response.StatusCode} - {error}");
            }

            await InvalidateCacheAsync();

            return await response.Content.ReadFromJsonAsync<UrlRuleResponse>();
        }

        // 5. DELETE /api/url-rules/{id}
        public async Task<bool> DeleteUrlRuleAsync(Guid id)
        {
            var response = await _httpClient.DeleteAsync($"/api/url-rules/{id}");
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return false;
            }

            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync();
                _logger.LogError("Lỗi khi xóa UrlRule {Id}: {StatusCode} - {Error}", id, response.StatusCode, error);
                throw new HttpRequestException($"AI Service error: {response.StatusCode} - {error}");
            }

            await InvalidateCacheAsync();

            return true;
        }

        private async Task<List<UrlRuleResponse>> FilterSoftDeletedRulesAsync(string rawJson, bool activeOnly)
        {
            if (string.IsNullOrWhiteSpace(rawJson))
            {
                return new List<UrlRuleResponse>();
            }

            using var document = JsonDocument.Parse(rawJson);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return new List<UrlRuleResponse>();
            }

            var candidates = new List<(UrlRuleResponse Rule, bool HasDeleteMetadata)>();

            foreach (var element in document.RootElement.EnumerateArray())
            {
                if (IsExplicitlySoftDeleted(element))
                {
                    continue;
                }

                var rule = element.Deserialize<UrlRuleResponse>(JsonOptions);
                if (rule == null)
                {
                    continue;
                }

                if (activeOnly && !rule.IsActive)
                {
                    continue;
                }

                candidates.Add((rule, HasSoftDeleteMetadata(element)));
            }

            var probeTasks = candidates.Select(async candidate =>
            {
                // Nếu AI Service không trả cờ soft-delete trong danh sách tổng,
                // kiểm tra riêng các mục đang inactive (GET /{id} trả 404 = đã xóa mềm).
                if (!candidate.Rule.IsActive && !candidate.HasDeleteMetadata && candidate.Rule.Id != Guid.Empty)
                {
                    var isDeleted = await IsSoftDeletedByProbeAsync(candidate.Rule.Id);
                    if (isDeleted)
                    {
                        return null;
                    }
                }

                return candidate.Rule;
            });

            var resolved = await Task.WhenAll(probeTasks);
            return resolved.Where(r => r != null).Cast<UrlRuleResponse>().ToList();
        }

        private static bool HasSoftDeleteMetadata(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            foreach (var prop in element.EnumerateObject())
            {
                if (prop.Name.Equals("is_deleted", StringComparison.OrdinalIgnoreCase) ||
                    prop.Name.Equals("isDeleted", StringComparison.OrdinalIgnoreCase) ||
                    prop.Name.Equals("deleted_at", StringComparison.OrdinalIgnoreCase) ||
                    prop.Name.Equals("deletedAt", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsExplicitlySoftDeleted(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            foreach (var prop in element.EnumerateObject())
            {
                if ((prop.Name.Equals("is_deleted", StringComparison.OrdinalIgnoreCase) ||
                     prop.Name.Equals("isDeleted", StringComparison.OrdinalIgnoreCase)) &&
                    prop.Value.ValueKind == JsonValueKind.True)
                {
                    return true;
                }

                if ((prop.Name.Equals("deleted_at", StringComparison.OrdinalIgnoreCase) ||
                     prop.Name.Equals("deletedAt", StringComparison.OrdinalIgnoreCase)) &&
                    prop.Value.ValueKind != JsonValueKind.Null &&
                    prop.Value.ValueKind != JsonValueKind.Undefined &&
                    !(prop.Value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(prop.Value.GetString())))
                {
                    return true;
                }

                if (prop.Name.Equals("status", StringComparison.OrdinalIgnoreCase) &&
                    prop.Value.ValueKind == JsonValueKind.String &&
                    string.Equals(prop.Value.GetString(), "DELETED", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private async Task<bool> IsSoftDeletedByProbeAsync(Guid id)
        {
            try
            {
                using var probeResponse = await _httpClient.GetAsync($"/api/url-rules/{id}");
                return probeResponse.StatusCode == HttpStatusCode.NotFound;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Không thể kiểm tra trạng thái xóa mềm của UrlRule {Id}.", id);
                return false;
            }
        }

        private async Task InvalidateCacheAsync()
        {
            if (_redisCache == null)
            {
                return;
            }

            await _redisCache.RemoveAsync(CacheKeyAll);
            await _redisCache.RemoveAsync(CacheKeyActive);
            await _redisCache.RemoveByPrefixAsync(CachePrefix);
        }
    }
}
