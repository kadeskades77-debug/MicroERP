namespace MicroERP.Application.Common.Email.DTOs;

public class EmailMessage
{
    public string To { get; set; } = null!;

    public string Subject { get; set; } = null!;

    public string Body { get; set; } = null!;

    public bool IsHtml { get; set; }
}
