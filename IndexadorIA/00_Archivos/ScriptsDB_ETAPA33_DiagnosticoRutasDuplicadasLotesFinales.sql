-- ETAPA 33: Diagnostico de archivos originales con la misma ruta dentro de los lotes finales (SOLO LECTURA)
-- Los lotes 163/164 no tienen filas repetidas en TD_LOTE_FINAL_ARCHIVOS: lo repetido son registros distintos de
-- TD_ARCHIVOS_ORIGINAL (cdArchivo distinto) con el mismo nombre/ruta.

SET NOCOUNT ON;

IF OBJECT_ID('tempdb..#Lotes') IS NOT NULL DROP TABLE #Lotes;
CREATE TABLE #Lotes (cdLoteFinal INT NOT NULL PRIMARY KEY);
INSERT INTO #Lotes VALUES (163), (164);

-- 1) Resumen: cuantas rutas estan repetidas en cada lote y cuantos registros sobran
SELECT x.cdLoteFinal, COUNT(*) AS nuRutasRepetidas, SUM(x.nuRegistros) AS nuRegistrosInvolucrados, SUM(x.nuRegistros - 1) AS nuSobrantes
FROM (
	SELECT a.cdLoteFinal, o.dsRutaCompleta, COUNT(*) AS nuRegistros
	FROM TD_LOTE_FINAL_ARCHIVOS a
	JOIN #Lotes l ON l.cdLoteFinal = a.cdLoteFinal
	JOIN TD_ARCHIVOS_ORIGINAL o ON o.cdArchivo = a.cdArchivoOriginal
	GROUP BY a.cdLoteFinal, o.dsRutaCompleta
	HAVING COUNT(*) > 1
) x
GROUP BY x.cdLoteFinal;

-- 2) Detalle de las primeras 200 rutas repetidas: que distingue a un registro del otro
SELECT TOP 200 o.dsRutaCompleta, o.cdArchivo, o.cdProyecto, o.nuCantidadPaginas, o.cdEstadoArchivo, o.nuTamanoBytes,
	   o.feModificacionArchivo, o.feAlta, a.cdLoteFinal, a.cdLoteFinalArchivo, a.cdEstado,
	   (SELECT COUNT(*) FROM TD_ARCHIVOS_PAGINAS p WHERE p.cdArchivoOriginal = o.cdArchivo) AS nuPaginasReales,
	   (SELECT COUNT(*) FROM TD_ARCHIVOS_PAGINAS p JOIN TD_001_RESULTADO_IA r ON r.cdArchivoPagina = p.cdArchivoPagina
		 WHERE p.cdArchivoOriginal = o.cdArchivo) AS nuResultados
FROM TD_LOTE_FINAL_ARCHIVOS a
JOIN #Lotes l ON l.cdLoteFinal = a.cdLoteFinal
JOIN TD_ARCHIVOS_ORIGINAL o ON o.cdArchivo = a.cdArchivoOriginal
WHERE o.dsRutaCompleta IN (
	SELECT o2.dsRutaCompleta
	FROM TD_LOTE_FINAL_ARCHIVOS a2
	JOIN #Lotes l2 ON l2.cdLoteFinal = a2.cdLoteFinal
	JOIN TD_ARCHIVOS_ORIGINAL o2 ON o2.cdArchivo = a2.cdArchivoOriginal
	GROUP BY o2.dsRutaCompleta HAVING COUNT(*) > 1)
ORDER BY o.dsRutaCompleta, o.cdArchivo;

-- 3) Duplicados globales en TD_ARCHIVOS_ORIGINAL (misma ruta) y su relacion con proyecto / fecha de alta
SELECT COUNT(*) AS nuRutasDuplicadasGlobal, SUM(nuRegistros) AS nuRegistrosInvolucrados,
	   SUM(CASE WHEN nuProyectos > 1 THEN 1 ELSE 0 END) AS nuConProyectosDistintos
FROM (
	SELECT dsRutaCompleta, COUNT(*) AS nuRegistros, COUNT(DISTINCT cdProyecto) AS nuProyectos
	FROM TD_ARCHIVOS_ORIGINAL
	GROUP BY dsRutaCompleta
	HAVING COUNT(*) > 1
) d;

-- 4) Distribucion por fecha de alta de los registros repetidos (para ver si fue una carga/escaneo doble)
SELECT CONVERT(DATE, o.feAlta) AS feAltaDia, COUNT(*) AS nuRegistros
FROM TD_ARCHIVOS_ORIGINAL o
WHERE o.dsRutaCompleta IN (SELECT dsRutaCompleta FROM TD_ARCHIVOS_ORIGINAL GROUP BY dsRutaCompleta HAVING COUNT(*) > 1)
GROUP BY CONVERT(DATE, o.feAlta)
ORDER BY feAltaDia;
GO
