-- ETAPA 36: Limpieza definitiva de los "falsos originales" ubicados en la carpeta de proceso "Planos Originales" (PRODUCCION)
-- Requiere haber ejecutado antes la ETAPA 35 (quita los falsos pendientes de TD_LOTE_FINAL_ARCHIVOS).
-- Contexto: ver ETAPA 35. Los 5238 TD_ARCHIVOS_ORIGINAL con dsRutaCompleta LIKE '%\Planos Originales\%' son en realidad paginas
-- que la separacion de imagenes dejo en esa carpeta y que fueron indexadas por error como originales. Su contenido real ya existe
-- como TD_ARCHIVOS_PAGINAS de otro original (mismo dsRutaCompleta), por lo que NO se pierde ningun plano.
--
-- Elimina, SOLO para los falsos originales que:
--   * tienen contenido real equivalente (pdf: pagina con la misma ruta de otro original; jpg: pdf gemelo que lo cumpla),
--   * NO estan en ningun lote final (TD_LOTE_FINAL_ARCHIVOS) -> los finalizados/devueltos quedan para revision manual,
--   * NO tienen paginas en TD_LOTE_FINAL_PAGINAS (no hay salida final generada),
-- los datos dependientes, en este orden:
--   TD_SMP_VALIDACION, TD_001_RESULTADO_IA_ERROR, TD_PAGINA_OCR, TD_ROTACIONES, TD_LOTE_ARCHIVOS, TD_001_RESULTADO_IA,
--   TD_ARCHIVOS_PAGINAS y TD_ARCHIVOS_ORIGINAL.
-- Luego recalcula TD_LOTE.nuCantidadArchivos y elimina los lotes de proceso en estado 1 que quedaron vacios.
-- Cada tabla afectada se respalda en BKP_<tabla>_ETAPA36. Si algun BKP ya existe el script aborta (evita mezclar corridas).
-- Todo corre en una transaccion. @Confirmar = 0 simula (muestra conteos y hace ROLLBACK).
-- Los archivos fisicos en disco NO se tocan (p. ej. "Planos Originales\Planos Originales\" generado el 16/09).

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Confirmar BIT = 0;       -- 0 = simulacion, 1 = confirmar

BEGIN TRAN;

IF OBJECT_ID('BKP_TD_ARCHIVOS_ORIGINAL_ETAPA36') IS NOT NULL
   OR OBJECT_ID('BKP_TD_ARCHIVOS_PAGINAS_ETAPA36') IS NOT NULL
   OR OBJECT_ID('BKP_TD_001_RESULTADO_IA_ETAPA36') IS NOT NULL
   OR OBJECT_ID('BKP_TD_LOTE_ARCHIVOS_ETAPA36') IS NOT NULL
   OR OBJECT_ID('BKP_TD_ROTACIONES_ETAPA36') IS NOT NULL
   OR OBJECT_ID('BKP_TD_SMP_VALIDACION_ETAPA36') IS NOT NULL
   OR OBJECT_ID('BKP_TD_PAGINA_OCR_ETAPA36') IS NOT NULL
   OR OBJECT_ID('BKP_TD_001_RESULTADO_IA_ERROR_ETAPA36') IS NOT NULL
   OR OBJECT_ID('BKP_TD_LOTE_ETAPA36') IS NOT NULL
BEGIN
	ROLLBACK TRAN;
	THROW 50036, 'Ya existen tablas BKP_*_ETAPA36: la ETAPA 36 ya se ejecuto o quedo a medias. Revisar antes de volver a correr.', 1;
END

-- 1) Falsos originales
IF OBJECT_ID('tempdb..#Falsos') IS NOT NULL DROP TABLE #Falsos;
SELECT o.cdArchivo, o.dsExtension, o.dsRutaCompleta,
	   LEFT(o.dsRutaCompleta, LEN(o.dsRutaCompleta) - CHARINDEX('.', REVERSE(o.dsRutaCompleta))) AS dsRutaBase,
	   CAST(0 AS BIT) AS snTieneReal
INTO #Falsos
FROM TD_ARCHIVOS_ORIGINAL o
WHERE o.dsRutaCompleta LIKE '%\Planos Originales\%';
CREATE CLUSTERED INDEX IX_Falsos ON #Falsos (cdArchivo);

-- 2) Contenido real equivalente (igual que ETAPA 35)
UPDATE f SET snTieneReal = 1
FROM #Falsos f
WHERE f.dsExtension = 'pdf'
  AND EXISTS (SELECT 1 FROM TD_ARCHIVOS_PAGINAS p
			  WHERE p.dsRutaCompleta = f.dsRutaCompleta AND p.cdArchivoOriginal <> f.cdArchivo);

