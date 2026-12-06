-- Times the gallery statements (GalleryService) on a seeded collection: first
-- page, month groups, facets, and viewer position, with no filter and with one,
-- two, and three of the most used tags (People, Places, Topics). The statements
-- mirror the SQL in GalleryService.cs; keep them in step when it changes.
-- Variables (psql -v): user_name. seed-gallery.ps1 -Benchmark appends
-- gallery-benchmark-statements.sql once per filter, setting :tags.
\set ON_ERROR_STOP on

SELECT id AS owner_id FROM users WHERE user_name = :'user_name' \gset

SELECT array_agg(id ORDER BY category) AS top3
FROM (
    SELECT DISTINCT ON (t.category) t.id, t.category
    FROM tags AS t JOIN image_tags AS l ON l.tag_id = t.id
    WHERE t.owner_id = :owner_id
    GROUP BY t.id, t.category
    ORDER BY t.category, count(*) DESC
) AS top \gset

SELECT id AS middle_image FROM images
WHERE owner_id = :owner_id AND status = 2
ORDER BY effective_at DESC, id DESC OFFSET 20000 LIMIT 1 \gset

\timing on
