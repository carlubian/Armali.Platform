-- Seeds a synthetic gallery for performance checks (ROADMAP Phase 5): validated
-- images with random effective dates and skewed tag use (a few tags are on many
-- images, most on few). Rows only: the files do not exist, so thumbnails answer
-- 404. Everything seeded is marked (file names "seed-…", tag names "Seed …") and
-- removed again by gallery-seed-remove.sql.
--
-- Variables (psql -v): user_name, image_count, tag_count.
\set ON_ERROR_STOP on

SELECT id AS owner_id FROM users WHERE user_name = :'user_name' \gset

BEGIN;

INSERT INTO tags (id, owner_id, category, name, normalized_name, created_at)
SELECT gen_random_uuid(), :owner_id, c.category,
       format('Seed %s %s', c.label, lpad(n::text, 4, '0')),
       format('seed %s %s', c.label, lpad(n::text, 4, '0')),
       now()
FROM (VALUES (0::smallint, 'person', 0.4), (1::smallint, 'place', 0.2), (2::smallint, 'topic', 0.4))
     AS c(category, label, share)
CROSS JOIN LATERAL generate_series(1, ceil(:tag_count * c.share)::int) AS n
ON CONFLICT DO NOTHING;

CREATE TEMP TABLE seed_tags ON COMMIT DROP AS
SELECT id, category,
       (row_number() OVER (PARTITION BY category ORDER BY normalized_name) - 1)::int AS rank
FROM tags
WHERE owner_id = :owner_id AND normalized_name LIKE 'seed %';

CREATE TEMP TABLE seed_images ON COMMIT DROP AS
SELECT gen_random_uuid() AS id,
       timestamptz '2010-01-01' + random() * (now() - timestamptz '2010-01-01') AS captured_at,
       n
FROM generate_series(1, :image_count) AS n;

INSERT INTO images (id, owner_id, status, original_file_name, content_type, extension,
                    size_bytes, width, height, sha256, captured_at, uploaded_at, validated_at)
SELECT id, :owner_id, 2, format('seed-%s.jpg', n), 'image/jpeg', 'jpg',
       2500000, 4000, 3000, decode(md5(random()::text) || md5(random()::text), 'hex'),
       captured_at, now(), now()
FROM seed_images;

-- Per image: always one person, often a second person, a place, and one or two
-- topics. power(random(), 3) favours the first tags of each category. The random
-- values are drawn per row in a subquery (OFFSET 0 keeps the planner from
-- evaluating the volatile condition once per category before the join).
INSERT INTO image_tags (image_id, tag_id, owner_id)
SELECT DISTINCT p.image_id, t.id, :owner_id
FROM (
    SELECT s.id AS image_id, c.category, k, c.total, random() AS keep, random() AS pick
    FROM seed_images AS s
    CROSS JOIN (SELECT category, count(*) AS total FROM seed_tags GROUP BY category) AS c
    CROSS JOIN generate_series(1, 2) AS k
    OFFSET 0
) AS p
JOIN seed_tags AS t
  ON t.category = p.category AND t.rank = floor(power(p.pick, 3) * p.total)::int
WHERE (p.category = 0 AND p.k = 1)
   OR p.keep < CASE p.category WHEN 1 THEN 0.4 ELSE 0.7 END
ON CONFLICT DO NOTHING;

INSERT INTO tag_stars (tag_id, day)
SELECT t.id, current_date - (random() * 365)::int
FROM seed_tags AS t
CROSS JOIN generate_series(1, 5)
WHERE random() < 0.2
ON CONFLICT DO NOTHING;

COMMIT;

ANALYZE images;
ANALYZE image_tags;
ANALYZE tags;
ANALYZE tag_stars;

SELECT (SELECT count(*) FROM images WHERE owner_id = :owner_id AND status = 2) AS validated_images,
       (SELECT count(*) FROM tags WHERE owner_id = :owner_id) AS tags,
       (SELECT count(*) FROM image_tags WHERE owner_id = :owner_id) AS links;
