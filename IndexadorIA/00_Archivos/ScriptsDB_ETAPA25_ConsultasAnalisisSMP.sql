-- ETAPA 25: Consultas de analisis (solo lectura, no modifican datos)

-- ============================================================
-- QUERY 1: Registros de TD_001_RESULTADO_IA que NO pasaron por la API SMP (pendientes del Validador)
-- Criterio igual al del Validador: sin validacion, con HTTP no exitoso (distinto de 200/400)
-- o con Seccion/Manzana/Parcela modificados luego de la ultima validacion.
-- ============================================================
SELECT
	r.cdResultado,
	r.cdLote,
	r.cdArchivoPagina,
	p.cdArchivoOriginal,
	p.nuPagina,
	r.cdTipoPlano,
	r.dsExpediente,
	r.dsSeccion,
	r.dsManzana,
	r.dsParcela,
	r.dsDireccion,
	r.feAlta,
	r.feUltimaModificacion,
	CASE
		WHEN v.cdResultado IS NULL THEN 'SIN_VALIDACION'
		WHEN v.nuHttpStatus IS NOT NULL AND v.nuHttpStatus NOT IN (200, 400) THEN 'HTTP_NO_EXITOSO'
		ELSE 'DATOS_MODIFICADOS'
	END                         AS dsMotivoPendiente,
	v.nuHttpStatus,
	v.dsEstado                  AS dsEstadoValidacion,
	v.dsMensaje,
	v.feConsulta,
	CASE WHEN NULLIF(LTRIM(RTRIM(r.dsSeccion)), '') IS NULL
		   OR NULLIF(LTRIM(RTRIM(r.dsManzana)), '') IS NULL
		   OR NULLIF(LTRIM(RTRIM(r.dsParcela)), '') IS NULL
		 THEN 'SI' ELSE 'NO' END AS snDatosSMPIncompletos
FROM TD_001_RESULTADO_IA r
LEFT JOIN TD_SMP_VALIDACION v      ON v.cdResultado = r.cdResultado
LEFT JOIN TD_ARCHIVOS_PAGINAS p    ON p.cdArchivoPagina = r.cdArchivoPagina
WHERE v.cdResultado IS NULL
   OR (v.nuHttpStatus IS NOT NULL AND v.nuHttpStatus NOT IN (200, 400))
   OR ISNULL(v.dsSeccion, '') <> ISNULL(r.dsSeccion, '')
   OR ISNULL(v.dsManzana, '') <> ISNULL(r.dsManzana, '')
   OR ISNULL(v.dsParcela, '') <> ISNULL(r.dsParcela, '')
ORDER BY dsMotivoPendiente, r.cdLote, r.cdResultado;
GO

-- ============================================================
-- QUERY 2: Archivos madre (TD_ARCHIVOS_ORIGINAL) con UNA sola pagina (TD_ARCHIVOS_PAGINAS)
-- que aun faltan procesar en Control Final (excluye los ya finalizados, cdEstado = 2),
-- con su estado de lote final y el resultado de la API SMP (cabecera + parcelas).
-- Estado: SIN_LOTE_FINAL = falta asignar | EN_LOTE_FINAL = asignado, pendiente | DEVUELTO_ACTUALIZAR_SMP
-- ============================================================
SELECT
	o.cdArchivo                 AS cdArchivoOriginal,
	o.dsNombreArchivo,
	o.dsRutaCompleta            AS dsRutaOriginal,
	o.nuCantidadPaginas,
	o.cdEstadoArchivo,
	p.cdArchivoPagina,
	p.nuPagina,
	p.dsNombreArchivoPagina,
	CASE
		WHEN lfa.cdLoteFinalArchivo IS NULL THEN 'SIN_LOTE_FINAL'
		WHEN lfa.cdEstado = 1 THEN 'EN_LOTE_FINAL'
		WHEN lfa.cdEstado = 3 THEN 'DEVUELTO_ACTUALIZAR_SMP'
		ELSE 'OTRO'
	END                         AS dsEstadoLoteFinal,
	lf.cdLoteFinal,
	lf.dsNombreLote,
	lf.cdUsuarioAsignado,
	lfa.cdEstado                AS cdEstadoLoteFinalArchivo,
	lfa.feUltimoCambio          AS feUltimoCambioLoteFinal,
	r.cdResultado,
	r.dsSeccion,
	r.dsManzana,
	r.dsParcela,
	v.cdValidacion,
	v.dsEstado                  AS dsEstadoApiSmp,
	v.nuHttpStatus,
	v.dsSmpConsultado,
	v.dsMensaje,
	v.dsMotivoOmision,
	v.feConsulta,
	vp.dsSmp                    AS dsSmpParcela,
	vp.dsSurgeDe,
	vp.feRegistro               AS feRegistroParcela,
	vp.dsCaso,
	vp.dsObservacion,
	vp.dsDirecciones
