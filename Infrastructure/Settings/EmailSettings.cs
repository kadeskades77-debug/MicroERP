namespace MicroERP.Infrastructure.Settings
{
    public class EmailSettings
    {
        public SmtpSettings Smtp { get; set; } = null!;

        public FromSettings From { get; set; } = null!;
    }

    public class SmtpSettings
    {
        public string Host { get; set; } = null!;

        public int Port { get; set; }

        public bool UseStartTls { get; set; } = true;

        public string UserName { get; set; } = null!;

        public string Password { get; set; } = null!;
    }

    public class FromSettings
    {
        public string Address { get; set; } = null!;

        public string Name { get; set; } = null!;
    }
}
