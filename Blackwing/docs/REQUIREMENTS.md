# Blackwing Requirements

Blackwing is a private, self-hosted web application to upload, tag, browse, and
download images. This document is the functional source of truth for v1. The
screen designs live in the claude.ai design artifact "Blackwing" (canvas of nine
boards: Launcher, Gallery, Viewer, Viewer editing, Upload, Queue, Queue blocked,
Tags, Tag delete) and are summarized here so that implementation does not depend
on the artifact.

## 1. Product Shape

- Internally hosted web application on the household server, online-only.
- Desktop and large displays are primary. Layouts should not break on narrow
  windows, but mobile is not a v1 target.
- UI language is English, built on i18next from the start so Spanish can follow.
- Locale conventions: `Europe/Madrid` time zone, `dd MMM yyyy` dates,
  Monday-first weeks.
- Keyboard-first interaction is a core requirement, not polish: every primary
  flow (queue tagging, gallery filtering, viewer navigation) has the shortcuts
  listed in section 9.

## 2. Users And Privacy

- Several users, each with a **fully isolated collection**: images, tags, stars,
  and queue belong to exactly one owner and are never visible to anyone else,
  administrators included.
- Roles: `User` and `Admin`. There is no self-registration.
- An initial administrator is created from deployment configuration.
- Administrators manage accounts: list, create (username + initial password),
  rename, reset password, and delete. An admin cannot delete themselves or the
  last remaining admin. An account that still owns images or tags cannot be
  deleted (in v1 its owner must empty the collection first; transferring it to
  another account is deferred).
- Every user can change their own password.
- Authentication uses a cookie session; an expired session redirects to login.

## 3. Domain Concepts

### 3.1 Image

| Field | Notes |
| --- | --- |
| Id | Server-generated. |
| Owner | The uploading user. |
| Original file name | As uploaded, shown in the viewer and used for downloads. |
| Content type / format | JPEG, PNG, or WebP, detected from file content (not extension). |
| Size in bytes, width, height | Extracted during processing. |
| SHA-256 | Of the original bytes; used for duplicate detection. |
| Captured at | From EXIF `DateTimeOriginal` (fallback `DateTimeDigitized`/`DateTime`) when present; otherwise empty. Not editable in v1. |
| Uploaded at | Server time when the upload completed. |
| Effective date | `Captured at` if present, else `Uploaded at`. Drives gallery ordering and month grouping. |
| Status | See 3.2. |
| Validated at | When it last entered the gallery. |

The original file is stored **byte-for-byte unchanged**. Display uses generated
derivatives (thumbnail and preview) with EXIF orientation applied.

### 3.2 Image Lifecycle

```text
upload ──► Processing ──► Pending (queue) ──► Validated (gallery)
                │               │  ▲                 │
                ▼               │  └─ tag deleted ───┘ (no tags left)
             Failed             ▼
                            Rejected ──(grace period)──► permanently deleted
```

- **Processing**: file received; derivatives and metadata being generated.
- **Failed**: processing failed (corrupt or unsupported file). Shown in the
  queue/upload views with the reason; the only action is to discard it.
- **Pending**: waiting in the processing queue.
- **Validated**: in the gallery. Must always have at least one tag.
- **Rejected**: hidden immediately; can be restored with Undo during a short
  grace period (the UI shows 8 seconds; the server purges after a slightly longer
  window so an Undo in flight never races the purge). After that the row and all
  files are deleted permanently.
- A validated image can be **deleted from the viewer**, after a confirmation
  dialog. Deletion is permanent.

### 3.3 Tag

- Belongs to one owner and exactly one of three fixed categories: **People**,
  **Places**, **Topics**. Categories are not configurable.
- Name: 1–64 characters, trimmed, with repeated internal spaces collapsed to
  one. Unique per owner and category, compared
  case- and accent-insensitively ("Álvaro" equals "alvaro"). The original
  spelling is displayed.
- A tag may exist with no images ("No images yet").
- **Cover**: automatically the most recent (by effective date) validated image
  carrying the tag. Manual cover selection is deferred.
- Image count shown on cards and suggestions counts **validated** images only.

### 3.4 Stars

