using System.Data;
using IndexadorIA.Entidades;
using Microsoft.Data.SqlClient;

namespace IndexadorIA.Datos
{
    /// <summary>Produccion del Control Final: paginas (TD_LOTE_FINAL_PAGINAS) y archivos madre (TD_LOTE_FINAL_ARCHIVOS).</summary>
    public class ProduccionFinalDAL
    {
        private readonly string _cadenaConexion = Configuracion.CadenaConexion;

        public List<ProduccionFinalDto> ObtenerProduccion(int? cdUsuario, DateTime feDesde, DateTime feHasta, bool detallePorFecha)
        {
            string colFechaPag = detallePorFecha ? "CAST(f.feFinalizacion AS DATE)" : "CAST(NULL AS DATE)";
            string colFechaArch = detallePorFecha ? "CAST(a.feFinalizacion AS DATE)" : "CAST(NULL AS DATE)";

            string sqlPaginas = $@"
SELECT {colFechaPag} AS fe, f.cdUsuario, u.dsUsuario,
       COUNT(*) AS nuPaginas,
       COUNT(DISTINCT CONCAT(f.cdLoteFinal, '|', f.dsRutaArchivoFinal, '|', f.dsNombreArchivoFinal)) AS nuPdfs,
       SUM(CASE WHEN f.snIlegible = 'SI' THEN 1 ELSE 0 END) AS nuIlegibles
FROM TD_LOTE_FINAL_PAGINAS f
JOIN TD_USUARIOS u ON u.cdUsuario = f.cdUsuario
WHERE f.feFinalizacion BETWEEN @d AND @h
  AND (@u IS NULL OR f.cdUsuario = @u)
GROUP BY {colFechaPag}, f.cdUsuario, u.dsUsuario";

            // El usuario del archivo madre es quien finalizo su ultima pagina.
            string sqlArchivos = $@"
SELECT {colFechaArch} AS fe, x.cdUsuario, u.dsUsuario, COUNT(*) AS nuArchivos
FROM TD_LOTE_FINAL_ARCHIVOS a
CROSS APPLY (SELECT TOP 1 f.cdUsuario
             FROM TD_LOTE_FINAL_PAGINAS f
             JOIN TD_ARCHIVOS_PAGINAS p ON p.cdArchivoPagina = f.cdArchivoPagina
             WHERE p.cdArchivoOriginal = a.cdArchivoOriginal
             ORDER BY f.feFinalizacion DESC, f.cdLoteFinalPagina DESC) x
JOIN TD_USUARIOS u ON u.cdUsuario = x.cdUsuario
WHERE a.cdEstado = 2 AND a.feFinalizacion BETWEEN @d AND @h
  AND (@u IS NULL OR x.cdUsuario = @u)
GROUP BY {colFechaArch}, x.cdUsuario, u.dsUsuario";

            var mapa = new Dictionary<(DateTime?, int), ProduccionFinalDto>();
            ProduccionFinalDto Obtener(DateTime? fe, int cd, string ds)
            {
                if (!mapa.TryGetValue((fe, cd), out var dto))
                {
                    dto = new ProduccionFinalDto { Fecha = fe, CdUsuario = cd, DsUsuario = ds };
                    mapa[(fe, cd)] = dto;
                }
                return dto;
            }

            using var cn = new SqlConnection(_cadenaConexion);
            cn.Open();

            using (var cmd = CrearComando(sqlPaginas, cn, cdUsuario, feDesde, feHasta))
            using (var rd = cmd.ExecuteReader())
            {
                while (rd.Read())
                {
                    var dto = Obtener(rd.IsDBNull(0) ? null : rd.GetDateTime(0), rd.GetInt32(1), rd.GetString(2));
                    dto.PaginasFinalizadas = rd.GetInt32(3);
                    dto.PdfsFinales = rd.GetInt32(4);
                    dto.PaginasIlegibles = rd.IsDBNull(5) ? 0 : rd.GetInt32(5);
                }
            }

            using (var cmd = CrearComando(sqlArchivos, cn, cdUsuario, feDesde, feHasta))
            using (var rd = cmd.ExecuteReader())
            {
                while (rd.Read())
                {
                    var dto = Obtener(rd.IsDBNull(0) ? null : rd.GetDateTime(0), rd.GetInt32(1), rd.GetString(2));
                    dto.ArchivosMadreFinalizados = rd.GetInt32(3);
                }
            }

            return mapa.Values
                .OrderByDescending(x => x.Fecha)
                .ThenBy(x => x.DsUsuario)
                .ToList();
        }

        private static SqlCommand CrearComando(string sql, SqlConnection cn, int? cdUsuario, DateTime desde, DateTime hasta)
        {
            var cmd = new SqlCommand(sql, cn) { CommandTimeout = 120 };
            cmd.Parameters.Add("@d", SqlDbType.DateTime).Value = desde;
            cmd.Parameters.Add("@h", SqlDbType.DateTime).Value = hasta;
            cmd.Parameters.Add("@u", SqlDbType.Int).Value = (object?)cdUsuario ?? DBNull.Value;
            return cmd;
        }
    }
}
