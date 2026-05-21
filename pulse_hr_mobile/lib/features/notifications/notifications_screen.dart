import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../core/l10n.dart';
import '../../core/tokens.dart';
import '../auth/auth_provider.dart';
import 'notifications_repository.dart';

/// All-notifications list page. Opened from the bell icon in the home header.
///
/// On first build the page auto-calls /notifications/read-all so every item
/// the user actually sees is considered "seen" — matches the iOS / Android
/// system inbox convention. The list itself still shows the read/unread
/// styling for the moment so the user can tell which ones are new.
final allNotificationsProvider = FutureProvider<List<Map<String, dynamic>>>((ref) {
  ref.watch(sessionProvider);
  return ref.watch(notificationsRepoProvider).list();
});

class NotificationsScreen extends ConsumerStatefulWidget {
  const NotificationsScreen({super.key});

  @override
  ConsumerState<NotificationsScreen> createState() => _NotificationsScreenState();
}

class _NotificationsScreenState extends ConsumerState<NotificationsScreen> {
  bool _markedAllRead = false;

  @override
  void initState() {
    super.initState();
    // Mark everything read once on entry. Failures are silent — the worst
    // case is the badge stays non-zero, and the next pull-to-refresh fixes
    // it. We do this in a microtask so the first frame still renders the
    // unread styling, giving the user a brief visual cue of what's new.
    Future.microtask(() async {
      if (_markedAllRead || !mounted) return;
      _markedAllRead = true;
      try {
        await ref.read(notificationsRepoProvider).markAllRead();
      } catch (_) {/* swallowed */}
    });
  }

  @override
  Widget build(BuildContext context) {
    final l = L(ref.watch(localeProvider));
    final notifs = ref.watch(allNotificationsProvider);
    return Scaffold(
      backgroundColor: T.canvas,
      appBar: AppBar(
        backgroundColor: Colors.white,
        elevation: 0,
        scrolledUnderElevation: 0.5,
        leading: IconButton(
          icon: Icon(l.isAr ? Icons.arrow_forward : Icons.arrow_back, color: T.ink900),
          onPressed: () => context.pop(),
        ),
        title: Text(
          l.notifications,
          style: const TextStyle(color: T.ink900, fontWeight: FontWeight.w700),
        ),
      ),
      body: RefreshIndicator(
        onRefresh: () async {
          ref.invalidate(allNotificationsProvider);
          try {
            await ref.read(allNotificationsProvider.future);
          } catch (_) {/* ignore */}
        },
        child: notifs.when(
          data: (rows) {
            if (rows.isEmpty) {
              return ListView(
                physics: const AlwaysScrollableScrollPhysics(),
                children: [
                  const SizedBox(height: 120),
                  const Icon(Icons.notifications_off_outlined, size: 48, color: T.ink400),
                  const SizedBox(height: 12),
                  Center(
                    child: Text(
                      l.noNotifications,
                      style: const TextStyle(color: T.ink500, fontSize: 14),
                    ),
                  ),
                ],
              );
            }
            return ListView.separated(
              physics: const AlwaysScrollableScrollPhysics(),
              padding: EdgeInsets.zero,
              itemCount: rows.length,
              separatorBuilder: (_, __) => const Divider(height: 1, color: T.ink100),
              itemBuilder: (_, i) => _NotificationTile(notif: rows[i], l: l, ref: ref),
            );
          },
          loading: () => const Center(child: CircularProgressIndicator()),
          error: (e, _) => ListView(
            physics: const AlwaysScrollableScrollPhysics(),
            children: [
              const SizedBox(height: 120),
              Center(
                child: Text(
                  l.isAr ? 'تعذّر تحميل الإشعارات' : "Couldn't load notifications",
                  style: const TextStyle(color: T.ink500),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _NotificationTile extends StatelessWidget {
  final Map<String, dynamic> notif;
  final L l;
  final WidgetRef ref;
  const _NotificationTile({required this.notif, required this.l, required this.ref});

  @override
  Widget build(BuildContext context) {
    final isRead = notif['isRead'] == true;
    final title = (l.isAr ? notif['titleAr'] : notif['titleEn']) as String? ?? '';
    final body = (l.isAr ? notif['bodyAr'] : notif['bodyEn']) as String? ?? '';
    final createdAt = notif['createdAt'] as String?;
    final url = notif['url'] as String?;
    return InkWell(
      onTap: () async {
        if (!isRead) {
          try {
            await ref.read(notificationsRepoProvider).markRead(notif['id'] as String);
            ref.invalidate(allNotificationsProvider);
          } catch (_) {/* ignore */}
        }
        if (url != null && url.isNotEmpty && url.startsWith('/') && context.mounted) {
          context.go(url);
        }
      },
      child: Container(
        color: isRead ? Colors.white : T.pulseBlue.withValues(alpha: 0.04),
        padding: const EdgeInsetsDirectional.fromSTEB(16, 14, 16, 14),
        child: Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Container(
              width: 8, height: 8,
              margin: const EdgeInsetsDirectional.only(top: 7, end: 12),
              decoration: BoxDecoration(
                color: isRead ? Colors.transparent : T.pulseOrange,
                shape: BoxShape.circle,
              ),
            ),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  if (title.isNotEmpty)
                    Text(
                      title,
                      style: TextStyle(
                        fontWeight: isRead ? FontWeight.w500 : FontWeight.w700,
                        color: T.ink900,
                        fontSize: 15,
                      ),
                    ),
                  if (body.isNotEmpty) ...[
                    const SizedBox(height: 3),
                    Text(body, style: const TextStyle(color: T.ink700, fontSize: 13)),
                  ],
                  if (createdAt != null) ...[
                    const SizedBox(height: 6),
                    Text(_relative(createdAt, l), style: const TextStyle(color: T.ink500, fontSize: 11)),
                  ],
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }

  static String _relative(String iso, L l) {
    try {
      final t = DateTime.parse(iso).toLocal();
      final diff = DateTime.now().difference(t);
      if (diff.inMinutes < 1) return l.justNow;
      if (diff.inMinutes < 60) return l.minutesAgo(diff.inMinutes);
      if (diff.inHours < 24) return l.hoursAgo(diff.inHours);
      return l.daysAgo(diff.inDays);
    } catch (_) {
      return '';
    }
  }
}
