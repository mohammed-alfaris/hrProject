import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../core/l10n.dart';
import '../../core/tokens.dart';
import '../../shared/widgets/error_view.dart';
import '../auth/auth_provider.dart';
import '../home/home_screen.dart';

class ProfileScreen extends ConsumerWidget {
  const ProfileScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l = L(ref.watch(localeProvider));
    final me = ref.watch(homeMeProvider);
    return Padding(
      padding: const EdgeInsets.fromLTRB(20, 16, 20, 0),
      child: me.when(
        data: (u) {
          return Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Expanded(
                child: ListView(
                  padding: EdgeInsets.zero,
                  children: [
                    Text(l.profileTitle, style: Theme.of(context).textTheme.headlineMedium),
                    const SizedBox(height: 14),

                    // Identity card
                    Container(
                      padding: const EdgeInsets.all(20),
                      decoration: BoxDecoration(color: T.paper, borderRadius: BorderRadius.circular(T.rCard), boxShadow: T.sh1, border: Border.all(color: T.ink100)),
                      child: Column(children: [
                        CircleAvatar(
                          radius: 36,
                          backgroundColor: T.pulseBlue,
                          child: Text((l.isAr ? u['firstNameAr'] : u['firstNameEn'])?.toString().substring(0, 1) ?? 'U',
                              style: const TextStyle(color: Colors.white, fontSize: 28, fontWeight: FontWeight.w800)),
                        ),
                        const SizedBox(height: 10),
                        Text(u['displayName'] ?? '', style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 18, color: T.ink900)),
                        const SizedBox(height: 2),
                        Text((u['jobTitle']?['name'] ?? '') as String, style: const TextStyle(color: T.ink500)),
                      ]),
                    ),
                    const SizedBox(height: 14),

                    _InfoCard(rows: [
                      (l.employeeCode, u['employeeCode']?.toString() ?? '—'),
                      (l.nationalId, u['nationalId']?.toString() ?? '—'),
                      (l.hireDate, u['hireDate']?.toString() ?? '—'),
                      (l.department, (u['department']?['name'] ?? '—') as String),
                      (l.jobTitle, (u['jobTitle']?['name'] ?? '—') as String),
                      (l.branch, (u['branch']?['name'] ?? '—') as String),
                    ]),
                    const SizedBox(height: 14),

                    // Language toggle
                    Container(
                      padding: const EdgeInsets.all(14),
                      decoration: BoxDecoration(color: T.paper, borderRadius: BorderRadius.circular(T.rCard), boxShadow: T.sh1, border: Border.all(color: T.ink100)),
                      child: Row(children: [
                        const Icon(Icons.language, color: T.pulseBlue),
                        const SizedBox(width: 10),
                        Expanded(child: Text(l.language, style: const TextStyle(fontWeight: FontWeight.w600, color: T.ink900))),
                        ElevatedButton(
                          onPressed: () => ref.read(localeProvider.notifier).toggle(),
                          style: ElevatedButton.styleFrom(
                            backgroundColor: T.pulseBlue50,
                            foregroundColor: T.pulseBlue,
                            minimumSize: const Size(96, 36),
                            elevation: 0,
                          ),
                          child: Text(l.isAr ? 'EN' : 'العربية'),
                        ),
                      ]),
                    ),
                  ],
                ),
              ),
              // App version — small grey label above the logout button.
              const Padding(
                padding: EdgeInsets.only(bottom: 8),
                child: Center(
                  child: Text(
                    'v1.17',
                    style: TextStyle(color: T.ink400, fontSize: 12, fontWeight: FontWeight.w500),
                  ),
                ),
              ),
              // Logout — pinned flush against the bottom nav (no margin)
              ElevatedButton.icon(
                onPressed: () async {
                  await ref.read(authProvider.notifier).logout();
                  if (context.mounted) context.go('/login');
                },
                icon: const Icon(Icons.logout),
                label: Text(l.logout),
                style: ElevatedButton.styleFrom(
                  backgroundColor: T.stRedBg,
                  foregroundColor: T.stRedFg,
                  elevation: 0,
                  minimumSize: const Size.fromHeight(48),
                ),
              ),
            ],
          );
        },
        loading: () => const Center(child: CircularProgressIndicator()),
        error: (e, _) => ErrorView(
          error: e,
          onRetry: () => ref.invalidate(homeMeProvider),
        ),
      ),
    );
  }
}

class _InfoCard extends StatelessWidget {
  final List<(String, String)> rows;
  const _InfoCard({required this.rows});

  @override
  Widget build(BuildContext context) {
    return Container(
      decoration: BoxDecoration(color: T.paper, borderRadius: BorderRadius.circular(T.rCard), boxShadow: T.sh1, border: Border.all(color: T.ink100)),
      child: Column(
        children: [
          for (var i = 0; i < rows.length; i++) ...[
            Padding(
              padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 12),
              child: Row(children: [
                Expanded(child: Text(rows[i].$1, style: const TextStyle(color: T.ink500))),
                Text(rows[i].$2, style: const TextStyle(color: T.ink900, fontWeight: FontWeight.w600)),
              ]),
            ),
            if (i < rows.length - 1) const Divider(height: 1, color: T.ink100),
          ],
        ],
      ),
    );
  }
}
