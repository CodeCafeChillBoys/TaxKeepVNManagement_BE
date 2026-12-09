using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using TaxKeepVN.Application.DTOs.TaxAI;
using TaxKeepVN.Application.Service.Interfaces;
using TaxKeepVNManagementSystem.Attributes;

namespace TaxKeepVNManagementSystem.Controllers
{
    [ApiController]
    [Route("api/v1/admin/tax-rules")]
    [HasPermission("admin.tax_rule.manage")]
    public class TaxAdminController : ControllerBase
    {
        private readonly ITaxAIProducerService _producerService;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IDependentRuleService _dependentRuleService;
        private readonly ILogger<TaxAdminController> _logger;

        public TaxAdminController(
            ITaxAIProducerService producerService,
            IHttpClientFactory httpClientFactory,
            IDependentRuleService dependentRuleService,
            ILogger<TaxAdminController> logger)
        {
            _producerService = producerService;
            _httpClientFactory = httpClientFactory;
            _dependentRuleService = dependentRuleService;
            _logger = logger;
        }

        [HttpPost("upload")]
        [Consumes("multipart/form-data")]
        [ProducesResponseType(StatusCodes.Status202Accepted)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public async Task<IActionResult> UploadTaxDocument([FromForm] TaxDocumentUploadRequest request)
        {
            if (request.File == null || request.File.Length == 0)
                return BadRequest("Vui long chon file PDF luat thue.");

            var adminIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("userId")?. Value;
            Guid? adminId = Guid.TryParse(adminIdClaim, out var parsedGuid) ? parsedGuid : null;

            string fileBase64;
            using (var memoryStream = new MemoryStream())
            {
                await request.File.CopyToAsync(memoryStream);
                fileBase64 = Convert.ToBase64String(memoryStream.ToArray());
            }

            var taskId = Guid.NewGuid();
            var message = new TaxRuleExtractRequestMessage
            {
                TaskId    = taskId,
                AdminId   = adminId,
                FileName  = request.File.FileName,
                FileBase64 = fileBase64,
                TaxYear   = request.TaxYear,
                Name      = request.Name,
                SourceUrl = request.SourceUrl
            };
            _producerService.PublishExtractionTask(message);
            return Accepted(new { message = "Tai lieu dang duoc AI phan tich.", taskId, adminId });
        }

        [HttpPost("documents/upload")]
        [Consumes("multipart/form-data")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public async Task<IActionResult> UploadTaxDocumentSync(
            [FromForm] TaxDocumentUploadRequest request,
            CancellationToken cancellationToken)
        {
            if (request.File == null || request.File.Length == 0)
                return BadRequest(new { message = "Vui long chon file PDF luat thue." });

            var adminIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? User.FindFirst("userId")?.Value
                ?? User.FindFirst("sub")?.Value
                ?? User.FindFirst("adminId")?.Value;

            using var content = new MultipartFormDataContent();
            await using var fileStream = request.File.OpenReadStream();
            using var fileContent = new StreamContent(fileStream);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue(
                string.IsNullOrWhiteSpace(request.File.ContentType) ? "application/pdf" : request.File.ContentType);
            content.Add(fileContent, "file", request.File.FileName);
            content.Add(new StringContent(request.TaxYear.ToString(CultureInfo.InvariantCulture)), "taxYear");

            if (!string.IsNullOrWhiteSpace(request.Name))
                content.Add(new StringContent(request.Name), "name");
            if (!string.IsNullOrWhiteSpace(request.SourceUrl))
                content.Add(new StringContent(request.SourceUrl), "sourceUrl");
            if (!string.IsNullOrWhiteSpace(adminIdClaim) && Guid.TryParse(adminIdClaim, out var parsedAdminId))
                content.Add(new StringContent(parsedAdminId.ToString()), "adminId");

            return await ForwardTaxRuleRequestAsync(HttpMethod.Post, "/api/tax-rules/documents/upload", cancellationToken, content);
        }

        [HttpGet]
        public Task<IActionResult> GetTaxRules(CancellationToken cancellationToken) =>
            ForwardTaxRuleRequestAsync(HttpMethod.Get, "/api/tax-rules", cancellationToken);

        [HttpGet("year/{taxYear:int}")]
        public Task<IActionResult> GetTaxRulesByYear([FromRoute] int taxYear, CancellationToken cancellationToken) =>
            ForwardTaxRuleRequestAsync(HttpMethod.Get, $"/api/tax-rules/year/{taxYear}", cancellationToken);

        [HttpGet("{id:guid}")]
        public Task<IActionResult> GetTaxRule([FromRoute] Guid id, CancellationToken cancellationToken) =>
            ForwardTaxRuleRequestAsync(HttpMethod.Get, $"/api/tax-rules/{id}", cancellationToken);

        [HttpPut("{id:guid}")]
        [Consumes("application/json")]
        public Task<IActionResult> UpdateTaxRule(
            [FromRoute] Guid id,
            [FromBody] JsonElement payload,
            CancellationToken cancellationToken) =>
            ForwardTaxRuleRequestAsync(HttpMethod.Put, $"/api/tax-rules/{id}", cancellationToken, JsonContent.Create(payload));

        [HttpPost("{ruleId:guid}/dependent-rules")]
        [Consumes("application/json")]
        public Task<IActionResult> CreateDependentRule(
            [FromRoute] Guid ruleId,
            [FromBody] JsonElement payload,
            CancellationToken cancellationToken) =>
            ForwardTaxRuleRequestAsync(HttpMethod.Post, $"/api/tax-rules/{ruleId}/dependent-rules", cancellationToken, JsonContent.Create(payload));

        [HttpPut("dependent-rules/{dependentRuleId:guid}")]
        [Consumes("application/json")]
        public Task<IActionResult> UpdateDependentRule(
            [FromRoute] Guid dependentRuleId,
            [FromBody] JsonElement payload,
            CancellationToken cancellationToken) =>
            ForwardTaxRuleRequestAsync(HttpMethod.Put, $"/api/tax-rules/dependent-rules/{dependentRuleId}", cancellationToken, JsonContent.Create(payload));

        [HttpDelete("dependent-rules/{dependentRuleId:guid}")]
        public Task<IActionResult> DeleteDependentRule(
            [FromRoute] Guid dependentRuleId,
            CancellationToken cancellationToken) =>
            ForwardTaxRuleRequestAsync(HttpMethod.Delete, $"/api/tax-rules/dependent-rules/{dependentRuleId}", cancellationToken);

        [HttpPost("dependent-rules/{dependentRuleId:guid}/documents")]
        [Consumes("application/json")]
        public Task<IActionResult> AddRequiredDocument(
            [FromRoute] Guid dependentRuleId,
            [FromBody] JsonElement payload,
            CancellationToken cancellationToken) =>
            ForwardTaxRuleRequestAsync(HttpMethod.Post, $"/api/tax-rules/dependent-rules/{dependentRuleId}/documents", cancellationToken, JsonContent.Create(payload));

        [HttpPut("dependent-rules/documents/{documentId:guid}")]
        [Consumes("application/json")]
        public Task<IActionResult> UpdateRequiredDocument(
            [FromRoute] Guid documentId,
            [FromBody] JsonElement payload,
            CancellationToken cancellationToken) =>
            ForwardTaxRuleRequestAsync(HttpMethod.Put, $"/api/tax-rules/dependent-rules/documents/{documentId}", cancellationToken, JsonContent.Create(payload));

        [HttpDelete("dependent-rules/documents/{documentId:guid}")]
        public Task<IActionResult> DeleteRequiredDocument(
            [FromRoute] Guid documentId,
            CancellationToken cancellationToken) =>
            ForwardTaxRuleRequestAsync(HttpMethod.Delete, $"/api/tax-rules/dependent-rules/documents/{documentId}", cancellationToken);

        private async Task<IActionResult> ForwardTaxRuleRequestAsync(
            HttpMethod method,
            string path,
            CancellationToken cancellationToken,
            HttpContent? content = null)
        {
            using var request = new HttpRequestMessage(method, path) { Content = content };
            var httpClient = _httpClientFactory.CreateClient("TaxAIService");

            try
            {
                using var response = await httpClient.SendAsync(request, cancellationToken);
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                var mediaType = response.Content.Headers.ContentType?.MediaType;
                var isJson = mediaType == "application/json" ||
                    mediaType?.EndsWith("+json", StringComparison.OrdinalIgnoreCase) == true;

                return new ContentResult
                {
                    StatusCode = (int)response.StatusCode,
                    Content = body,
                    ContentType = isJson ? mediaType : "text/plain"
                };
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return StatusCode(StatusCodes.Status504GatewayTimeout,
                    new { message = "TaxAIService phan hoi qua thoi gian cho." });
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "[TaxAdmin] TaxAIService request failed for {Method} {Path}.", method, path);
                return StatusCode(StatusCodes.Status503ServiceUnavailable,
                    new { message = "Khong the ket noi TaxAIService." });
            }
        }

        [HttpPost("{id:guid}/approve")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
        public async Task<IActionResult> ApproveTaxRule([FromRoute] Guid id)
        {
            var adminIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier)
                               ?? User.FindFirstValue("sub")
                               ?? User.FindFirstValue("adminId");
            if (string.IsNullOrWhiteSpace(adminIdClaim) || !Guid.TryParse(adminIdClaim, out var adminGuid))
                return Unauthorized(new { message = "Khong xac dinh duoc danh tinh Admin." });

            var httpClient = _httpClientFactory.CreateClient("TaxAIService");
            var payload = new { adminId = adminGuid };

            try
            {
                var approveResponse = await httpClient.PostAsJsonAsync($"/api/tax-rules/{id}/approve", payload);
                if (!approveResponse.IsSuccessStatusCode)
                {
                    var error = await approveResponse.Content.ReadFromJsonAsync<object>();
                    return StatusCode((int)approveResponse.StatusCode, error);
                }
                var approveResult = await approveResponse.Content.ReadFromJsonAsync<TaxRuleApproveResponse>();

                try
                {
                    var detailResponse = await httpClient.GetAsync($"/api/tax-rules/{id}");
                    if (detailResponse.IsSuccessStatusCode)
                    {
                        var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                        var detail = await detailResponse.Content.ReadFromJsonAsync<TaxRuleDetailFromAiDto>(jsonOptions);
                        var depRules = detail?.Data?.DependentRules;
                        if (depRules != null && depRules.Count > 0)
                        {
                            var (added, updated, deactivated) = await _dependentRuleService.SyncFromAiAsync(depRules);
                            _logger.LogInformation("[TaxAdmin] Auto-sync sau Approve ruleSetId={Id}: +{Added} moi, {Updated} cap nhat, {Deactivated} vo hieu hoa.", id, added, updated, deactivated);
                        }
                        else
                        {
                            _logger.LogWarning("[TaxAdmin] Approve ruleSetId={Id} OK nhung dependentRules rong.", id);
                        }
                    }
                    else
                    {
                        _logger.LogWarning("[TaxAdmin] Approve OK, khong lay duoc detail ruleSetId={Id}.", id);
                    }
                }
                catch (Exception syncEx)
                {
                    _logger.LogWarning(syncEx, "[TaxAdmin] Auto-sync that bai sau Approve ruleSetId={Id}.", id);
                }

                return Ok(approveResult);
            }
            catch (HttpRequestException ex)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable,
                    new { message = "Khong the ket noi TaxAIService.", detail = ex.Message });
            }
        }

