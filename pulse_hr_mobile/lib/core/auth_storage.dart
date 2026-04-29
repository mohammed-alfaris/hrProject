import 'dart:convert';
import 'package:shared_preferences/shared_preferences.dart';

class AuthStorage {
  static const _kAccess = 'pulse.access';
  static const _kRefresh = 'pulse.refresh';
  static const _kUser = 'pulse.user';
  static const _kLang = 'pulse.lang';

  Future<void> save({required String accessToken, required String refreshToken, required Map<String, dynamic> user}) async {
    final p = await SharedPreferences.getInstance();
    await p.setString(_kAccess, accessToken);
    await p.setString(_kRefresh, refreshToken);
    await p.setString(_kUser, jsonEncode(user));
  }

  Future<({String? access, String? refresh, Map<String, dynamic>? user})> load() async {
    final p = await SharedPreferences.getInstance();
    final access = p.getString(_kAccess);
    final refresh = p.getString(_kRefresh);
    final userJson = p.getString(_kUser);
    final user = userJson == null ? null : (jsonDecode(userJson) as Map<String, dynamic>);
    return (access: access, refresh: refresh, user: user);
  }

  Future<void> clear() async {
    final p = await SharedPreferences.getInstance();
    await p.remove(_kAccess);
    await p.remove(_kRefresh);
    await p.remove(_kUser);
  }

  Future<void> saveAccess(String access) async {
    final p = await SharedPreferences.getInstance();
    await p.setString(_kAccess, access);
  }

  Future<String?> getLanguage() async {
    final p = await SharedPreferences.getInstance();
    return p.getString(_kLang);
  }

  Future<void> setLanguage(String code) async {
    final p = await SharedPreferences.getInstance();
    await p.setString(_kLang, code);
  }
}
