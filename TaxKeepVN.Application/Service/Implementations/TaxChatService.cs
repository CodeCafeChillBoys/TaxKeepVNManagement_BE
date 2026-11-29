using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TaxKeepVN.Application.DTOs.TaxAI;
using TaxKeepVN.Application.Exceptions;
using TaxKeepVN.Application.Service.Interfaces;

namespace TaxKeepVN.Application.Service.Implementations
{
    public class TaxChatService : ITaxChatService
    {
        private readonly HttpClient _httpClient;
        private readonly ILogger<TaxChatService> _logger;
        private readonly ISubscriptionQuotaService? _quotaService;

        public TaxChatService(
            IHttpClientFactory httpClientFactory,
            ILogger<TaxChatService> logger,
            ISubscriptionQuotaService? quotaService = null)
        {
            _httpClient = httpClientFactory.CreateClient("TaxAIService");
            _logger = logger;
            _quotaService = quotaService;
        }

        // 1. POST /api/tax-chat (Blocking)
        public async Task<TaxChatResponse> AskAsync(Guid userId, TaxChatRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Question))
            {
                throw new BadRequestException("INVALID_QUESTION", "Vui lòng nhập câu hỏi.");
            }

            var cleanQuestion = request.Question.Trim();

            if (_quotaService != null && userId != Guid.Empty)
            {
                await _quotaService.CheckAndConsumeAiQuestionAsync(userId);
            }

            var payload = new
            {
                question = cleanQuestion,
                session_id = request.SessionId,
                tax_year = request.TaxYear,
                user_id = userId
            };

