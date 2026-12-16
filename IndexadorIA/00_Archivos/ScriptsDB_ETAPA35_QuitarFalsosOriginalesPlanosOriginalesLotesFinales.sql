-- ETAPA 35: Quitar de los lotes finales los "falsos originales" ubicados en la carpeta de proceso "Planos Originales" (PRODUCCION)
-- Causa: el 15/09 (alta masiva, usuario 1) FrmIngresoArchivos indexo con subcarpetas los PDF/JPG de pagina que la separacion de imagenes
-- habia generado en "...\Planos Originales\" y los registro como TD_ARCHIVOS_ORIGINAL (2619 pdf + 2619 jpg = 5238).
-- Luego fueron procesados (paginas anidadas "Planos Originales\Planos Originales\", IA, rotaciones, SMP) y la ETAPA 30
-- (BKP_TD_001_RESULTADO_IA_Control1) los incluyo en los lotes finales 182, 194 y 195.
-- Cada falso PDF tiene su contenido real en TD_ARCHIVOS_PAGINAS (mismo dsRutaCompleta, cdArchivoOriginal = original real) y cada JPG tiene un PDF gemelo.
--
-- Este script SOLO toca TD_LOTE_FINAL_ARCHIVOS (+ recalculo de TD_LOTE_FINAL):
--   * Elimina los registros PENDIENTES (cdEstado = 1) de falsos originales sin paginas en TD_LOTE_FINAL_PAGINAS
--     y que tengan contenido real equivalente (pdf: pagina con la misma ruta de otro original; jpg: pdf gemelo con esa condicion).
--   * NO se tocan: finalizados (2) / devueltos (3), TD_LOTE_FINAL_PAGINAS, TD_ARCHIVOS_ORIGINAL, TD_ARCHIVOS_PAGINAS ni resultados IA.
--   * Las filas eliminadas se guardan en BKP_TD_LOTE_FINAL_ARCHIVOS_ETAPA35.
-- Los falsos ya finalizados (salidas finales duplicadas) se listan al final para revision manual.
-- Todo corre en una transaccion. @Confirmar = 0 simula (muestra conteos y hace ROLLBACK).
-- Conviene ejecutarlo cuando los usuarios de los lotes 182, 194 y 195 no esten finalizando planos.

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Confirmar BIT = 0;       -- 0 = simulacion, 1 = confirmar

BEGIN TRAN;

-- 1) Falsos originales
IF OBJECT_ID('tempdb..#Falsos') IS NOT NULL DROP TABLE #Falsos;
SELECT o.cdArchivo, o.dsExtension, o.dsRutaCompleta,
	   LEFT(o.dsRutaCompleta, LEN(o.dsRutaCompleta) - CHARINDEX('.', REVERSE(o.dsRutaCompleta))) AS dsRutaBase,
	   CAST(0 AS BIT) AS snTieneReal
INTO #Falsos
FROM TD_ARCHIVOS_ORIGINAL o
WHERE o.dsRutaCompleta LIKE '%\Planos Originales\%';
CREATE CLUSTERED INDEX IX_Falsos ON #Falsos (cdArchivo);

-- 2) Contenido real equivalente: pdf con pagina de otro original con la misma ruta; jpg con pdf gemelo que cumpla lo anterior
UPDATE f SET snTieneReal = 1
FROM #Falsos f
WHERE f.dsExtension = 'pdf'
  AND EXISTS (SELECT 1 FROM TD_ARCHIVOS_PAGINAS p
			  WHERE p.dsRutaCompleta = f.dsRutaCompleta AND p.cdArchivoOriginal <> f.cdArchivo);

UPDATE j SET snTieneReal = 1
FROM #Falsos j
WHERE j.dsExtension = 'jpg'
  AND EXISTS (SELECT 1 FROM #Falsos p WHERE p.dsExtension = 'pdf' AND p.dsRutaBase = j.dsRutaBase AND p.snTieneReal = 1);

-- 3) Registros a eliminar
IF OBJECT_ID('tempdb..#Eliminar') IS NOT NULL DROP TABLE #Eliminar;
SELECT a.cdLoteFinalArchivo, a.cdLoteFinal, a.cdArchivoOriginal, f.dsExtension
INTO #Eliminar
FROM TD_LOTE_FINAL_ARCHIVOS a
JOIN #Falsos f ON f.cdArchivo = a.cdArchivoOriginal
WHERE a.cdEstado = 1
  AND f.snTieneReal = 1
  AND NOT EXISTS (SELECT 1 FROM TD_ARCHIVOS_PAGINAS p
				  JOIN TD_LOTE_FINAL_PAGINAS l ON l.cdArchivoPagina = p.cdArchivoPagina
				  WHERE p.cdArchivoOriginal = f.cdArchivo);
