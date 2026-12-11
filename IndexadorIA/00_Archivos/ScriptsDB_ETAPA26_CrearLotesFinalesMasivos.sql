-- ETAPA 26: Crea 2 lotes finales nuevos asignados a cdUsuario = 1
--   Lote A: archivos de 1 sola pagina, cdEstadoControl = 2, que YA estan en un lote final (pendientes, cdEstado = 1) -> se REASIGNAN
--   Lote B: archivos de 1 sola pagina, cdEstadoControl = 2, SIN lote final -> se ASIGNAN
-- Todo corre en una transaccion. Si algo falla se hace ROLLBACK. Revisar los conteos antes de confirmar.
-- Para solo simular: cambiar @Confirmar a 0 (hace ROLLBACK al final y muestra los conteos).

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Confirmar   BIT = 1;
DECLARE @cdUsuario   INT = 1;
DECLARE @fecha       VARCHAR(20) = CONVERT(VARCHAR(8), GETDATE(), 112) + '_' + REPLACE(CONVERT(VARCHAR(5), GETDATE(), 108), ':', '');
DECLARE @nombreA     VARCHAR(100) = 'REASIGNADOS_1PAG_CONTROLADOS_' + @fecha;
DECLARE @nombreB     VARCHAR(100) = 'NUEVOS_1PAG_CONTROLADOS_' + @fecha;
DECLARE @cdLoteA     INT, @cdLoteB INT;

IF NOT EXISTS (SELECT 1 FROM TD_USUARIOS WHERE cdUsuario = @cdUsuario)
BEGIN
	RAISERROR('El usuario %d no existe en TD_USUARIOS.', 16, 1, @cdUsuario);
	RETURN;
END

BEGIN TRAN;

-- 1) Candidatos: archivos madre con UNA sola pagina y cdEstadoControl = 2 en su resultado
IF OBJECT_ID('tempdb..#Candidatos') IS NOT NULL DROP TABLE #Candidatos;
CREATE TABLE #Candidatos
(
	cdArchivoOriginal   INT NOT NULL PRIMARY KEY,
	cdLoteFinalArchivo  INT NULL,       -- fila vigente en lote final (NULL = sin lote)
	cdLoteFinalOrigen   INT NULL
);

INSERT INTO #Candidatos (cdArchivoOriginal, cdLoteFinalArchivo, cdLoteFinalOrigen)
SELECT o.cdArchivo, lfa.cdLoteFinalArchivo, lfa.cdLoteFinal
FROM TD_ARCHIVOS_ORIGINAL o
OUTER APPLY (
	-- ultimo registro de lote final del archivo (igual criterio que la Query 2)
	SELECT TOP 1 a.cdLoteFinalArchivo, a.cdLoteFinal, a.cdEstado
	FROM TD_LOTE_FINAL_ARCHIVOS a
	WHERE a.cdArchivoOriginal = o.cdArchivo
	ORDER BY a.cdLoteFinalArchivo DESC
) lfa
WHERE o.cdArchivo IN (SELECT cdArchivoOriginal FROM TD_ARCHIVOS_PAGINAS GROUP BY cdArchivoOriginal HAVING COUNT(*) = 1)
  AND EXISTS (SELECT 1
			  FROM TD_ARCHIVOS_PAGINAS p
			  JOIN TD_001_RESULTADO_IA r ON r.cdArchivoPagina = p.cdArchivoPagina
			  WHERE p.cdArchivoOriginal = o.cdArchivo AND r.cdEstadoControl = 2)
  AND (lfa.cdLoteFinalArchivo IS NULL OR lfa.cdEstado = 1);   -- sin lote, o en lote pero pendiente

