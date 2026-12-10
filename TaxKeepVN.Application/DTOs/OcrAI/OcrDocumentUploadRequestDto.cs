using Microsoft.AspNetCore.Http;
using System.ComponentModel.DataAnnotations;

namespace TaxKeepVN.Application.DTOs.OcrAI
{
[System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    public class OcrDocumentUploadRequestDto
    {
        [Required(ErrorMessage = "Vui lòng chọn file ảnh giấy tờ.")]
        public IFormFile File { get; set; } = null!;

        public IFormFile? BackFile { get; set; }

        public string? TargetGroup { get; set; }

        public string? RulesJson { get; set; }

        public double? AppliedThreshold { get; set; }
    }
}
