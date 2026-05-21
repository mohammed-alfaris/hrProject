import 'dart:convert';
import 'package:flutter/foundation.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:shared_preferences/shared_preferences.dart';

/// Token-aware storage.
///
/// - **Tokens** (`accessToken`, `refreshToken`) live in `flutter_secure_storage`:
///   Keychain on iOS (`first_unlock_this_device`) and EncryptedSharedPreferences
///   on Android.
/// - **User profile JSON** and **UI language preference** stay in
///   `SharedPreferences` — neither is secret and we want fast synchronous
///   access on first frame.
///
/// On first launch after the upgrade, any tokens still living in
/// SharedPreferences are migrated forward and then deleted from the plaintext
/// store. The public surface (`save`, `load`, `clear`, `saveAccess`,
/// `getLanguage`, `setLanguage`) is unchanged so callers don't need to know.
class AuthStorage {
  static const _kAccess = 'pulse.access';
  static const _kRefresh = 'pulse.refresh';
  static const _kUser = 'pulse.user';
  static const _kLang = 'pulse.lang';

  static const _secure = FlutterSecureStorage(
    aOptions: AndroidOptions(encryptedSharedPreferences: true),
    iOptions: IOSOptions(
      accessibility: KeychainAccessibility.first_unlock_this_device,
    ),
  );

  // In-memory cache. iOS Keychain has eventual consistency on reads — for
  // ~200ms after a write, the next read can still return null even though the
  // value is committed. Without this cache, the Dio interceptor fires a
  // request immediately after login without the Authorization header,
  // the API returns 401, the refresh path also reads null, and the user gets
  // bounced back to the login screen seconds after logging in.
  String? _cachedAccess;
  String? _cachedRefresh;
  Map<String, dynamic>? _cachedUser;
  bool _hydrated = false;

  Future<void> save({
    required String accessToken,
    required String refreshToken,
    required Map<String, dynamic> user,
  }) async {
    // Hydrate the cache first so any in-flight request after login can read
    // the tokens synchronously. Then persist.
    _cachedAccess = accessToken;
    _cachedRefresh = refreshToken;
    _cachedUser = user;
    _hydrated = true;
    await _secure.write(key: _kAccess, value: accessToken);
    await _secure.write(key: _kRefresh, value: refreshToken);
    final p = await SharedPreferences.getInstance();
    await p.setString(_kUser, jsonEncode(user));
  }

  Future<({String? access, String? refresh, Map<String, dynamic>? user})> load() async {
    // Serve from in-memory cache once it's been hydrated — secure-storage reads
    // are the slow / racy path. We only hit Keychain on cold start.
    if (_hydrated) {
      return (access: _cachedAccess, refresh: _cachedRefresh, user: _cachedUser);
    }

    var access = await _secure.read(key: _kAccess);
    var refresh = await _secure.read(key: _kRefresh);

    final p = await SharedPreferences.getInstance();

    // One-time migration: pull tokens out of SharedPreferences (where they
    // lived pre-secure-storage) and into the Keychain / EncryptedSharedPreferences.
    if (access == null) {
      final legacy = p.getString(_kAccess);
      if (legacy != null) {
        await _secure.write(key: _kAccess, value: legacy);
        await p.remove(_kAccess);
        access = legacy;
      }
    }
    if (refresh == null) {
      final legacy = p.getString(_kRefresh);
      if (legacy != null) {
        await _secure.write(key: _kRefresh, value: legacy);
        await p.remove(_kRefresh);
        refresh = legacy;
      }
    }

    final userJson = p.getString(_kUser);
    final user = userJson == null
        ? null
        : (jsonDecode(userJson) as Map<String, dynamic>);

    _cachedAccess = access;
    _cachedRefresh = refresh;
    _cachedUser = user;
    _hydrated = true;

    return (access: access, refresh: refresh, user: user);
  }

  Future<void> clear() async {
    // Drop in-memory cache before persistent stores — anything still reading
    // mid-logout must see the cleared state.
    _cachedAccess = null;
    _cachedRefresh = null;
    _cachedUser = null;
    _hydrated = true; // serve nulls from cache rather than re-hitting storage
    try {
      await _secure.delete(key: _kAccess);
      await _secure.delete(key: _kRefresh);
    } catch (e) {
      if (kDebugMode) debugPrint('AuthStorage.clear secure-delete failed: $e');
    }
    final p = await SharedPreferences.getInstance();
    await p.remove(_kUser);
    await p.remove(_kAccess);
    await p.remove(_kRefresh);
  }

  Future<void> saveAccess(String access) async {
    _cachedAccess = access;
    _hydrated = true;
    await _secure.write(key: _kAccess, value: access);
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
