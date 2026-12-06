# Backup, Restore, And Maintenance

Blackwing backs itself up into `BLACKWING_DATA_PATH/backups/` once a day; the
household backup service copies that folder off-server. Derivatives
(thumbnails and previews) are not backed up: they are regenerated from the
originals after a restore.

## What Is Backed Up

```text
/data/volumes/blackwing/backups/
|-- db/blackwing.dump     pg_dump, custom format, replaced atomically each run
|-- originals/            mirror of images/originals/<owner>/<shard>/<id>.<ext>
`-- backup.json           summary of the last successful run
```

- **Database**: `pg_dump --format=custom --no-owner --no-privileges`, written to
  a temporary file and renamed over the previous dump only when it succeeds,
  so a failed run leaves the last good dump in place. The backend image
  carries the PostgreSQL 17 client.
- **Originals**: an incremental mirror. Originals never change once stored, so
  a file already mirrored with the same size is skipped; new files are copied
  (temporary file + rename) and files whose image was deleted are removed from
  the mirror.
- **Order**: mirror the originals, dump the database, then copy any original
  that arrived during the dump. Every image row in the dump therefore has its
  original in the mirror; the mirror may hold a few extra files (deleted after
  the dump), which the orphan sweep removes after a restore. Images that were
  still processing when the dump ran come back as `Failed` ("The uploaded file
  is missing"), because their upload lived in `staging/`; discard them and
  upload them again.
- **`backup.json`**: completion time, duration, dump size, number and size of
  originals, files copied and removed. The household backup service can check
  `completedAt` to alert on a stale backup.

The external service owns retention, encryption, and off-server transfer.
Blackwing keeps only the latest dump and the current mirror.

## Schedule

The backend runs the backup and then the orphan sweep every day at
`BLACKWING_BACKUP_TIME` (default `03:30`, `Europe/Madrid`). Disable the schedule
with `BLACKWING_BACKUP_ENABLED=false` (the commands below still work). A failed
run is logged at Error level (`Scheduled backup failed`) and tried again the
next day. A PostgreSQL advisory lock keeps one backup at a time, also between
the schedule and a manual command.

Configuration (`Blackwing:Maintenance`): `ScheduleEnabled`, `DailyAt`,
`OrphanGracePeriod` (default 1 hour), `PgDumpPath` (default `pg_dump`). The
backups folder is `Blackwing:Storage:BackupsPath` (`/data/backups` in the
container).

## Maintenance Commands

The backend executable takes maintenance commands. Run them in the running
backend container; they use its configuration and do not start a second web
server:

```bash
docker compose -p blackwing exec backend dotnet Blackwing.Api.dll maintenance backup
docker compose -p blackwing exec backend dotnet Blackwing.Api.dll maintenance sweep-orphans --dry-run
docker compose -p blackwing exec backend dotnet Blackwing.Api.dll maintenance sweep-orphans
docker compose -p blackwing exec backend dotnet Blackwing.Api.dll maintenance regenerate-derivatives
docker compose -p blackwing exec backend dotnet Blackwing.Api.dll maintenance regenerate-derivatives --all --parallelism 4
```

(In Portainer, open a console on the `backend` container and run
`dotnet Blackwing.Api.dll maintenance …`.) Exit code 0 is success, 1 a failure
(details in the output), 2 a malformed command.

| Command | What it does |
| --- | --- |
| `backup` | The daily backup, now. |
| `sweep-orphans [--dry-run]` | Deletes files under `images/` that no image row owns: originals and derivatives of deleted images, staged uploads that never became an image, interrupted temporary files. Files younger than the grace period (1 hour) are never touched, and files with names the store never writes are reported and left alone. Also reports pending and validated images whose original or derivatives are missing. `--dry-run` only lists. |
| `regenerate-derivatives [--all] [--parallelism N]` | Renders the thumbnail and preview of pending and validated images from their originals with the current settings. By default only images missing a derivative; `--all` re-renders everything (after changing derivative settings). `N` images at a time (default 2). Exit code 1 if an original is missing or cannot be decoded. |

## Restoring

Restoring is **destructive**: it replaces the live database and originals with
the backup's contents. `scripts/restore.sh` runs on the Linux host, as root.

1. Bring the backup folder onto the host (for example from the household backup
   service) and check `backup.json`.
2. Make sure the stack is running with the right images and that
   `deploy/compose/.env` (or exported variables) has the PostgreSQL settings.
3. Run:

   ```bash
   sudo ./scripts/restore.sh --backup /path/to/backups --confirm \
     [--data-path /data/volumes/blackwing] [--project blackwing] [--env-file deploy/compose/.env]
   ```

   The script stops the backend and frontend, restores the dump with
   `pg_restore --clean --if-exists --no-owner --no-privileges`, mirrors
   `originals/` into `images/originals` (rsync `--delete`), removes
   `images/derivatives` and `images/staging`, restores ownership to UID 5526,
   starts the stack, and runs `regenerate-derivatives` and `sweep-orphans`.
4. Verify: sign in, open the gallery, the queue, and a few images in the
   viewer, and download an original.

If the backups folder is the live one (`<data>/backups`), restore from a copy:
the next scheduled backup would otherwise overwrite it.

## Restore Rehearsal

Rehearse the restore against a disposable stack (another Compose project and
data path, or a scratch host) at least **quarterly**, and after any change to
the backup layout, the storage layout, or the PostgreSQL major version. Record
the date and outcome in the acceptance record.
