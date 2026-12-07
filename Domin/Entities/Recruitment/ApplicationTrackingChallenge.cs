using MicroERP.Domin.Common;

namespace MicroERP.Domin.Entities.Recruitment;

/// <summary>
/// Email-ownership verification challenge for public application tracking.
/// Stores only HMAC-SHA-256 protected code material; never the plaintext
/// verification code and never candidate email or other redundant PII.
/// </summary>
public class ApplicationTrackingChallenge : BaseEntity
{
    public int JobApplicationId { get; set; }

    /// <summary>HMAC-SHA-256 output; exactly 32 bytes.</summary>
    public byte[] SecretHash { get; set; } = null!;

    /// <summary>Per-challenge random salt; exactly 16 bytes.</summary>
    public byte[] Salt { get; set; } = null!;

    public DateTime CreatedAtUtc { get; set; }

    public DateTime ExpiresAtUtc { get; set; }

    public int AttemptCount { get; set; }

    public DateTime? ConsumedAtUtc { get; set; }

    public DateTime? DeliveryFailedAtUtc { get; set; }

    public JobApplication JobApplication { get; set; } = null!;
}