        [HttpPost("sync-active")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
        public async Task<IActionResult> SyncActiveTaxRules([FromQuery] int? taxYear = null)
        {
            var targetYear = taxYear ?? DateTime.UtcNow.Year;
            var httpClient = _httpClientFactory.CreateClient("TaxAIService");
            try
            {
                var listResponse = await httpClient.GetAsync("/api/tax-rules");
                if (!listResponse.IsSuccessStatusCode)
                    return StatusCode((int)listResponse.StatusCode, new { message = "Khong lay duoc danh sach bo luat tu TaxAIService." });

                var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                var ruleSets = await listResponse.Content
                    .ReadFromJsonAsync<System.Collections.Generic.List<TaxRuleSetFromAiDto>>(jsonOptions);

                if (ruleSets == null || ruleSets.Count == 0)
                    return NotFound(new { message = "TaxAIService chua co bo luat nao." });

                var activeSets = ruleSets.FindAll(r =>
                    (string.Equals(r.Status, "Active", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(r.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase)) &&
                    r.TaxYear == targetYear);

                if (activeSets.Count == 0)
                    return NotFound(new { message = $"Khong co bo luat nao dang Active cho nam thue {targetYear} trong TaxAIService." });

                // Có nhiều bộ cùng năm thì lấy bộ có effectiveDate mới nhất
                var selectedSets = activeSets
                    .OrderByDescending(r => r.EffectiveDate ?? DateTime.MinValue)
                    .Take(1)
                    .ToList();

                var allDepRules = new System.Collections.Generic.List<TaxKeepVN.Application.DTOs.TaxAI.DependentRuleFromAiDto>();
                foreach (var ruleSet in selectedSets)
                {
                    if (ruleSet.RuleSetId == null) continue;
                    var detailResp = await httpClient.GetAsync($"/api/tax-rules/{ruleSet.RuleSetId}");
                    if (!detailResp.IsSuccessStatusCode) continue;
                    var detail = await detailResp.Content.ReadFromJsonAsync<TaxRuleDetailFromAiDto>(jsonOptions);
                    var depRules = detail?.Data?.DependentRules;
                    if (depRules != null && depRules.Count > 0)
                    {
                        allDepRules.AddRange(depRules);
                    }
                }

                int totalAdded = 0, totalUpdated = 0, totalDeactivated = 0;
                if (allDepRules.Count > 0)
                {
                    var (added, updated, deactivated) = await _dependentRuleService.SyncFromAiAsync(allDepRules);
                    totalAdded = added;
                    totalUpdated = updated;
                    totalDeactivated = deactivated;
                }

                _logger.LogInformation("[TaxAdmin] sync-active hoan tat: taxYear={TaxYear}, +{Added} moi, {Updated} cap nhat, {Deactivated} vo hieu hoa.", targetYear, totalAdded, totalUpdated, totalDeactivated);

                return Ok(new
                {
                    message = "Dong bo bo luat Active tu TaxAIService thanh cong.",
                    taxYear = targetYear,
                    activeSetsCount = selectedSets.Count,
                    added = totalAdded,
                    updated = totalUpdated,
                    deactivated = totalDeactivated
                });
            }
            catch (HttpRequestException ex)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable,
                    new { message = "Khong the ket noi TaxAIService.", detail = ex.Message });
            }
        }
    }
}
