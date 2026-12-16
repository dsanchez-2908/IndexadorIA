-- ETAPA 37: Baja de los "falsos originales" de "Planos Originales" que ya fueron FINALIZADOS por los usuarios (PRODUCCION)
-- Requiere ETAPA 35 y 36 ejecutadas. Tras ellas quedan los falsos originales finalizados (TD_LOTE_FINAL_PAGINAS) que generaron una
-- salida final DUPLICADA: el plano real equivalente (otro TD_ARCHIVOS_ORIGINAL con una pagina de la misma ruta) tiene su propia salida final.
--
-- Este script SIEMPRE muestra, antes de borrar, el listado de revision (nombre final del falso vs nombre final del real) y la lista de
-- archivos fisicos en disco a eliminar. REVISAR ese listado antes de usar @Confirmar = 1: el nombre del falso a veces difiere del real
-- (el usuario pudo haber corregido expediente/parcela) y en ese caso puede convenir conservar el dato del falso.
--
-- Solo se dan de baja los falsos que tengan al menos un equivalente real YA FINALIZADO (en TD_LOTE_FINAL_PAGINAS).
-- Los falsos cuyo equivalente real aun esta pendiente NO se tocan (su salida final seria la unica).
--
-- Elimina: TD_LOTE_FINAL_PAGINAS, TD_LOTE_FINAL_ARCHIVOS, TD_SMP_VALIDACION, TD_001_RESULTADO_IA_ERROR, TD_PAGINA_OCR, TD_ROTACIONES,
--          TD_LOTE_ARCHIVOS, TD_001_RESULTADO_IA, TD_ARCHIVOS_PAGINAS y TD_ARCHIVOS_ORIGINAL de esos falsos; recalcula TD_LOTE_FINAL.nuCantidadArchivos.
-- Cada tabla se respalda en BKP_<tabla>_ETAPA37. Si algun BKP ya existe el script aborta.
-- Los archivos fisicos NO se tocan: se listan para borrado manual.
-- Todo corre en una transaccion. @Confirmar = 0 simula (muestra listados y hace ROLLBACK).

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Confirmar BIT = 0;       -- 0 = simulacion, 1 = confirmar

BEGIN TRAN;

IF OBJECT_ID('BKP_TD_ARCHIVOS_ORIGINAL_ETAPA37') IS NOT NULL
   OR OBJECT_ID('BKP_TD_ARCHIVOS_PAGINAS_ETAPA37') IS NOT NULL
   OR OBJECT_ID('BKP_TD_001_RESULTADO_IA_ETAPA37') IS NOT NULL
   OR OBJECT_ID('BKP_TD_LOTE_ARCHIVOS_ETAPA37') IS NOT NULL
   OR OBJECT_ID('BKP_TD_ROTACIONES_ETAPA37') IS NOT NULL
   OR OBJECT_ID('BKP_TD_SMP_VALIDACION_ETAPA37') IS NOT NULL
   OR OBJECT_ID('BKP_TD_PAGINA_OCR_ETAPA37') IS NOT NULL
   OR OBJECT_ID('BKP_TD_001_RESULTADO_IA_ERROR_ETAPA37') IS NOT NULL
   OR OBJECT_ID('BKP_TD_LOTE_FINAL_PAGINAS_ETAPA37') IS NOT NULL
   OR OBJECT_ID('BKP_TD_LOTE_FINAL_ARCHIVOS_ETAPA37') IS NOT NULL
BEGIN
	ROLLBACK TRAN;
	THROW 50037, 'Ya existen tablas BKP_*_ETAPA37: la ETAPA 37 ya se ejecuto o quedo a medias. Revisar antes de volver a correr.', 1;
END

-- 1) Falsos originales que siguen existiendo
IF OBJECT_ID('tempdb..#Falsos') IS NOT NULL DROP TABLE #Falsos;
SELECT o.cdArchivo, o.dsRutaCompleta
INTO #Falsos
FROM TD_ARCHIVOS_ORIGINAL o
WHERE o.dsRutaCompleta LIKE '%\Planos Originales\%';
CREATE CLUSTERED INDEX IX_Falsos ON #Falsos (cdArchivo);