DECLARE @nReasignar INT = (SELECT COUNT(*) FROM #Candidatos WHERE cdLoteFinalArchivo IS NOT NULL);
DECLARE @nAsignar   INT = (SELECT COUNT(*) FROM #Candidatos WHERE cdLoteFinalArchivo IS NULL);

SELECT @nReasignar AS nuAReasignar_LoteA, @nAsignar AS nuAAsignar_LoteB;

-- 2) Lote A: reasignacion (se mueven las filas existentes al lote nuevo)
IF @nReasignar > 0
BEGIN
	INSERT INTO TD_LOTE_FINAL (dsNombreLote, cdUsuarioAsignado, cdUsuarioAlta, cdEstadoLote, nuCantidadArchivos, feUltimoCambio)
	VALUES (@nombreA, @cdUsuario, @cdUsuario, 1, @nReasignar, GETDATE());
	SET @cdLoteA = SCOPE_IDENTITY();

	UPDATE a
	SET a.cdLoteFinal = @cdLoteA, a.feUltimoCambio = GETDATE()
	FROM TD_LOTE_FINAL_ARCHIVOS a
	JOIN #Candidatos c ON c.cdLoteFinalArchivo = a.cdLoteFinalArchivo
	WHERE a.cdEstado = 1;

	-- Lotes de origen: recalcular cantidad y finalizar los que ya no tienen archivos pendientes
	UPDATE l
	SET l.nuCantidadArchivos = (SELECT COUNT(*) FROM TD_LOTE_FINAL_ARCHIVOS x WHERE x.cdLoteFinal = l.cdLoteFinal),
		l.feUltimoCambio = GETDATE()
	FROM TD_LOTE_FINAL l
	WHERE l.cdLoteFinal IN (SELECT DISTINCT cdLoteFinalOrigen FROM #Candidatos WHERE cdLoteFinalOrigen IS NOT NULL);

	UPDATE l
	SET l.cdEstadoLote = 2, l.feFinalizacion = GETDATE(), l.feUltimoCambio = GETDATE()
	FROM TD_LOTE_FINAL l
	WHERE l.cdLoteFinal IN (SELECT DISTINCT cdLoteFinalOrigen FROM #Candidatos WHERE cdLoteFinalOrigen IS NOT NULL)
	  AND l.cdEstadoLote = 1
	  AND NOT EXISTS (SELECT 1 FROM TD_LOTE_FINAL_ARCHIVOS x WHERE x.cdLoteFinal = l.cdLoteFinal AND x.cdEstado = 1);
END

-- 3) Lote B: asignacion de los que no tenian lote
IF @nAsignar > 0
BEGIN
	INSERT INTO TD_LOTE_FINAL (dsNombreLote, cdUsuarioAsignado, cdUsuarioAlta, cdEstadoLote, nuCantidadArchivos, feUltimoCambio)
	VALUES (@nombreB, @cdUsuario, @cdUsuario, 1, @nAsignar, GETDATE());
	SET @cdLoteB = SCOPE_IDENTITY();

	INSERT INTO TD_LOTE_FINAL_ARCHIVOS (cdLoteFinal, cdArchivoOriginal, cdEstado, feUltimoCambio)
	SELECT @cdLoteB, c.cdArchivoOriginal, 1, GETDATE()
	FROM #Candidatos c
	WHERE c.cdLoteFinalArchivo IS NULL;
END

-- 4) Verificacion
SELECT l.cdLoteFinal, l.dsNombreLote, l.cdUsuarioAsignado, l.cdEstadoLote, l.nuCantidadArchivos,
	   (SELECT COUNT(*) FROM TD_LOTE_FINAL_ARCHIVOS a WHERE a.cdLoteFinal = l.cdLoteFinal) AS nuArchivosReales
FROM TD_LOTE_FINAL l
WHERE l.cdLoteFinal IN (ISNULL(@cdLoteA, 0), ISNULL(@cdLoteB, 0));

IF @Confirmar = 1
BEGIN
	COMMIT TRAN;
	PRINT 'Lotes creados y confirmados.';
END
ELSE
BEGIN
	ROLLBACK TRAN;
	PRINT 'Simulacion: se hizo ROLLBACK, no se modifico nada.';
END
GO
