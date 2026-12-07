namespace MicroERP.Application.Features.Notifications.Interfaces;

public interface INotificationRecipientResolver
{
    Task<string?> ResolveAdministrativeRecipientAsync(
        int affectedEmployeeId,
        int departmentId,
        CancellationToken cancellationToken = default);

    Task<string?> ResolveTicketRecipientAsync(
        int? assignedToEmployeeId,
        int? assignedDepartmentId,
        CancellationToken cancellationToken = default);
}