-- 2) Pares falso -> pagina real equivalente ya finalizada
IF OBJECT_ID('tempdb..#Pares') IS NOT NULL DROP TABLE #Pares;
SELECT f.cdArchivo AS cdFalso, r.cdArchivoOriginal AS cdRealOriginal, r.cdArchivoPagina AS cdPaginaReal,
	   rl.cdLoteFinal AS cdLoteFinalReal, rl.dsNombreArchivoFinal AS dsNombreFinalReal, rl.dsRutaArchivoFinal AS dsRutaFinalReal
INTO #Pares
FROM #Falsos f
JOIN TD_ARCHIVOS_PAGINAS r ON r.dsRutaCompleta = f.dsRutaCompleta AND r.cdArchivoOriginal <> f.cdArchivo
JOIN TD_LOTE_FINAL_PAGINAS rl ON rl.cdArchivoPagina = r.cdArchivoPagina;
CREATE CLUSTERED INDEX IX_Pares ON #Pares (cdFalso);

-- 3) Originales a eliminar: tienen equivalente real finalizado
IF OBJECT_ID('tempdb..#OrigEliminar') IS NOT NULL DROP TABLE #OrigEliminar;
SELECT DISTINCT cdFalso AS cdArchivo
INTO #OrigEliminar
FROM #Pares;
CREATE CLUSTERED INDEX IX_OrigEliminar ON #OrigEliminar (cdArchivo);

IF OBJECT_ID('tempdb..#PagEliminar') IS NOT NULL DROP TABLE #PagEliminar;
SELECT p.cdArchivoPagina
INTO #PagEliminar
FROM TD_ARCHIVOS_PAGINAS p
JOIN #OrigEliminar o ON o.cdArchivo = p.cdArchivoOriginal;
CREATE CLUSTERED INDEX IX_PagEliminar ON #PagEliminar (cdArchivoPagina);

