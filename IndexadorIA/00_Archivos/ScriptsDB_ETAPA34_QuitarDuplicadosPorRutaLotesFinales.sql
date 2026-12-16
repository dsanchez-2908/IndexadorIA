-- ETAPA 34: Quitar de los lotes finales los archivos originales DUPLICADOS por ruta (PRODUCCION)
-- Causa: la misma ruta fue indexada dos veces en TD_ARCHIVOS_ORIGINAL (altas 29/09 y 01-02/10), por lo que
-- existen dos cdArchivo con la misma dsRutaCompleta y ambos quedaron en los lotes finales.
--
-- Por cada ruta duplicada que tenga registros en los lotes indicados se CONSERVA un registro:
--   1) el que ya esta finalizado (cdEstado = 2); si no hay,
--   2) el pendiente (cdEstado = 1) con menor cdArchivo.
-- Se ELIMINAN de TD_LOTE_FINAL_ARCHIVOS los demas registros PENDIENTES (cdEstado = 1) que esten en los lotes indicados,
-- siempre que ninguna de sus paginas haya sido incluida ya en TD_LOTE_FINAL_PAGINAS.
-- NO se tocan: registros finalizados (2) o devueltos (3), ni TD_ARCHIVOS_ORIGINAL / paginas / resultados.
-- Las filas eliminadas se guardan en BKP_TD_LOTE_FINAL_ARCHIVOS_ETAPA34 (con el cdArchivo conservado).
-- Luego se recalcula nuCantidadArchivos y se finalizan los lotes que quedan sin pendientes.
-- Todo corre en una transaccion. @Confirmar = 0 simula (muestra conteos y hace ROLLBACK).

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Confirmar BIT = 0;       -- 0 = simulacion, 1 = confirmar

IF OBJECT_ID('tempdb..#Lotes') IS NOT NULL DROP TABLE #Lotes;
CREATE TABLE #Lotes (cdLoteFinal INT NOT NULL PRIMARY KEY);
INSERT INTO #Lotes VALUES (163), (164);

BEGIN TRAN;

-- 1) Rutas duplicadas en TD_ARCHIVOS_ORIGINAL
IF OBJECT_ID('tempdb..#RutasDup') IS NOT NULL DROP TABLE #RutasDup;
SELECT dsRutaCompleta
INTO #RutasDup
FROM TD_ARCHIVOS_ORIGINAL
GROUP BY dsRutaCompleta
HAVING COUNT(*) > 1;

