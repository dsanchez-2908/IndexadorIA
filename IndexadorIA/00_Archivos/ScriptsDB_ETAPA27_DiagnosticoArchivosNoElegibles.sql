-- ETAPA 27: Diagnostico de archivos madre que NO aparecen en "Crear Lotes Final" (solo lectura)
-- Replica la regla de LoteFinalDAL.ObtenerElegibles y clasifica el motivo por el que cada archivo queda afuera.
-- Un archivo es elegible si TODAS sus paginas con resultado IA cumplen:
--    (cdEstadoControl = 2 con TD_SMP_VALIDACION existente y mismos Seccion/Manzana/Parcela)  O  cdEstadoControl IN (3,4,7)
-- y ademas no esta en un lote final con cdEstado IN (1,2). Paginas sin resultado IA NO bloquean (se ignoran).

IF OBJECT_ID('tempdb..#Diag') IS NOT NULL DROP TABLE #Diag;

SELECT
	p.cdArchivoOriginal,
	COUNT(*)                                                                  AS nuPaginas,
	SUM(CASE WHEN r.cdResultado IS NULL THEN 1 ELSE 0 END)                    AS nuSinResultadoIA,
	SUM(CASE WHEN r.cdEstadoControl = 1 THEN 1 ELSE 0 END)                    AS nuPendienteControl,
	SUM(CASE WHEN r.cdEstadoControl NOT IN (1,2,3,4,7) THEN 1 ELSE 0 END)     AS nuOtroEstadoControl,
	SUM(CASE WHEN r.cdEstadoControl = 2 AND v.cdResultado IS NULL THEN 1 ELSE 0 END) AS nuControladaSinValidacionSMP,
	SUM(CASE WHEN r.cdEstadoControl = 2 AND v.cdResultado IS NOT NULL
			  AND (ISNULL(v.dsSeccion,'') <> ISNULL(r.dsSeccion,'')
				OR ISNULL(v.dsManzana,'') <> ISNULL(r.dsManzana,'')
				OR ISNULL(v.dsParcela,'') <> ISNULL(r.dsParcela,'')) THEN 1 ELSE 0 END) AS nuControladaSMPDesactualizado,
	SUM(CASE WHEN r.cdResultado IS NOT NULL THEN 1 ELSE 0 END)                AS nuConResultadoIA
INTO #Diag
FROM TD_ARCHIVOS_PAGINAS p
LEFT JOIN TD_001_RESULTADO_IA r ON r.cdArchivoPagina = p.cdArchivoPagina
LEFT JOIN TD_SMP_VALIDACION v   ON v.cdResultado = r.cdResultado
GROUP BY p.cdArchivoOriginal;

CREATE UNIQUE CLUSTERED INDEX IX_Diag ON #Diag (cdArchivoOriginal);

IF OBJECT_ID('tempdb..#Clasif') IS NOT NULL DROP TABLE #Clasif;

SELECT
	o.cdArchivo, o.dsNombreArchivo, o.dsRutaCompleta, o.cdEstadoArchivo,
	d.nuPaginas, d.nuSinResultadoIA, d.nuPendienteControl, d.nuOtroEstadoControl,
	d.nuControladaSinValidacionSMP, d.nuControladaSMPDesactualizado,
	CASE
		WHEN d.cdArchivoOriginal IS NULL THEN '1. SIN PAGINAS'
		WHEN d.nuConResultadoIA = 0 THEN '2. NINGUNA PAGINA CON RESULTADO IA'
		WHEN EXISTS (SELECT 1 FROM TD_LOTE_FINAL_ARCHIVOS lf WHERE lf.cdArchivoOriginal = o.cdArchivo AND lf.cdEstado IN (1,2))
			 AND d.nuPendienteControl + d.nuOtroEstadoControl + d.nuControladaSinValidacionSMP + d.nuControladaSMPDesactualizado = 0
			THEN '3. YA ESTA EN LOTE FINAL (pendiente o finalizado)'
		WHEN d.nuPendienteControl > 0 THEN '4. TIENE PAGINAS PENDIENTES DE CONTROL (cdEstadoControl=1)'
		WHEN d.nuOtroEstadoControl > 0 THEN '5. TIENE PAGINAS CON OTRO ESTADO DE CONTROL (no 2,3,4,7)'
		WHEN d.nuControladaSinValidacionSMP > 0 THEN '6. CONTROLADAS (2) SIN VALIDACION SMP'
		WHEN d.nuControladaSMPDesactualizado > 0 THEN '7. CONTROLADAS (2) CON SMP DESACTUALIZADO (S/M/P distinto a la validacion)'
		ELSE '0. ELEGIBLE (aparece en la pantalla)'
	END AS dsMotivo
INTO #Clasif
FROM TD_ARCHIVOS_ORIGINAL o
LEFT JOIN #Diag d ON d.cdArchivoOriginal = o.cdArchivo;

-- RESUMEN
SELECT dsMotivo, COUNT(*) AS nuArchivos
FROM #Clasif
GROUP BY dsMotivo
ORDER BY dsMotivo;

-- DETALLE de los que quedan afuera (excluye elegibles y los que ya estan en lote)
SELECT *
FROM #Clasif
WHERE dsMotivo NOT LIKE '0.%' AND dsMotivo NOT LIKE '3.%'
ORDER BY dsMotivo, cdArchivo;
