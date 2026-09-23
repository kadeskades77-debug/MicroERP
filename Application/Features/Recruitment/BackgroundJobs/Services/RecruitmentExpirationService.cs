using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Recruitment.BackgroundJobs;
using MicroERP.Application.Features.Recruitment.JobVacancies.Interfaces;
using MicroERP.Domain.Audit;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Recruitment.BackgroundJobs.Services;

public class RecruitmentExpirationService
    : IRecruitmentExpirationService
{
    private const int BatchSize = 100;

    private readonly IApplicationDbContext _context;
    private readonly IJobVacancyService _jobVacancyService;
    private readonly IAuditService _auditService;

    public RecruitmentExpirationService(
        IApplicationDbContext context,
        IJobVacancyService jobVacancyService,
        IAuditService auditService)
    {
        _context = context;
        _jobVacancyService = jobVacancyService;
        _auditService = auditService;
    }

    // =========================================================
    // Vacancy Expiration
    // =========================================================

    public async Task ExpireDueVacanciesAsync(
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        var dueVacancyIds =
            await _context.JobVacancies
                .Where(x =>
                    x.Status == VacancyStatus.Published &&
                    x.ExpiresOn != null &&
                    x.ExpiresOn <= now)
                .Select(x => x.Id)
                .Take(BatchSize)
                .ToListAsync(cancellationToken);

        foreach (var vacancyId in dueVacancyIds)
        {
            try
            {
                await _jobVacancyService.CloseAsync(
                    vacancyId,
                    cancellationToken);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
            }
        }
    }

    // =========================================================
    // Offer Expiration
    // =========================================================

    public async Task ExpireDueOffersAsync(
        CancellationToken cancellationToken = default)
    {
        var today = DateTime.UtcNow.Date;

        var dueOfferIds =
            await _context.JobOffers
                .Where(x =>
                    x.Status == OfferStatus.Sent &&
                    x.ExpiryDate != null &&
                    x.ExpiryDate.Value.Date < today)
                .Select(x => x.Id)
                .Take(BatchSize)
                .ToListAsync(cancellationToken);

        foreach (var offerId in dueOfferIds)
        {
            try
            {
                await ExpireOfferAsync(
                    offerId,
                    cancellationToken);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
            }
        }
    }

    // =========================================================
    // Offer Expiration (Single Record)
    // =========================================================

    private async Task ExpireOfferAsync(
        int offerId,
        CancellationToken cancellationToken)
    {
        var offer =
            await _context.JobOffers
                .Include(x => x.JobApplication)
                .FirstOrDefaultAsync(
                    x => x.Id == offerId,
                    cancellationToken);

        if (offer is null)
            return;

        var today = DateTime.UtcNow.Date;

        if (offer.Status != OfferStatus.Sent ||
            !offer.ExpiryDate.HasValue ||
            offer.ExpiryDate.Value.Date >= today)
        {
            return;
        }

        offer.Status = OfferStatus.Expired;
        offer.DecisionByUserId = null;
        offer.DecidedOn = DateTime.UtcNow;
        offer.DecisionNotes = "Offer expired.";

        var application = offer.JobApplication;

        if (application is not null &&
            application.Status == ApplicationStatus.Offer)
        {
            application.Status =
                ApplicationStatus.Interviewing;

            _context.ApplicationHistories.Add(
                new ApplicationHistory
                {
                    JobApplicationId = application.Id,
                    Action =
                        ApplicationHistoryAction.StatusChanged,
                    FromStatus = ApplicationStatus.Offer,
                    ToStatus =
                        ApplicationStatus.Interviewing,
                    Comment = "Offer expired.",
                    ActorUserId = null
                });
        }

        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            RecruitmentAuditActions.ExpireOffer,
            nameof(JobOffer),
            offer.Id.ToString(),
            new { Status = OfferStatus.Sent },
            new
            {
                offer.Status,
                offer.DecidedOn,
                offer.DecisionNotes,
                ApplicationStatus = application?.Status
            },
            cancellationToken);
    }
}
