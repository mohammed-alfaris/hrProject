import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../core/api_client.dart';
import '../auth/auth_provider.dart';

class EarlyLeaveRepository {
  final Dio _dio;
  EarlyLeaveRepository(this._dio);

  Future<List<Map<String, dynamic>>> mine() async {
    final r = await _dio.get('/early-leaves/me');
    return (r.data as List).cast<Map<String, dynamic>>();
  }

  Future<List<Map<String, dynamic>>> pendingForMe() async {
    final r = await _dio.get('/early-leaves/pending-for-me');
    return (r.data as List).cast<Map<String, dynamic>>();
  }

  Future<Map<String, dynamic>> submit({
    required String date,         // 'yyyy-MM-dd'
    required String startTime,    // 'HH:mm:ss'
    required String endTime,      // 'HH:mm:ss'
    String? reason,
    String? kind,                  // 'Personal' | 'Work' (server defaults to Personal)
  }) async {
    final r = await _dio.post('/early-leaves/requests', data: {
      'date': date,
      'startTime': startTime,
      'endTime': endTime,
      if (reason != null && reason.isNotEmpty) 'reason': reason,
      if (kind != null) 'kind': kind,
    });
    return (r.data as Map).cast<String, dynamic>();
  }

  Future<Map<String, dynamic>> approve(String id) async {
    final r = await _dio.put('/early-leaves/requests/$id/approve');
    return (r.data as Map).cast<String, dynamic>();
  }

  Future<Map<String, dynamic>> reject(String id, {String? note}) async {
    final r = await _dio.put('/early-leaves/requests/$id/reject', data: {if (note != null) 'note': note});
    return (r.data as Map).cast<String, dynamic>();
  }

  /// Phase 15: cancel an Approved مغادرة that hasn't been scanned yet.
  /// Owner can cancel their own; admins can cancel anyone's. 409 if scanned.
  Future<Map<String, dynamic>> cancel(String id) async {
    final r = await _dio.post('/early-leaves/$id/cancel');
    return (r.data as Map).cast<String, dynamic>();
  }
}

final earlyLeaveRepoProvider = Provider<EarlyLeaveRepository>((ref) => EarlyLeaveRepository(ref.watch(dioProvider)));

final earlyLeaveMineProvider = FutureProvider<List<Map<String, dynamic>>>((ref) {
  ref.watch(sessionProvider);
  return ref.watch(earlyLeaveRepoProvider).mine();
});
final earlyLeavePendingProvider = FutureProvider<List<Map<String, dynamic>>>((ref) {
  ref.watch(sessionProvider);
  return ref.watch(earlyLeaveRepoProvider).pendingForMe();
});
