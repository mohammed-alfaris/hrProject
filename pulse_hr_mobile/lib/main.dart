// TODO(devops): `lib/firebase_options.dart` ships as a placeholder. Run
// `flutterfire configure --project=pulsehr-4bb71` once to generate the real
// per-platform config. Until then push notifications are disabled (the
// try/catch around Firebase.initializeApp below swallows the
// UnsupportedError thrown by the placeholder).

import 'package:firebase_core/firebase_core.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:flutter_native_splash/flutter_native_splash.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/date_symbol_data_local.dart';

import 'core/router.dart';
import 'core/theme.dart';
import 'features/auth/auth_provider.dart';
import 'features/notifications/push_service.dart';
import 'firebase_options.dart';

void main() async {
  final binding = WidgetsFlutterBinding.ensureInitialized();
  FlutterNativeSplash.preserve(widgetsBinding: binding);

  // Employee self-service is a portrait-only app — no landscape layouts in
  // the codebase, and rotating a phone mid-check-in is a footgun. Locks both
  // ways to portraitUp; iOS still allows portraitDown on iPad but we ship
  // phone-only.
  await SystemChrome.setPreferredOrientations([DeviceOrientation.portraitUp]);

  await initializeDateFormatting('ar');
  await initializeDateFormatting('en');

  // Firebase init is best-effort. The placeholder firebase_options.dart throws
  // UnsupportedError until the developer runs `flutterfire configure`; we
  // catch it here so the app still launches with full attendance + leaves
  // functionality. Push is the only feature that requires Firebase.
  try {
    await Firebase.initializeApp(options: DefaultFirebaseOptions.currentPlatform);
    await PushService.registerBackgroundHandler();
  } catch (e, st) {
    if (kDebugMode) {
      debugPrint('Firebase init skipped (push disabled): $e\n$st');
    }
  }

  runApp(const ProviderScope(child: PulseHrApp()));
}

class PulseHrApp extends ConsumerStatefulWidget {
  const PulseHrApp({super.key});

  @override
  ConsumerState<PulseHrApp> createState() => _PulseHrAppState();
}

class _PulseHrAppState extends ConsumerState<PulseHrApp> with WidgetsBindingObserver {
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    Future.microtask(() async {
      await ref.read(localeProvider.notifier).bootstrap();
      await ref.read(authProvider.notifier).bootstrap();
      // Wire notification-tap → router after both the router and auth state are
      // available, so cold-start taps don't fire before the redirect logic runs.
      await PushService.wireTapHandlers(ref.read(routerProvider));
      // Clear iOS badge + any stale notifications on cold launch.
      PushService.clearBadge();
      FlutterNativeSplash.remove();
    });
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    super.dispose();
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    // Every time the user brings the app back to foreground, treat that as
    // "I've seen what was in the badge" and zero it out. The notifications
    // themselves stay readable in the in-app inbox.
    if (state == AppLifecycleState.resumed) {
      PushService.clearBadge();
    }
  }

  @override
  Widget build(BuildContext context) {
    final code = ref.watch(localeProvider);
    final router = ref.watch(routerProvider);
    final locale = Locale(code);
    return MaterialApp.router(
      title: 'PulseHR',
      debugShowCheckedModeBanner: false,
      theme: buildTheme(locale),
      locale: locale,
      supportedLocales: const [Locale('ar'), Locale('en')],
      localizationsDelegates: const [
        GlobalMaterialLocalizations.delegate,
        GlobalWidgetsLocalizations.delegate,
        GlobalCupertinoLocalizations.delegate,
      ],
      routerConfig: router,
    );
  }
}
