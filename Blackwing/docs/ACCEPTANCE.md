# Blackwing v1 Acceptance Record

Maps every requirement in `REQUIREMENTS.md` to the automated test or manual
check that covers it. Recorded 2026-12-06 at the end of Phase 6.

**Where the evidence lives**

| Key | Location | Runs in CI |
| --- | --- | --- |
| IT | `tests/backend/Blackwing.IntegrationTests/<File>` (Testcontainers PostgreSQL, real libvips) | Yes |
| UT | `tests/backend/Blackwing.UnitTests/<File>` | Yes |
| FE | `src/frontend/src/<path>.test.tsx` (Vitest + Testing Library) | Yes |
| E2E | `tests/frontend/e2e/<spec>` (Playwright against a running stack) | No: run before a release (see `operations/local-development.md`) |
| Smoke | `scripts/compose-smoke-test.sh` (built images, Compose) | Yes |
| Manual | A check done by hand, with its date | — |

**Status**: ✅ covered and passing · ⏳ pending (needs the production server) ·
⚠️ accepted deviation.

Last full run, 2026-12-06: backend unit and integration tests, frontend Vitest,
Compose smoke test, and all five Playwright specs passed against a local
Compose stack built from this commit. The `pg_dump` integration test is
skipped on Windows development machines and required in CI.

## 1. Product Shape

| Requirement | Evidence | Status |
| --- | --- | --- |
| Self-hosted web app, online-only, Compose deployment | Smoke; `operations/deployment.md` | ✅ (⏳ household server) |
| Desktop-first; narrow windows do not break | Manual: layouts reviewed per phase at narrow widths | ✅ |
| English UI on i18next | FE tests run against the English resources; `src/app/i18n` | ✅ |
| `Europe/Madrid`, `dd MMM yyyy`, Monday weeks | UT `AppTimeZoneTests`; IT `GalleryTests.Summary_counts_months_in_the_household_time_zone…`; UT `MaintenanceTests.The_daily_run_happens_at_the_local_time` | ✅ |
| Keyboard-first primary flows | See section 9 | ✅ |

## 2. Users And Privacy

| Requirement | Evidence | Status |
| --- | --- | --- |
| Fully isolated collections, admins included | IT `Security/EndpointSecurityTests.Another_account_cannot_reach_images_tags_or_stars_by_id` (walks every image/tag/launcher endpoint); IT `ImageDeliveryTests.Images_are_delivered_to_their_owner_only`; IT `TagPersistenceTests.Images_and_tags_of_different_owners_cannot_be_linked`; IT `ImagePersistenceTests.Owner_scope_hides_other_collections`; Smoke (other account gets 404) | ✅ |
| Roles User/Admin, no self-registration, seeded admin | IT `SessionTests.Seeded_administrator_can_sign_in…`; IT `AccountTests.Regular_users_cannot_manage_accounts`; E2E `foundation.spec.ts` | ✅ |
| Admin list/create/rename/reset/delete; no self or last-admin delete | IT `AccountTests` (create, rename and promote, own role/delete refused, demote and delete, reset password); FE `AccountsPage.test.tsx` | ✅ |
| Account with images or tags cannot be deleted | IT `AccountTests.Accounts_that_own_content_cannot_be_deleted`; IT `ImagePersistenceTests.Users_that_own_images_cannot_be_deleted`; IT `TagPersistenceTests.Users_that_own_tags_cannot_be_deleted`; FE shows `account.has_content` | ✅ (transfer deferred) |
| Change own password | IT `SessionTests.Users_change_their_own_password…`; FE `ProfilePage.test.tsx` | ✅ |
| Cookie session; expiry redirects to login | IT `SessionTests`; FE `app/api/client.test.ts` (401 announces expiry), `LoginPage.test.tsx` | ✅ |
| Every endpoint authenticated; antiforgery on writes | IT `EndpointSecurityTests.Every_api_endpoint_refuses_anonymous_requests`, `Every_state_changing_endpoint_requires_the_antiforgery_token` | ✅ |

## 3. Domain Concepts

