using System.Diagnostics;
using System.Text.RegularExpressions;

namespace IndexadorIA.Negocio.Api
{
    /// <summary>Carpeta temporal propia para los PDF descargados en modo remoto, con limpieza automatica.</summary>
    public static class TempRemoto
    {
        private static readonly Regex _patronLegado =
            new(@"^(IndexadorIA_final_\d+|[0-9a-f]{32})\.pdf$", RegexOptions.IgnoreCase);

        public static string Carpeta => Path.Combine(Path.GetTempPath(), "IndexadorIA_Remoto");

        /// <summary>Devuelve una ruta dentro de la carpeta propia; si no se puede crear, usa %TEMP%.</summary>
        public static string NuevaRuta(string nombre)
        {
            try
            {
                Directory.CreateDirectory(Carpeta);
                return Path.Combine(Carpeta, nombre);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"TempRemoto: no se pudo crear la carpeta: {ex.Message}");
                return Path.Combine(Path.GetTempPath(), nombre);
            }
        }

        /// <summary>
        /// Elimina los archivos con mas de antiguedad (null = todos), de la carpeta propia y los PDF que
        /// versiones anteriores dejaban en la raiz de %TEMP%. Nunca lanza excepciones: si un archivo esta en uso
        /// o no hay permisos, se omite.
        /// </summary>
        public static void Limpiar(TimeSpan? antiguedad = null)
        {
            try
            {
                DateTime limite = antiguedad.HasValue ? DateTime.Now - antiguedad.Value : DateTime.MaxValue;
                Borrar(Path.GetTempPath(), "*.pdf", limite, soloLegado: true);
                Borrar(Carpeta, "*", limite, soloLegado: false);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"TempRemoto: error en limpieza: {ex.Message}");
            }
        }

        private static void Borrar(string carpeta, string filtro, DateTime limite, bool soloLegado)
        {
            try
            {
                if (!Directory.Exists(carpeta)) return;
                foreach (string archivo in Directory.EnumerateFiles(carpeta, filtro))
                {
                    try
                    {
                        if (soloLegado && !_patronLegado.IsMatch(Path.GetFileName(archivo))) continue;
                        if (File.GetLastWriteTime(archivo) < limite)
                            File.Delete(archivo);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        Debug.WriteLine($"TempRemoto: no se pudo borrar {archivo}: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"TempRemoto: no se pudo recorrer {carpeta}: {ex.Message}");
            }
        }
    }
}
