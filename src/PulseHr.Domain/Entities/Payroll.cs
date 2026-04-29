using PulseHr.Domain.Enums;

namespace PulseHr.Domain.Entities;

public enum PaymentStatus { Unpaid, Processing, Paid, Failed }

public class PayrollRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Month { get; set; }
    public int Year { get; set; }
    public DateOnly RunDate { get; set; }
    public PayrollRunStatus Status { get; set; } = PayrollRunStatus.Draft;
    /// <summary>Disbursement state — separate from approval. Set when payments to bank are issued.</summary>
    public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.Unpaid;
    public DateOnly? PaidOn { get; set; }
    public string? PaymentNotes { get; set; }
    public decimal TotalGross { get; set; }
    public decimal TotalSscEmployee { get; set; }
    public decimal TotalSscEmployer { get; set; }
    public decimal TotalTax { get; set; }
    public decimal TotalNet { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<PayrollEntry> Entries { get; set; } = new List<PayrollEntry>();
}

public class PayrollEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PayrollRunId { get; set; }
    public Guid EmployeeId { get; set; }
    public decimal BasicSalary { get; set; }
    public decimal TotalAllowances { get; set; }
    public decimal GrossSalary { get; set; }
    public decimal SscBase { get; set; }             // min(gross, cap)
    public decimal SscEmployeeShare { get; set; }    // sscBase × 0.075
    public decimal SscEmployerShare { get; set; }    // sscBase × 0.1425
    public decimal TaxableIncome { get; set; }       // annualized, post-exemption
    public decimal IncomeTaxMonthly { get; set; }
    public decimal TotalBonuses { get; set; }
    public decimal OtherDeductions { get; set; }   // total deductions (penalties)
    public decimal NetSalary { get; set; }
    public bool SscCapApplied { get; set; }
    public string? BankAccount { get; set; }
    public PayrollEntryStatus Status { get; set; } = PayrollEntryStatus.Calculated;
    public PayrollRun? PayrollRun { get; set; }
    public Employee? Employee { get; set; }
}
