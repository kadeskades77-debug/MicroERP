namespace MicroERP.Application.Features.Documents.EmployeeDocuments.DTOs;

public class EmployeeDocumentDashboardDto
{
    public int TotalDocuments { get; set; }

    public int ExpiredDocuments { get; set; }

    public int ExpiringSoonDocuments { get; set; }

    public int ValidDocuments { get; set; }

    public int NoExpiryDocuments { get; set; }

    public List<EmployeeDocumentAttentionItem> AttentionList { get; set; } = new();
}

public class EmployeeDocumentAttentionItem
{
    public int Id { get; set; }

    public int EmployeeId { get; set; }

    public string EmployeeName { get; set; } = null!;

    public string DocumentName { get; set; } = null!;

    public DateTime? ExpiryDate { get; set; }

    public string ExpirationStatus { get; set; } = null!;
}