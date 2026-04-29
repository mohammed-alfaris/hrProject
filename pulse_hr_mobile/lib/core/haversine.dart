import 'dart:math';

/// Distance in meters between two lat/lng points.
double haversineMeters(double lat1, double lng1, double lat2, double lng2) {
  const r = 6371000.0;
  final dLat = _radians(lat2 - lat1);
  final dLng = _radians(lng2 - lng1);
  final a = pow(sin(dLat / 2), 2) +
      cos(_radians(lat1)) * cos(_radians(lat2)) * pow(sin(dLng / 2), 2);
  final c = 2 * atan2(sqrt(a), sqrt(1 - a));
  return r * c;
}

double _radians(double d) => d * pi / 180.0;
