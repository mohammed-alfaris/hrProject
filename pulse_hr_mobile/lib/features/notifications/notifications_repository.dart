import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../core/api_client.dart';

/// Server-side notification inbox (DB-backed by the `notifications` table).
/// Separate from `push_service.dart`, which handles the FCM transport layer.
/// Push delivery is best-effort; this is the durable history HR cares about.
class NotificationsRepository {
  final Dio _dio;
  NotificationsRepository(this._dio);

  Future<List<Map<String, dynamic>>> list({bool unreadOnly = false}) async {
    final r = await _dio.get('/notifications', queryParameters: {
      if (unreadOnly) 'unreadOnly': true,
    });
    return (r.data as List).cast<Map<String, dynamic>>();
  }

  Future<int> unreadCount() async {
    final r = await _dio.get('/notifications/unread-count');
    return (r.data['count'] as num).toInt();
  }

  Future<void> markRead(String id) async {
    await _dio.put('/notifications/$id/read');
  }

  Future<void> markAllRead() async {
    await _dio.put('/notifications/read-all');
  }
}

final notificationsRepoProvider = Provider<NotificationsRepository>(
  (ref) => NotificationsRepository(ref.watch(dioProvider)),
);
