# Notes for future work

This file captures items that were intentionally left out of the
pre-launch hardening pass. They're real, just too risky / too large to
land alongside production-blocker fixes.

## Localization: migrate `l.isAr ? 'ar' : 'en'` to ARB / l10n

There are ~175 inline ternary expressions of the form
`l.isAr ? 'النص العربي' : 'English text'` scattered across screens. The
current `lib/core/l10n.dart` only covers the strings that were factored
out into named getters; everything else is inline.

Recommended path forward (do **not** attempt in a single PR — it's a
multi-day refactor):

1. Run `flutter gen-l10n` boilerplate; create `lib/l10n/app_en.arb` +
   `app_ar.arb` (the latter is the source of truth — most strings were
   written Arabic-first).
2. Sweep one feature folder at a time. Use the AST helper in
   `tools/extract_inline_strings.dart` (TODO: build) to pull each
   ternary into an ARB key, replacing the inline expression with
   `AppLocalizations.of(context)!.fooBar`.
3. Migrate the `L` class in `core/l10n.dart` last — keep it as a thin
   wrapper around the generated `AppLocalizations` so callers don't all
   churn at once.

Until then, new strings should continue using the existing inline
ternary pattern for consistency. Adding more keys to `core/l10n.dart`
just delays the eventual migration.

## Other deferred items

- **Certificate pinning** — see TODO comment in `core/api_client.dart`.
  Wait until the backend's TLS issuance cadence is documented.
- **Biometric / inactivity lock** — feature work, not a blocker. The
  v1 push hardening + secure-storage migration covers the credential
  side; biometric gating on app foreground is additional UX polish.
- **Offline attendance queue** — see the QR-scan handler. Currently a
  failed check-in surfaces an actionable retry. A real outbox
  (persist + replay) is several days of work and was rejected from
  the launch scope.