UPDATE j SET snTieneReal = 1
FROM #Falsos j
WHERE j.dsExtension = 'jpg'
  AND EXISTS (SELECT 1 FROM #Falsos p WHERE p.dsExtension = 'pdf' AND p.dsRutaBase = j.dsRutaBase AND p.snTieneReal = 1);

-- 3) Originales a eliminar: con contenido real, fuera de lotes finales y sin salida final generada
IF OBJECT_ID('tempdb..#OrigEliminar') IS NOT NULL DROP TABLE #OrigEliminar;
SELECT f.cdArchivo, f.dsExtension
INTO #OrigEliminar
FROM #Falsos f
WHERE f.snTieneReal = 1
  AND NOT EXISTS (SELECT 1 FROM TD_LOTE_FINAL_ARCHIVOS a WHERE a.cdArchivoOriginal = f.cdArchivo)
  AND NOT EXISTS (SELECT 1 FROM TD_ARCHIVOS_PAGINAS p
				  JOIN TD_LOTE_FINAL_PAGINAS l ON l.cdArchivoPagina = p.cdArchivoPagina
				  WHERE p.cdArchivoOriginal = f.cdArchivo);
CREATE CLUSTERED INDEX IX_OrigEliminar ON #OrigEliminar (cdArchivo);

IF OBJECT_ID('tempdb..#PagEliminar') IS NOT NULL DROP TABLE #PagEliminar;
SELECT p.cdArchivoPagina
INTO #PagEliminar
FROM TD_ARCHIVOS_PAGINAS p
JOIN #OrigEliminar o ON o.cdArchivo = p.cdArchivoOriginal;
CREATE CLUSTERED INDEX IX_PagEliminar ON #PagEliminar (cdArchivoPagina);

IF OBJECT_ID('tempdb..#LotesAfectados') IS NOT NULL DROP TABLE #LotesAfectados;
SELECT DISTINCT la.cdLote
INTO #LotesAfectados
FROM TD_LOTE_ARCHIVOS la
JOIN #PagEliminar p ON p.cdArchivoPagina = la.cdArchivoPagina;

