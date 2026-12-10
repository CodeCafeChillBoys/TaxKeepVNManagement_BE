using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TaxKeepVN.Application.DTOs.Responses;
using TaxKeepVN.Application.DTOs.TaxAI;
using TaxKeepVN.Application.Exceptions;
using TaxKeepVN.Application.Service.Interfaces;
using TaxKeepVNManagementSystem.Attributes;

namespace TaxKeepVNManagementSystem.Controllers
{
    [ApiController]
    [Route("api/v1/tax-chat")]
    [Authorize]
    [HasPermission("tax_chat.use")]
    [Produces("application/json")]
    public class TaxChatController : ControllerBase
    {
        private readonly ITaxChatService _chatService;

        public TaxChatController(ITaxChatService chatService)
        {
            _chatService = chatService;
        }

        /// <summary>
        /// Gửi câu hỏi tư vấn luật thuế tới AI (truyền sessionId nếu tiếp tục cuộc trò chuyện)
        /// </summary>
        [HttpPost]
        [ProducesResponseType(typeof(ApiResponse<TaxChatResponse>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
        public async Task<IActionResult> Ask([FromBody] TaxChatRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ApiResponse<object>.ValidationFail(ModelState));
            }

            if (request == null || string.IsNullOrWhiteSpace(request.Question))
            {
                return BadRequest(ApiResponse<object>.Fail("INVALID_QUESTION", "Vui lòng nhập câu hỏi."));
            }

            try
            {
                var userId = GetUserIdFromToken();
                var result = await _chatService.AskAsync(userId, request);
                return Ok(ApiResponse<TaxChatResponse>.Ok(result, "Phản hồi từ Tax AI thành công."));
            }
            catch (BadRequestException ex)
            {
                return BadRequest(ApiResponse<object>.Fail(ex.ErrorCode, ex.Message));
            }
            catch (System.Net.Http.HttpRequestException ex)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new
                {
                    message = "Không thể kết nối tới Tax AI Service.",
                    detail = ex.Message
                });
            }
        }

        /// <summary>
        /// Stream câu hỏi tư vấn luật thuế thời gian thực qua Server-Sent Events (SSE)
        /// </summary>
        [HttpPost("stream")]
        [Produces("text/event-stream")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
        public async Task Stream([FromBody] TaxChatRequest request, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
            {
                Response.StatusCode = StatusCodes.Status400BadRequest;
                Response.ContentType = "application/json";
                await Response.WriteAsJsonAsync(ApiResponse<object>.ValidationFail(ModelState), cancellationToken);
                return;
            }

            if (request == null || string.IsNullOrWhiteSpace(request.Question))
            {
                Response.StatusCode = StatusCodes.Status400BadRequest;
                Response.ContentType = "application/json";
                await Response.WriteAsJsonAsync(ApiResponse<object>.Fail("INVALID_QUESTION", "Vui lòng nhập câu hỏi."), cancellationToken);
                return;
            }

            try
            {
                var userId = GetUserIdFromToken();
                Response.ContentType = "text/event-stream";
                Response.Headers["Cache-Control"] = "no-cache";
                Response.Headers["Connection"] = "keep-alive";
                Response.Headers["X-Accel-Buffering"] = "no";

                await _chatService.StreamAsync(userId, request, Response.Body, cancellationToken);
            }
            catch (BadRequestException ex)
            {
                Response.StatusCode = StatusCodes.Status400BadRequest;
                Response.ContentType = "application/json";
                await Response.WriteAsJsonAsync(ApiResponse<object>.Fail(ex.ErrorCode, ex.Message), cancellationToken);
            }
            catch (System.Net.Http.HttpRequestException ex)
            {
                Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                Response.ContentType = "application/json";
                await Response.WriteAsJsonAsync(new
                {
                    message = "Không thể kết nối tới Tax AI Service.",
                    detail = ex.Message
                }, cancellationToken);
            }
        }

        /// <summary>
        /// Lấy danh sách các phiên trò chuyện của người dùng hiện tại (hỗ trợ phân trang)
        /// </summary>
        [HttpGet("sessions")]
        [ProducesResponseType(typeof(ApiResponse<List<ChatSessionResponse>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetSessions([FromQuery] int limit = 50, [FromQuery] int skip = 0)
        {
            try
            {
                var userId = GetUserIdFromToken();
                var result = await _chatService.GetSessionsAsync(userId, limit, skip);
                return Ok(ApiResponse<List<ChatSessionResponse>>.Ok(result, "Lấy danh sách phiên chat thành công."));
            }
            catch (System.Net.Http.HttpRequestException ex)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new
                {
                    message = "Không thể kết nối tới Tax AI Service.",
                    detail = ex.Message
                });
            }
        }

        /// <summary>
        /// Lấy toàn bộ lịch sử tin nhắn trong một phiên trò chuyện (kiểm tra quyền sở hữu IDOR)
        /// </summary>
        [HttpGet("sessions/{sessionId:guid}/messages")]
        [ProducesResponseType(typeof(ApiResponse<List<ChatMessageResponse>>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        public async Task<IActionResult> GetMessages([FromRoute] Guid sessionId)
        {
            try
            {
                var userId = GetUserIdFromToken();
                var result = await _chatService.GetMessagesAsync(userId, sessionId);
                return Ok(ApiResponse<List<ChatMessageResponse>>.Ok(result, "Lấy danh sách tin nhắn thành công."));
            }
            catch (ForbiddenException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<object>.Fail(ex.ErrorCode, ex.Message));
            }
            catch (System.Net.Http.HttpRequestException ex)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new
                {
                    message = "Không thể kết nối tới Tax AI Service.",
                    detail = ex.Message
                });
            }
        }

        /// <summary>
        /// Đổi tên tiêu đề của phiên trò chuyện
        /// </summary>
        [HttpPatch("sessions/{sessionId:guid}")]
        [ProducesResponseType(typeof(ApiResponse<ChatSessionResponse>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        public async Task<IActionResult> UpdateSessionTitle([FromRoute] Guid sessionId, [FromBody] UpdateSessionTitleRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ApiResponse<object>.ValidationFail(ModelState));
            }

            try
            {
                var userId = GetUserIdFromToken();
                var result = await _chatService.UpdateSessionTitleAsync(userId, sessionId, request);
                return Ok(ApiResponse<ChatSessionResponse>.Ok(result, "Cập nhật tiêu đề phiên trò chuyện thành công."));
            }
            catch (NotFoundException ex)
            {
                return NotFound(ApiResponse<object>.Fail(ex.ErrorCode, ex.Message));
            }
            catch (ForbiddenException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<object>.Fail(ex.ErrorCode, ex.Message));
            }
            catch (System.Net.Http.HttpRequestException ex)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new
                {
                    message = "Không thể kết nối tới Tax AI Service.",
                    detail = ex.Message
                });
            }
        }

