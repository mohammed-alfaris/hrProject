namespace PulseHr.Domain.Entities;

/// <summary>
/// HR-defined template item that gets instantiated for every new employee on creation
/// (e.g. "Sign contract", "Provide laptop", "Issue access badge", "Schedule induction").
/// Items are ordered by SortOrder. Toggle IsActive to retire an item without deleting history.
/// </summary>
public class OnboardingItemTemplate
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TitleAr { get; set; } = string.Empty;
    public string TitleEn { get; set; } = string.Empty;
    public string? DescriptionAr { get; set; }
    public string? DescriptionEn { get; set; }
    public int SortOrder { get; set; }
    /// <summary>Default deadline = HireDate + DueWithinDays (null = no deadline).</summary>
    public int? DueWithinDays { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// Per-employee instance of an onboarding template — checked off as work progresses.
/// </summary>
public class EmployeeOnboardingItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public Guid? TemplateId { get; set; }      // null = ad-hoc item added later
    public string TitleAr { get; set; } = string.Empty;
    public string TitleEn { get; set; } = string.Empty;
    public DateOnly? DueOn { get; set; }
    public bool IsCompleted { get; set; } = false;
    public DateTimeOffset? CompletedAt { get; set; }
    public Guid? CompletedByUserId { get; set; }
    public string? Notes { get; set; }
    public Employee? Employee { get; set; }
    public OnboardingItemTemplate? Template { get; set; }
}
