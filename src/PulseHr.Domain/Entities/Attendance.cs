namespace PulseHr.Domain.Entities;

public class AttendanceRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public DateOnly Date { get; set; }
    public DateTimeOffset? CheckInAt { get; set; }
    public DateTimeOffset? CheckOutAt { get; set; }
    public decimal? CheckInLat { get; set; }
    public decimal? CheckInLng { get; set; }
    public decimal? CheckOutLat { get; set; }
    public decimal? CheckOutLng { get; set; }
    public Guid? BranchId { get; set; }
    public bool IsWithinGeo { get; set; }
    public string? DeviceId { get; set; }
    public string? IpAddress { get; set; }
    public bool MockGpsFlag { get; set; }
    public int? LateMinutes { get; set; }
    public int? CheckOutLateMinutes { get; set; }
    public string? Notes { get; set; }
    public Employee? Employee { get; set; }
    public Branch? Branch { get; set; }
}