-- Resumen (esperado segun analisis tras ETAPA 35: ~4855 originales = 2236 pdf + 2619 jpg, ~4855 paginas)
SELECT (SELECT COUNT(*) FROM #Falsos) AS nuFalsosOriginales,
	   (SELECT COUNT(*) FROM #OrigEliminar) AS nuOriginalesAEliminar,
	   (SELECT COUNT(*) FROM #OrigEliminar WHERE dsExtension = 'pdf') AS nuPdf,
	   (SELECT COUNT(*) FROM #OrigEliminar WHERE dsExtension = 'jpg') AS nuJpg,
	   (SELECT COUNT(*) FROM #Falsos WHERE snTieneReal = 0) AS nuSinContenidoReal_NoSeTocan,
	   (SELECT COUNT(*) FROM #Falsos f WHERE NOT EXISTS (SELECT 1 FROM #OrigEliminar o WHERE o.cdArchivo = f.cdArchivo)) AS nuFalsosQueQuedan_RevisionManual,
	   (SELECT COUNT(*) FROM #PagEliminar) AS nuPaginasAEliminar,
	   (SELECT COUNT(*) FROM #LotesAfectados) AS nuLotesProcesoAfectados;

-- Seguridad: el contenido real que se conserva debe seguir existiendo (paginas de otros originales con la misma ruta)
SELECT COUNT(*) AS nuPaginasReales_ProtegidasPorRuta
FROM TD_ARCHIVOS_PAGINAS p
JOIN #Falsos f ON f.dsRutaCompleta = p.dsRutaCompleta AND f.dsExtension = 'pdf'
WHERE p.cdArchivoOriginal <> f.cdArchivo
  AND f.cdArchivo IN (SELECT cdArchivo FROM #OrigEliminar);

-- 4) Respaldos
SELECT o.*, GETDATE() AS feBackup INTO BKP_TD_ARCHIVOS_ORIGINAL_ETAPA36 FROM TD_ARCHIVOS_ORIGINAL o JOIN #OrigEliminar e ON e.cdArchivo = o.cdArchivo;
SELECT p.*, GETDATE() AS feBackup INTO BKP_TD_ARCHIVOS_PAGINAS_ETAPA36 FROM TD_ARCHIVOS_PAGINAS p JOIN #PagEliminar e ON e.cdArchivoPagina = p.cdArchivoPagina;
SELECT r.*, GETDATE() AS feBackup INTO BKP_TD_001_RESULTADO_IA_ETAPA36 FROM TD_001_RESULTADO_IA r JOIN #PagEliminar e ON e.cdArchivoPagina = r.cdArchivoPagina;
SELECT x.*, GETDATE() AS feBackup INTO BKP_TD_LOTE_ARCHIVOS_ETAPA36 FROM TD_LOTE_ARCHIVOS x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
SELECT x.*, GETDATE() AS feBackup INTO BKP_TD_ROTACIONES_ETAPA36 FROM TD_ROTACIONES x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
SELECT x.*, GETDATE() AS feBackup INTO BKP_TD_SMP_VALIDACION_ETAPA36 FROM TD_SMP_VALIDACION x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
SELECT x.*, GETDATE() AS feBackup INTO BKP_TD_PAGINA_OCR_ETAPA36 FROM TD_PAGINA_OCR x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
SELECT x.*, GETDATE() AS feBackup INTO BKP_TD_001_RESULTADO_IA_ERROR_ETAPA36 FROM TD_001_RESULTADO_IA_ERROR x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;

-- 5) Eliminar en orden de dependencia
DELETE x FROM TD_SMP_VALIDACION x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
DELETE x FROM TD_001_RESULTADO_IA_ERROR x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
DELETE x FROM TD_PAGINA_OCR x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
DELETE x FROM TD_ROTACIONES x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
DELETE x FROM TD_LOTE_ARCHIVOS x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
DELETE x FROM TD_001_RESULTADO_IA x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
DELETE x FROM TD_ARCHIVOS_PAGINAS x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
DELETE x FROM TD_ARCHIVOS_ORIGINAL x JOIN #OrigEliminar e ON e.cdArchivo = x.cdArchivo;

-- 6) Lotes de proceso: recalcular cantidad y eliminar los pendientes de preparar que quedaron vacios
UPDATE l
SET l.nuCantidadArchivos = (SELECT COUNT(*) FROM TD_LOTE_ARCHIVOS x WHERE x.cdLote = l.cdLote),
	l.feUltimoCambio = GETDATE()
FROM TD_LOTE l
WHERE l.cdLote IN (SELECT cdLote FROM #LotesAfectados);

IF OBJECT_ID('tempdb..#LotesVacios') IS NOT NULL DROP TABLE #LotesVacios;
SELECT l.cdLote
INTO #LotesVacios
FROM TD_LOTE l
WHERE l.cdLote IN (SELECT cdLote FROM #LotesAfectados)
  AND l.cdEstadoLote = 1
  AND NOT EXISTS (SELECT 1 FROM TD_LOTE_ARCHIVOS x WHERE x.cdLote = l.cdLote)
  AND NOT EXISTS (SELECT 1 FROM TD_001_RESULTADO_IA x WHERE x.cdLote = l.cdLote)
  AND NOT EXISTS (SELECT 1 FROM TD_SMP_VALIDACION x WHERE x.cdLote = l.cdLote)
  AND NOT EXISTS (SELECT 1 FROM TD_001_RESULTADO_IA_ERROR x WHERE x.cdLote = l.cdLote)
  AND NOT EXISTS (SELECT 1 FROM TD_BATCH_TRACKING x WHERE x.cdLote = l.cdLote);

SELECT l.*, GETDATE() AS feBackup INTO BKP_TD_LOTE_ETAPA36 FROM TD_LOTE l JOIN #LotesVacios v ON v.cdLote = l.cdLote;
DELETE l FROM TD_LOTE l JOIN #LotesVacios v ON v.cdLote = l.cdLote;

-- 7) Verificacion
SELECT (SELECT COUNT(*) FROM #LotesVacios) AS nuLotesVaciosEliminados,
	   (SELECT COUNT(*) FROM TD_LOTE l JOIN #LotesAfectados a ON a.cdLote = l.cdLote) AS nuLotesAfectadosQueQuedan;

SELECT l.cdLote, l.dsNombreLote, l.cdEstadoLote, l.nuCantidadArchivos,
	   (SELECT COUNT(*) FROM TD_LOTE_ARCHIVOS x WHERE x.cdLote = l.cdLote) AS nuArchivosReales
FROM TD_LOTE l
WHERE l.cdLote IN (SELECT cdLote FROM #LotesAfectados)
ORDER BY l.cdLote;

-- Deben ser 0: restos de lo eliminado
SELECT (SELECT COUNT(*) FROM TD_ARCHIVOS_ORIGINAL o JOIN #OrigEliminar e ON e.cdArchivo = o.cdArchivo) AS nuOriginalesRestantes,
	   (SELECT COUNT(*) FROM TD_ARCHIVOS_PAGINAS p JOIN #PagEliminar e ON e.cdArchivoPagina = p.cdArchivoPagina) AS nuPaginasRestantes,
	   (SELECT COUNT(*) FROM TD_001_RESULTADO_IA r JOIN #PagEliminar e ON e.cdArchivoPagina = r.cdArchivoPagina) AS nuIARestantes,
	   (SELECT COUNT(*) FROM TD_LOTE_ARCHIVOS r JOIN #PagEliminar e ON e.cdArchivoPagina = r.cdArchivoPagina) AS nuLoteArchivosRestantes;

-- Falsos que quedan (finalizados/devueltos o sin contenido real): revisar manualmente
SELECT (SELECT COUNT(*) FROM #Falsos f WHERE EXISTS (SELECT 1 FROM TD_ARCHIVOS_ORIGINAL o WHERE o.cdArchivo = f.cdArchivo)) AS nuFalsosQueQuedan,
	   (SELECT COUNT(DISTINCT a.cdArchivoOriginal) FROM TD_LOTE_FINAL_ARCHIVOS a JOIN #Falsos f ON f.cdArchivo = a.cdArchivoOriginal WHERE a.cdEstado = 1) AS nuAunPendientesEnLoteFinal;

IF @Confirmar = 1
BEGIN
	COMMIT TRAN;
	PRINT 'Limpieza de falsos originales confirmada.';
END
ELSE
BEGIN
	ROLLBACK TRAN;
	PRINT 'Simulacion: se hizo ROLLBACK, no se modifico nada.';
END
GO
