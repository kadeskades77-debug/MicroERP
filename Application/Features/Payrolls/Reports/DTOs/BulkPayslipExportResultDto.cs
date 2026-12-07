namespace MicroERP.Application.Features.Payrolls.Reports.DTOs
{
    public class BulkPayslipExportResultDto
    {
        public byte[] Pdf { get; set; } = Array.Empty<byte>();

        public int Requested { get; set; }

        public int Exported { get; set; }

        public List<int> SkippedIds { get; set; } = new();
    }
}
