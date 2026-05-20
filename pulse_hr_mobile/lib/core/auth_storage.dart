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

  Future<void> save({
    required String accessToken,
    required String refreshToken,
    required Map<String, dynamic> user,
  }) async {
    await _secure.write(key: _kAccess, value: accessToken);
    await _secure.write(key: _kRefresh, value: refreshToken);
    final p = await SharedPreferences.getInstance();
    await p.setString(_kUser, jsonEncode(user));
  }

  Future<({String? access, String? refresh, Map<String, dynamic>? user})> load() async {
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
    return (access: access, refresh: refresh, user: user);
  }

  Future<void> clear() async {
    // Wipe tokens from secure store first — losing them is the security-critical
    // part. Then drop the non-sensitive profile blob and any legacy plaintext
    // keys that might still be hanging around from a prior install.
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