| Requirement | Evidence | Status |
| --- | --- | --- |
| Image fields; format from content; SHA-256; sizes | IT `ImageUploadTests.An_upload_is_processed_into_the_queue_with_metadata_and_derivatives`; UT `ImageUploadRulesTests.Formats_are_recognised_by_content`; IT `LocalImageStoreTests.Staging_computes_size_and_sha256` | ✅ |
| Capture date from EXIF (offset, household time), not editable | UT `ImageProcessingTests` (capture date cases) | ✅ |
| Effective date = captured or uploaded | IT `ImagePersistenceTests.Effective_date_is_the_capture_date_or_else_the_upload_date`; IT `ImageUploadTests.Png_and_webp_are_accepted_and_images_without_exif_use_the_upload_time` | ✅ |
| Original stored byte-for-byte; derivatives with orientation | IT `ImageDeliveryTests.The_original_is_the_exact_upload…`; UT `ImageProcessingTests.Exif_orientation_is_applied…`; Smoke (rotated size) | ✅ |
| Lifecycle Processing → Pending → Validated; Failed; Rejected + purge; requeue | IT `QueueTests`; IT `ProcessingRecoveryTests`; IT `TagManagementTests.Deleting_a_tag_requeues_exactly_the_images_left_without_tags`; E2E `full-flow.spec.ts` | ✅ |
| Validated image deletable from the viewer, permanently | IT `GalleryTests.A_validated_image_can_be_deleted_for_good_and_its_tags_stay`; FE `GalleryPage.test.tsx` (delete) | ✅ |
| Tag categories, name rules, uniqueness case/accent-insensitive | UT `TagNamesTests`; IT `TagPersistenceTests.Names_are_unique_per_owner_and_category…`; IT `TagApiTests.Creating_a_tag_tidies_the_name_and_refuses_duplicates_per_category` | ✅ |
| Tag cover = most recent validated image; counts validated only | IT `TagManagementTests.Listing_groups_by_initial_sorts_and_shows_covers_and_counts` | ✅ |
| One star per tag per day, undo same day, never decays | IT `TagPersistenceTests.A_tag_gets_at_most_one_star_per_day…`; IT `TagManagementTests.A_tag_gets_at_most_one_star_per_day_and_only_today_can_be_undone` | ✅ |

## 4. Upload

| Requirement | Evidence | Status |
| --- | --- | --- |
| Dropzone and "Choose images" | FE `UploadPage.test.tsx`; E2E `full-flow.spec.ts` | ✅ |
| 200 files per batch, 50 MB, JPEG/PNG/WebP, clear refusal, pixel limit | FE `uploadManager.test.ts` (200 limit, refusals); IT `ImageUploadTests.Unsupported_formats…`, `Files_over_the_limit_are_rejected_while_streaming`; UT `ImageProcessingTests.Images_over_the_pixel_limit_fail_permanently` | ✅ |
| Limited concurrency, per-file status, retry, ETA | FE `uploadManager.test.ts` | ✅ |
| Global progress in the top bar; warn before leaving | FE `UploadPage.test.tsx`, `uploadManager.test.ts`; Manual (Phase 2) | ✅ |
| "Ready to tag" panel and Start tagging | FE `UploadPage.test.tsx`; E2E `full-flow.spec.ts` | ✅ |
| 200-file batch processes; failures visible and retryable | Manual (Phase 2 acceptance); IT `ImageUploadTests.Undecodable_images_fail_with_a_reason` | ✅ |

## 5. Processing Queue

