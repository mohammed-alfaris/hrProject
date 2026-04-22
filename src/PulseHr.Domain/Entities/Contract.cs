using PulseHr.Domain.Enums;

namespace PulseHr.Domain.Entities;

public class Contract
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public ContractType Type { get; set; } = ContractType.Unlimited;
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }       // null for Unlimited
    public DateOnly? ProbationEnd { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Employee? Employee { get; set; }
}

public class SalaryStructure
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public decimal BasicSalary { get; set; }            // actual gross JOD
    /// <summary>
    /// The salary declared to SSC for contribution purposes.
    /// Null = no change to SSC declared salary at this record; look back to previous non-null entry.
    /// In Jordan, this is set at hire and updated annually (or whenever the employer re-declares).
    /// </summary>
    public decimal? SscDeclaredSalary { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public bool IsCurrent { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Employee? Employee { get; set; }
    public ICollection<Allowance> Allowances { get; set; } = new List<Allowance>();
}

public class Allowance
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SalaryStructureId { get; set; }
    public AllowanceType Type { get; set; }
    public string NameAr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public decimal Amount { get; set; }          // JOD
    public bool IsSscSubject { get; set; } = true;
    public bool IsTaxSubject { get; set; } = true;
    public SalaryStructure? SalaryStructure { get; set; }
}
