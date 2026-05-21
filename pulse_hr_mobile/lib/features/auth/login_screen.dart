import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../core/l10n.dart';
import '../../core/tokens.dart';
import '../../shared/widgets/pulse_logo.dart';
import 'auth_provider.dart';

class LoginScreen extends ConsumerStatefulWidget {
  const LoginScreen({super.key});

  @override
  ConsumerState<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends ConsumerState<LoginScreen> {
  final _user = TextEditingController();
  final _pass = TextEditingController();
  bool _obscure = true;
  bool _busy = false;
  String? _error;

  @override
  void dispose() { _user.dispose(); _pass.dispose(); super.dispose(); }

  Future<void> _submit() async {
    setState(() { _busy = true; _error = null; });
    final ok = await ref.read(authProvider.notifier).login(_user.text.trim(), _pass.text);
    if (!mounted) return;
    setState(() => _busy = false);
    if (ok) {
      context.go('/home');
    } else {
      setState(() => _error = L(ref.read(localeProvider)).loginError);
    }
  }

  @override
  Widget build(BuildContext context) {
    final l = L(ref.watch(localeProvider));
    return Scaffold(
      backgroundColor: T.canvas,
      // Lets the column scroll above the soft keyboard instead of overflowing.
      resizeToAvoidBottomInset: true,
      body: SafeArea(
        child: SingleChildScrollView(
          // Make sure the layout still feels centered when the keyboard is hidden,
          // and scrollable when it's up.
          padding: EdgeInsets.symmetric(
            horizontal: 24,
            vertical: 24,
          ).copyWith(bottom: MediaQuery.of(context).viewInsets.bottom + 24),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              // Header — logo + lang toggle
              Row(
                mainAxisAlignment: MainAxisAlignment.spaceBetween,
                children: [
                  const PulseLogo(size: 44),
                  TextButton.icon(
                    onPressed: () => ref.read(localeProvider.notifier).toggle(),
                    icon: const Icon(Icons.language, size: 18),
                    label: Text(l.isAr ? 'EN' : 'العربية'),
                    style: TextButton.styleFrom(foregroundColor: T.ink700),
                  ),
                ],
              ),
              const SizedBox(height: 48),

              // Hero
              Text(l.appName, style: Theme.of(context).textTheme.headlineLarge?.copyWith(fontSize: 32, color: T.pulseBlue)),
              const SizedBox(height: 24),
              Text(l.loginTitle, style: Theme.of(context).textTheme.headlineMedium),
              const SizedBox(height: 6),
              Text(l.loginSubtitle, style: const TextStyle(color: T.ink500, fontSize: 14)),
              const SizedBox(height: 24),

              // Inputs
              TextField(
                controller: _user,
                textInputAction: TextInputAction.next,
                decoration: InputDecoration(
                  labelText: l.username,
                  prefixIcon: const Icon(Icons.person_outline),
                ),
              ),
              const SizedBox(height: 14),
              TextField(
                controller: _pass,
                obscureText: _obscure,
                textInputAction: TextInputAction.done,
                onSubmitted: (_) => _submit(),
                decoration: InputDecoration(
                  labelText: l.password,
                  prefixIcon: const Icon(Icons.lock_outline),
                  suffixIcon: IconButton(
                    icon: Icon(_obscure ? Icons.visibility_off : Icons.visibility, size: 20),
                    onPressed: () => setState(() => _obscure = !_obscure),
                  ),
                ),
              ),

              if (_error != null) ...[
                const SizedBox(height: 12),
                Container(
                  padding: const EdgeInsets.all(12),
                  decoration: BoxDecoration(
                    color: const Color(0xFF2A0A06),
                    borderRadius: BorderRadius.circular(14),
                  ),
                  child: Row(children: [
                    Container(
                      width: 22, height: 22,
                      decoration: const BoxDecoration(color: T.pulseOrange, shape: BoxShape.circle),
                      child: const Icon(Icons.close, size: 14, color: Colors.white),
                    ),
                    const SizedBox(width: 10),
                    Expanded(child: Text(_error!, style: const TextStyle(color: Color(0xFFFFE3DA), fontSize: 13.5))),
                  ]),
                ),
              ],

              const SizedBox(height: 20),
              ElevatedButton(
                onPressed: _busy ? null : _submit,
                child: _busy
                    ? const SizedBox(width: 22, height: 22, child: CircularProgressIndicator(color: Colors.white, strokeWidth: 2.4))
                    : Text(l.loginCta),
              ),
              const SizedBox(height: 80),
              const Center(child: Text('© PulseHR', style: TextStyle(color: T.ink400, fontSize: 12))),
            ],
          ),
        ),
      ),
    );
  }
}
