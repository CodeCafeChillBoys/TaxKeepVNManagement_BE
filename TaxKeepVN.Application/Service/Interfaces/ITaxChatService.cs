using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using TaxKeepVN.Application.DTOs.TaxAI;

namespace TaxKeepVN.Application.Service.Interfaces
{
    public interface ITaxChatService
    {
        /// <summary>
        /// Gửi câu hỏi tư vấn luật thuế tới AI Service (chặn đồng bộ đến khi trả kết quả)
        /// </summary>
        Task<TaxChatResponse> AskAsync(Guid userId, TaxChatRequest request);

        /// <summary>
        /// Stream câu hỏi tư vấn luật thuế thời gian thực (SSE Streaming)
        /// </summary>
        Task StreamAsync(Guid userId, TaxChatRequest request, Stream outputStream, CancellationToken cancellationToken = default);

        /// <summary>
        /// Lấy danh sách các phiên trò chuyện của người dùng (có hỗ trợ phân trang)
        /// </summary>
        Task<List<ChatSessionResponse>> GetSessionsAsync(Guid userId, int limit = 50, int skip = 0);

        /// <summary>
        /// Lấy toàn bộ tin nhắn trong một phiên trò chuyện (kiểm tra quyền sở hữu IDOR với userId)
        /// </summary>
        Task<List<ChatMessageResponse>> GetMessagesAsync(Guid userId, Guid sessionId);

        /// <summary>
        /// Đổi tên tiêu đề của phiên trò chuyện
        /// </summary>
        Task<ChatSessionResponse> UpdateSessionTitleAsync(Guid userId, Guid sessionId, UpdateSessionTitleRequest request);

        /// <summary>
        /// Xóa một phiên trò chuyện (kiểm tra quyền sở hữu IDOR với userId)
        /// </summary>
        Task<bool> DeleteSessionAsync(Guid userId, Guid sessionId);

        /// <summary>
        /// Tính thuế TNCN xác định theo luật (công cụ deterministic không qua LLM)
        /// </summary>
        Task<TaxCalculationResponse> CalculateTaxAsync(TaxCalculationRequest request);

        /// <summary>
        /// Gửi đánh giá phản hồi (like/dislike) cho một tin nhắn trả lời của AI
        /// </summary>
        Task<MessageFeedbackResponse> SubmitFeedbackAsync(Guid userId, Guid messageId, MessageFeedbackRequest request);
    }
}
