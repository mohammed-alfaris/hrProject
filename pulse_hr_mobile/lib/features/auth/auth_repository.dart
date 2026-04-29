import 'package:dio/dio.dart';
import '../../core/api_client.dart';
import '../../core/auth_storage.dart';

class AuthRepository {
  final Dio _dio;
  final AuthStorage _storage;
  AuthRepository(this._dio, this._storage);

  /// Returns the user object on success; throws on failure.
  Future<Map<String, dynamic>> login(String username, String password) async {
    final r = await _dio.post('/auth/login', data: {'username': username, 'password': password});
    final access = r.data['accessToken'] as String;
    final refresh = r.data['refreshToken'] as String;
    final user = (r.data['user'] as Map).cast<String, dynamic>();
    await _storage.save(accessToken: access, refreshToken: refresh, user: user);
    return user;
  }

  Future<void> logout() async {
    await _storage.clear();
  }

  Future<Map<String, dynamic>?> currentUser() async {
    return (await _storage.load()).user;
  }
}
