using Microsoft.Data.SqlClient;

namespace IndexadorIA.Datos
{
    public class PaginaConversionItem
    {
        public int Prioridad { get; set; }
        public int CdArchivoPagina { get; set; }
        public string DsRutaCompleta { get; set; } = string.Empty;
    }

    /// <summary>Consultas para la conversion masiva PDF a JPG de TD_ARCHIVOS_PAGINAS.</summary>
    public class ConversionJpgDAL
    {
        private readonly string _cadenaConexion = Configuracion.CadenaConexion;

        public int ContarPaginas(int totalPcs = 1, int nroPc = 1)
        {
            using var cn = new SqlConnection(_cadenaConexion);
            cn.Open();
            using var cmd = new SqlCommand("SELECT COUNT(*) FROM TD_ARCHIVOS_PAGINAS WHERE dsRutaCompleta IS NOT NULL AND cdArchivoPagina % " + totalPcs + " = " + (nroPc - 1), cn) { CommandTimeout = 300 };
            return Convert.ToInt32(cmd.ExecuteScalar());
        }

        public int ContarPrioritarias(int totalPcs = 1, int nroPc = 1)
        {
            using var cn = new SqlConnection(_cadenaConexion);
            cn.Open();
            using var cmd = new SqlCommand(@"
SELECT COUNT(*) FROM TD_ARCHIVOS_PAGINAS p
WHERE p.dsRutaCompleta IS NOT NULL
  AND EXISTS (SELECT 1 FROM TD_LOTE_FINAL_ARCHIVOS a WHERE a.cdArchivoOriginal = p.cdArchivoOriginal AND a.cdEstado = 1) AND p.cdArchivoPagina % " + totalPcs + " = " + (nroPc - 1), cn) { CommandTimeout = 300 };
            return Convert.ToInt32(cmd.ExecuteScalar());
        }

        /// <summary>
        /// Siguiente bloque de paginas (cursor por prioridad y id). Prioridad 0 = archivos pendientes de Control Final.
        /// </summary>
        public List<PaginaConversionItem> ObtenerBloque(int prioridadDesde, int idDesde, int cantidad, int totalPcs = 1, int nroPc = 1)
        {
            const string sql = @"
SELECT TOP (@n) x.prio, x.cdArchivoPagina, x.dsRutaCompleta
FROM (
    SELECT p.cdArchivoPagina, p.dsRutaCompleta,
           CASE WHEN EXISTS (SELECT 1 FROM TD_LOTE_FINAL_ARCHIVOS a
                             WHERE a.cdArchivoOriginal = p.cdArchivoOriginal AND a.cdEstado = 1) THEN 0 ELSE 1 END AS prio
    FROM TD_ARCHIVOS_PAGINAS p
    WHERE p.dsRutaCompleta IS NOT NULL AND p.cdArchivoPagina % @mod = @res
) x
WHERE x.prio > @pp OR (x.prio = @pp AND x.cdArchivoPagina > @id)
ORDER BY x.prio, x.cdArchivoPagina";
            var lista = new List<PaginaConversionItem>();
            using var cn = new SqlConnection(_cadenaConexion);
            cn.Open();
            using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 300 };
            cmd.Parameters.AddWithValue("@n", cantidad);
            cmd.Parameters.AddWithValue("@pp", prioridadDesde);
            cmd.Parameters.AddWithValue("@id", idDesde);
            cmd.Parameters.AddWithValue("@mod", totalPcs);
            cmd.Parameters.AddWithValue("@res", nroPc - 1);
            using var rd = cmd.ExecuteReader();
            while (rd.Read())
            {
                lista.Add(new PaginaConversionItem
                {
                    Prioridad = rd.GetInt32(0),
                    CdArchivoPagina = rd.GetInt32(1),
                    DsRutaCompleta = rd.GetString(2)
                });
            }
            return lista;
        }
    }
}
