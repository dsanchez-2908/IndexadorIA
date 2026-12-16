-- ETAPA 30: Lote final para los planos originales del backup BKP_TD_001_RESULTADO_IA_Control1 (PRODUCCION)
-- Crea 1 lote final asignado al usuario 1055 con los archivos originales (TD_ARCHIVOS_ORIGINAL) cuyas paginas
-- estan en BKP_TD_001_RESULTADO_IA_Control1 (en TD_001_RESULTADO_IA ya pasaron a cdEstadoControl = 2).
-- Se mueven al lote nuevo SOLO los originales que NO fueron procesados por el Control Final:
--   * sin paginas en TD_LOTE_FINAL_PAGINAS, y
--   * sin registro finalizado (cdEstado = 2) en TD_LOTE_FINAL_ARCHIVOS.
-- No importa si ya estaban en otro lote final (pendiente o devuelto): se REUBICAN al lote nuevo.
-- Luego se recalculan los lotes de origen y se informan/finalizan los que quedaron vacios (huerfanos).
-- Todo corre en una transaccion. @Confirmar = 0 simula (muestra conteos y hace ROLLBACK).

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Confirmar   BIT = 0;       -- 0 = simulacion, 1 = confirmar
DECLARE @cdUsuario   INT = 1055;    -- usuario asignado al lote
DECLARE @nombre      VARCHAR(100) = 'CONTROL1_BKP_' + CONVERT(VARCHAR(8), GETDATE(), 112) + '_' + REPLACE(CONVERT(VARCHAR(5), GETDATE(), 108), ':', '');
DECLARE @cdLote      INT;

IF NOT EXISTS (SELECT 1 FROM TD_USUARIOS WHERE cdUsuario = @cdUsuario)
BEGIN
	RAISERROR('El usuario %d no existe en TD_USUARIOS.', 16, 1, @cdUsuario);
	RETURN;
END

IF OBJECT_ID('BKP_TD_001_RESULTADO_IA_Control1') IS NULL
BEGIN
	RAISERROR('No existe la tabla BKP_TD_001_RESULTADO_IA_Control1.', 16, 1);
	RETURN;
END

BEGIN TRAN;

-- 1) Originales del backup
IF OBJECT_ID('tempdb..#Originales') IS NOT NULL DROP TABLE #Originales;
CREATE TABLE #Originales (cdArchivoOriginal INT NOT NULL PRIMARY KEY, snProcesado BIT NOT NULL DEFAULT 0);

INSERT INTO #Originales (cdArchivoOriginal)
SELECT DISTINCT o.cdArchivo
FROM BKP_TD_001_RESULTADO_IA_Control1 a
JOIN TD_ARCHIVOS_PAGINAS b ON b.cdArchivoPagina = a.cdArchivoPagina
JOIN TD_ARCHIVOS_ORIGINAL o ON o.cdArchivo = b.cdArchivoOriginal;

-- 2) Marcar los ya procesados por el Control Final
UPDATE o SET snProcesado = 1
FROM #Originales o
WHERE EXISTS (SELECT 1 FROM TD_ARCHIVOS_PAGINAS p
			  JOIN TD_LOTE_FINAL_PAGINAS f ON f.cdArchivoPagina = p.cdArchivoPagina
			  WHERE p.cdArchivoOriginal = o.cdArchivoOriginal)
   OR EXISTS (SELECT 1 FROM TD_LOTE_FINAL_ARCHIVOS x
			  WHERE x.cdArchivoOriginal = o.cdArchivoOriginal AND x.cdEstado = 2);

-- 3) Candidatos y su ubicacion actual
IF OBJECT_ID('tempdb..#Reubicar') IS NOT NULL DROP TABLE #Reubicar;
SELECT a.cdLoteFinalArchivo, a.cdLoteFinal AS cdLoteFinalOrigen, a.cdArchivoOriginal
INTO #Reubicar
FROM TD_LOTE_FINAL_ARCHIVOS a
JOIN #Originales o ON o.cdArchivoOriginal = a.cdArchivoOriginal
WHERE o.snProcesado = 0;
CREATE CLUSTERED INDEX IX_Reubicar ON #Reubicar (cdLoteFinalArchivo);

