namespace PulseHr.Application.Attendance.Services;

public class GeofenceService
{
    private const double EarthRadiusMeters = 6_371_000;

    /// <summary>
    /// Returns true if (lat, lng) is within radiusMeters of the branch center.
    /// Uses the Haversine formula.
    /// </summary>
    public bool IsWithinRadius(double lat, double lng, double centerLat, double centerLng, int radiusMeters)
    {
        var dLat = ToRad(lat - centerLat);
        var dLng = ToRad(lng - centerLng);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
              + Math.Cos(ToRad(centerLat)) * Math.Cos(ToRad(lat))
              * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        var distanceMeters = EarthRadiusMeters * c;
        return distanceMeters <= radiusMeters;
    }

    /// <summary>
    /// Detects likely mock/spoofed GPS based on implausible movement speed.
    /// prevLat/prevLng: last known coordinates; prevTime: when they were recorded.
    /// Returns true if the distance travelled implies >500 km/h (physically impossible on foot).
    /// </summary>
    public bool IsMockGps(double lat, double lng, double prevLat, double prevLng, DateTimeOffset prevTime)
    {
        var elapsedHours = (DateTimeOffset.UtcNow - prevTime).TotalHours;
        if (elapsedHours <= 0) return false;

        var dLat = ToRad(lat - prevLat);
        var dLng = ToRad(lng - prevLng);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
              + Math.Cos(ToRad(prevLat)) * Math.Cos(ToRad(lat))
              * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        var distanceKm = (EarthRadiusMeters * c) / 1000.0;
        var speedKmh = distanceKm / elapsedHours;

        return speedKmh > 500;
    }

    private static double ToRad(double degrees) => degrees * Math.PI / 180.0;
}
