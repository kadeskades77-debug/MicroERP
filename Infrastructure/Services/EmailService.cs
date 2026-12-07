using System.ComponentModel.DataAnnotations;
using MailKit.Net.Smtp;
using MimeKit;
using MicroERP.Application.Common.Email.DTOs;
using MicroERP.Application.Common.Email.Interfaces;
using MicroERP.Application.Common.Utils;
using MicroERP.Infrastructure.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ValidationException = MicroERP.Application.Common.Exceptions.ValidationException;

namespace MicroERP.Infrastructure.Services
{
    public class EmailService : IEmailService
    {
        private readonly EmailSettings _settings;
        private readonly ILogger<EmailService> _logger;

        public EmailService(
            IOptions<EmailSettings> settings,
            ILogger<EmailService> logger)
        {
            _settings = settings.Value;
            _logger = logger;
        }

        public async Task SendAsync(
            EmailMessage message,
            CancellationToken cancellationToken = default)
        {
            ValidateMessage(message);
            ValidateSettings();

            using var mimeMessage = BuildMimeMessage(message);

            using var smtpClient = new SmtpClient();

            await smtpClient.ConnectAsync(
                _settings.Smtp.Host,
                _settings.Smtp.Port,
                MailKit.Security.SecureSocketOptions.StartTls,
                cancellationToken);

            try
            {
                await smtpClient.AuthenticateAsync(
                    _settings.Smtp.UserName,
                    _settings.Smtp.Password,
                    cancellationToken);

                await smtpClient.SendAsync(
                    mimeMessage,
                    cancellationToken);
            }
            finally
            {
                await smtpClient.DisconnectAsync(
                    quit: true,
                    cancellationToken);
            }

            _logger.LogInformation(
                "Email sent (recipient: {MaskedRecipient}, subject: {Subject}).",
                SensitiveValueMasker.Mask(message.To),
                message.Subject);
        }

        private MimeMessage BuildMimeMessage(EmailMessage message)
        {
            var mimeMessage = new MimeMessage();

            mimeMessage.From.Add(
                new MailboxAddress(
                    _settings.From.Name,
                    _settings.From.Address));

            mimeMessage.To.Add(
                MailboxAddress.Parse(message.To));

            mimeMessage.Subject = message.Subject;

            var bodyBuilder = new BodyBuilder();

            if (message.IsHtml)
            {
                bodyBuilder.HtmlBody = message.Body;
            }
            else
            {
                bodyBuilder.TextBody = message.Body;
            }

            mimeMessage.Body = bodyBuilder.ToMessageBody();

            return mimeMessage;
        }

        private static void ValidateMessage(EmailMessage message)
        {
            if (message is null)
            {
                throw new ValidationException(
                    "Email message is required.");
            }

            if (string.IsNullOrWhiteSpace(message.To) ||
                !new EmailAddressAttribute().IsValid(message.To))
            {
                throw new ValidationException(
                    "A valid recipient email address is required.");
            }

            if (string.IsNullOrWhiteSpace(message.Subject))
            {
                throw new ValidationException(
                    "Email subject is required.");
            }

            if (string.IsNullOrWhiteSpace(message.Body))
            {
                throw new ValidationException(
                    "Email body is required.");
            }
        }

        private void ValidateSettings()
        {
            var missing = new List<string>();

            if (string.IsNullOrWhiteSpace(_settings.Smtp?.Host))
                missing.Add("Email:Smtp:Host");

            if (_settings.Smtp is null || _settings.Smtp.Port <= 0)
                missing.Add("Email:Smtp:Port");

            if (string.IsNullOrWhiteSpace(_settings.Smtp?.UserName))
                missing.Add("Email:Smtp:UserName");

            if (string.IsNullOrWhiteSpace(_settings.Smtp?.Password))
                missing.Add("Email:Smtp:Password");

            if (string.IsNullOrWhiteSpace(_settings.From?.Address))
                missing.Add("Email:From:Address");

            if (string.IsNullOrWhiteSpace(_settings.From?.Name))
                missing.Add("Email:From:Name");

            if (missing.Count > 0)
            {
                throw new InvalidOperationException(
                    "Email settings are incomplete. Missing: " +
                    string.Join(", ", missing) + ".");
            }

            if (!_settings.Smtp.UseStartTls)
            {
                throw new InvalidOperationException(
                    "Email:Smtp:UseStartTls must be enabled. " +
                    "Plaintext SMTP authentication is not allowed.");
            }
        }
    }
}
