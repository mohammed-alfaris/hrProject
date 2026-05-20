import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/l10n.dart';
import '../../core/tokens.dart';
import '../../features/auth/auth_provider.dart';

/// Replaces raw `Text('$error')` blocks that used to leak `DioException(…)`
/// strings to the user. Maps the common Dio failure modes to bilingual,
/// human-readable copy, and (in debug builds only) reveals the technical
/// message behind a "تفاصيل" expand tile.
///
/// Pass an `onRetry` for screens that can re-trigger the failed future
/// (typically by invalidating the underlying provider).
class ErrorView extends ConsumerWidget {
  const ErrorView({
    super.key,
    required this.error,
    this.onRetry,
    this.compact = false,
  });

  final Object error;
  final VoidCallback? onRetry;

  /// When true, render inline (no Center, no big padding) — for use inside
  /// list rows or tight containers.
  final bool compact;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l = L(ref.watch(localeProvider));
    final kind = _classify(error);
    final title = _titleFor(kind, l);
    final icon = _iconFor(kind);

    final body = Column(
      mainAxisSize: MainAxisSize.min,
      crossAxisAlignment: CrossAxisAlignment.center,
      children: [
        Icon(icon, size: compact ? 32 : 48, color: T.ink400),
        SizedBox(height: compact ? 8 : 14),
        Text(
          title,
          textAlign: TextAlign.center,
          style: TextStyle(
            fontWeight: FontWeight.w700,
            color: T.ink900,
            fontSize: compact ? 14 : 16,
          ),
        ),
        if (onRetry != null && kind != _ErrorKind.unauthorized) ...[
          SizedBox(height: compact ? 8 : 14),
          OutlinedButton.icon(
            onPressed: onRetry,
            icon: const Icon(Icons.refresh, size: 18),
            label: Text(l.isAr ? 'إعادة المحاولة' : 'Retry'),
          ),
        ],
        if (kDebugMode) ...[
          const SizedBox(height: 10),
          Theme(
            data: Theme.of(context).copyWith(dividerColor: Colors.transparent),
            child: ExpansionTile(
              tilePadding: EdgeInsets.zero,
              childrenPadding: const EdgeInsets.symmetric(horizontal: 4),
              title: Text(
                l.isAr ? 'تفاصيل (debug)' : 'Details (debug)',
                style: const TextStyle(fontSize: 12, color: T.ink500),
              ),
              children: [
                Text(
                  error.toString(),
                  style: const TextStyle(
                    fontSize: 11,
                    color: T.ink500,
                    fontFamily: 'monospace',
                  ),
                  textAlign: TextAlign.center,
                ),
              ],
            ),
          ),
        ],
      ],
    );

    if (compact) return body;
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(24),
        child: body,
      ),
    );
  }

  static _ErrorKind _classify(Object e) {
    if (e is DioException) {
      switch (e.type) {
        case DioExceptionType.connectionError:
        case DioExceptionType.connectionTimeout:
        case DioExceptionType.sendTimeout:
        case DioExceptionType.receiveTimeout:
          return _ErrorKind.network;
        case DioExceptionType.badResponse:
          if (e.response?.statusCode == 401) return _ErrorKind.unauthorized;
          return _ErrorKind.generic;
        default:
          return _ErrorKind.generic;
      }
    }
    return _ErrorKind.generic;
  }

  static String _titleFor(_ErrorKind k, L l) {
    switch (k) {
      case _ErrorKind.network:
        return l.isAr ? 'تعذّر الاتصال' : "Couldn't connect";
      case _ErrorKind.unauthorized:
        return l.isAr ? 'انتهت الجلسة' : 'Session expired';
      case _ErrorKind.generic:
        return l.isAr ? 'حدث خطأ' : 'Something went wrong';
    }
  }

  static IconData _iconFor(_ErrorKind k) {
    switch (k) {
      case _ErrorKind.network:
        return Icons.wifi_off_rounded;
      case _ErrorKind.unauthorized:
        return Icons.lock_clock;
      case _ErrorKind.generic:
        return Icons.error_outline;
    }
  }
}

enum _ErrorKind { network, unauthorized, generic }
