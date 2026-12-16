SET client_min_messages = warning;

\getenv owner_password PREGON_OWNER_PASSWORD
\getenv app_password PREGON_APP_PASSWORD
\if :{?owner_password}
\else
DO $$ BEGIN RAISE EXCEPTION 'Falta la variable de entorno PREGON_OWNER_PASSWORD'; END $$;
\endif
\if :{?app_password}
\else
DO $$ BEGIN RAISE EXCEPTION 'Falta la variable de entorno PREGON_APP_PASSWORD'; END $$;
\endif

SELECT format('CREATE ROLE pregon_owner LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD %L', :'owner_password')
 WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'pregon_owner') \gexec
SELECT format('CREATE ROLE pregon_app LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS NOINHERIT PASSWORD %L', :'app_password')
 WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'pregon_app') \gexec

\unset owner_password
\unset app_password

ALTER SCHEMA public OWNER TO pregon_owner;
REVOKE ALL ON SCHEMA public FROM PUBLIC;
GRANT USAGE ON SCHEMA public TO pregon_app;

SET ROLE pregon_owner;

CREATE TABLE campana (
    codigo     text PRIMARY KEY,
    nombre     text NOT NULL,
    inicia_en  date
);

CREATE TABLE politica (
    version      text PRIMARY KEY,
    texto_corto  text
);

CREATE SEQUENCE prospecto_id_seq START WITH 1001;

CREATE TABLE prospecto (
    id                  bigint PRIMARY KEY DEFAULT nextval('prospecto_id_seq'),
    correo_normalizado  text NOT NULL,
    nombre_completo     text NOT NULL,
    celular             char(10) NOT NULL CHECK (celular ~ '^3[0-9]{9}$'),
    fecha_nacimiento    date NOT NULL,
    campana_origen      text NOT NULL REFERENCES campana (codigo),
    creado_en           timestamptz NOT NULL DEFAULT now(),
    actualizado_en      timestamptz NOT NULL DEFAULT now(),
    contacto_estado     text NULL CHECK (contacto_estado IN ('OTORGADA', 'NO_OTORGADA', 'REVOCADA')),
    contacto_en         timestamptz NULL,
    CONSTRAINT uq_prospecto_correo UNIQUE (correo_normalizado),
    CONSTRAINT ck_prospecto_correo_normalizado CHECK (correo_normalizado = lower(btrim(correo_normalizado)))
);
ALTER SEQUENCE prospecto_id_seq OWNED BY prospecto.id;

CREATE INDEX ix_prospecto_contactables
    ON prospecto (campana_origen, contacto_en DESC, id DESC)
    WHERE contacto_estado = 'OTORGADA';

CREATE TABLE autorizacion (
    id                bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    prospecto_id      bigint NOT NULL REFERENCES prospecto (id),
    finalidad         text NOT NULL CHECK (finalidad IN ('CONTACTO', 'CORREO')),
    estado            text NOT NULL CHECK (estado IN ('OTORGADA', 'NO_OTORGADA', 'REVOCADA')),
    version_politica  text NOT NULL REFERENCES politica (version),
    canal             text NOT NULL CHECK (canal IN ('FORMULARIO_WEB', 'CENTRO_CONTACTO', 'LINEA_PRIVACIDAD')),
    recibida_en       timestamptz NOT NULL DEFAULT clock_timestamp(),
    asesor_id         text NULL
);

CREATE INDEX ix_autorizacion_historial
    ON autorizacion (prospecto_id, finalidad, recibida_en DESC, id DESC);

CREATE FUNCTION fn_autorizacion_inmutable() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = public, pg_temp AS $$
BEGIN
    RAISE EXCEPTION 'La tabla autorizacion es append-only: % no está permitido', TG_OP
        USING ERRCODE = 'restrict_violation';
END;
$$;

CREATE TRIGGER trg_autorizacion_append_only
    BEFORE UPDATE OR DELETE ON autorizacion
    FOR EACH ROW EXECUTE FUNCTION fn_autorizacion_inmutable();

CREATE TRIGGER trg_autorizacion_no_truncate
    BEFORE TRUNCATE ON autorizacion
    FOR EACH STATEMENT EXECUTE FUNCTION fn_autorizacion_inmutable();

CREATE FUNCTION fn_autorizacion_sin_fecha_futura() RETURNS trigger
LANGUAGE plpgsql SET search_path = public, pg_temp AS $$
BEGIN
    IF NEW.recibida_en > clock_timestamp() THEN
        RAISE EXCEPTION 'recibida_en (%) no puede ser posterior a la hora de la base de datos', NEW.recibida_en
            USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END;
$$;

CREATE TRIGGER trg_autorizacion_sin_fecha_futura
    BEFORE INSERT ON autorizacion
    FOR EACH ROW EXECUTE FUNCTION fn_autorizacion_sin_fecha_futura();

CREATE TABLE manifestacion_fuera_de_orden (
    id               bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    autorizacion_id  bigint NOT NULL REFERENCES autorizacion (id),
    prospecto_id     bigint NOT NULL REFERENCES prospecto (id),
    estado           text NOT NULL,
    recibida_en      timestamptz NOT NULL,
    estado_vigente   text NOT NULL,
    vigente_desde    timestamptz NOT NULL,
    detectada_en     timestamptz NOT NULL DEFAULT now()
);

