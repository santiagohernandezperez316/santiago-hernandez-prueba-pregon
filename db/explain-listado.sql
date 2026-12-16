\set ON_ERROR_STOP on

\echo '=== Página 1 ==='
EXPLAIN (ANALYZE, BUFFERS)
SELECT id, nombre_completo, correo_normalizado, celular, contacto_en
  FROM prospecto
 WHERE campana_origen = 'NAV-2026' AND contacto_estado = 'OTORGADA'
 ORDER BY contacto_en DESC, id DESC
 LIMIT 51;

\echo '=== Página 380 (posición 18.950, como la línea 22 del incidente) ==='
SELECT contacto_en AS en, id AS ultimo_id
  FROM prospecto
 WHERE campana_origen = 'NAV-2026' AND contacto_estado = 'OTORGADA'
 ORDER BY contacto_en DESC, id DESC
OFFSET 18949 LIMIT 1 \gset
EXPLAIN (ANALYZE, BUFFERS)
SELECT id, nombre_completo, correo_normalizado, celular, contacto_en
  FROM prospecto
 WHERE campana_origen = 'NAV-2026' AND contacto_estado = 'OTORGADA'
   AND (contacto_en, id) < (:'en'::timestamptz, :ultimo_id)
 ORDER BY contacto_en DESC, id DESC
 LIMIT 51;

\echo '=== Última página (posición ~1.030.000) ==='
SELECT contacto_en AS en, id AS ultimo_id
  FROM prospecto
 WHERE campana_origen = 'NAV-2026' AND contacto_estado = 'OTORGADA'
 ORDER BY contacto_en ASC, id ASC
OFFSET 30 LIMIT 1 \gset
EXPLAIN (ANALYZE, BUFFERS)
SELECT id, nombre_completo, correo_normalizado, celular, contacto_en
  FROM prospecto
 WHERE campana_origen = 'NAV-2026' AND contacto_estado = 'OTORGADA'
   AND (contacto_en, id) < (:'en'::timestamptz, :ultimo_id)
 ORDER BY contacto_en DESC, id DESC
 LIMIT 51;
