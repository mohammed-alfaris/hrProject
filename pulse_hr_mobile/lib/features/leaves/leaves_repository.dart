import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../core/api_client.dart';
import '../auth/auth_provider.dart';

class LeavesRepository {
  final Dio _dio;
  LeavesRepository(this._dio);

  Future<List<Map<String, dynamic>>> myBalance({int? year}) async {
    final r = await _dio.get('/leaves/balance/me', queryParameters: {if (year != null) 'year': year});
    return (r.data as List).cast<Map<String, dynamic>>();
  }

  Future<List<Map<String, dynamic>>> myRequests({int page = 1, int pageSize = 50}) async {
    final r = await _dio.get('/leaves/requests', queryParameters: {'page': page, 'pageSize': pageSize});
    return (r.data['items'] as List).cast<Map<String, dynamic>>();
  }

  Future<List<Map<String, dynamic>>> types() async {
    final r = await _dio.get('/leaves/types');
    return (r.data as List).cast<Map<String, dynamic>>();
  }

  Future<void> submit({required String leaveTypeId, required String startDate, required String endDate, required double daysRequested, String? reason}) async {
    await _dio.post('/leaves/requests', data: {
      'leaveTypeId': leaveTypeId,
      'startDate': startDate,
      'endDate': endDate,
      'daysRequested': daysRequested,
      if (reason != null && reason.isNotEmpty) 'reason': reason,
    });
  }

  /// All requests visible to the current user (server filters by role).
  /// Used to derive the "awaiting your approval" inbox client-side.
  Future<List<Map<String, dynamic>>> listAll({int page = 1, int pageSize = 100}) async {
    final r = await _dio.get('/leaves/requests', queryParameters: {'page': page, 'pageSize': pageSize});
    return (r.data['items'] as List).cast<Map<String, dynamic>>();
  }

  Future<void> approve(String id) async {
    await _dio.put('/leaves/requests/$id/approve');
  }

  Future<void> reject(String id, {String? note}) async {
    await _dio.put('/leaves/requests/$id/reject', data: {if (note != null) 'note': note});
  }
}

final leavesRepoProvider = Provider<LeavesRepository>((ref) => LeavesRepository(ref.watch(dioProvider)));

/// All visible requests — used by the manager/HR inbox to filter to pending-for-me.
final allLeaveRequestsProvider = FutureProvider<List<Map<String, dynamic>>>((ref) {
  ref.watch(sessionProvider);
  return ref.watch(leavesRepoProvider).listAll();
});
