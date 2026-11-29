using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace TaxKeepVN.Application.DTOs.TaxAI
{
    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    public class TaxChatRequest
    {
        [Required(AllowEmptyStrings = false, ErrorMessage = "Vui lòng nhập câu hỏi.")]
        [MinLength(1, ErrorMessage = "Vui lòng nhập câu hỏi.")]
        [JsonPropertyName("question")]
        public string Question { get; set; } = string.Empty;

        [JsonPropertyName("session_id")]
        public Guid? SessionId { get; set; }

        [JsonPropertyName("tax_year")]
        public int? TaxYear { get; set; }

        [JsonIgnore]
        public Guid? UserId { get; set; }
    }

    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    public class TaxChatResponse
    {
        [JsonPropertyName("session_id")]
        public Guid? SessionId { get; set; }

        [JsonPropertyName("question")]
        public string Question { get; set; } = string.Empty;

        [JsonPropertyName("answer")]
        public string Answer { get; set; } = string.Empty;
    }

    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    public class ChatSessionResponse
    {
        [JsonPropertyName("id")]
        public Guid Id { get; set; }

        [JsonPropertyName("user_id")]
        public Guid? UserId { get; set; }

        [JsonPropertyName("title")]
        public string Title { get; set; } = string.Empty;

        [JsonPropertyName("tax_year")]
        public int? TaxYear { get; set; }

        [JsonPropertyName("created_at")]
        public DateTime CreatedAt { get; set; }

        [JsonPropertyName("updated_at")]
        public DateTime UpdatedAt { get; set; }
    }

    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    public class ChatMessageResponse
    {
        [JsonPropertyName("id")]
        public Guid Id { get; set; }

        [JsonPropertyName("session_id")]
        public Guid SessionId { get; set; }

        [JsonPropertyName("role")]
        public string Role { get; set; } = string.Empty;

        [JsonPropertyName("content")]
        public string Content { get; set; } = string.Empty;

        [JsonPropertyName("rating")]
        public string? Rating { get; set; }

        [JsonPropertyName("feedback_comment")]
        public string? FeedbackComment { get; set; }

        [JsonPropertyName("created_at")]
        public DateTime CreatedAt { get; set; }
    }

    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    public class UpdateSessionTitleRequest
    {
        [Required(AllowEmptyStrings = false, ErrorMessage = "Tiêu đề không được để trống.")]
        [StringLength(255, ErrorMessage = "Tiêu đề không được vượt quá 255 ký tự.")]
        [JsonPropertyName("title")]
        public string Title { get; set; } = string.Empty;

        [JsonIgnore]
        public Guid? UserId { get; set; }
    }

    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    public class MessageFeedbackRequest
    {
        [Required(ErrorMessage = "Đánh giá là bắt buộc.")]
        [RegularExpression("^(?i)(like|dislike)$", ErrorMessage = "Đánh giá chỉ chấp nhận 'like' hoặc 'dislike'.")]
        [JsonPropertyName("rating")]
        public string Rating { get; set; } = string.Empty;

        [MaxLength(500, ErrorMessage = "Nội dung góp ý không được vượt quá 500 ký tự.")]
        [JsonPropertyName("feedback_text")]
        public string? FeedbackText { get; set; }

        [JsonIgnore]
        public Guid? UserId { get; set; }
    }

    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    public class MessageFeedbackResponse
    {
        [JsonPropertyName("message")]
        public string Message { get; set; } = string.Empty;

        [JsonPropertyName("message_id")]
        public Guid MessageId { get; set; }

        [JsonPropertyName("rating")]
        public string Rating { get; set; } = string.Empty;

        [JsonPropertyName("feedback_text")]
        public string? FeedbackText { get; set; }
    }

    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    public class TaxBracketDetailDto
    {
        [JsonPropertyName("bracket")]
        public int Bracket { get; set; }

        [JsonPropertyName("range")]
        public string Range { get; set; } = string.Empty;

        [JsonPropertyName("rate")]
        public double Rate { get; set; }

        [JsonPropertyName("taxable_amount")]
        public double TaxableAmount { get; set; }

        [JsonPropertyName("tax_amount")]
        public double TaxAmount { get; set; }
    }

    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    public class TaxCalculationRequest
    {
        [Required(ErrorMessage = "Mức lương gross hàng tháng là bắt buộc.")]
        [Range(0.01, double.MaxValue, ErrorMessage = "Mức lương gross hàng tháng phải lớn hơn 0.")]
        [JsonPropertyName("monthly_salary")]
        public double MonthlySalary { get; set; }

        [Range(0, 100, ErrorMessage = "Số người phụ thuộc phải lớn hơn hoặc bằng 0.")]
        [JsonPropertyName("dependents_count")]
        public int DependentsCount { get; set; } = 0;

        [Range(0, double.MaxValue, ErrorMessage = "Tiền bảo hiểm bắt buộc phải lớn hơn hoặc bằng 0.")]
        [JsonPropertyName("insurance_amount")]
        public double? InsuranceAmount { get; set; }

        [JsonPropertyName("tax_year")]
        public int? TaxYear { get; set; } = 2026;

        [Range(0, double.MaxValue, ErrorMessage = "Tiền OT phải lớn hơn hoặc bằng 0.")]
        [JsonPropertyName("ot_salary")]
        public double OtSalary { get; set; } = 0.0;

        [Range(0, double.MaxValue, ErrorMessage = "Tiền OT miễn thuế phải lớn hơn hoặc bằng 0.")]
        [JsonPropertyName("ot_exempt_amount")]
        public double OtExemptAmount { get; set; } = 0.0;

        [Range(0, double.MaxValue, ErrorMessage = "Khoản giảm trừ khác phải lớn hơn hoặc bằng 0.")]
        [JsonPropertyName("other_deductions")]
        public double OtherDeductions { get; set; } = 0.0;
    }

    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    public class TaxCalculationResponse
    {
        [JsonPropertyName("tax_year")]
        public int TaxYear { get; set; }

        [JsonPropertyName("monthly_salary")]
        public double MonthlySalary { get; set; }

        [JsonPropertyName("ot_salary")]
        public double OtSalary { get; set; }

        [JsonPropertyName("ot_exempt_amount")]
        public double OtExemptAmount { get; set; }

        [JsonPropertyName("total_income")]
        public double TotalIncome { get; set; }

        [JsonPropertyName("insurance_deduction")]
        public double InsuranceDeduction { get; set; }

        [JsonPropertyName("personal_deduction")]
        public double PersonalDeduction { get; set; }

        [JsonPropertyName("dependents_count")]
        public int DependentsCount { get; set; }

        [JsonPropertyName("dependents_deduction")]
        public double DependentsDeduction { get; set; }

        [JsonPropertyName("other_deductions")]
        public double OtherDeductions { get; set; }

        [JsonPropertyName("total_deductions")]
        public double TotalDeductions { get; set; }

        [JsonPropertyName("assessable_income")]
        public double AssessableIncome { get; set; }

        [JsonPropertyName("bracket_details")]
        public List<TaxBracketDetailDto> BracketDetails { get; set; } = new List<TaxBracketDetailDto>();

        [JsonPropertyName("total_tax")]
        public double TotalTax { get; set; }

        [JsonPropertyName("net_income")]
        public double NetIncome { get; set; }
    }
}
