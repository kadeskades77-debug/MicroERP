namespace MicroERP.Application.Features.Payrolls.Reports.DTOs
{
    public class BulkPayslipExportDto
    {
        public const int MaxIds = 50;

        public List<int> Ids { get; set; } = new();
    }
}
