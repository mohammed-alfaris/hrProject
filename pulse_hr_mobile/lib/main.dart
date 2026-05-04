import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:flutter_native_splash/flutter_native_splash.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/date_symbol_data_local.dart';

import 'core/router.dart';
import 'core/theme.dart';
import 'features/auth/auth_provider.dart';

void main() async {
  final binding = WidgetsFlutterBinding.ensureInitialized();
  FlutterNativeSplash.preserve(widgetsBinding: binding);
  await initializeDateFormatting('ar');
  await initializeDateFormatting('en');
  runApp(const ProviderScope(child: PulseHrApp()));
}

class PulseHrApp extends ConsumerStatefulWidget {
  const PulseHrApp({super.key});

  @override
  ConsumerState<PulseHrApp> createState() => _PulseHrAppState();
}

class _PulseHrAppState extends ConsumerState<PulseHrApp> {
  @override
  void initState() {
    super.initState();
    Future.microtask(() async {
      await ref.read(localeProvider.notifier).bootstrap();
      await ref.read(authProvider.notifier).bootstrap();
      FlutterNativeSplash.remove();
    });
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
