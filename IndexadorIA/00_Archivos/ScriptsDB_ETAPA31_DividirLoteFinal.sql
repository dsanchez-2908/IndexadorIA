-- ETAPA 31: Dividir un lote final en N lotes (PRODUCCION)
-- Divide los archivos PENDIENTES (cdEstado = 1) del lote origen en @nPartes partes de tamano similar.
--   * La parte 1 queda en el lote origen (que se renombra con sufijo _P1).
--   * Las partes 2..N se crean como lotes nuevos asignados al mismo usuario del lote origen.
-- Los archivos ya finalizados/devueltos (cdEstado <> 1) NO se mueven.
-- Todo corre en una transaccion. @Confirmar = 0 simula (muestra conteos y hace ROLLBACK).

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Confirmar   BIT = 0;       -- 0 = simulacion, 1 = confirmar
DECLARE @cdLoteOrigen INT = 182;
DECLARE @nPartes     INT = 7;
DECLARE @cdUsuario   INT = 1055;    -- usuario asignado a todos los lotes

DECLARE @nombreBase VARCHAR(100), @cdUsuarioOrigen INT, @estadoOrigen INT;
SELECT @nombreBase = dsNombreLote, @cdUsuarioOrigen = cdUsuarioAsignado, @estadoOrigen = cdEstadoLote
FROM TD_LOTE_FINAL WHERE cdLoteFinal = @cdLoteOrigen;

IF @nombreBase IS NULL
BEGIN
	RAISERROR('No existe el lote final %d.', 16, 1, @cdLoteOrigen);
	RETURN;
END
IF @cdUsuarioOrigen <> @cdUsuario
BEGIN
	RAISERROR('El lote %d no esta asignado al usuario %d.', 16, 1, @cdLoteOrigen, @cdUsuario);
	RETURN;
END
IF @estadoOrigen <> 1
BEGIN
	RAISERROR('El lote %d no esta en estado pendiente (cdEstadoLote = 1).', 16, 1, @cdLoteOrigen);
	RETURN;
END

BEGIN TRAN;

-- 1) Archivos pendientes del lote origen, repartidos en @nPartes grupos
IF OBJECT_ID('tempdb..#Reparto') IS NOT NULL DROP TABLE #Reparto;
SELECT a.cdLoteFinalArchivo, NTILE(@nPartes) OVER (ORDER BY a.cdLoteFinalArchivo) AS nuParte
INTO #Reparto
FROM TD_LOTE_FINAL_ARCHIVOS a
WHERE a.cdLoteFinal = @cdLoteOrigen AND a.cdEstado = 1;
CREATE CLUSTERED INDEX IX_Reparto ON #Reparto (cdLoteFinalArchivo);

DECLARE @nTotal INT = (SELECT COUNT(*) FROM #Reparto);
IF @nTotal < @nPartes
BEGIN
	ROLLBACK TRAN;
	RAISERROR('El lote tiene solo %d archivos pendientes; no alcanzan para %d partes.', 16, 1, @nTotal, @nPartes);
	RETURN;
END

-- 2) Crear lotes 2..N y mover sus archivos
IF OBJECT_ID('tempdb..#Lotes') IS NOT NULL DROP TABLE #Lotes;
CREATE TABLE #Lotes (nuParte INT NOT NULL PRIMARY KEY, cdLoteFinal INT NOT NULL);
INSERT INTO #Lotes VALUES (1, @cdLoteOrigen);

DECLARE @p INT = 2, @cdNuevo INT, @nombre VARCHAR(100), @cant INT;
WHILE @p <= @nPartes
BEGIN
	SET @cant = (SELECT COUNT(*) FROM #Reparto WHERE nuParte = @p);
	SET @nombre = LEFT(@nombreBase, 90) + '_P' + CAST(@p AS VARCHAR(3));

	INSERT INTO TD_LOTE_FINAL (dsNombreLote, cdUsuarioAsignado, cdUsuarioAlta, cdEstadoLote, nuCantidadArchivos, feUltimoCambio)
	VALUES (@nombre, @cdUsuario, @cdUsuario, 1, @cant, GETDATE());
	SET @cdNuevo = SCOPE_IDENTITY();
	INSERT INTO #Lotes VALUES (@p, @cdNuevo);

	UPDATE a
	SET a.cdLoteFinal = @cdNuevo, a.feUltimoCambio = GETDATE()
	FROM TD_LOTE_FINAL_ARCHIVOS a
	JOIN #Reparto r ON r.cdLoteFinalArchivo = a.cdLoteFinalArchivo
	WHERE r.nuParte = @p;

	SET @p += 1;
END

-- 3) Lote origen = parte 1: renombrar y recalcular cantidad
UPDATE TD_LOTE_FINAL
SET dsNombreLote = LEFT(@nombreBase, 90) + '_P1',
	nuCantidadArchivos = (SELECT COUNT(*) FROM TD_LOTE_FINAL_ARCHIVOS x WHERE x.cdLoteFinal = @cdLoteOrigen),
	feUltimoCambio = GETDATE()
WHERE cdLoteFinal = @cdLoteOrigen;

-- 4) Verificacion
SELECT l.cdLoteFinal, l.dsNombreLote, l.cdUsuarioAsignado, l.cdEstadoLote, l.nuCantidadArchivos,
	   (SELECT COUNT(*) FROM TD_LOTE_FINAL_ARCHIVOS a WHERE a.cdLoteFinal = l.cdLoteFinal) AS nuArchivosReales,
	   (SELECT COUNT(*) FROM TD_LOTE_FINAL_ARCHIVOS a WHERE a.cdLoteFinal = l.cdLoteFinal AND a.cdEstado = 1) AS nuPendientes
FROM TD_LOTE_FINAL l
JOIN #Lotes t ON t.cdLoteFinal = l.cdLoteFinal
ORDER BY t.nuParte;

SELECT @nTotal AS nuPendientesRepartidos,
	   (SELECT SUM(nuArchivosReales) FROM (SELECT COUNT(*) AS nuArchivosReales FROM TD_LOTE_FINAL_ARCHIVOS a
			JOIN #Lotes t ON t.cdLoteFinal = a.cdLoteFinal WHERE a.cdEstado = 1 GROUP BY a.cdLoteFinal) z) AS nuPendientesEnLotes;

IF @Confirmar = 1
BEGIN
	COMMIT TRAN;
	PRINT 'Lote dividido y confirmado.';
END
ELSE
BEGIN
	ROLLBACK TRAN;
	PRINT 'Simulacion: se hizo ROLLBACK, no se modifico nada.';
END
GO
