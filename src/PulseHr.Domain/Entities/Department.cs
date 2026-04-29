namespace PulseHr.Domain.Entities;

public enum PayFrequency { Monthly, BiWeekly, Weekly }

public class Department
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string NameAr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public Guid? ManagerId { get; set; }
    /// <summary>Parent department for hierarchy. Null = top-level department.</summary>
    /// <summary>Work-week days bitmask: Sun=1,Mon=2,Tue=4,Wed=8,Thu=16,Fri=32,Sat=64. Jordan default=31 (Sun–Thu).</summary>
    public int WorkDays { get; set; } = 31;
    public TimeOnly? WorkStartTime { get; set; }
    public TimeOnly? WorkEndTime { get; set; }
    /// <summary>Payroll cycle for this department's employees. Default Monthly.</summary>
    public PayFrequency PayFrequency { get; set; } = PayFrequency.Monthly;
    public ICollection<Employee> Employees { get; set; } = new List<Employee>();
    public ICollection<JobTitle> JobTitles { get; set; } = new List<JobTitle>();
}

public class JobTitle
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string NameAr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public Guid DepartmentId { get; set; }
    /// <summary>Hierarchy level within the department. 1=highest (Director/Head), 2=mid (Team Leader/Manager), 3=lower (Specialist/Employee), etc.</summary>
    public int Level { get; set; } = 3;
    /// <summary>The job title this position reports to. Null = top of the chain.</summary>
    public Guid? ReportsToJobTitleId { get; set; }
    public JobTitle? ReportsToJobTitle { get; set; }
    public ICollection<JobTitle> Subordinates { get; set; } = new List<JobTitle>();
    public Department? Department { get; set; }
    public ICollection<Employee> Employees { get; set; } = new List<Employee>();
}

public class Branch
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string NameAr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public decimal Latitude { get; set; }
    public decimal Longitude { get; set; }
    public int RadiusMeters { get; set; } = 150;
    public string? Address { get; set; }
    public bool IsActive { get; set; } = true;
    public ICollection<Employee> Employees { get; set; } = new List<Employee>();
}