FROM TD_ARCHIVOS_ORIGINAL o
JOIN TD_ARCHIVOS_PAGINAS p ON p.cdArchivoOriginal = o.cdArchivo
OUTER APPLY (
	-- ultimo registro de lote final del archivo original
	SELECT TOP 1 a.*
	FROM TD_LOTE_FINAL_ARCHIVOS a
	WHERE a.cdArchivoOriginal = o.cdArchivo
	ORDER BY a.cdLoteFinalArchivo DESC
) lfa
LEFT JOIN TD_LOTE_FINAL lf               ON lf.cdLoteFinal = lfa.cdLoteFinal
LEFT JOIN TD_001_RESULTADO_IA r          ON r.cdArchivoPagina = p.cdArchivoPagina
LEFT JOIN TD_SMP_VALIDACION v            ON v.cdResultado = r.cdResultado
LEFT JOIN TD_SMP_VALIDACION_PARCELA vp   ON vp.cdValidacion = v.cdValidacion
WHERE o.cdArchivo IN (
		SELECT cdArchivoOriginal
		FROM TD_ARCHIVOS_PAGINAS
		GROUP BY cdArchivoOriginal
		HAVING COUNT(*) = 1
	  )
  AND (lfa.cdLoteFinalArchivo IS NULL OR lfa.cdEstado <> 2)   -- falta procesar (no finalizado)
ORDER BY dsEstadoLoteFinal, o.cdArchivo, vp.cdValidacionParcela;
GO

-- ============================================================
-- QUERY 3A: RESUMEN de omitidos por motivo (equivale al contador "Omitidos" del Validador).
-- Los omitidos NO se consultan a la API: se guardan en TD_SMP_VALIDACION con dsEstado = 'OMITIDO'
-- y el motivo en dsMotivoOmision. Reglas (SmpHelper): S/M/P vacios, o con . - / , ; _ \ (mas de un valor),
-- o sin 3 a 4 caracteres alfanumericos luego de quitar espacios.
-- ============================================================
SELECT
    CASE
        WHEN v.dsMotivoOmision LIKE 'Falta:%' THEN v.dsMotivoOmision
        WHEN v.dsMotivoOmision LIKE '%mas de un valor%' THEN 'Con mas de un valor / caracteres separadores'
        WHEN v.dsMotivoOmision LIKE '%debe tener 3 o 4 caracteres%' THEN 'Longitud distinta de 3-4 caracteres'
        ELSE ISNULL(v.dsMotivoOmision, '(sin motivo)')
    END                         AS dsCategoriaOmision,
    COUNT(*)                    AS nuCantidad
FROM TD_SMP_VALIDACION v
WHERE v.dsEstado = 'OMITIDO'
GROUP BY
    CASE
        WHEN v.dsMotivoOmision LIKE 'Falta:%' THEN v.dsMotivoOmision
        WHEN v.dsMotivoOmision LIKE '%mas de un valor%' THEN 'Con mas de un valor / caracteres separadores'
        WHEN v.dsMotivoOmision LIKE '%debe tener 3 o 4 caracteres%' THEN 'Longitud distinta de 3-4 caracteres'
        ELSE ISNULL(v.dsMotivoOmision, '(sin motivo)')
    END
ORDER BY nuCantidad DESC;
GO

-- ============================================================
-- QUERY 3B: DETALLE de cada omitido con el valor exacto de Seccion/Manzana/Parcela y su motivo.
-- Se une con TD_001_RESULTADO_IA para ver los datos actuales y detectar si ya fueron corregidos.
-- ============================================================
SELECT
    v.cdValidacion,
    v.cdResultado,
    v.cdLote,
    v.cdArchivoPagina,
    p.cdArchivoOriginal,
    o.dsNombreArchivo,
    p.nuPagina,
    v.dsSeccion                 AS dsSeccionValidada,
    v.dsManzana                 AS dsManzanaValidada,
    v.dsParcela                 AS dsParcelaValidada,
    r.dsSeccion                 AS dsSeccionActual,
    r.dsManzana                 AS dsManzanaActual,
    r.dsParcela                 AS dsParcelaActual,
    v.dsMotivoOmision,
    CASE WHEN ISNULL(v.dsSeccion, '') <> ISNULL(r.dsSeccion, '')
           OR ISNULL(v.dsManzana, '') <> ISNULL(r.dsManzana, '')
           OR ISNULL(v.dsParcela, '') <> ISNULL(r.dsParcela, '')
         THEN 'SI' ELSE 'NO' END AS snDatosCambiaronDesdeOmision,
    v.feConsulta,
    v.feAlta,
    v.feModificacion
FROM TD_SMP_VALIDACION v
LEFT JOIN TD_001_RESULTADO_IA r   ON r.cdResultado = v.cdResultado
LEFT JOIN TD_ARCHIVOS_PAGINAS p   ON p.cdArchivoPagina = v.cdArchivoPagina
LEFT JOIN TD_ARCHIVOS_ORIGINAL o  ON o.cdArchivo = p.cdArchivoOriginal
WHERE v.dsEstado = 'OMITIDO'
ORDER BY v.dsMotivoOmision, v.cdLote, v.cdResultado;
GO
