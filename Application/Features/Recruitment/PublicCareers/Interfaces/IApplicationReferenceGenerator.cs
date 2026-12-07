namespace MicroERP.Application.Features.Recruitment.PublicCareers.Interfaces;

public interface IApplicationReferenceGenerator
{
    Task<string> GenerateAsync(
        CancellationToken ct = default);
}
