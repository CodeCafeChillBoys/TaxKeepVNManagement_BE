using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using Moq.Protected;
using TaxKeepVN.Application.DTOs.TaxAI;
using TaxKeepVN.Application.Exceptions;
using TaxKeepVN.Application.Service.Implementations;
using TaxKeepVN.Application.Service.Interfaces;
using Xunit;

namespace TaxKeepVN.UnitTests.Application.Services
{
    public class TaxChatServiceTests
    {
        private readonly Mock<IHttpClientFactory> _mockHttpClientFactory;
        private readonly Mock<ILogger<TaxChatService>> _mockLogger;
        private readonly Mock<HttpMessageHandler> _mockHandler;
        private readonly HttpClient _httpClient;
        private readonly TaxChatService _service;

        public TaxChatServiceTests()
        {
            _mockHttpClientFactory = new Mock<IHttpClientFactory>();
            _mockLogger = new Mock<ILogger<TaxChatService>>();
            _mockHandler = new Mock<HttpMessageHandler>();

            _httpClient = new HttpClient(_mockHandler.Object)
            {
                BaseAddress = new Uri("http://ai-service.local")
            };

            _mockHttpClientFactory.Setup(f => f.CreateClient("TaxAIService")).Returns(_httpClient);

            _service = new TaxChatService(_mockHttpClientFactory.Object, _mockLogger.Object);
        }

        #region AskAsync

        [Fact]
        public async Task UTCID01_AskAsync_Success_ReturnsTaxChatResponse()
        {
            var expectedResponse = new TaxChatResponse
            {
                Answer = "Mức giảm trừ gia cảnh cho người nộp thuế là 11 triệu đồng/tháng."
            };

            var responseMessage = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(expectedResponse), System.Text.Encoding.UTF8, "application/json")
            };

            _mockHandler.Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(r => r.Method == HttpMethod.Post),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(responseMessage);

            var request = new TaxChatRequest { Question = "Mức giảm trừ là bao nhiêu?" };
            var result = await _service.AskAsync(Guid.NewGuid(), request);

