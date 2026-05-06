import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../core/api_client.dart';

class AttendanceRepository {
  final Dio _dio;
  AttendanceRepository(this._dio);

  Future<List<Map<String, dynamic>>> myRecords({String? from, String? to}) async {
    final r = await _dio.get('/attendance/me', queryParameters: {if (from != null) 'from': from, if (to != null) 'to': to, 'pageSize': 200});
    return (r.data['items'] as List).cast<Map<String, dynamic>>();
  }

  Future<List<Map<String, dynamic>>> myCredits({String? from, String? to}) async {
    final r = await _dio.get('/attendance/credits', queryParameters: {if (from != null) 'from': from, if (to != null) 'to': to});
    return (r.data as List).cast<Map<String, dynamic>>();
  }

  /// Returns the response body (may include record id, checkInAt, isWithinGeo, mockGpsFlag).
  Future<Map<String, dynamic>> checkIn({required double lat, required double lng, String? deviceId}) async {
    final r = await _dio.post('/attendance/check-in', data: {'lat': lat, 'lng': lng, if (deviceId != null) 'deviceId': deviceId});
    return (r.data as Map).cast<String, dynamic>();
  }

  Future<Map<String, dynamic>> checkOut({required double lat, required double lng}) async {
    final r = await _dio.post('/attendance/check-out', data: {'lat': lat, 'lng': lng});
    return (r.data as Map).cast<String, dynamic>();
  }

  /// Scan a kiosk QR. Server validates token freshness + uniqueness + geofence,
  /// then classifies the punch into one of six outcomes (CheckIn, CheckOut,
  /// LeaveOut, LeaveReturn, CheckInAndLeaveReturn, CheckOutAndLeaveOut).
  /// Response carries action / record / leave / extension / shrinkApplied.
  Future<Map<String, dynamic>> scanQr({
    required String qrPayload,
    required double lat,
    required double lng,
    String? deviceId,
  }) async {
    final r = await _dio.post('/attendance/qr/scan', data: {
      'qrPayload': qrPayload,
      'lat': lat,
      'lng': lng,
      if (deviceId != null) 'deviceId': deviceId,
    });
    return (r.data as Map).cast<String, dynamic>();
  }

  /// Phase 15: today's state machine snapshot for the home card.
  /// Returns { state: 'NotCheckedIn' | 'Working' | 'OnLeave' | 'Done',
  ///           record, leaves: [...], now: ISO }
  Future<Map<String, dynamic>> todayContext() async {
    final r = await _dio.get('/attendance/me/today-context');
    return (r.data as Map).cast<String, dynamic>();
  }
}

final attendanceRepoProvider = Provider<AttendanceRepository>((ref) => AttendanceRepository(ref.watch(dioProvider)));