- A user can give a tag **at most one star per calendar day** (`Europe/Madrid`).
- Clicking again on the same day undoes that day's star.
- A tag's star total is the number of days it has been starred. Stars never
  decay.
- Stars rank tags ("Most starred" sort) and break ties in autocomplete
  suggestions.
- Stars are given from the viewer tag chips and the tag cards.

## 4. Upload

- Drag-and-drop area plus a "Choose images" button.
- Up to **200 files per batch**, **50 MB per file**, formats **JPEG, PNG,
  WebP** (validated by content on the server; HEIC and others are rejected with
  a clear message). Very large pixel counts are rejected as a safety limit.
- Files upload individually with limited concurrency; per-file status:
  Waiting, Uploading (percentage), Upload failed (with Retry), In the queue.
- Batch summary: uploaded / failed / waiting counts and an estimated time left.
- **Global progress** is shown in the top bar on every screen; the user may
  navigate within the app while uploading. Closing or reloading the tab loses
  files not yet sent (the browser warns first); files already received stay in
  the queue.
- A "Ready to tag" panel shows the queue size (this batch + earlier) and a
  "Start tagging" action. Images join the end of the queue as they finish
  processing.

## 5. Processing Queue

The queue is where every new image is tagged, then validated into the gallery or
rejected.

- Order: arrival order (first uploaded, first shown). Images still in
  `Processing` appear as placeholders and become workable when ready.
- Header: progress "N of M done" for the current session and the global upload
  indicator.
- Main area: the current image (large preview) and a strip of upcoming images
  with marks for already validated (✓) and rejected (✕) ones.
- **Skip** without deciding (Alt+← / Alt+→): moves within the queue; the skipped
  image stays pending.
