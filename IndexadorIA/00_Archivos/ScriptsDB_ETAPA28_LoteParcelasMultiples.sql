-- ETAPA 28: Lote final para planos con PARCELAS MULTIPLES (cdEstadoControl = 6)
-- Crea 1 lote final nuevo y ubica en el todos los archivos madre (TD_ARCHIVOS_ORIGINAL) que tengan
-- AL MENOS una pagina con cdEstadoControl = 6 y cuyo control final NO fue realizado.
--   * "Control final no realizado" = el archivo NO tiene registro en TD_LOTE_FINAL_ARCHIVOS con cdEstado = 2 (Finalizado).
--   * Si el archivo esta en un lote final pendiente (cdEstado = 1): se REUBICA (se mueve al lote nuevo).
--   * Si no tiene lote (o esta Devuelto, cdEstado = 3): se ASIGNA al lote nuevo.
-- Todo corre en una transaccion. @Confirmar = 0 simula (muestra conteos y hace ROLLBACK).

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Confirmar   BIT = 0;      -- 0 = simulacion, 1 = confirmar
DECLARE @cdUsuario   INT = 1;      -- usuario asignado al lote
DECLARE @nombre      VARCHAR(100) = 'PARCELAS_MULTIPLES_' + CONVERT(VARCHAR(8), GETDATE(), 112) + '_' + REPLACE(CONVERT(VARCHAR(5), GETDATE(), 108), ':', '');
DECLARE @cdLote      INT;

IF NOT EXISTS (SELECT 1 FROM TD_USUARIOS WHERE cdUsuario = @cdUsuario)
BEGIN
	RAISERROR('El usuario %d no existe en TD_USUARIOS.', 16, 1, @cdUsuario);
	RETURN;
END

BEGIN TRAN;

-- 1) Archivos con al menos una pagina en cdEstadoControl = 6
IF OBJECT_ID('tempdb..#Candidatos') IS NOT NULL DROP TABLE #Candidatos;
CREATE TABLE #Candidatos (cdArchivoOriginal INT NOT NULL PRIMARY KEY);

INSERT INTO #Candidatos (cdArchivoOriginal)
SELECT DISTINCT p.cdArchivoOriginal
FROM TD_001_RESULTADO_IA r
JOIN TD_ARCHIVOS_PAGINAS p ON p.cdArchivoPagina = r.cdArchivoPagina
WHERE r.cdEstadoControl = 6;

-- 2) Quitar los que ya tienen el control final realizado (finalizados)
DELETE c
FROM #Candidatos c
WHERE EXISTS (SELECT 1 FROM TD_LOTE_FINAL_ARCHIVOS a
			  WHERE a.cdArchivoOriginal = c.cdArchivoOriginal AND a.cdEstado = 2);

-- 3) Filas pendientes (cdEstado = 1) de esos archivos: se reubican
IF OBJECT_ID('tempdb..#Reubicar') IS NOT NULL DROP TABLE #Reubicar;
SELECT a.cdLoteFinalArchivo, a.cdLoteFinal AS cdLoteFinalOrigen, a.cdArchivoOriginal
INTO #Reubicar
FROM TD_LOTE_FINAL_ARCHIVOS a
JOIN #Candidatos c ON c.cdArchivoOriginal = a.cdArchivoOriginal
WHERE a.cdEstado = 1;

CREATE CLUSTERED INDEX IX_Reubicar ON #Reubicar (cdLoteFinalArchivo);

DECLARE @nCandidatos INT = (SELECT COUNT(*) FROM #Candidatos);
DECLARE @nReubicar   INT = (SELECT COUNT(DISTINCT cdArchivoOriginal) FROM #Reubicar);
DECLARE @nAsignar    INT = @nCandidatos - @nReubicar;

SELECT @nCandidatos AS nuTotalArchivos, @nReubicar AS nuAReubicar, @nAsignar AS nuAAsignarSinLote;

IF @nCandidatos = 0
BEGIN
	ROLLBACK TRAN;
	PRINT 'No hay archivos con cdEstadoControl = 6 pendientes de control final.';
	RETURN;
END

-- 4) Crear el lote nuevo
INSERT INTO TD_LOTE_FINAL (dsNombreLote, cdUsuarioAsignado, cdUsuarioAlta, cdEstadoLote, nuCantidadArchivos, feUltimoCambio)
VALUES (@nombre, @cdUsuario, @cdUsuario, 1, @nCandidatos, GETDATE());
SET @cdLote = SCOPE_IDENTITY();

-- 5) Reubicar los que estaban en un lote pendiente
UPDATE a
SET a.cdLoteFinal = @cdLote, a.feUltimoCambio = GETDATE()
FROM TD_LOTE_FINAL_ARCHIVOS a
JOIN #Reubicar r ON r.cdLoteFinalArchivo = a.cdLoteFinalArchivo;

-- 6) Asignar los que no tenian lote pendiente
INSERT INTO TD_LOTE_FINAL_ARCHIVOS (cdLoteFinal, cdArchivoOriginal, cdEstado, feUltimoCambio)
SELECT @cdLote, c.cdArchivoOriginal, 1, GETDATE()
FROM #Candidatos c
WHERE NOT EXISTS (SELECT 1 FROM #Reubicar r WHERE r.cdArchivoOriginal = c.cdArchivoOriginal);

-- 7) Lotes de origen: recalcular cantidad y finalizar los que quedaron sin archivos pendientes
UPDATE l
SET l.nuCantidadArchivos = (SELECT COUNT(*) FROM TD_LOTE_FINAL_ARCHIVOS x WHERE x.cdLoteFinal = l.cdLoteFinal),
	l.feUltimoCambio = GETDATE()
FROM TD_LOTE_FINAL l
WHERE l.cdLoteFinal IN (SELECT DISTINCT cdLoteFinalOrigen FROM #Reubicar);

UPDATE l
SET l.cdEstadoLote = 2, l.feFinalizacion = GETDATE(), l.feUltimoCambio = GETDATE()
FROM TD_LOTE_FINAL l
WHERE l.cdLoteFinal IN (SELECT DISTINCT cdLoteFinalOrigen FROM #Reubicar)
  AND l.cdEstadoLote = 1
  AND NOT EXISTS (SELECT 1 FROM TD_LOTE_FINAL_ARCHIVOS x WHERE x.cdLoteFinal = l.cdLoteFinal AND x.cdEstado = 1);

-- 8) Verificacion
SELECT l.cdLoteFinal, l.dsNombreLote, l.cdUsuarioAsignado, l.cdEstadoLote, l.nuCantidadArchivos,
	   (SELECT COUNT(*) FROM TD_LOTE_FINAL_ARCHIVOS a WHERE a.cdLoteFinal = l.cdLoteFinal) AS nuArchivosReales
FROM TD_LOTE_FINAL l
WHERE l.cdLoteFinal = @cdLote;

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
