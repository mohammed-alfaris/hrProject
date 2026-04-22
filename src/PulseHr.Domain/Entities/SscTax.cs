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
    public Employee? Employee { get; set; }
    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
}

public class RefreshToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Token { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public bool IsActive => RevokedAt == null && DateTimeOffset.UtcNow < ExpiresAt;
    public AppUser? User { get; set; }
}
