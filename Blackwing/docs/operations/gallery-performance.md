# Gallery Performance Check

REQUIREMENTS asks for gallery filtering to show the first page in under 500 ms
on the target server with 50,000 images. There is no performance test in CI:
the check is a seeded collection on the development database plus timings of
the gallery statements, repeated when the gallery queries change.

## Seed A Collection

The seed runs against the infra PostgreSQL (`./scripts/infra-up.ps1`) and adds a
synthetic collection to an **existing** account (create a dedicated one; it
needs no images of its own). Files are not created, so thumbnails do not load:
the seed only exercises the database.

```powershell
./scripts/seed-gallery.ps1 -UserName gallery-benchmark            # 50,000 images, 2,000 tags
./scripts/seed-gallery.ps1 -UserName gallery-benchmark -Images 10000 -Tags 500
```

- Tags: 40 % People, 20 % Places, 40 % Topics, named `Seed person 0001` and so
  on; images are named `seed-N.jpg`, validated, with capture dates spread
  uniformly from 2010 to today.
- Every image gets 1–2 people, 0–2 places and 0–2 topics, picked with a skew
  (`power(random, 3)`) so a few tags are very common, as in a real collection.
  About a fifth of the tags get star days. The script ends with `ANALYZE` and
  prints counts.

## Measure

```powershell
./scripts/seed-gallery.ps1 -UserName gallery-benchmark -Benchmark
```

Runs the statements the API sends (`scripts/sql/gallery-benchmark-statements.sql`,
kept in step with `GalleryService`) with `\timing on`, four times: no filter,
then the most used person, + the most used place, + the most used topic. Each
run times the first page, the month groups, a facet search, and the viewer
position of an image deep in the collection. Prefix a statement with
`EXPLAIN (ANALYZE, BUFFERS)` in that file to see its plan.

## Remove

```powershell
./scripts/seed-gallery.ps1 -UserName gallery-benchmark -Remove
```

Deletes the account's `seed-*` images and `Seed *` tags (links and stars
cascade). Delete the account afterwards from Accounts if it was created only
for the check (an account that still owns images or tags cannot be deleted).

## Results

2026-12-06, development laptop (Docker Desktop, PostgreSQL 17), 50,000 images,
2,000 tags, ~194,000 links. Times in ms, warm cache.

| Filter | First page | Month groups | Facets | Position |
| --- | ---: | ---: | ---: | ---: |
| None | 0.6 | 90 | 116 | 11 |
| 1 tag | 7.7 | 35 | 36 | 33 |
| 2 tags | 9.8 | 21 | 33 | 33 |
| 3 tags | 21 | 21 | 38 | 40 |

Every statement stays well under the 500 ms target. The slowest are the
unfiltered month groups and facets, which read the whole collection; both run
in parallel with the first page and do not delay the thumbnails.

### Phase 6 re-check

2026-12-06, same laptop and seed (50,000 images, 2,000 tags, ~194,000 links),
run for the acceptance record on a throwaway account that was removed
afterwards. Times in ms, first benchmark run after seeding.

| Filter | First page | Month groups | Facets | Position |
| --- | ---: | ---: | ---: | ---: |
| None | 0.8 | 97 | 102 | 22 |
| 1 tag | 11 | 39 | 52 | 49 |
| 2 tags | 18 | 27 | 51 | 50 |
| 3 tags | 44 | 29 | 55 | 61 |

All statements remain far below the 500 ms target. The target server has not
been measured yet; repeat the check there after the production deployment if
the gallery feels slow.
