namespace PulseHr.Domain.Entities;

public class SscSettings
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int EffectiveYear { get; set; }
    public decimal EmployeeRate { get; set; } = 0.075m;
    public decimal EmployerRate { get; set; } = 0.1425m;
    public decimal MonthlyCapJod { get; set; } = 3500m;
    public bool IsActive { get; set; } = true;
}

public class TaxBracket
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int EffectiveYear { get; set; }
    public decimal LowerBound { get; set; }
    public decimal? UpperBound { get; set; }     // null = top bracket (∞)
    public decimal Rate { get; set; }            // 0.05, 0.10, etc.
    public int SortOrder { get; set; }
}

public class TaxExemption
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int EffectiveYear { get; set; }
    public decimal IndividualAmount { get; set; } = 9000m;   // JOD annual
    public decimal? FamilyAmount { get; set; }
}

public class AppUser
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? EmployeeId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string Role { get; set; } = "Employee";
    public bool IsActive { get; set; } = true;
    public DateTimeOffset? LastLoginAt { get; set; }

    /// <summary>UI locale the user prefers — drives which language we send in push
    /// notification titles/bodies. "ar" or "en"; null = legacy (treat as "en").
    /// Mobile updates this on login + every locale toggle.</summary>
    public string? Locale { get; set; }

    /// <summary>Latest FCM token registered by this user's mobile app. Mirrored
    /// from device_push_tokens on every register call so we have a fast O(1)
    /// lookup for the user's current device — useful for debugging and as a
    /// fallback when the device_push_tokens table is empty (e.g. iOS users
    /// whose multi-device row hasn't been created yet).</summary>
    public string? FcmToken { get; set; }
    public string? FcmPlatform { get; set; }
    public DateTimeOffset? FcmTokenUpdatedAt { get; set; }

    // Account lockout — bumped on each failed login, reset on success
    public int FailedLoginAttempts { get; set; } = 0;
    public DateTimeOffset? LockedUntil { get; set; }

    // Password reset (single-use, ~1h TTL)
    public string? PasswordResetTokenHash { get; set; }
    public DateTimeOffset? PasswordResetExpiresAt { get; set; }

    public Employee? Employee { get; set; }
    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
}

public class RefreshToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    /// <summary>SHA-256 hash of the issued token. The plaintext is only seen by the client.</summary>
    public string TokenHash { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public bool IsActive => RevokedAt == null && DateTimeOffset.UtcNow < ExpiresAt;
    public AppUser? User { get; set; }
}

/// <summary>Append-only login audit. Records every login attempt — success or failure.</summary>
public class LoginAudit
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? UserId { get; set; }
    public string Username { get; set; } = string.Empty;
    public bool Success { get; set; }
    public string? FailureReason { get; set; }   // "BadPassword" / "Locked" / "InactiveUser" / "UnknownUser"
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
}