        /// <summary>
        /// Xóa một phiên trò chuyện (kiểm tra quyền sở hữu IDOR)
        /// </summary>
        [HttpDelete("sessions/{sessionId:guid}")]
        [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        public async Task<IActionResult> DeleteSession([FromRoute] Guid sessionId)
        {
            try
            {
                var userId = GetUserIdFromToken();
                var success = await _chatService.DeleteSessionAsync(userId, sessionId);
                if (!success)
                {
                    return NotFound(ApiResponse<object>.Fail("SESSION_NOT_FOUND", "Không tìm thấy phiên trò chuyện cần xóa."));
                }
                return Ok(ApiResponse<object>.Ok(null, "Đã xóa phiên trò chuyện thành công."));
            }
            catch (ForbiddenException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<object>.Fail(ex.ErrorCode, ex.Message));
            }
            catch (System.Net.Http.HttpRequestException ex)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new
                {
                    message = "Không thể kết nối tới Tax AI Service.",
                    detail = ex.Message
                });
            }
        }

        /// <summary>
        /// Tính thuế TNCN xác định theo luật (công cụ deterministic không qua LLM)
        /// </summary>
        [HttpPost("calculate-tax")]
        [ProducesResponseType(typeof(ApiResponse<TaxCalculationResponse>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> CalculateTax([FromBody] TaxCalculationRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ApiResponse<object>.ValidationFail(ModelState));
            }

            try
            {
                var result = await _chatService.CalculateTaxAsync(request);
                return Ok(ApiResponse<TaxCalculationResponse>.Ok(result, "Tính thuế TNCN thành công."));
            }
            catch (BadRequestException ex)
            {
                return BadRequest(ApiResponse<object>.Fail(ex.ErrorCode, ex.Message));
            }
            catch (System.Net.Http.HttpRequestException ex)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new
                {
                    message = "Không thể kết nối tới Tax AI Service.",
                    detail = ex.Message
                });
            }
        }

        /// <summary>
        /// Đánh giá câu trả lời của AI (like / dislike) và để lại phản hồi
        /// </summary>
        [HttpPost("messages/{messageId:guid}/feedback")]
        [ProducesResponseType(typeof(ApiResponse<MessageFeedbackResponse>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> SubmitFeedback([FromRoute] Guid messageId, [FromBody] MessageFeedbackRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ApiResponse<object>.ValidationFail(ModelState));
            }

            try
            {
                var userId = GetUserIdFromToken();
                var result = await _chatService.SubmitFeedbackAsync(userId, messageId, request);
                return Ok(ApiResponse<MessageFeedbackResponse>.Ok(result, "Cảm ơn bạn đã gửi đánh giá cho câu trả lời của AI."));
            }
            catch (NotFoundException ex)
            {
                return NotFound(ApiResponse<object>.Fail(ex.ErrorCode, ex.Message));
            }
            catch (System.Net.Http.HttpRequestException ex)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new
                {
                    message = "Không thể kết nối tới Tax AI Service.",
                    detail = ex.Message
                });
            }
        }

        // ── Helper: trích userId từ JWT claim ──────────────────────────────────
        private Guid GetUserIdFromToken()
        {
            var userIdClaim = User.FindFirst("userId")?.Value ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userIdClaim) || !Guid.TryParse(userIdClaim, out var userId))
            {
                throw new UnauthorizedException("INVALID_TOKEN", "Không thể xác định danh tính người dùng từ token.");
            }
            return userId;
        }
    }
}
