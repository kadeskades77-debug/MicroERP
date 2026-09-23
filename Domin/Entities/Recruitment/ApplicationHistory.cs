using MicroERP.Domin.Common;
using MicroERP.Domin.Enums;

namespace MicroERP.Domin.Entities.Recruitment;

public class ApplicationHistory : BaseEntity
{
    public int JobApplicationId { get; set; }

    public ApplicationHistoryAction Action { get; set; }

    public ApplicationStatus? FromStatus { get; set; }

    public ApplicationStatus? ToStatus { get; set; }

    public string? Comment { get; set; }

    public string? ActorUserId { get; set; }

    public JobApplication JobApplication { get; set; } = null!;
}