CREATE FUNCTION fn_autorizacion_proyeccion() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = public, pg_temp AS $$
DECLARE
    estado_vigente  text;
    vigente_desde   timestamptz;
BEGIN
    SELECT contacto_estado, contacto_en
      INTO estado_vigente, vigente_desde
      FROM prospecto
     WHERE id = NEW.prospecto_id
       FOR UPDATE;

    IF vigente_desde IS NULL OR NEW.recibida_en >= vigente_desde THEN
        UPDATE prospecto
           SET contacto_estado = NEW.estado,
               contacto_en     = NEW.recibida_en
         WHERE id = NEW.prospecto_id;
    ELSE
        INSERT INTO manifestacion_fuera_de_orden
            (autorizacion_id, prospecto_id, estado, recibida_en, estado_vigente, vigente_desde)
        VALUES
            (NEW.id, NEW.prospecto_id, NEW.estado, NEW.recibida_en, estado_vigente, vigente_desde);
    END IF;
    RETURN NULL;
END;
$$;

CREATE TRIGGER trg_autorizacion_proyeccion
    AFTER INSERT ON autorizacion
    FOR EACH ROW
    WHEN (NEW.finalidad = 'CONTACTO')
    EXECUTE FUNCTION fn_autorizacion_proyeccion();

CREATE TABLE idempotencia (
    clave           text PRIMARY KEY,
    hash_solicitud  text NOT NULL,
    status          int NULL,
    respuesta       text NULL,
    creado_en       timestamptz NOT NULL DEFAULT now()
);

INSERT INTO campana (codigo, nombre, inicia_en) VALUES
    ('NAV-2026', 'Navidad 2026', DATE '2026-12-01'),
    ('VERANO-26', 'Verano 2026', NULL);

INSERT INTO politica (version, texto_corto) VALUES
    ('PT-2025-01', NULL),
    ('PT-2026-03', 'Autorizo a Pregón Mercadeo Directo S.A.S. a tratar mis datos personales para las finalidades que marqué, según su política de tratamiento PT-2026-03');

INSERT INTO prospecto (id, correo_normalizado, nombre_completo, celular, fecha_nacimiento, campana_origen, creado_en, actualizado_en) VALUES
    (1001, 'mfrios@correo.com',  'María Fernanda Ríos Gómez', '3104567821', DATE '1994-08-21', 'VERANO-26',
        TIMESTAMPTZ '2025-11-03 15:12:00+00', TIMESTAMPTZ '2025-11-03 15:12:00+00'),
    (1003, 'locampo@correo.com', 'Luisa Ocampo Restrepo',     '3001234567', DATE '1988-02-29', 'VERANO-26',
        TIMESTAMPTZ '2026-09-02 14:05:00+00', TIMESTAMPTZ '2026-09-02 14:05:00+00');

SELECT setval('prospecto_id_seq', 1003);

INSERT INTO autorizacion (prospecto_id, finalidad, estado, version_politica, canal, recibida_en) VALUES
    (1001, 'CONTACTO', 'OTORGADA',    'PT-2025-01', 'FORMULARIO_WEB',   TIMESTAMPTZ '2025-11-03 15:12:00+00'),
    (1001, 'CORREO',   'OTORGADA',    'PT-2025-01', 'FORMULARIO_WEB',   TIMESTAMPTZ '2025-11-03 15:12:00+00'),
    (1001, 'CONTACTO', 'REVOCADA',    'PT-2025-01', 'LINEA_PRIVACIDAD', TIMESTAMPTZ '2026-06-18 21:40:00+00'),
    (1003, 'CONTACTO', 'OTORGADA',    'PT-2026-03', 'CENTRO_CONTACTO',  TIMESTAMPTZ '2026-09-02 14:05:00+00'),
    (1003, 'CORREO',   'NO_OTORGADA', 'PT-2026-03', 'CENTRO_CONTACTO',  TIMESTAMPTZ '2026-09-02 14:05:00+00');

REVOKE ALL ON ALL TABLES IN SCHEMA public FROM PUBLIC;
REVOKE ALL ON ALL SEQUENCES IN SCHEMA public FROM PUBLIC;
REVOKE ALL ON FUNCTION fn_autorizacion_inmutable(), fn_autorizacion_proyeccion(), fn_autorizacion_sin_fecha_futura() FROM PUBLIC;

GRANT SELECT ON campana, politica TO pregon_app;
GRANT SELECT ON autorizacion TO pregon_app;
GRANT INSERT (prospecto_id, finalidad, estado, version_politica, canal, asesor_id) ON autorizacion TO pregon_app;
GRANT SELECT ON prospecto TO pregon_app;
GRANT INSERT (correo_normalizado, nombre_completo, celular, fecha_nacimiento, campana_origen, creado_en, actualizado_en)
    ON prospecto TO pregon_app;
GRANT UPDATE (nombre_completo, celular, fecha_nacimiento, campana_origen, actualizado_en)
    ON prospecto TO pregon_app;
GRANT SELECT, INSERT, UPDATE ON idempotencia TO pregon_app;
GRANT USAGE ON SEQUENCE prospecto_id_seq TO pregon_app;

RESET ROLE;
