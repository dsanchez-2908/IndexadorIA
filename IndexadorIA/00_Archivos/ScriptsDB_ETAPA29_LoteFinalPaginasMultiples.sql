-- ETAPA 29: Parcelas multiples. Una misma pagina puede generar varios PDF finales (uno por parcela de la API).
-- Se reemplaza el indice unico por pagina por uno por (pagina, nombre de archivo final).
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_TD_LOTE_FINAL_PAG_pagina' AND object_id = OBJECT_ID('TD_LOTE_FINAL_PAGINAS'))
	DROP INDEX UX_TD_LOTE_FINAL_PAG_pagina ON TD_LOTE_FINAL_PAGINAS;
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_TD_LOTE_FINAL_PAG_pagina_nombre' AND object_id = OBJECT_ID('TD_LOTE_FINAL_PAGINAS'))
	CREATE UNIQUE INDEX UX_TD_LOTE_FINAL_PAG_pagina_nombre ON TD_LOTE_FINAL_PAGINAS (cdArchivoPagina, dsNombreArchivoFinal);
GO