-- 2) Todos los registros de lote final (de cualquier lote) de esas rutas, con su orden de prioridad
IF OBJECT_ID('tempdb..#Copias') IS NOT NULL DROP TABLE #Copias;
SELECT a.cdLoteFinalArchivo, a.cdLoteFinal, a.cdArchivoOriginal, a.cdEstado, o.dsRutaCompleta,
	   CASE WHEN a.cdLoteFinal IN (SELECT cdLoteFinal FROM #Lotes) THEN 1 ELSE 0 END AS snEnLotes
INTO #Copias
FROM TD_LOTE_FINAL_ARCHIVOS a
JOIN TD_ARCHIVOS_ORIGINAL o ON o.cdArchivo = a.cdArchivoOriginal
JOIN #RutasDup d ON d.dsRutaCompleta = o.dsRutaCompleta;

-- Solo rutas con al menos un registro en los lotes indicados
DELETE c FROM #Copias c
WHERE NOT EXISTS (SELECT 1 FROM #Copias x WHERE x.dsRutaCompleta = c.dsRutaCompleta AND x.snEnLotes = 1);

IF OBJECT_ID('tempdb..#Ranking') IS NOT NULL DROP TABLE #Ranking;
SELECT c.*, ROW_NUMBER() OVER (PARTITION BY c.dsRutaCompleta
							   ORDER BY CASE c.cdEstado WHEN 2 THEN 0 WHEN 1 THEN 1 ELSE 2 END, c.cdArchivoOriginal, c.cdLoteFinalArchivo) AS nuOrden
INTO #Ranking
FROM #Copias c;
CREATE CLUSTERED INDEX IX_Ranking ON #Ranking (cdLoteFinalArchivo);

-- 3) Registros a eliminar: pendientes, en los lotes indicados, que no son el conservado y sin paginas ya finalizadas
IF OBJECT_ID('tempdb..#Eliminar') IS NOT NULL DROP TABLE #Eliminar;
SELECT r.cdLoteFinalArchivo, r.cdLoteFinal, r.cdArchivoOriginal, r.dsRutaCompleta,
	   k.cdArchivoOriginal AS cdArchivoOriginalConservado
INTO #Eliminar
FROM #Ranking r
JOIN #Ranking k ON k.dsRutaCompleta = r.dsRutaCompleta AND k.nuOrden = 1
WHERE r.nuOrden > 1
  AND r.cdEstado = 1
  AND r.snEnLotes = 1
  AND NOT EXISTS (SELECT 1 FROM TD_ARCHIVOS_PAGINAS p
				  JOIN TD_LOTE_FINAL_PAGINAS f ON f.cdArchivoPagina = p.cdArchivoPagina
				  WHERE p.cdArchivoOriginal = r.cdArchivoOriginal);
CREATE CLUSTERED INDEX IX_Eliminar ON #Eliminar (cdLoteFinalArchivo);

-- Resumen
SELECT (SELECT COUNT(DISTINCT dsRutaCompleta) FROM #Ranking) AS nuRutasAnalizadas,
	   (SELECT COUNT(*) FROM #Eliminar) AS nuPendientesAEliminar,
	   (SELECT COUNT(*) FROM #Ranking WHERE nuOrden > 1 AND cdEstado = 2) AS nuFinalizadosDuplicados_NoSeTocan,
	   (SELECT COUNT(*) FROM #Ranking WHERE nuOrden > 1 AND cdEstado = 1 AND snEnLotes = 1
		   AND cdLoteFinalArchivo NOT IN (SELECT cdLoteFinalArchivo FROM #Eliminar)) AS nuPendientesOmitidos_PaginasYaFinalizadas;

SELECT cdLoteFinal, COUNT(*) AS nuAEliminar FROM #Eliminar GROUP BY cdLoteFinal ORDER BY cdLoteFinal;

-- 4) Respaldo
IF OBJECT_ID('BKP_TD_LOTE_FINAL_ARCHIVOS_ETAPA34') IS NULL
BEGIN
	CREATE TABLE BKP_TD_LOTE_FINAL_ARCHIVOS_ETAPA34
	(
		cdLoteFinalArchivo          INT NOT NULL,
		cdLoteFinal                 INT NOT NULL,
		cdArchivoOriginal           INT NOT NULL,
		cdEstado                    INT NOT NULL,
		feFinalizacion              DATETIME NULL,
		feUltimoCambio              DATETIME NULL,
		cdArchivoOriginalConservado INT NULL,
		feBackup                    DATETIME NOT NULL
	);
END

INSERT INTO BKP_TD_LOTE_FINAL_ARCHIVOS_ETAPA34
	(cdLoteFinalArchivo, cdLoteFinal, cdArchivoOriginal, cdEstado, feFinalizacion, feUltimoCambio, cdArchivoOriginalConservado, feBackup)
SELECT a.cdLoteFinalArchivo, a.cdLoteFinal, a.cdArchivoOriginal, a.cdEstado, a.feFinalizacion, a.feUltimoCambio,
	   e.cdArchivoOriginalConservado, GETDATE()
FROM TD_LOTE_FINAL_ARCHIVOS a
JOIN #Eliminar e ON e.cdLoteFinalArchivo = a.cdLoteFinalArchivo;

-- 5) Eliminar
DELETE a
FROM TD_LOTE_FINAL_ARCHIVOS a
JOIN #Eliminar e ON e.cdLoteFinalArchivo = a.cdLoteFinalArchivo
WHERE a.cdEstado = 1;

-- 6) Recalcular cantidad y finalizar lotes sin pendientes
UPDATE l
SET l.nuCantidadArchivos = (SELECT COUNT(*) FROM TD_LOTE_FINAL_ARCHIVOS x WHERE x.cdLoteFinal = l.cdLoteFinal),
	l.feUltimoCambio = GETDATE()
FROM TD_LOTE_FINAL l
WHERE l.cdLoteFinal IN (SELECT DISTINCT cdLoteFinal FROM #Eliminar);

UPDATE l
SET l.cdEstadoLote = 2, l.feFinalizacion = ISNULL(l.feFinalizacion, GETDATE()), l.feUltimoCambio = GETDATE()
FROM TD_LOTE_FINAL l
WHERE l.cdLoteFinal IN (SELECT DISTINCT cdLoteFinal FROM #Eliminar)
  AND l.cdEstadoLote = 1
  AND NOT EXISTS (SELECT 1 FROM TD_LOTE_FINAL_ARCHIVOS x WHERE x.cdLoteFinal = l.cdLoteFinal AND x.cdEstado = 1);

-- 7) Verificacion
SELECT l.cdLoteFinal, l.dsNombreLote, l.cdEstadoLote, l.nuCantidadArchivos,
	   (SELECT COUNT(*) FROM TD_LOTE_FINAL_ARCHIVOS a WHERE a.cdLoteFinal = l.cdLoteFinal) AS nuArchivosReales,
	   (SELECT COUNT(*) FROM TD_LOTE_FINAL_ARCHIVOS a WHERE a.cdLoteFinal = l.cdLoteFinal AND a.cdEstado = 1) AS nuPendientes,
	   (SELECT COUNT(*) FROM TD_LOTE_FINAL_ARCHIVOS a WHERE a.cdLoteFinal = l.cdLoteFinal AND a.cdEstado = 2) AS nuFinalizados
FROM TD_LOTE_FINAL l
JOIN #Lotes t ON t.cdLoteFinal = l.cdLoteFinal
ORDER BY l.cdLoteFinal;

-- Pendientes que siguen repetidos por ruta dentro de los lotes (deberia ser 0)
SELECT COUNT(*) AS nuRutasPendientesRepetidas
FROM (
	SELECT o.dsRutaCompleta
	FROM TD_LOTE_FINAL_ARCHIVOS a
	JOIN #Lotes t ON t.cdLoteFinal = a.cdLoteFinal
	JOIN TD_ARCHIVOS_ORIGINAL o ON o.cdArchivo = a.cdArchivoOriginal
	WHERE a.cdEstado = 1
	GROUP BY o.dsRutaCompleta
	HAVING COUNT(*) > 1
) z;

IF @Confirmar = 1
BEGIN
	COMMIT TRAN;
	PRINT 'Duplicados eliminados y confirmados.';
END
ELSE
BEGIN
	ROLLBACK TRAN;
	PRINT 'Simulacion: se hizo ROLLBACK, no se modifico nada.';
END
GO