- Side panel, per image: file name, captured date (or "No capture date in the
  file · ordered by upload time"), dimensions, size.
- **Tag inputs**, one per category (People, Places, Topics), with chips and
  autocomplete:
  - Suggestions match by prefix, case/accent-insensitive; tags used on recent
    images in this session rank first ("used 2 images ago"), then by stars and
    image count.
  - "Create “x” in <Category>" when no exact match exists.
  - A tag created this way is only staged: it shows as a "new" chip and is
    created when the image is validated (or the viewer edit saved), so a typo
    removed before then never becomes a tag. Choosing an option keeps the focus
    in the input.
- **Pinned tag**: Alt+P pins the last added tag; pinned tags are added
  automatically to every next image until unpinned. Shown as a notice and marked
  "pinned" on the chip. Session-scoped (kept in the browser).
- **Copy from previous** (Ctrl+D): applies the tag set of the last validated
  image.
- **Validate and next** (Ctrl+Enter): requires at least one tag in any category.
  With no tags the button is disabled and Ctrl+Enter shows the explanation and
  returns the cursor to People.
- **Reject** (Ctrl+Del): no tags required; a toast offers Undo (Ctrl+Z) for 8 s.
- **Possible duplicate**: when another image of the same owner (pending or
  validated) has the same SHA-256, the panel shows "Same file as an image already
  in your gallery, validated on <date>" (or "…in your queue") with:
  - **Compare**: side-by-side view of both images and their metadata.
  - **Discard duplicate**: rejects this image (same undo behavior).
  Duplicates are flagged, never blocked at upload.
- The launcher shows the number of pending images and of possible duplicates.

## 6. Gallery

- Shows **validated images only**, as a thumbnail grid grouped by month of
  effective date, each group with its image count.
- Sort: Newest (default) or Oldest by effective date.
- **Filters**: one tag input per category; all selected tags combine with
  **AND** across and within categories. The result count ("1,284 images match
  all filters") and "Clear filters" are shown.
- Filter autocomplete only offers tags that **still match** together with the
  current filters, with their co-occurring image count and star total.
- Filters are part of the URL (shareable, back/forward safe).
- Infinite scroll over a stable, paginated result.
- Focused thumbnail is highlighted; arrows move focus; Enter opens the viewer.

## 7. Viewer

- Dark full-screen view of the preview image, opened from the gallery (or a tag
  card), keeping the current filter and sort.
- Header: position within the filtered set ("4 / 1,284"), active filter summary,
  **Edit tags** (E), **Download original** (D), **Delete** (with confirmation),
  Close (Esc, back to the gallery at the same position).
- Previous / next within the filter (← / →), with neighbors preloaded.
- Zoom: the mouse wheel zooms towards the cursor; once the image is larger than
  its frame it is moved by dragging. Double click (or `0`) fits it back; `+` / `−`
  zoom from the keyboard. The first zoom loads the original on top of the preview
  for full detail. Every image opens fitted.
- Tag panel grouped by category; each chip:
  - Click → gallery filtered by only that tag.
  - Ctrl+click → add the tag to the current filter.
  - Star button with the star total; filled when starred today (click again to
    undo). `S` stars the focused tag.
- Metadata line: captured date/time, original file name, size.
- **Download original** returns the exact original bytes with the original file
  name.

### 7.1 Editing Tags In The Viewer

- Three category inputs with chips, autocomplete, and inline creation, as in the
  queue.
- Changes are staged: removed tags show a Restore action; a summary line says
  what will change. Nothing is saved until **Save tags** (Ctrl+Enter); **Cancel**
  (Esc) discards. Arrow navigation is paused while editing.
- At least one tag must remain; saving with none is blocked.

## 8. Tags

- Entry points: launcher tiles People, Places, Topics (each opens the Tags view
  on its category), with tag counts.
- Category tabs with counts, a search box ("Find a person…"), sort **A–Z** or
  **Most starred**, an A–Z letter bar (letters without tags are disabled) and
  sections per initial letter with counts.
- Card: cover (or "No images yet"), name, image count, star button, and a menu:
  - **Rename**: same uniqueness rules; renaming onto an existing name is
    rejected with a suggestion to merge.
  - **Merge into another <category>…**: moves all its images to the chosen tag of
    the same category (an image carrying both ends up with the target once); star
    days are combined (one per day); the source tag is deleted.
  - **Delete…**: confirmation dialog shows how many images keep other tags and
    stay in the gallery, and how many have no other tag and **go back to the
    queue** (with a thumbnail preview), plus a "Merge instead…" shortcut. The tag
    and its stars are removed permanently.
- **New <category>** creates an empty tag.
- Clicking a card opens the gallery filtered by that tag.

## 9. Keyboard Shortcuts

| Context | Keys | Action |
| --- | --- | --- |
| Gallery | P / L / T | Focus People / Places / Topics filter |
| Gallery | Arrows, Enter | Move between thumbnails, open viewer |
| Tag inputs | ↑ ↓, Enter, Esc | Choose suggestion, add, close |
| Tag inputs | Backspace on empty | Remove the last chip |
| Queue | Tab | Next category input |
| Queue | Ctrl+Enter / Ctrl+Del | Validate and next / Reject |
| Queue | Ctrl+Z | Undo last reject |
| Queue | Ctrl+D | Copy tags from previous |
| Queue | Alt+P | Pin / unpin last tag |
| Queue | Alt+← / Alt+→ | Skip without deciding |
| Viewer | ← / → | Previous / next in filter |
| Viewer | E, D, S, Esc | Edit tags, download, star focused tag, close |
| Viewer | + / − / 0 | Zoom in / out / fit |
| Viewer edit | Ctrl+Enter / Esc | Save / cancel |

## 10. Launcher

- Greeting, total validated images, "all private to you".
- Badge with the number of images waiting in the queue.
- Tiles: Gallery (image count), People / Places / Topics (tag counts), Upload
  (accepted formats), Processing queue (pending count and possible duplicates).
- Top bar: profile, sign out; admins also reach account management.

## 11. Non-Functional Requirements

- Scale target: at least 50,000 images and 2,000 tags per user with responsive
  gallery filtering (first page < 500 ms on the target server).
- Image delivery: authenticated, owner-only, cacheable by the browser
  (immutable derivatives, ETag, range requests for originals).
- Backups: database dump plus the originals; derivatives are regenerable and not
  backed up.
- Observability: structured logs, health checks, trace id in error responses.
- Accessibility: labelled controls, visible focus, screen-reader names for icon
  buttons and star toggles (as in the design's aria labels).

## 12. Out Of Scope For v1

Bulk download (ZIP of a filter), manual cover selection, editable capture date,
perceptual (near-duplicate) detection, HEIC/RAW/video, sharing between users,
albums, face recognition or any automatic tagging, mobile-specific layouts,
public links.
