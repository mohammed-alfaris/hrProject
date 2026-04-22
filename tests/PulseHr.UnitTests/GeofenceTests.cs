using PulseHr.Application.Attendance.Services;

namespace PulseHr.UnitTests;

public class GeofenceTests
{
    private readonly GeofenceService _svc = new();

    // Head Office Amman: 31.9454, 35.9284, radius 150m
    private const double CenterLat = 31.9454;
    private const double CenterLng = 35.9284;
    private const int Radius = 150;

    [Fact]
    public void SamePoint_IsWithin()
    {
        Assert.True(_svc.IsWithinRadius(CenterLat, CenterLng, CenterLat, CenterLng, Radius));
    }

    [Fact]
    public void Within100m_IsWithin()
    {
        // ~50m north
        Assert.True(_svc.IsWithinRadius(31.9459, CenterLng, CenterLat, CenterLng, Radius));
    }

    [Fact]
    public void Outside500m_NotWithin()
    {
        // ~500m north (31.9454 + 0.0045 ≈ 500m)
        Assert.False(_svc.IsWithinRadius(31.9499, CenterLng, CenterLat, CenterLng, Radius));
    }

    [Fact]
    public void ImpossibleSpeed_MockGpsDetected()
    {
        // Teleported from Amman to Aqaba (300km) in 1 minute
        var prevTime = DateTimeOffset.UtcNow.AddMinutes(-1);
        Assert.True(_svc.IsMockGps(29.5321, 35.0061, 31.9454, 35.9284, prevTime));
    }

    [Fact]
    public void NormalWalk_NotMock()
    {
        // Moved 100m in 2 minutes — walking pace
        var prevTime = DateTimeOffset.UtcNow.AddMinutes(-2);
        Assert.False(_svc.IsMockGps(31.9455, 35.9285, 31.9454, 35.9284, prevTime));
    }
}