            var response = await _httpClient.PostAsJsonAsync("/api/tax-chat", payload);
            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync();
                _logger.LogError("Lỗi khi chat với Tax AI: {StatusCode} - {Error}", response.StatusCode, error);
                throw new HttpRequestException($"AI Service error: {response.StatusCode} - {error}");
            }

            var result = await response.Content.ReadFromJsonAsync<TaxChatResponse>();
            return result ?? throw new InvalidOperationException("Không nhận được dữ liệu phản hồi từ AI Service.");
        }

        // 2. POST /api/tax-chat/stream (SSE Streaming)
        public async Task StreamAsync(Guid userId, TaxChatRequest request, Stream outputStream, CancellationToken cancellationToken = default)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Question))
            {
                throw new BadRequestException("INVALID_QUESTION", "Vui lòng nhập câu hỏi.");
            }

            var cleanQuestion = request.Question.Trim();

            if (_quotaService != null && userId != Guid.Empty)
            {
                await _quotaService.CheckAndConsumeAiQuestionAsync(userId);
            }

            var payload = new
            {
                question = cleanQuestion,
                session_id = request.SessionId,
                tax_year = request.TaxYear,
                user_id = userId
            };

            var httpRequest = new HttpRequestMessage(HttpMethod.Post, "/api/tax-chat/stream")
            {
                Content = JsonContent.Create(payload)
            };

            var response = await _httpClient.SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync(cancellationToken);
                _logger.LogError("Lỗi khi stream chat với Tax AI: {StatusCode} - {Error}", response.StatusCode, error);
                throw new HttpRequestException($"AI Service error: {response.StatusCode} - {error}");
            }

            using var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken);
            await responseStream.CopyToAsync(outputStream, 81920, cancellationToken);
            await outputStream.FlushAsync(cancellationToken);
        }

        // 3. GET /api/tax-chat/sessions?user_id={userId}&limit={limit}&skip={skip}
        public async Task<List<ChatSessionResponse>> GetSessionsAsync(Guid userId, int limit = 50, int skip = 0)
        {
            var url = $"/api/tax-chat/sessions?user_id={userId}&limit={limit}&skip={skip}";
            var response = await _httpClient.GetAsync(url);
            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync();
                _logger.LogError("Lỗi khi lấy danh sách phiên chat: {StatusCode} - {Error}", response.StatusCode, error);
                throw new HttpRequestException($"AI Service error: {response.StatusCode} - {error}");
            }

            var result = await response.Content.ReadFromJsonAsync<List<ChatSessionResponse>>();
            return result ?? new List<ChatSessionResponse>();
        }

        // 4. GET /api/tax-chat/sessions/{sessionId}/messages?user_id={userId}
        public async Task<List<ChatMessageResponse>> GetMessagesAsync(Guid userId, Guid sessionId)
        {
            var url = $"/api/tax-chat/sessions/{sessionId}/messages?user_id={userId}";
            var response = await _httpClient.GetAsync(url);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return new List<ChatMessageResponse>();
            }

            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                throw new ForbiddenException("FORBIDDEN", "Bạn không có quyền truy cập phiên trò chuyện này.");
            }

            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync();
                _logger.LogError("Lỗi khi lấy tin nhắn phiên {SessionId}: {StatusCode} - {Error}", sessionId, response.StatusCode, error);
                throw new HttpRequestException($"AI Service error: {response.StatusCode} - {error}");
            }

            var result = await response.Content.ReadFromJsonAsync<List<ChatMessageResponse>>();
            return result ?? new List<ChatMessageResponse>();
        }

        // 5. PATCH /api/tax-chat/sessions/{sessionId}
        public async Task<ChatSessionResponse> UpdateSessionTitleAsync(Guid userId, Guid sessionId, UpdateSessionTitleRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Title))
            {
                throw new BadRequestException("INVALID_TITLE", "Tiêu đề không được để trống.");
            }

            var payload = new
            {
                title = request.Title.Trim(),
                user_id = userId
            };

            var requestMessage = new HttpRequestMessage(HttpMethod.Patch, $"/api/tax-chat/sessions/{sessionId}")
            {
                Content = JsonContent.Create(payload)
            };

            var response = await _httpClient.SendAsync(requestMessage);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                throw new NotFoundException("SESSION_NOT_FOUND", "Không tìm thấy phiên trò chuyện cần đổi tên.");
            }

            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                throw new ForbiddenException("FORBIDDEN", "Bạn không có quyền sửa phiên trò chuyện này.");
            }

            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync();
                _logger.LogError("Lỗi khi cập nhật tiêu đề phiên chat {SessionId}: {StatusCode} - {Error}", sessionId, response.StatusCode, error);
                throw new HttpRequestException($"AI Service error: {response.StatusCode} - {error}");
            }

            var result = await response.Content.ReadFromJsonAsync<ChatSessionResponse>();
            return result ?? throw new InvalidOperationException("Không nhận được dữ liệu phản hồi từ AI Service.");
        }

        // 6. DELETE /api/tax-chat/sessions/{sessionId}?user_id={userId}
        public async Task<bool> DeleteSessionAsync(Guid userId, Guid sessionId)
        {
            var response = await _httpClient.DeleteAsync($"/api/tax-chat/sessions/{sessionId}?user_id={userId}");
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return false;
            }

            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                throw new ForbiddenException("FORBIDDEN", "Bạn không có quyền xóa phiên trò chuyện này.");
            }

            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync();
                _logger.LogError("Lỗi khi xóa phiên chat {SessionId}: {StatusCode} - {Error}", sessionId, response.StatusCode, error);
                throw new HttpRequestException($"AI Service error: {response.StatusCode} - {error}");
            }

            return true;
        }

        // 7. POST /api/tax-chat/calculate-tax
        public async Task<TaxCalculationResponse> CalculateTaxAsync(TaxCalculationRequest request)
        {
            if (request == null || request.MonthlySalary <= 0)
            {
                throw new BadRequestException("INVALID_SALARY", "Mức lương gross hàng tháng phải lớn hơn 0.");
            }

            var response = await _httpClient.PostAsJsonAsync("/api/tax-chat/calculate-tax", request);
            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync();
                _logger.LogError("Lỗi khi tính thuế TNCN: {StatusCode} - {Error}", response.StatusCode, error);
                throw new HttpRequestException($"AI Service error: {response.StatusCode} - {error}");
            }

            var result = await response.Content.ReadFromJsonAsync<TaxCalculationResponse>();
            return result ?? throw new InvalidOperationException("Không nhận được kết quả tính thuế từ AI Service.");
        }

        // 8. POST /api/tax-chat/messages/{messageId}/feedback
        public async Task<MessageFeedbackResponse> SubmitFeedbackAsync(Guid userId, Guid messageId, MessageFeedbackRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Rating))
            {
                throw new BadRequestException("INVALID_RATING", "Đánh giá không được để trống.");
            }

            var payload = new
            {
                rating = request.Rating.Trim().ToLowerInvariant(),
                feedback_text = request.FeedbackText?.Trim(),
                user_id = userId
            };

            var response = await _httpClient.PostAsJsonAsync($"/api/tax-chat/messages/{messageId}/feedback", payload);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                throw new NotFoundException("MESSAGE_NOT_FOUND", "Không tìm thấy tin nhắn cần đánh giá.");
            }

            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync();
                _logger.LogError("Lỗi khi gửi đánh giá tin nhắn {MessageId}: {StatusCode} - {Error}", messageId, response.StatusCode, error);
                throw new HttpRequestException($"AI Service error: {response.StatusCode} - {error}");
            }

            var result = await response.Content.ReadFromJsonAsync<MessageFeedbackResponse>();
            return result ?? throw new InvalidOperationException("Không nhận được dữ liệu phản hồi từ AI Service.");
        }
    }
}
