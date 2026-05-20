import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:geolocator/geolocator.dart';
import 'package:intl/intl.dart';
import 'package:mobile_scanner/mobile_scanner.dart';
import 'package:permission_handler/permission_handler.dart' as ph;

import '../../core/l10n.dart';
import '../auth/auth_provider.dart';
import '../early_leaves/early_leave_repository.dart';
import 'attendance_repository.dart';

/// Full-screen camera that scans the kiosk QR. On detect, fetches GPS and posts
/// to /attendance/qr/scan. On success, returns the response Map to the caller
/// (which may include an `extension` payload for late-return reconciliation).
class QrScanScreen extends ConsumerStatefulWidget {
  const QrScanScreen({super.key});

  @override
  ConsumerState<QrScanScreen> createState() => _QrScanScreenState();
}

class _QrScanScreenState extends ConsumerState<QrScanScreen> {
  final _controller = MobileScannerController(
    detectionSpeed: DetectionSpeed.noDuplicates,
    facing: CameraFacing.back,
  );
  bool _busy = false;
  String? _error;
  bool _success = false;

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  Future<void> _onDetect(BarcodeCapture capture) async {
    if (_busy || _success) return;
    final raw = capture.barcodes.firstOrNull?.rawValue;
    if (raw == null || !raw.startsWith('PHRQR1|')) return;

    setState(() { _busy = true; _error = null; });
    await _controller.stop();

    try {
      final l = L(ref.read(localeProvider));

      // Permission: show rationale before the system prompt so the user
      // understands why we need location for check-in.
      var perm = await Geolocator.checkPermission();
      if (perm == LocationPermission.denied) {
        if (!mounted) return;
        final ok = await _showPermissionRationale(context, l);
        if (!ok) {
          throw _GpsAbort(l.isAr ? 'تم إلغاء الإذن' : 'Permission cancelled');
        }
        perm = await Geolocator.requestPermission();
      }

      // "Don't ask again" path on Android, "Denied" on iOS Settings — we can't
      // re-prompt; route the user to system settings explicitly.
      if (perm == LocationPermission.deniedForever) {
        if (!mounted) return;
        await _showOpenSettingsDialog(context, l);
        throw _GpsAbort(l.permissionNeeded);
      }
      if (perm == LocationPermission.denied) {
        throw _GpsAbort(l.permissionNeeded);
      }

      if (!await Geolocator.isLocationServiceEnabled()) {
        throw _GpsAbort(l.permissionNeeded);
      }

      // 15-second cap — better to surface a "GPS unavailable" message than
      // hang on the busy spinner forever indoors.
      final pos = await Geolocator.getCurrentPosition(
        locationSettings: const LocationSettings(
          accuracy: LocationAccuracy.high,
          timeLimit: Duration(seconds: 15),
        ),
      );

      final res = await ref.read(attendanceRepoProvider).scanQr(
        qrPayload: raw,
        lat: pos.latitude,
        lng: pos.longitude,
      );

      if (!mounted) return;
      setState(() { _success = true; _busy = false; });
      Navigator.of(context).pop(res);
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _busy = false;
        _error = _friendlyError(e, L(ref.read(localeProvider)));
      });
      // Re-arm scanner so the user can try again (move closer, get a fresh QR).
      await Future.delayed(const Duration(milliseconds: 800));
      if (mounted) await _controller.start();
    }
  }

  Future<bool> _showPermissionRationale(BuildContext context, L l) async {
    final ok = await showDialog<bool>(
      context: context,
      builder: (c) => AlertDialog(
        title: Text(l.isAr ? 'إذن الموقع مطلوب' : 'Location permission needed'),
        content: Text(
          l.isAr
              ? 'نستخدم موقعك للتحقق من أنك داخل نطاق فرعك عند تسجيل الحضور والانصراف. لا يتم تتبّع موقعك في الخلفية.'
              : 'PulseHR uses your location to confirm you are inside your branch when checking in and out. We never track your location in the background.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(c).pop(false),
            child: Text(l.isAr ? 'إلغاء' : 'Cancel'),
          ),
          ElevatedButton(
            onPressed: () => Navigator.of(c).pop(true),
            child: Text(l.isAr ? 'متابعة' : 'Continue'),
          ),
        ],
      ),
    );
    return ok ?? false;
  }

  Future<void> _showOpenSettingsDialog(BuildContext context, L l) async {
    await showDialog<void>(
      context: context,
      builder: (c) => AlertDialog(
        title: Text(l.isAr ? 'تم رفض إذن الموقع' : 'Location permission denied'),
        content: Text(
          l.isAr
              ? 'لا يمكننا طلب الإذن مرة أخرى من داخل التطبيق. افتح الإعدادات وفعّل إذن الموقع لـ PulseHR، ثم عد هنا وأعد المسح.'
              : "We can't ask again from inside the app. Open Settings, grant Location to PulseHR, then come back and re-scan.",
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(c).pop(),
            child: Text(l.isAr ? 'إغلاق' : 'Close'),
          ),
          ElevatedButton(
            onPressed: () async {
              Navigator.of(c).pop();
              await ph.openAppSettings();
            },
            child: Text(l.isAr ? 'فتح الإعدادات' : 'Open Settings'),
          ),
        ],
      ),
    );
  }

  /// Map server error codes (returned by /attendance/qr/scan as `{ "error": "..." }`)
  /// to a localized message. Falls back to a generic message for unknown errors so the
  /// user never sees the raw Dio exception text.
  String _friendlyError(Object e, L l) {
    // Local/GPS aborts thrown above already carry a localized message.
    if (e is _GpsAbort) return e.message;
    if (e is TimeoutException) {
      return l.isAr
          ? 'تعذّر تحديد موقعك في الوقت المتاح. حاول في منطقة مفتوحة وأعد المسح.'
          : "Couldn't get a GPS fix in time. Try again outdoors or near a window.";
    }
    if (e is DioException) {
      // Network-layer failures: surface a retryable hint, not the Dio class name.
      switch (e.type) {
        case DioExceptionType.connectionError:
        case DioExceptionType.connectionTimeout:
        case DioExceptionType.sendTimeout:
        case DioExceptionType.receiveTimeout:
          return l.isAr
              ? 'تعذّر الاتصال بالخادم. تحقق من الإنترنت وأعد المسح.'
              : "Couldn't reach the server. Check your connection and re-scan.";
        default:
          break;
      }
      final data = e.response?.data;
      final code = (data is Map ? data['error'] : null)?.toString();
      switch (code) {
        case 'InvalidQrFormat':
          return l.isAr ? 'رمز QR غير صالح' : 'Invalid QR format';
        case 'QrNotFound':
          return l.isAr ? 'رمز QR غير معروف' : 'QR not recognized';
        case 'QrAlreadyUsed':
          return l.isAr ? 'تم استخدام هذا الرمز بالفعل' : 'QR already used';
        case 'QrExpired':
          return l.isAr ? 'انتهت صلاحية الرمز، امسح الرمز الجديد' : 'QR expired, scan the new code';
        case 'QrNotForYou':
          return l.isAr ? 'هذا الرمز ليس مخصصاً لك' : 'This QR is not for you';
        case 'OutsideGeofence':
          return l.isAr ? 'أنت خارج نطاق الفرع' : 'You are outside the branch area';
        case 'BranchMissing':
          return l.isAr ? 'إعدادات الفرع غير مكتملة' : 'Branch configuration incomplete';
        // Phase 15 additions ───────────────────────────────────────────────
        case 'AlreadyCheckedOut':
          return l.isAr ? 'تم تسجيل انصرافك مسبقاً اليوم' : 'You already checked out today';
        case 'OnFullDayLeave':
          return l.isAr ? 'أنت في إجازة كاملة اليوم — لا حاجة للمسح' : 'You are on full-day leave — no scan needed';
        case 'NoSchedule':
          return l.isAr ? 'لا يوجد جدول دوام لقسمك' : 'No work schedule configured for your department';
        case 'TooEarlyToCheckOut':
          return l.isAr
              ? 'لا يمكنك تسجيل الانصراف قبل نهاية الدوام. لمغادرة مبكرة، قدّم طلب مغادرة.'
              : 'Too early to check out. File a مغادرة request to leave early.';
      }
      switch (e.response?.statusCode) {
        case 403:
          return l.isAr
              ? 'غير مصرح — تأكد من أن حسابك مرتبط بموظف'
              : 'Forbidden — make sure your account is linked to an employee';
        case 401:
          return l.isAr ? 'انتهت جلسة الدخول' : 'Session expired, please sign in again';
      }
      return l.isAr ? 'تعذر الاتصال بالخادم' : 'Server error';
    }
    return e.toString().replaceAll('Exception: ', '');
  }

  @override
  Widget build(BuildContext context) {
    final l = L(ref.watch(localeProvider));
    return Scaffold(
      backgroundColor: Colors.black,
      appBar: AppBar(
        backgroundColor: Colors.black,
        foregroundColor: Colors.white,
        title: Text(l.isAr ? 'مسح رمز QR' : 'Scan QR'),
        actions: [
          IconButton(
            icon: const Icon(Icons.flash_on),
            onPressed: () => _controller.toggleTorch(),
          ),
          IconButton(
            icon: const Icon(Icons.cameraswitch),
            onPressed: () => _controller.switchCamera(),
          ),
        ],
      ),
      body: Stack(
        children: [
          MobileScanner(
            controller: _controller,
            onDetect: _onDetect,
            errorBuilder: (ctx, err) => Center(
              child: Padding(
                padding: const EdgeInsets.all(24),
                child: Text(
                  l.isAr
                      ? 'تعذّر فتح الكاميرا. تأكد من إعطاء الإذن.'
                      : 'Could not open camera. Check permission.',
                  style: const TextStyle(color: Colors.white, fontSize: 16),
                  textAlign: TextAlign.center,
                ),
              ),
            ),
          ),
          // Reticle overlay
          Center(
            child: Container(
              width: 260,
              height: 260,
              decoration: BoxDecoration(
                border: Border.all(color: Colors.white.withValues(alpha: 0.7), width: 3),
                borderRadius: BorderRadius.circular(20),
              ),
            ),
          ),
          // Hint text
          Positioned(
            left: 0,
            right: 0,
            bottom: 80,
            child: Text(
              l.isAr ? 'وجّه الكاميرا نحو رمز QR على الشاشة' : 'Point the camera at the QR code on the screen',
              textAlign: TextAlign.center,
              style: const TextStyle(color: Colors.white, fontSize: 14),
            ),
          ),
          // Busy / error overlay
          if (_busy || _error != null)
            Positioned.fill(
              child: Container(
                color: Colors.black.withValues(alpha: 0.6),
                child: Center(
                  child: Column(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      if (_busy)
                        const CircularProgressIndicator(color: Colors.white)
                      else
                        const Icon(Icons.error_outline, color: Colors.redAccent, size: 56),
                      const SizedBox(height: 16),
                      Padding(
                        padding: const EdgeInsets.symmetric(horizontal: 32),
                        child: Text(
                          _busy
                              ? (l.isAr ? 'جارٍ التسجيل…' : 'Recording…')
                              : (_error ?? ''),
                          style: const TextStyle(color: Colors.white, fontSize: 14),
                          textAlign: TextAlign.center,
                        ),
                      ),
                    ],
                  ),
                ),
              ),
            ),
        ],
      ),
    );
  }
}