            result.Should().NotBeNull();
            result.Answer.Should().Contain("11 triệu đồng");
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("\t\n  ")]
        public async Task UTCID01B_AskAsync_EmptyOrWhitespaceQuestion_ThrowsBadRequestException(string invalidQuestion)
        {
            var mockQuotaService = new Mock<ISubscriptionQuotaService>();
            var serviceWithQuota = new TaxChatService(_mockHttpClientFactory.Object, _mockLogger.Object, mockQuotaService.Object);

            var request = invalidQuestion == null ? null : new TaxChatRequest { Question = invalidQuestion };
            var userId = Guid.NewGuid();

            var act = async () => await serviceWithQuota.AskAsync(userId, request!);

            var exception = await act.Should().ThrowAsync<BadRequestException>();
            exception.Which.ErrorCode.Should().Be("INVALID_QUESTION");
            exception.Which.Message.Should().Be("Vui lòng nhập câu hỏi.");

            mockQuotaService.Verify(q => q.CheckAndConsumeAiQuestionAsync(It.IsAny<Guid>()), Times.Never);
        }

        #endregion

        #region GetSessionsAsync

        [Fact]
        public async Task UTCID02_GetSessionsAsync_Success_ReturnsSessionList()
        {
            var sessions = new List<ChatSessionResponse>
            {
                new ChatSessionResponse { Id = Guid.NewGuid(), Title = "Hỏi về thuế TNCN" }
            };

            var responseMessage = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(sessions), System.Text.Encoding.UTF8, "application/json")
            };

            _mockHandler.Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(r => r.Method == HttpMethod.Get),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(responseMessage);

            var result = await _service.GetSessionsAsync(Guid.NewGuid());

            result.Should().HaveCount(1);
            result[0].Title.Should().Be("Hỏi về thuế TNCN");
        }

        #endregion

        #region DeleteSessionAsync

        [Fact]
        public async Task UTCID03_DeleteSessionAsync_NotFound_ReturnsFalse()
        {
            var responseMessage = new HttpResponseMessage(HttpStatusCode.NotFound);

            _mockHandler.Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(r => r.Method == HttpMethod.Delete),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(responseMessage);

            var result = await _service.DeleteSessionAsync(Guid.NewGuid(), Guid.NewGuid());

            result.Should().BeFalse();
        }

        [Fact]
        public async Task UTCID04_DeleteSessionAsync_Success_ReturnsTrue()
        {
            var responseMessage = new HttpResponseMessage(HttpStatusCode.OK);

            _mockHandler.Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(r => r.Method == HttpMethod.Delete),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(responseMessage);

            var result = await _service.DeleteSessionAsync(Guid.NewGuid(), Guid.NewGuid());

            result.Should().BeTrue();
        }

        #endregion

        #region GetMessagesAsync

        [Fact]
        public async Task UTCID05_GetMessagesAsync_NotFound_ReturnsEmptyList()
        {
            var responseMessage = new HttpResponseMessage(HttpStatusCode.NotFound);

            _mockHandler.Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(r => r.Method == HttpMethod.Get),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(responseMessage);

            var result = await _service.GetMessagesAsync(Guid.NewGuid(), Guid.NewGuid());

            result.Should().BeEmpty();
        }

        [Fact]
        public async Task UTCID06_GetMessagesAsync_Success_ReturnsMessages()
        {
            var messages = new List<ChatMessageResponse>
            {
                new ChatMessageResponse { Id = Guid.NewGuid(), Role = "user", Content = "Chào bot" },
                new ChatMessageResponse { Id = Guid.NewGuid(), Role = "assistant", Content = "Chào bạn" }
            };

            var responseMessage = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(messages), System.Text.Encoding.UTF8, "application/json")
            };

            _mockHandler.Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(r => r.Method == HttpMethod.Get),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(responseMessage);

            var result = await _service.GetMessagesAsync(Guid.NewGuid(), Guid.NewGuid());

            result.Should().HaveCount(2);
        }

        [Fact]
        public async Task UTCID07_AskAsync_Error_ThrowsHttpRequestException()
        {
            var responseMessage = new HttpResponseMessage(HttpStatusCode.InternalServerError)
            {
                Content = new StringContent("Internal AI Error")
            };

            _mockHandler.Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(r => r.Method == HttpMethod.Post),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(responseMessage);

            await Assert.ThrowsAsync<HttpRequestException>(() =>
                _service.AskAsync(Guid.NewGuid(), new TaxChatRequest { Question = "Error test" }));
        }

        [Fact]
        public async Task UTCID08_GetSessionsAsync_Error_ThrowsHttpRequestException()
        {
            var responseMessage = new HttpResponseMessage(HttpStatusCode.InternalServerError)
            {
                Content = new StringContent("Internal AI Error")
            };

            _mockHandler.Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(r => r.Method == HttpMethod.Get),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(responseMessage);

            await Assert.ThrowsAsync<HttpRequestException>(() =>
                _service.GetSessionsAsync(Guid.NewGuid()));
        }

        [Fact]
        public async Task UTCID09_GetMessagesAsync_Error_ThrowsHttpRequestException()
        {
            var responseMessage = new HttpResponseMessage(HttpStatusCode.InternalServerError)
            {
                Content = new StringContent("Internal AI Error")
            };

            _mockHandler.Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(r => r.Method == HttpMethod.Get),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(responseMessage);

            await Assert.ThrowsAsync<HttpRequestException>(() =>
                _service.GetMessagesAsync(Guid.NewGuid(), Guid.NewGuid()));
        }

        [Fact]
        public async Task UTCID10_DeleteSessionAsync_Error_ThrowsHttpRequestException()
        {
            var responseMessage = new HttpResponseMessage(HttpStatusCode.InternalServerError)
            {
                Content = new StringContent("Internal AI Error")
            };

            _mockHandler.Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(r => r.Method == HttpMethod.Delete),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(responseMessage);

            await Assert.ThrowsAsync<HttpRequestException>(() =>
                _service.DeleteSessionAsync(Guid.NewGuid(), Guid.NewGuid()));
        }

        #endregion

        #region New Features: UpdateSessionTitle, CalculateTax, SubmitFeedback, StreamAsync

        [Fact]
        public async Task UTCID11_UpdateSessionTitleAsync_Success_ReturnsUpdatedSession()
        {
            var sessionId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var expectedResponse = new ChatSessionResponse
            {
                Id = sessionId,
                Title = "Tiêu đề mới"
            };

            var responseMessage = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(expectedResponse), System.Text.Encoding.UTF8, "application/json")
            };

            _mockHandler.Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(r => r.Method == HttpMethod.Patch),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(responseMessage);

            var result = await _service.UpdateSessionTitleAsync(userId, sessionId, new UpdateSessionTitleRequest { Title = "Tiêu đề mới" });

            result.Should().NotBeNull();
            result.Title.Should().Be("Tiêu đề mới");
        }

        [Fact]
        public async Task UTCID12_CalculateTaxAsync_Success_ReturnsTaxCalculation()
        {
            var expectedResponse = new TaxCalculationResponse
            {
                TaxYear = 2026,
                MonthlySalary = 30000000,
                TotalTax = 1500000
            };

            var responseMessage = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(expectedResponse), System.Text.Encoding.UTF8, "application/json")
            };

            _mockHandler.Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(r => r.Method == HttpMethod.Post),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(responseMessage);

            var result = await _service.CalculateTaxAsync(new TaxCalculationRequest { MonthlySalary = 30000000 });

            result.Should().NotBeNull();
            result.TotalTax.Should().Be(1500000);
        }

        [Fact]
        public async Task UTCID13_SubmitFeedbackAsync_Success_ReturnsFeedbackResponse()
        {
            var messageId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var expectedResponse = new MessageFeedbackResponse
            {
                MessageId = messageId,
                Rating = "like",
                FeedbackText = "Rất tốt"
            };

            var responseMessage = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(expectedResponse), System.Text.Encoding.UTF8, "application/json")
            };

            _mockHandler.Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(r => r.Method == HttpMethod.Post),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(responseMessage);

            var result = await _service.SubmitFeedbackAsync(userId, messageId, new MessageFeedbackRequest { Rating = "like", FeedbackText = "Rất tốt" });

            result.Should().NotBeNull();
            result.Rating.Should().Be("like");
        }

        [Fact]
        public async Task UTCID14_StreamAsync_Success_WritesToStream()
        {
            var userId = Guid.NewGuid();
            var sseData = "data: {\"event\": \"chunk\", \"text\": \"Xin chào\"}\n\n";
            var responseMessage = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(sseData, System.Text.Encoding.UTF8, "text/event-stream")
            };

            _mockHandler.Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(r => r.Method == HttpMethod.Post),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(responseMessage);

            using var memStream = new MemoryStream();
            await _service.StreamAsync(userId, new TaxChatRequest { Question = "Chào" }, memStream);

            memStream.Seek(0, SeekOrigin.Begin);
            using var reader = new StreamReader(memStream);
            var content = await reader.ReadToEndAsync();
            content.Should().Contain("Xin chào");
        }

        #endregion
    }
}
