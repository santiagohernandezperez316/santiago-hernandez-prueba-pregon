\set ON_ERROR_STOP on
\timing on

DO $$
BEGIN
    IF current_user <> 'pregon_owner' THEN
        RAISE EXCEPTION 'volumen.sql debe ejecutarse como pregon_owner (psql -U pregon_owner), no como %', current_user;
    END IF;
END $$;

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM prospecto WHERE id > 100000) THEN
        RAISE EXCEPTION 'volumen.sql ya se ejecutó en esta base (docker compose down -v para reiniciar)';
    END IF;
END $$;

BEGIN;

ALTER TABLE autorizacion DISABLE TRIGGER trg_autorizacion_proyeccion;

INSERT INTO prospecto (id, correo_normalizado, nombre_completo, celular, fecha_nacimiento, campana_origen, creado_en, actualizado_en)
SELECT 100000 + n,
       'nav' || n || '@volumen.test',
       'Prospecto Navidad ' || n,
       '3' || lpad((n % 1000000000)::text, 9, '0'),
       DATE '1950-01-01' + (n % 18000),
       'NAV-2026',
       t, t
  FROM generate_series(1, 1200000) AS n,
       LATERAL (SELECT TIMESTAMPTZ '2026-12-01 05:00:00+00' + ((n::bigint * 7919) % 1000000) * INTERVAL '1 second' AS t) f;

INSERT INTO prospecto (id, correo_normalizado, nombre_completo, celular, fecha_nacimiento, campana_origen, creado_en, actualizado_en)
SELECT 1300000 + n,
       'verano' || n || '@volumen.test',
       'Prospecto Verano ' || n,
       '31' || lpad(n::text, 8, '0'),
       DATE '1960-01-01' + (n % 15000),
       'VERANO-26',
       t, t
  FROM generate_series(1, 9200) AS n,
       LATERAL (SELECT TIMESTAMPTZ '2026-06-01 13:00:00+00' + n * INTERVAL '17 minutes' AS t) f;

INSERT INTO autorizacion (prospecto_id, finalidad, estado, version_politica, canal, recibida_en)
SELECT p.id, f.finalidad,
       CASE WHEN f.finalidad = 'CONTACTO'
            THEN CASE WHEN p.id % 5 = 0 THEN 'NO_OTORGADA' ELSE 'OTORGADA' END
            ELSE CASE WHEN p.id % 3 = 0 THEN 'OTORGADA' ELSE 'NO_OTORGADA' END
       END,
       CASE WHEN p.id % 4 = 0 THEN 'PT-2025-01' ELSE 'PT-2026-03' END,
       CASE WHEN p.id % 2 = 0 THEN 'FORMULARIO_WEB' ELSE 'CENTRO_CONTACTO' END,
       p.creado_en
  FROM prospecto p
 CROSS JOIN (VALUES ('CONTACTO'), ('CORREO')) AS f (finalidad)
 WHERE p.id > 100000;

INSERT INTO autorizacion (prospecto_id, finalidad, estado, version_politica, canal, recibida_en)
SELECT p.id, 'CONTACTO',
       CASE WHEN p.id % 7 = 0 THEN 'REVOCADA' ELSE 'OTORGADA' END,
       'PT-2026-03',
       CASE WHEN p.id % 7 = 0 THEN 'LINEA_PRIVACIDAD' ELSE 'CENTRO_CONTACTO' END,
       p.creado_en + ((p.id % 48) + 1) * INTERVAL '1 hour'
  FROM prospecto p
 WHERE p.id BETWEEN 100001 AND 1300000
   AND p.id % 100 < 92;

UPDATE prospecto p
   SET contacto_estado = u.estado,
       contacto_en     = u.recibida_en
  FROM (SELECT DISTINCT ON (prospecto_id) prospecto_id, estado, recibida_en
          FROM autorizacion
         WHERE finalidad = 'CONTACTO' AND prospecto_id > 100000
         ORDER BY prospecto_id, recibida_en DESC, id DESC) u
 WHERE p.id = u.prospecto_id;

ALTER TABLE autorizacion ENABLE TRIGGER trg_autorizacion_proyeccion;

SELECT setval('prospecto_id_seq', (SELECT max(id) FROM prospecto));

COMMIT;

SET max_parallel_maintenance_workers = 0;
VACUUM ANALYZE prospecto;
VACUUM ANALYZE autorizacion;

SELECT campana_origen,
       count(*)                                          AS prospectos,
       count(*) FILTER (WHERE contacto_estado = 'OTORGADA') AS contactables
  FROM prospecto GROUP BY campana_origen ORDER BY 1;

SELECT p.campana_origen, count(*) AS manifestaciones
  FROM autorizacion a JOIN prospecto p ON p.id = a.prospecto_id
 GROUP BY 1 ORDER BY 1;
