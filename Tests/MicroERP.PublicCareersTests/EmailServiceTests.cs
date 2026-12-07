using MicroERP.Application.Common.Email.DTOs;
using MicroERP.Application.Common.Exceptions;
using MicroERP.Infrastructure.Services;
using MicroERP.Infrastructure.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace MicroERP.PublicCareersTests;

public sealed class EmailServiceTests
{
    // =========================================================
    // Message validation
    // =========================================================

    [Fact]
    public async Task SendAsync_NullMessage_ThrowsValidationException()
    {
        var service = CreateService(ValidSettings());

        var exception = await Assert.ThrowsAsync<ValidationException>(
            () => service.SendAsync(null!));

        Assert.Equal("Email message is required.", exception.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-an-email")]
    public async Task SendAsync_InvalidRecipient_ThrowsValidationException(
        string? recipient)
    {
        var service = CreateService(ValidSettings());

        var exception = await Assert.ThrowsAsync<ValidationException>(
            () => service.SendAsync(new EmailMessage
            {
                To = recipient!,
                Subject = "Subject",
                Body = "Body"
            }));

        Assert.Equal(
            "A valid recipient email address is required.",
            exception.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SendAsync_MissingSubject_ThrowsValidationException(
        string? subject)
    {
        var service = CreateService(ValidSettings());

        var exception = await Assert.ThrowsAsync<ValidationException>(
            () => service.SendAsync(new EmailMessage
            {
                To = "applicant@example.com",
                Subject = subject!,
                Body = "Body"
            }));

        Assert.Equal("Email subject is required.", exception.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SendAsync_MissingBody_ThrowsValidationException(
        string? body)
    {
        var service = CreateService(ValidSettings());

        var exception = await Assert.ThrowsAsync<ValidationException>(
            () => service.SendAsync(new EmailMessage
            {
                To = "applicant@example.com",
                Subject = "Subject",
                Body = body!
            }));

        Assert.Equal("Email body is required.", exception.Message);
    }

    // =========================================================
    // Settings validation (runs before any network I/O)
    // =========================================================

    [Theory]
    [InlineData("Email:Smtp:Host")]
    [InlineData("Email:Smtp:Port")]
    [InlineData("Email:Smtp:UserName")]
    [InlineData("Email:Smtp:Password")]
    [InlineData("Email:From:Address")]
    [InlineData("Email:From:Name")]
    public async Task SendAsync_IncompleteSettings_ThrowsListingMissingKeys(
        string missingKey)
    {
        var settings = ValidSettings();

        switch (missingKey)
        {
            case "Email:Smtp:Host":
                settings.Smtp.Host = " ";
                break;
            case "Email:Smtp:Port":
                settings.Smtp.Port = 0;
                break;
            case "Email:Smtp:UserName":
                settings.Smtp.UserName = "";
                break;
            case "Email:Smtp:Password":
                settings.Smtp.Password = "";
                break;
            case "Email:From:Address":
                settings.From.Address = "";
                break;
            case "Email:From:Name":
                settings.From.Name = "";
                break;
        }

        var service = CreateService(settings);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.SendAsync(new EmailMessage
            {
                To = "applicant@example.com",
                Subject = "Subject",
                Body = "Body"
            }));

        Assert.Contains(missingKey, exception.Message);

        // Must not disclose secret values.
        Assert.DoesNotContain("super-secret", exception.Message);
    }

    [Fact]
    public async Task SendAsync_MissingSettings_DoesNotDiscloseSecretValues()
    {
        var settings = ValidSettings();
        settings.Smtp.Host = "";

        var service = CreateService(settings);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.SendAsync(new EmailMessage
            {
                To = "applicant@example.com",
                Subject = "Subject",
                Body = "Body"
            }));

        Assert.DoesNotContain("super-secret", exception.Message);
    }

    // =========================================================
    // STARTTLS safety (rejection happens before any network I/O)
    // =========================================================

    [Fact]
    public async Task SendAsync_StartTlsDisabled_ThrowsBeforeNetworkOperations()
    {
        // Validation runs before any SMTP connection, so the real Brevo
        // host is never contacted. A failure to reach this assertion would
        // surface as a connection error instead of the configuration error.
        var settings = ValidSettings();
        settings.Smtp.UseStartTls = false;

        var service = CreateService(settings);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.SendAsync(new EmailMessage
            {
                To = "applicant@example.com",
                Subject = "Subject",
                Body = "Body"
            }));

        Assert.Equal(
            "Email:Smtp:UseStartTls must be enabled. " +
            "Plaintext SMTP authentication is not allowed.",
            exception.Message);
    }

    [Fact]
    public async Task SendAsync_StartTlsDisabled_DoesNotDiscloseSecretValues()
    {
        var settings = ValidSettings();
        settings.Smtp.UseStartTls = false;

        var service = CreateService(settings);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.SendAsync(new EmailMessage
            {
                To = "applicant@example.com",
                Subject = "Subject",
                Body = "Body"
            }));

        Assert.DoesNotContain("super-secret", exception.Message);
        Assert.DoesNotContain("smtp-login@example.com", exception.Message);
    }

    // =========================================================
    // Fake service contract
    // =========================================================

    [Fact]
    public async Task FakeEmailService_RecordsSentMessages()
    {
        var fake = new FakeEmailService();

        var message = new EmailMessage
        {
            To = "applicant@example.com",
            Subject = "Verify your application",
            Body = "Your verification code is 123456.",
            IsHtml = false
        };

        await fake.SendAsync(message);

        var sent = Assert.Single(fake.SentMessages);
        Assert.Same(message, sent);
        Assert.False(sent.IsHtml);
    }

    [Fact]
    public async Task FakeEmailService_PropagatesConfiguredException()
    {
        var fake = new FakeEmailService
        {
            ExceptionToThrow = new InvalidOperationException("smtp down")
        };

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => fake.SendAsync(new EmailMessage
            {
                To = "applicant@example.com",
                Subject = "Subject",
                Body = "Body"
            }));

        Assert.Equal("smtp down", exception.Message);
        Assert.Empty(fake.SentMessages);
    }

    // =========================================================
    // Helpers
    // =========================================================

    private static EmailService CreateService(EmailSettings settings)
    {
        return new EmailService(
            Options.Create(settings),
            NullLogger<EmailService>.Instance);
    }

    private static EmailSettings ValidSettings()
    {
        return new EmailSettings
        {
            Smtp = new SmtpSettings
            {
                Host = "smtp-relay.brevo.com",
                Port = 587,
                UseStartTls = true,
                UserName = "smtp-login@example.com",
                Password = "super-secret"
            },
            From = new FromSettings
            {
                Address = "noreply@example.com",
                Name = "MicroERP"
            }
        };
    }
}
