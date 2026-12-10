namespace WBP.Domain.Entities;

public class RefreshToken
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public required string TokenHash { get; set; }

    /// <summary>The creation time in UTC.</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>The token expiry time in UTC.</summary>
    public DateTime ExpiryDate { get; set; }

    /// <summary>The token revocation time in UTC, if revoked.</summary>
    public DateTime? RevokedAt { get; set; }
    public Guid? ReplacedByTokenId { get; set; }

    public RefreshToken? ReplacedByToken { get; set; }
}