IF OBJECT_ID('tempdb..#LotesFinalAfectados') IS NOT NULL DROP TABLE #LotesFinalAfectados;
SELECT DISTINCT cdLoteFinal
INTO #LotesFinalAfectados
FROM (SELECT cdLoteFinal FROM TD_LOTE_FINAL_ARCHIVOS WHERE cdArchivoOriginal IN (SELECT cdArchivo FROM #OrigEliminar)
	  UNION
	  SELECT lp.cdLoteFinal FROM TD_LOTE_FINAL_PAGINAS lp JOIN #PagEliminar p ON p.cdArchivoPagina = lp.cdArchivoPagina) x;

IF OBJECT_ID('tempdb..#LotesProcesoAfectados') IS NOT NULL DROP TABLE #LotesProcesoAfectados;
SELECT DISTINCT la.cdLote
INTO #LotesProcesoAfectados
FROM TD_LOTE_ARCHIVOS la
JOIN #PagEliminar p ON p.cdArchivoPagina = la.cdArchivoPagina;

-- Resumen
SELECT (SELECT COUNT(*) FROM #Falsos) AS nuFalsosExistentes,
	   (SELECT COUNT(*) FROM #OrigEliminar) AS nuOriginalesAEliminar,
	   (SELECT COUNT(*) FROM #Falsos f WHERE NOT EXISTS (SELECT 1 FROM #OrigEliminar o WHERE o.cdArchivo = f.cdArchivo)) AS nuFalsosQueQuedan_RevisionManual,
	   (SELECT COUNT(*) FROM #PagEliminar) AS nuPaginasAEliminar,
	   (SELECT COUNT(*) FROM TD_LOTE_FINAL_PAGINAS lp JOIN #PagEliminar p ON p.cdArchivoPagina = lp.cdArchivoPagina) AS nuSalidasFinalesFalsas,
	   (SELECT COUNT(*) FROM TD_LOTE_FINAL_ARCHIVOS a JOIN #OrigEliminar o ON o.cdArchivo = a.cdArchivoOriginal) AS nuLoteFinalArchivosAEliminar;

-- 4) LISTADO DE REVISION: salida del falso vs salida del real (mismo plano)
SELECT lp.cdLoteFinal AS cdLoteFinalFalso, lp.cdArchivoPagina AS cdPaginaFalsa, lp.cdUsuario,
	   lp.dsNombreArchivoFinal AS dsNombreFinalFalso,
	   pr.cdLoteFinalReal, pr.dsNombreFinalReal,
	   CASE WHEN pr.dsNombreFinalReal = lp.dsNombreArchivoFinal THEN 'IGUAL' ELSE 'DISTINTO' END AS snNombre,
	   lp.dsRutaArchivoFinal AS dsCarpetaFalso
FROM TD_LOTE_FINAL_PAGINAS lp
JOIN TD_ARCHIVOS_PAGINAS p ON p.cdArchivoPagina = lp.cdArchivoPagina
JOIN #Pares pr ON pr.cdFalso = p.cdArchivoOriginal
ORDER BY CASE WHEN pr.dsNombreFinalReal = lp.dsNombreArchivoFinal THEN 1 ELSE 0 END, lp.cdArchivoPagina;

-- Cantidad de nombres iguales / distintos (pares)
SELECT CASE WHEN pr.dsNombreFinalReal = lp.dsNombreArchivoFinal THEN 'IGUAL' ELSE 'DISTINTO' END AS snNombre, COUNT(*) AS nuPares
FROM TD_LOTE_FINAL_PAGINAS lp
JOIN TD_ARCHIVOS_PAGINAS p ON p.cdArchivoPagina = lp.cdArchivoPagina
JOIN #Pares pr ON pr.cdFalso = p.cdArchivoOriginal
GROUP BY CASE WHEN pr.dsNombreFinalReal = lp.dsNombreArchivoFinal THEN 'IGUAL' ELSE 'DISTINTO' END;

-- 5) Archivos fisicos de salida del falso a borrar manualmente (los que NO coinciden en carpeta+nombre con una salida real)
SELECT DISTINCT lp.dsRutaArchivoFinal AS dsCarpeta, lp.dsNombreArchivoFinal AS dsArchivo
FROM TD_LOTE_FINAL_PAGINAS lp
JOIN #PagEliminar p ON p.cdArchivoPagina = lp.cdArchivoPagina
WHERE NOT EXISTS (SELECT 1 FROM #Pares pr
				  WHERE pr.dsNombreFinalReal = lp.dsNombreArchivoFinal AND pr.dsRutaFinalReal = lp.dsRutaArchivoFinal)
ORDER BY lp.dsRutaArchivoFinal, lp.dsNombreArchivoFinal;

-- 6) Respaldos
SELECT o.*, GETDATE() AS feBackup INTO BKP_TD_ARCHIVOS_ORIGINAL_ETAPA37 FROM TD_ARCHIVOS_ORIGINAL o JOIN #OrigEliminar e ON e.cdArchivo = o.cdArchivo;
SELECT p.*, GETDATE() AS feBackup INTO BKP_TD_ARCHIVOS_PAGINAS_ETAPA37 FROM TD_ARCHIVOS_PAGINAS p JOIN #PagEliminar e ON e.cdArchivoPagina = p.cdArchivoPagina;
SELECT r.*, GETDATE() AS feBackup INTO BKP_TD_001_RESULTADO_IA_ETAPA37 FROM TD_001_RESULTADO_IA r JOIN #PagEliminar e ON e.cdArchivoPagina = r.cdArchivoPagina;
SELECT x.*, GETDATE() AS feBackup INTO BKP_TD_LOTE_ARCHIVOS_ETAPA37 FROM TD_LOTE_ARCHIVOS x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
SELECT x.*, GETDATE() AS feBackup INTO BKP_TD_ROTACIONES_ETAPA37 FROM TD_ROTACIONES x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
SELECT x.*, GETDATE() AS feBackup INTO BKP_TD_SMP_VALIDACION_ETAPA37 FROM TD_SMP_VALIDACION x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
SELECT x.*, GETDATE() AS feBackup INTO BKP_TD_PAGINA_OCR_ETAPA37 FROM TD_PAGINA_OCR x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
SELECT x.*, GETDATE() AS feBackup INTO BKP_TD_001_RESULTADO_IA_ERROR_ETAPA37 FROM TD_001_RESULTADO_IA_ERROR x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
SELECT x.*, GETDATE() AS feBackup INTO BKP_TD_LOTE_FINAL_PAGINAS_ETAPA37 FROM TD_LOTE_FINAL_PAGINAS x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
SELECT x.*, GETDATE() AS feBackup INTO BKP_TD_LOTE_FINAL_ARCHIVOS_ETAPA37 FROM TD_LOTE_FINAL_ARCHIVOS x JOIN #OrigEliminar e ON e.cdArchivo = x.cdArchivoOriginal;

-- 7) Eliminar en orden de dependencia
DELETE x FROM TD_LOTE_FINAL_PAGINAS x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
DELETE x FROM TD_LOTE_FINAL_ARCHIVOS x JOIN #OrigEliminar e ON e.cdArchivo = x.cdArchivoOriginal;
DELETE x FROM TD_SMP_VALIDACION x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
DELETE x FROM TD_001_RESULTADO_IA_ERROR x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
DELETE x FROM TD_PAGINA_OCR x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
DELETE x FROM TD_ROTACIONES x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
DELETE x FROM TD_LOTE_ARCHIVOS x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
DELETE x FROM TD_001_RESULTADO_IA x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
DELETE x FROM TD_ARCHIVOS_PAGINAS x JOIN #PagEliminar e ON e.cdArchivoPagina = x.cdArchivoPagina;
DELETE x FROM TD_ARCHIVOS_ORIGINAL x JOIN #OrigEliminar e ON e.cdArchivo = x.cdArchivo;

-- 8) Recalcular cantidades de lotes finales y de proceso
UPDATE l
SET l.nuCantidadArchivos = (SELECT COUNT(*) FROM TD_LOTE_FINAL_ARCHIVOS x WHERE x.cdLoteFinal = l.cdLoteFinal),
	l.feUltimoCambio = GETDATE()
FROM TD_LOTE_FINAL l
WHERE l.cdLoteFinal IN (SELECT cdLoteFinal FROM #LotesFinalAfectados);

UPDATE l
SET l.nuCantidadArchivos = (SELECT COUNT(*) FROM TD_LOTE_ARCHIVOS x WHERE x.cdLote = l.cdLote),
	l.feUltimoCambio = GETDATE()
FROM TD_LOTE l
WHERE l.cdLote IN (SELECT cdLote FROM #LotesProcesoAfectados);

-- 9) Verificacion
SELECT l.cdLoteFinal, l.dsNombreLote, l.cdEstadoLote, l.nuCantidadArchivos,
	   (SELECT COUNT(*) FROM TD_LOTE_FINAL_ARCHIVOS a WHERE a.cdLoteFinal = l.cdLoteFinal) AS nuArchivosReales,
	   (SELECT COUNT(*) FROM TD_LOTE_FINAL_ARCHIVOS a WHERE a.cdLoteFinal = l.cdLoteFinal AND a.cdEstado = 1) AS nuPendientes
FROM TD_LOTE_FINAL l
WHERE l.cdLoteFinal IN (SELECT cdLoteFinal FROM #LotesFinalAfectados)
ORDER BY l.cdLoteFinal;

SELECT (SELECT COUNT(*) FROM TD_ARCHIVOS_ORIGINAL o JOIN #OrigEliminar e ON e.cdArchivo = o.cdArchivo) AS nuOriginalesRestantes,
	   (SELECT COUNT(*) FROM TD_ARCHIVOS_PAGINAS p JOIN #PagEliminar e ON e.cdArchivoPagina = p.cdArchivoPagina) AS nuPaginasRestantes,
	   (SELECT COUNT(*) FROM TD_LOTE_FINAL_PAGINAS p JOIN #PagEliminar e ON e.cdArchivoPagina = p.cdArchivoPagina) AS nuSalidasFinalesRestantes,
	   (SELECT COUNT(*) FROM TD_ARCHIVOS_ORIGINAL WHERE dsRutaCompleta LIKE '%\Planos Originales\%') AS nuFalsosQueQuedan;

IF @Confirmar = 1
BEGIN
	COMMIT TRAN;
	PRINT 'Baja de falsos originales finalizados confirmada. Borrar manualmente los archivos listados en el punto 5.';
END
ELSE
BEGIN
	ROLLBACK TRAN;
	PRINT 'Simulacion: se hizo ROLLBACK, no se modifico nada.';
END
GO
