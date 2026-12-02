using System;

namespace TaxKeepVN.Application.Exceptions
{
[System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    public class NotFoundException : Exception
    {
        public string ErrorCode { get; }

        public NotFoundException(string message) : base(message)
        {
            ErrorCode = "NOT_FOUND";
        }

        public NotFoundException(string errorCode, string message) : base(message)
        {
            ErrorCode = errorCode;
        }
    }
}
