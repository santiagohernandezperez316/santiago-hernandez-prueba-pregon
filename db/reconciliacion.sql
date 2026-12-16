\set ON_ERROR_STOP on

DO $$
BEGIN
    IF current_user <> 'pregon_owner' THEN
        RAISE EXCEPTION 'reconciliacion.sql debe ejecutarse como pregon_owner (psql -U pregon_owner), no como %', current_user;
    END IF;
END $$;

WITH ultima_de_contacto AS (
    SELECT DISTINCT ON (prospecto_id) prospecto_id, estado, recibida_en
      FROM autorizacion
     WHERE finalidad = 'CONTACTO'
     ORDER BY prospecto_id, recibida_en DESC, id DESC
)
SELECT p.id              AS prospecto_id,
       p.contacto_estado AS proyeccion_estado,
       p.contacto_en     AS proyeccion_en,
       u.estado          AS historial_estado,
       u.recibida_en     AS historial_en
  FROM prospecto p
  LEFT JOIN ultima_de_contacto u ON u.prospecto_id = p.id
 WHERE p.contacto_estado IS DISTINCT FROM u.estado
    OR p.contacto_en IS DISTINCT FROM u.recibida_en
 ORDER BY p.id;