CREATE CLUSTERED INDEX IX_Eliminar ON #Eliminar (cdLoteFinalArchivo);

-- Resumen (esperado segun analisis: 2237 pdf + 2619 jpg = 4856)
SELECT (SELECT COUNT(*) FROM #Falsos) AS nuFalsosOriginales,
	   (SELECT COUNT(*) FROM #Falsos WHERE snTieneReal = 0) AS nuFalsosSinContenidoReal_NoSeTocan,
	   (SELECT COUNT(*) FROM #Eliminar) AS nuPendientesAEliminar,
	   (SELECT COUNT(*) FROM #Eliminar WHERE dsExtension = 'pdf') AS nuPdf,
	   (SELECT COUNT(*) FROM #Eliminar WHERE dsExtension = 'jpg') AS nuJpg;

SELECT cdLoteFinal, COUNT(*) AS nuAEliminar FROM #Eliminar GROUP BY cdLoteFinal ORDER BY cdLoteFinal;

-- 4) Respaldo
IF OBJECT_ID('BKP_TD_LOTE_FINAL_ARCHIVOS_ETAPA35') IS NULL
BEGIN
	CREATE TABLE BKP_TD_LOTE_FINAL_ARCHIVOS_ETAPA35
	(
		cdLoteFinalArchivo INT NOT NULL,
		cdLoteFinal        INT NOT NULL,
		cdArchivoOriginal  INT NOT NULL,
		cdEstado           INT NOT NULL,
		feFinalizacion     DATETIME NULL,
		feUltimoCambio     DATETIME NULL,
		feBackup           DATETIME NOT NULL
	);
END

INSERT INTO BKP_TD_LOTE_FINAL_ARCHIVOS_ETAPA35
	(cdLoteFinalArchivo, cdLoteFinal, cdArchivoOriginal, cdEstado, feFinalizacion, feUltimoCambio, feBackup)
SELECT a.cdLoteFinalArchivo, a.cdLoteFinal, a.cdArchivoOriginal, a.cdEstado, a.feFinalizacion, a.feUltimoCambio, GETDATE()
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
WHERE l.cdLoteFinal IN (SELECT DISTINCT cdLoteFinal FROM #Eliminar)
ORDER BY l.cdLoteFinal;

-- Falsos que siguen en lotes finales pendientes (deberia ser 0)
SELECT COUNT(*) AS nuFalsosPendientesRestantes
FROM TD_LOTE_FINAL_ARCHIVOS a
JOIN #Falsos f ON f.cdArchivo = a.cdArchivoOriginal
WHERE a.cdEstado = 1;

-- Falsos ya finalizados (salida final duplicada): revisar manualmente contra la salida del original real
SELECT lfp.cdLoteFinal, lfp.cdLoteFinalPagina, lfp.cdArchivoPagina AS cdPaginaFalsa, p.cdArchivoOriginal AS cdFalsoOriginal,
	   lfp.dsNombreArchivoFinal, lfp.dsRutaArchivoFinal, lfp.snIlegible, lfp.cdUsuario, lfp.feFinalizacion
FROM TD_LOTE_FINAL_PAGINAS lfp
JOIN TD_ARCHIVOS_PAGINAS p ON p.cdArchivoPagina = lfp.cdArchivoPagina
JOIN #Falsos f ON f.cdArchivo = p.cdArchivoOriginal
ORDER BY lfp.feFinalizacion;

IF @Confirmar = 1
BEGIN
	COMMIT TRAN;
	PRINT 'Falsos originales quitados de los lotes finales y confirmado.';
END
ELSE
BEGIN
	ROLLBACK TRAN;
	PRINT 'Simulacion: se hizo ROLLBACK, no se modifico nada.';
END
GO
