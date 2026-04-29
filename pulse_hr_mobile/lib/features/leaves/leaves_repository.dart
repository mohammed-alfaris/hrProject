import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../core/api_client.dart';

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
}

final leavesRepoProvider = Provider<LeavesRepository>((ref) => LeavesRepository(ref.watch(dioProvider)));