DECLARE @nTotal     INT = (SELECT COUNT(*) FROM #Originales);
DECLARE @nProcesado INT = (SELECT COUNT(*) FROM #Originales WHERE snProcesado = 1);
DECLARE @nMover     INT = @nTotal - @nProcesado;
DECLARE @nReubicar  INT = (SELECT COUNT(DISTINCT cdArchivoOriginal) FROM #Reubicar);
DECLARE @nSinLote   INT = @nMover - @nReubicar;

SELECT @nTotal AS nuOriginalesBackup, @nProcesado AS nuYaProcesadosControlFinal,
	   @nMover AS nuAMoverAlLoteNuevo, @nReubicar AS nuReubicadosDeOtroLote, @nSinLote AS nuAsignadosSinLote;

IF @nMover = 0
BEGIN
	ROLLBACK TRAN;
	PRINT 'No hay originales para mover.';
	RETURN;
END

-- 4) Crear el lote
INSERT INTO TD_LOTE_FINAL (dsNombreLote, cdUsuarioAsignado, cdUsuarioAlta, cdEstadoLote, nuCantidadArchivos, feUltimoCambio)
VALUES (@nombre, @cdUsuario, @cdUsuario, 1, @nMover, GETDATE());
SET @cdLote = SCOPE_IDENTITY();

-- 5) Reubicar los que estaban en otro lote (pendientes o devueltos pasan a pendiente)
UPDATE a
SET a.cdLoteFinal = @cdLote, a.cdEstado = 1, a.feUltimoCambio = GETDATE()
FROM TD_LOTE_FINAL_ARCHIVOS a
JOIN #Reubicar r ON r.cdLoteFinalArchivo = a.cdLoteFinalArchivo;

-- 6) Asignar los que no tenian lote
INSERT INTO TD_LOTE_FINAL_ARCHIVOS (cdLoteFinal, cdArchivoOriginal, cdEstado, feUltimoCambio)
SELECT @cdLote, o.cdArchivoOriginal, 1, GETDATE()
FROM #Originales o
WHERE o.snProcesado = 0
  AND NOT EXISTS (SELECT 1 FROM #Reubicar r WHERE r.cdArchivoOriginal = o.cdArchivoOriginal);

-- 7) Lotes de origen: recalcular cantidad
UPDATE l
SET l.nuCantidadArchivos = (SELECT COUNT(*) FROM TD_LOTE_FINAL_ARCHIVOS x WHERE x.cdLoteFinal = l.cdLoteFinal),
	l.feUltimoCambio = GETDATE()
FROM TD_LOTE_FINAL l
WHERE l.cdLoteFinal IN (SELECT DISTINCT cdLoteFinalOrigen FROM #Reubicar);

-- 8) Lotes huerfanos (quedaron sin ningun archivo): se listan y se finalizan
IF OBJECT_ID('tempdb..#Huerfanos') IS NOT NULL DROP TABLE #Huerfanos;
SELECT l.cdLoteFinal, l.dsNombreLote, l.cdUsuarioAsignado, l.cdEstadoLote
INTO #Huerfanos
FROM TD_LOTE_FINAL l
WHERE l.cdLoteFinal IN (SELECT DISTINCT cdLoteFinalOrigen FROM #Reubicar)
  AND NOT EXISTS (SELECT 1 FROM TD_LOTE_FINAL_ARCHIVOS x WHERE x.cdLoteFinal = l.cdLoteFinal);

SELECT 'LOTE HUERFANO (vacio)' AS tipo, * FROM #Huerfanos ORDER BY cdLoteFinal;

UPDATE l
SET l.cdEstadoLote = 2, l.feFinalizacion = ISNULL(l.feFinalizacion, GETDATE()), l.feUltimoCambio = GETDATE()
FROM TD_LOTE_FINAL l
JOIN #Huerfanos h ON h.cdLoteFinal = l.cdLoteFinal
WHERE l.cdEstadoLote = 1;

-- 9) Lotes de origen que conservan archivos pero ya sin pendientes: finalizar
UPDATE l
SET l.cdEstadoLote = 2, l.feFinalizacion = GETDATE(), l.feUltimoCambio = GETDATE()
FROM TD_LOTE_FINAL l
WHERE l.cdLoteFinal IN (SELECT DISTINCT cdLoteFinalOrigen FROM #Reubicar)
  AND l.cdEstadoLote = 1
  AND NOT EXISTS (SELECT 1 FROM TD_LOTE_FINAL_ARCHIVOS x WHERE x.cdLoteFinal = l.cdLoteFinal AND x.cdEstado = 1);

-- 10) Verificacion
SELECT l.cdLoteFinal, l.dsNombreLote, l.cdUsuarioAsignado, l.cdEstadoLote, l.nuCantidadArchivos,
	   (SELECT COUNT(*) FROM TD_LOTE_FINAL_ARCHIVOS a WHERE a.cdLoteFinal = l.cdLoteFinal) AS nuArchivosReales
FROM TD_LOTE_FINAL l
WHERE l.cdLoteFinal = @cdLote;

SELECT COUNT(*) AS nuLotesHuerfanosFinalizados FROM #Huerfanos;

-- Control global: lotes vacios que sigan existiendo en el sistema
SELECT l.cdLoteFinal, l.dsNombreLote, l.cdEstadoLote
FROM TD_LOTE_FINAL l
WHERE NOT EXISTS (SELECT 1 FROM TD_LOTE_FINAL_ARCHIVOS x WHERE x.cdLoteFinal = l.cdLoteFinal);

IF @Confirmar = 1
BEGIN
	COMMIT TRAN;
	PRINT 'Lote creado y confirmado.';
END
ELSE
BEGIN
	ROLLBACK TRAN;
	PRINT 'Simulacion: se hizo ROLLBACK, no se modifico nada.';
END
GO
