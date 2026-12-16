-- ETAPA 32: Diagnostico de duplicados en lotes finales (SOLO LECTURA, no modifica nada)
-- Ajustar @lotes con los lotes a revisar.

SET NOCOUNT ON;

IF OBJECT_ID('tempdb..#Lotes') IS NOT NULL DROP TABLE #Lotes;
CREATE TABLE #Lotes (cdLoteFinal INT NOT NULL PRIMARY KEY);
INSERT INTO #Lotes VALUES (163), (164);

-- 1) Mismo archivo original repetido DENTRO del mismo lote (lo que veria la grilla de archivos)
SELECT 'DUP_EN_MISMO_LOTE' AS chequeo, a.cdLoteFinal, a.cdArchivoOriginal, COUNT(*) AS nuFilas,
	   MIN(a.cdLoteFinalArchivo) AS primerRegistro, MAX(a.cdLoteFinalArchivo) AS ultimoRegistro
FROM TD_LOTE_FINAL_ARCHIVOS a
JOIN #Lotes l ON l.cdLoteFinal = a.cdLoteFinal
GROUP BY a.cdLoteFinal, a.cdArchivoOriginal
HAVING COUNT(*) > 1;

-- 2) Archivos de estos lotes que ADEMAS tienen otro registro vigente (pendiente/finalizado) en otro lote
SELECT 'EN_OTRO_LOTE' AS chequeo, a.cdLoteFinal, o.cdLoteFinal AS cdLoteFinalOtro, o.cdEstado AS cdEstadoOtro,
	   COUNT(*) AS nuArchivos
FROM TD_LOTE_FINAL_ARCHIVOS a
JOIN #Lotes l ON l.cdLoteFinal = a.cdLoteFinal
JOIN TD_LOTE_FINAL_ARCHIVOS o ON o.cdArchivoOriginal = a.cdArchivoOriginal AND o.cdLoteFinalArchivo <> a.cdLoteFinalArchivo
GROUP BY a.cdLoteFinal, o.cdLoteFinal, o.cdEstado
ORDER BY a.cdLoteFinal, nuArchivos DESC;

-- 3) Paginas con mas de un TD_001_RESULTADO_IA (duplica filas en la grilla de planos)
SELECT 'PAGINA_CON_VARIOS_RESULTADOS' AS chequeo, a.cdLoteFinal, p.cdArchivoPagina, COUNT(*) AS nuResultados
FROM TD_LOTE_FINAL_ARCHIVOS a
JOIN #Lotes l ON l.cdLoteFinal = a.cdLoteFinal
JOIN TD_ARCHIVOS_PAGINAS p ON p.cdArchivoOriginal = a.cdArchivoOriginal
JOIN TD_001_RESULTADO_IA r ON r.cdArchivoPagina = p.cdArchivoPagina
GROUP BY a.cdLoteFinal, p.cdArchivoPagina
HAVING COUNT(*) > 1;

-- 4) Originales con mas de una fila de pagina (no deberian estar en estos lotes de 1 pagina)
SELECT 'ORIGINAL_CON_VARIAS_PAGINAS' AS chequeo, a.cdLoteFinal, a.cdArchivoOriginal, COUNT(*) AS nuPaginas
FROM TD_LOTE_FINAL_ARCHIVOS a
JOIN #Lotes l ON l.cdLoteFinal = a.cdLoteFinal
JOIN TD_ARCHIVOS_PAGINAS p ON p.cdArchivoOriginal = a.cdArchivoOriginal
GROUP BY a.cdLoteFinal, a.cdArchivoOriginal
HAVING COUNT(*) > 1;

-- 5) Resumen por lote: cantidad declarada vs filas reales vs archivos distintos
SELECT t.cdLoteFinal, t.dsNombreLote, t.nuCantidadArchivos,
	   COUNT(a.cdLoteFinalArchivo) AS nuFilasReales,
	   COUNT(DISTINCT a.cdArchivoOriginal) AS nuArchivosDistintos
FROM TD_LOTE_FINAL t
JOIN #Lotes l ON l.cdLoteFinal = t.cdLoteFinal
LEFT JOIN TD_LOTE_FINAL_ARCHIVOS a ON a.cdLoteFinal = t.cdLoteFinal
GROUP BY t.cdLoteFinal, t.dsNombreLote, t.nuCantidadArchivos;

-- 6) Duplicados globales: originales con mas de un registro pendiente (cdEstado = 1) en cualquier lote
SELECT 'ORIGINAL_PENDIENTE_EN_VARIOS_REGISTROS' AS chequeo, a.cdArchivoOriginal, COUNT(*) AS nuRegistrosPendientes,
	   COUNT(DISTINCT a.cdLoteFinal) AS nuLotes
FROM TD_LOTE_FINAL_ARCHIVOS a
WHERE a.cdEstado = 1
GROUP BY a.cdArchivoOriginal
HAVING COUNT(*) > 1;
GO
