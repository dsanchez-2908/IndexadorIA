namespace IndexadorIA.Utilidades
{
    /// <summary>Ruta del JPG liviano generado para el Control Final remoto (no pisa los .jpg antiguos).</summary>
    public static class RutaJpgControl
    {
        public const string Sufijo = "_ctrl";

        /// <summary>P:\...\004365_1.pdf  =>  P:\...\004365_1_ctrl.jpg</summary>
        public static string Desde(string rutaPdf)
        {
            string dir = Path.GetDirectoryName(rutaPdf) ?? string.Empty;
            return Path.Combine(dir, Path.GetFileNameWithoutExtension(rutaPdf) + Sufijo + ".jpg");
        }
    }
}