| Requirement | Evidence | Status |
| --- | --- | --- |
| Arrival order; processing placeholders | IT `QueueTests.Queue_lists_images_in_arrival_order…`; IT `ImagePersistenceTests.Queue_sequence_follows_arrival_order…` | ✅ |
| Progress, strip with ✓/✕, skip with Alt+arrows | FE `QueuePage.test.tsx` (skip, marks) | ✅ |
| Metadata panel (no capture date text) | FE `QueuePage.test.tsx` | ✅ |
| Tag inputs with prefix/accent-insensitive suggestions, recent first, inline create | IT `TagApiTests.Search_matches_name_and_word_prefixes…`; FE `QueuePage.test.tsx` (recent first, create inline); E2E `full-flow.spec.ts` | ✅ |
| Pinned tags (Alt+P), copy from previous (Ctrl+D) | FE `QueuePage.test.tsx` | ✅ |
| Validate (Ctrl+Enter) needs a tag; blocked state | IT `QueueTests.Validating_needs_own_tags…`; FE `QueuePage.test.tsx`; E2E `full-flow.spec.ts` (keyboard) | ✅ |
| Reject (Ctrl+Del) with 8 s undo (Ctrl+Z); purge after 30 s | IT `QueueTests.Rejected_images_leave_the_queue_and_can_be_restored…`, `The_purge_deletes_rejected_images_and_their_files…`; FE `QueuePage.test.tsx` | ✅ |
| Possible duplicate: flag, Compare, Discard | IT `QueueTests.Same_bytes_are_flagged_as_duplicates…`; IT `ImageUploadTests.Identical_files_are_both_accepted`; FE `QueuePage.test.tsx` | ✅ |
| Launcher pending and duplicate counts | FE `LauncherPage.test.tsx`; IT `EndpointSecurityTests` (launcher scoped) | ✅ |

## 6. Gallery

| Requirement | Evidence | Status |
| --- | --- | --- |
| Validated only, grouped by month with counts; Newest/Oldest | IT `GalleryTests.Filter_combines_tags…`, `Summary_counts_months…`; FE `GalleryPage.test.tsx` | ✅ |
| AND filters across/within categories; count; Clear filters | IT `GalleryTests.Filter_combines_tags_with_and…`; FE `GalleryPage.test.tsx` | ✅ |
| Facets only offer still-matching tags with co-occurrence and stars | IT `GalleryTests.Facets_offer_only_tags_that_still_match…`; FE `GalleryPage.test.tsx` | ✅ |
| Filters in the URL | FE `GalleryPage.test.tsx`; E2E `full-flow.spec.ts` (`?image=`) | ✅ |
| Infinite scroll over a stable keyset | IT `GalleryTests.Filter_combines_tags…` (cursor pages) | ✅ |
| Focus moves with arrows; Enter opens the viewer | FE `GalleryPage.test.tsx`; E2E `full-flow.spec.ts` | ✅ |
| 50k images / 2k tags, first page < 500 ms | Manual `operations/gallery-performance.md` (Phase 5 and Phase 6 runs: first page ≤ 44 ms with three tags) | ✅ (⏳ target server) |

## 7. Viewer

| Requirement | Evidence | Status |
| --- | --- | --- |
| Overlay keeps filter and sort; position "n / N"; ←/→; Esc back | IT `GalleryTests.Position_gives_the_rank_and_neighbours…`; FE `GalleryPage.test.tsx`; E2E `full-flow.spec.ts` | ✅ |
| Chips: click filters, Ctrl+click adds, star toggle (S) | FE `GalleryPage.test.tsx` (chips, star) | ✅ |
| Download original with its name (D) | IT `ImageDeliveryTests.The_original_is_the_exact_upload_with_its_file_name…` | ✅ |
| Delete with confirmation, then next image | FE `GalleryPage.test.tsx`; IT `GalleryTests.A_validated_image_can_be_deleted…` | ✅ |
| Staged tag editing (E, Ctrl+Enter, Esc), at least one tag | IT `GalleryTests.Viewer_replaces_the_tags…keeping_at_least_one`; FE `GalleryPage.test.tsx` | ✅ |

## 8. Tags

| Requirement | Evidence | Status |
| --- | --- | --- |
| Category tabs, search, A–Z / Most starred, letter bar | IT `TagManagementTests.Listing_groups_by_initial…`; FE `TagsPage.test.tsx` | ✅ |
| Rename with uniqueness and "merge instead" | IT `TagManagementTests.Rename_keeps_names_unique…`; FE `TagsPage.test.tsx` | ✅ |
| Merge keeps links once and combines star days | IT `TagManagementTests.Merging_preserves_every_link_once_and_combines_star_days` | ✅ |
| Delete previews stay/requeue and requeues exactly the untagged images | IT `TagManagementTests.Deleting_a_tag_requeues_exactly_the_images_left_without_tags`; FE `TagsPage.test.tsx`; E2E `full-flow.spec.ts` | ✅ |
| New tag; card opens the filtered gallery | IT `TagApiTests`; FE `TagsPage.test.tsx` | ✅ |

