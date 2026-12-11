using IndexadorIA.Entidades;
using Microsoft.Data.SqlClient;

namespace IndexadorIA.Datos
{
    /// <summary>Acceso a SQL Server para el Validador API SMP (requiere VPN de base de datos).</summary>
    public class SmpValidacionDAL
    {
        private readonly string _cadenaConexion;

        public SmpValidacionDAL()
        {
            _cadenaConexion = Configuracion.CadenaConexion;
        }

        /// <summary>
        /// Registros de TD_001_RESULTADO_IA sin validacion registrada, o cuya seccion/manzana/parcela
        /// cambio desde la ultima validacion (reproceso por correccion). Lectura en streaming.
        /// </summary>
        public IEnumerable<SmpPendiente> ObtenerPendientes()
        {
            using var conexion = new SqlConnection(_cadenaConexion);
            conexion.Open();
            using var cmd = new SqlCommand(@"
SELECT r.cdResultado, r.cdLote, r.cdArchivoPagina, r.dsSeccion, r.dsManzana, r.dsParcela
FROM TD_001_RESULTADO_IA r
LEFT JOIN TD_SMP_VALIDACION v ON v.cdResultado = r.cdResultado
WHERE v.cdResultado IS NULL
   OR ISNULL(v.dsSeccion, '') <> ISNULL(r.dsSeccion, '')
   OR ISNULL(v.dsManzana, '') <> ISNULL(r.dsManzana, '')
   OR ISNULL(v.dsParcela, '') <> ISNULL(r.dsParcela, '')", conexion)
            { CommandTimeout = 0 };

            using var rd = cmd.ExecuteReader();
            while (rd.Read())
            {
                yield return new SmpPendiente
                {
                    CdResultado = rd.GetInt32(0),
                    CdLote = rd.IsDBNull(1) ? null : rd.GetInt32(1),
                    CdArchivoPagina = rd.IsDBNull(2) ? null : rd.GetInt32(2),
                    DsSeccion = rd.IsDBNull(3) ? null : rd.GetString(3),
                    DsManzana = rd.IsDBNull(4) ? null : rd.GetString(4),
                    DsParcela = rd.IsDBNull(5) ? null : rd.GetString(5)
                };
            }
        }

        /// <summary>
        /// Registros ya guardados en TD_SMP_VALIDACION cuyo nuHttpStatus es distinto de 200 (ej. 500 por API caida).
        /// Se reprocesan con maxima prioridad. Lectura en streaming.
        /// </summary>
        public IEnumerable<SmpPendiente> ObtenerNoExitosos()
        {
            using var conexion = new SqlConnection(_cadenaConexion);
            conexion.Open();
            using var cmd = new SqlCommand(@"
SELECT r.cdResultado, r.cdLote, r.cdArchivoPagina, r.dsSeccion, r.dsManzana, r.dsParcela
FROM TD_SMP_VALIDACION v
INNER JOIN TD_001_RESULTADO_IA r ON r.cdResultado = v.cdResultado
WHERE v.nuHttpStatus IS NOT NULL AND v.nuHttpStatus NOT IN (200, 400)", conexion)
            { CommandTimeout = 0 };

            using var rd = cmd.ExecuteReader();
            while (rd.Read())
            {
                yield return new SmpPendiente
                {
                    CdResultado = rd.GetInt32(0),
                    CdLote = rd.IsDBNull(1) ? null : rd.GetInt32(1),
                    CdArchivoPagina = rd.IsDBNull(2) ? null : rd.GetInt32(2),
                    DsSeccion = rd.IsDBNull(3) ? null : rd.GetString(3),
                    DsManzana = rd.IsDBNull(4) ? null : rd.GetString(4),
                    DsParcela = rd.IsDBNull(5) ? null : rd.GetString(5)
                };
            }
        }

        /// <summary>
        /// Registros sin validacion cuyo archivo original fue devuelto con "Actualizar SMP" (cdEstado = 3 en
        /// TD_LOTE_FINAL_ARCHIVOS). Se reprocesan con prioridad alta, despues de los HTTP no exitosos.
        /// </summary>
        public IEnumerable<SmpPendiente> ObtenerDevueltosActualizarSmp()
        {
            using var conexion = new SqlConnection(_cadenaConexion);
            conexion.Open();
            using var cmd = new SqlCommand(@"
SELECT r.cdResultado, r.cdLote, r.cdArchivoPagina, r.dsSeccion, r.dsManzana, r.dsParcela
FROM TD_001_RESULTADO_IA r
JOIN TD_ARCHIVOS_PAGINAS p ON p.cdArchivoPagina = r.cdArchivoPagina
LEFT JOIN TD_SMP_VALIDACION v ON v.cdResultado = r.cdResultado
WHERE v.cdResultado IS NULL
  AND p.cdArchivoOriginal IN (SELECT cdArchivoOriginal FROM TD_LOTE_FINAL_ARCHIVOS WHERE cdEstado = 3)", conexion)
            { CommandTimeout = 0 };

            using var rd = cmd.ExecuteReader();
            while (rd.Read())
            {
                yield return new SmpPendiente
                {
                    CdResultado = rd.GetInt32(0),
                    CdLote = rd.IsDBNull(1) ? null : rd.GetInt32(1),
                    CdArchivoPagina = rd.IsDBNull(2) ? null : rd.GetInt32(2),
                    DsSeccion = rd.IsDBNull(3) ? null : rd.GetString(3),
                    DsManzana = rd.IsDBNull(4) ? null : rd.GetString(4),
                    DsParcela = rd.IsDBNull(5) ? null : rd.GetString(5)
                };
            }
        }

        /// <summary>Guarda (upsert por cdResultado) un lote de validaciones con sus parcelas en una transaccion. Solo admite HTTP 200 o 400.</summary>
        public void Guardar(IEnumerable<SmpValidacion> validaciones)
        {
            var lista = validaciones.ToList();
            var invalido = lista.FirstOrDefault(v => v.NuHttpStatus.HasValue && v.NuHttpStatus.Value != 200 && v.NuHttpStatus.Value != 400);
            if (invalido != null)
                throw new InvalidOperationException($"No se guarda en TD_SMP_VALIDACION un resultado con nuHttpStatus={invalido.NuHttpStatus} (cdResultado {invalido.CdResultado}). Solo se admite 200 o 400.");

            using var conexion = new SqlConnection(_cadenaConexion);
            conexion.Open();
            using var tx = conexion.BeginTransaction();

            foreach (var v in lista)
            {
                int cdValidacion;
                using (var cmd = new SqlCommand(@"
UPDATE TD_SMP_VALIDACION SET
    cdLote=@cdLote, cdArchivoPagina=@cdArchivoPagina, dsSeccion=@s, dsManzana=@m, dsParcela=@p,
    dsSmpConsultado=@smp, dsEstado=@estado, dsMensaje=@mensaje, dsMotivoOmision=@motivo,
    nuHttpStatus=@http, dsJson=@json, feConsulta=@fe, feModificacion=GETDATE()
WHERE cdResultado=@cdResultado;
IF @@ROWCOUNT = 0
    INSERT INTO TD_SMP_VALIDACION (cdResultado, cdLote, cdArchivoPagina, dsSeccion, dsManzana, dsParcela,
        dsSmpConsultado, dsEstado, dsMensaje, dsMotivoOmision, nuHttpStatus, dsJson, feConsulta)
    VALUES (@cdResultado, @cdLote, @cdArchivoPagina, @s, @m, @p, @smp, @estado, @mensaje, @motivo, @http, @json, @fe);
SELECT cdValidacion FROM TD_SMP_VALIDACION WHERE cdResultado=@cdResultado;", conexion, tx))
                {
                    cmd.Parameters.AddWithValue("@cdResultado", v.CdResultado);
                    cmd.Parameters.AddWithValue("@cdLote", (object?)v.CdLote ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@cdArchivoPagina", (object?)v.CdArchivoPagina ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@s", (object?)v.DsSeccion ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@m", (object?)v.DsManzana ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@p", (object?)v.DsParcela ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@smp", (object?)v.DsSmp ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@estado", v.DsEstado);
                    cmd.Parameters.AddWithValue("@mensaje", (object?)v.DsMensaje ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@motivo", (object?)v.DsMotivoOmision ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@http", (object?)v.NuHttpStatus ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@json", (object?)v.DsJson ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@fe", (object?)v.FeConsulta ?? DBNull.Value);
                    cdValidacion = Convert.ToInt32(cmd.ExecuteScalar());
                }

                using (var del = new SqlCommand("DELETE FROM TD_SMP_VALIDACION_PARCELA WHERE cdValidacion=@id", conexion, tx))
                {
                    del.Parameters.AddWithValue("@id", cdValidacion);
                    del.ExecuteNonQuery();
                }

                foreach (var p in v.Parcelas)
                {
                    using var ins = new SqlCommand(@"
INSERT INTO TD_SMP_VALIDACION_PARCELA (cdValidacion, dsSmp, dsSurgeDe, feRegistro, dsCaso, dsObservacion, dsDirecciones)
VALUES (@id, @smp, @surge, @fe, @caso, @obs, @dir)", conexion, tx);
                    ins.Parameters.AddWithValue("@id", cdValidacion);
                    ins.Parameters.AddWithValue("@smp", p.DsSmp);
                    ins.Parameters.AddWithValue("@surge", (object?)p.DsSurgeDe ?? DBNull.Value);
                    ins.Parameters.Add("@fe", System.Data.SqlDbType.Date).Value = (object?)p.FeRegistro ?? DBNull.Value;
                    ins.Parameters.AddWithValue("@caso", (object?)p.DsCaso ?? DBNull.Value);
                    ins.Parameters.AddWithValue("@obs", (object?)p.DsObservacion ?? DBNull.Value);
                    ins.Parameters.AddWithValue("@dir", (object?)p.DsDirecciones ?? DBNull.Value);
                    ins.ExecuteNonQuery();
                }
            }

            tx.Commit();
        }
    }
}