/// Extension dialog identical to the one in home_screen.dart's _CheckInCard,
/// extracted here so QR-driven check-ins can reuse it.
Future<void> showExtensionDialog(BuildContext context, WidgetRef ref, Map<String, dynamic> ext) async {
  final l = L(ref.read(localeProvider));
  final extra = ext['extraMinutes'] as int;
  final start = ext['suggestedStartTime'] as String;
  final end = ext['suggestedEndTime'] as String;
  final kind = (ext['kind'] as String?) ?? 'Personal';
  final src = ext['sourceRequestId']?.toString();

  final accepted = await showDialog<bool>(
    context: context,
    builder: (c) => AlertDialog(
      title: Text(l.isAr ? 'تأخرت $extra دقيقة على المغادرة' : 'You returned $extra min late'),
      content: Text(l.isAr
          ? 'بدون طلب إضافي ستُحسب هذه الدقائق كتأخّر. هل تريد تقديم طلب مغادرة إضافي ($start → $end)؟'
          : "Without an extension request, these minutes count as late. Submit a new مغادرة ($start → $end)?"),
      actions: [
        TextButton(onPressed: () => Navigator.of(c).pop(false), child: Text(l.isAr ? 'تجاهل' : 'Ignore')),
        ElevatedButton(onPressed: () => Navigator.of(c).pop(true), child: Text(l.isAr ? 'إرسال طلب' : 'Submit')),
      ],
    ),
  );

  if (accepted == true) {
    try {
      final today = DateFormat('yyyy-MM-dd').format(DateTime.now());
      await ref.read(earlyLeaveRepoProvider).submit(
        date: today,
        startTime: '$start:00',
        endTime: '$end:00',
        kind: kind,
        reason: src == null ? 'Auto-extension' : 'Auto-extension from $src',
      );
      if (context.mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(
          content: Text(l.isAr ? 'تم إرسال طلب الإضافة' : 'Extension request submitted'),
        ));
      }
    } catch (e) {
      if (context.mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(
          content: Text(e.toString().replaceAll('Exception: ', '')),
        ));
      }
    }
  }
}

/// Sentinel for "user-visible GPS / permission cancellation" so the catch
/// block can surface the localized message without trimming an
/// `Exception: ` prefix. Distinct from server-side errors which arrive as
/// DioException and are mapped separately.
class _GpsAbort implements Exception {
  final String message;
  _GpsAbort(this.message);
  @override
  String toString() => message;
}
