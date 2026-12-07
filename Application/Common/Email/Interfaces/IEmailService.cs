using MicroERP.Application.Common.Email.DTOs;

namespace MicroERP.Application.Common.Email.Interfaces;

public interface IEmailService
{
    Task SendAsync(
        EmailMessage message,
        CancellationToken cancellationToken = default);
}
