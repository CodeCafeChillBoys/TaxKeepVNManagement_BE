using Microsoft.AspNetCore.Http;
using System.ComponentModel.DataAnnotations;

namespace TaxKeepVN.Application.DTOs.OcrAI
{
    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    public class CertificateOcrUploadRequestDto
    {
        [Required(ErrorMessage = "Vui lòng chọn file ảnh/PDF chứng chỉ hành nghề.")]
        public IFormFile File { get; set; } = null!;

        public string? AllowedTypesJson { get; set; }

        public double? AppliedThreshold { get; set; }
    }
}