## 9. Keyboard Shortcuts

| Context | Evidence | Status |
| --- | --- | --- |
| Gallery P/L/T, arrows, Enter | FE `GalleryPage.test.tsx`; E2E `full-flow.spec.ts` (Enter) | ✅ |
| Tag inputs ↑↓ Enter Esc, Backspace | FE `QueuePage.test.tsx`; E2E `full-flow.spec.ts` (Enter adds) | ✅ |
| Queue Tab, Ctrl+Enter, Ctrl+Del, Ctrl+Z, Ctrl+D, Alt+P, Alt+←/→ | FE `QueuePage.test.tsx`; E2E `full-flow.spec.ts` (Ctrl+Enter) | ✅ |
| Viewer ←/→, E, D, S, Esc; edit Ctrl+Enter/Esc | FE `GalleryPage.test.tsx`; E2E `full-flow.spec.ts` (→, Esc), `accessibility.spec.ts` (E, Esc) | ✅ |

## 10. Launcher

| Requirement | Evidence | Status |
| --- | --- | --- |
| Greeting, totals, queue badge, tiles with counts | FE `LauncherPage.test.tsx`; IT `EndpointSecurityTests` (launcher scoped) | ✅ |
| Top bar profile, sign out, admin link | FE `AppShell.test.tsx` | ✅ |

## 11. Non-Functional Requirements

| Requirement | Evidence | Status |
| --- | --- | --- |
| Scale and first page < 500 ms | See section 6 | ✅ (⏳ target server) |
| Authenticated, owner-only, cacheable delivery (immutable, ETag, ranges) | IT `ImageDeliveryTests` | ✅ |
| Backups: database dump plus originals; derivatives regenerated | IT `Maintenance/MaintenanceTests` (incremental mirror, atomic dump, single run, `pg_dump` format, orphan sweep, regeneration); UT `MaintenanceTests` (mirror, schedule, commands); Smoke (backup, regeneration, sweep in the container); Manual 2026-12-06: dump of the local stack restored with `pg_restore` into a new database, identical row counts and migration | ✅ |
| Restore procedure | `scripts/restore.sh`, `operations/backup-and-restore.md` | ⏳ rehearse on the household server after deployment |
| Structured logs, health checks, trace id in errors | IT `PlatformTests`; Smoke (readiness) | ✅ |
| Accessibility: labels, focus, names for icon buttons and stars | E2E `accessibility.spec.ts`: axe-core WCAG 2.1 A/AA on login, launcher, upload, queue (with suggestions), gallery, viewer, viewer editing, tags, tag delete dialog, profile, accounts, new account dialog: no violations; FE component tests query by role and name | ✅ |
| Colour contrast (WCAG AA 4.5:1) | axe reports the Armali palette's filled buttons (white on aqua-500, 2.9:1; on terracotta-500, 4.1:1), secondary text on dialogs and sunk panels (4.2:1), and muted text used for counts (2.9:1) | ⚠️ accepted for v1 (palette kept; rule excluded from the axe run) |
| Security review | `operations/security-review.md` (two fixes: per-client sign-in limit behind the proxy, security headers) | ✅ |

## 12. Out Of Scope

Bulk download, manual cover, editable capture date, near-duplicates,
HEIC/RAW/video, sharing, albums, automatic tagging, mobile layouts, public
links, and transferring a collection on account deletion: none implemented,
all recorded as deferred in the roadmap decision log.

## Open Before Closing Phase 6

1. Deploy the production Compose stack on the household server
   (`operations/deployment.md`), including the `backups/` directory and the
   household backup service pointing at it.
2. Run a first backup there and a restore rehearsal with `scripts/restore.sh`
   on a disposable project; record the date here.
3. Optionally repeat the gallery performance check on the server.
