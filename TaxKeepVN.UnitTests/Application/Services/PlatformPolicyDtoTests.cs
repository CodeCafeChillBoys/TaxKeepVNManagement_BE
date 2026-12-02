using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using FluentAssertions;
using TaxKeepVN.Application.DTOs.PlatformPolicy;
using Xunit;

namespace TaxKeepVN.UnitTests.Application.Services
{
    public class PlatformPolicyDtoTests
    {
        [Fact]
        public void UpdatePlatformPolicyRequest_AllowsSessionOpenBeforeMoreThan120Minutes()
        {
            var request = new UpdatePlatformPolicyRequest { SessionOpenBeforeMinutes = 180 };
            var validationResults = new List<ValidationResult>();

            var isValid = Validator.TryValidateObject(
                request,
                new ValidationContext(request),
                validationResults,
                validateAllProperties: true);

            isValid.Should().BeTrue();
            validationResults.Should().BeEmpty();
        }

        [Fact]
        public void UpdatePlatformPolicyRequest_RejectsNegativeSessionOpenBeforeMinutes()
        {
            var request = new UpdatePlatformPolicyRequest { SessionOpenBeforeMinutes = -1 };
            var validationResults = new List<ValidationResult>();

            var isValid = Validator.TryValidateObject(
                request,
                new ValidationContext(request),
                validationResults,
                validateAllProperties: true);

            isValid.Should().BeFalse();
        }
    }
}
