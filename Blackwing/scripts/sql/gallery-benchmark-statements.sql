-- Appended by seed-gallery.ps1 -Benchmark after gallery-benchmark.sql, once per
-- filter, with :tags set to a uuid[] expression.
\echo
\echo '=== filter tags:' :tags

\echo '--- first page'
SELECT count(*) AS page_rows FROM (
    SELECT i.id FROM images AS i
    WHERE i.owner_id = :owner_id AND i.status = 2
      AND (cardinality(:tags) = 0 OR i.id IN (
          SELECT l.image_id FROM image_tags AS l
          WHERE l.owner_id = :owner_id AND l.tag_id = ANY(:tags)
          GROUP BY l.image_id HAVING count(*) = cardinality(:tags)))
    ORDER BY i.effective_at DESC, i.id DESC
    LIMIT 121) AS page;

\echo '--- month groups'
SELECT count(*) AS months, sum(count) AS total FROM (
    SELECT EXTRACT(YEAR FROM i.effective_at AT TIME ZONE 'Europe/Madrid')::int,
           EXTRACT(MONTH FROM i.effective_at AT TIME ZONE 'Europe/Madrid')::int,
           count(*)::int AS count
    FROM images AS i
    WHERE i.owner_id = :owner_id AND i.status = 2
      AND (cardinality(:tags) = 0 OR i.id IN (
          SELECT l.image_id FROM image_tags AS l
          WHERE l.owner_id = :owner_id AND l.tag_id = ANY(:tags)
          GROUP BY l.image_id HAVING count(*) = cardinality(:tags)))
    GROUP BY 1, 2) AS months;

\echo '--- facets (People, "seed person 00")'
SELECT count(*) AS facets FROM (
    SELECT t.id, count(*)::int AS image_count,
           (SELECT count(*)::int FROM tag_stars AS s WHERE s.tag_id = t.id) AS star_count
    FROM image_tags AS l
    JOIN tags AS t ON t.id = l.tag_id AND t.owner_id = l.owner_id
    WHERE l.owner_id = :owner_id AND t.category = 0
      AND NOT (t.id = ANY(:tags))
      AND l.image_id IN (
          SELECT i.id FROM images AS i
          WHERE i.owner_id = :owner_id AND i.status = 2
            AND (cardinality(:tags) = 0 OR i.id IN (
                SELECT l2.image_id FROM image_tags AS l2
                WHERE l2.owner_id = :owner_id AND l2.tag_id = ANY(:tags)
                GROUP BY l2.image_id HAVING count(*) = cardinality(:tags))))
      AND t.normalized_name LIKE 'seed person 00%'
    GROUP BY t.id
    ORDER BY star_count DESC, image_count DESC
    LIMIT 8) AS facets;

\echo '--- viewer position of an image deep in the collection'
SELECT
    (SELECT count(*) FROM images AS i WHERE i.owner_id = :owner_id AND i.status = 2
        AND (cardinality(:tags) = 0 OR i.id IN (
            SELECT l.image_id FROM image_tags AS l
            WHERE l.owner_id = :owner_id AND l.tag_id = ANY(:tags)
            GROUP BY l.image_id HAVING count(*) = cardinality(:tags)))) AS total,
    (SELECT count(*) FROM images AS i WHERE i.owner_id = :owner_id AND i.status = 2
        AND (i.effective_at, i.id) > (SELECT effective_at, id FROM images WHERE id = :'middle_image')
        AND (cardinality(:tags) = 0 OR i.id IN (
            SELECT l.image_id FROM image_tags AS l
            WHERE l.owner_id = :owner_id AND l.tag_id = ANY(:tags)
            GROUP BY l.image_id HAVING count(*) = cardinality(:tags)))) AS before;
