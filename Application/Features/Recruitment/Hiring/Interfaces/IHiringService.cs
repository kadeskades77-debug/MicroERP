using MicroERP.Application.Common.Models;

namespace MicroERP.Application.Features.Recruitment.Hiring.Interfaces;

public interface IHiringService
{
    Task<Result> HireAsync(
        int jobApplicationId,
        CancellationToken cancellationToken = default);
}
