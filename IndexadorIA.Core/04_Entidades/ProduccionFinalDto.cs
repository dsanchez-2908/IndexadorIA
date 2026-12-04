namespace IndexadorIA.Entidades
{
    /// <summary>Produccion del Control Final por usuario (y opcionalmente por dia).</summary>
    public class ProduccionFinalDto
    {
        public DateTime? Fecha { get; set; }
        public int CdUsuario { get; set; }
        public string DsUsuario { get; set; } = string.Empty;
        public int ArchivosMadreFinalizados { get; set; }
        public int PaginasFinalizadas { get; set; }
        public int PdfsFinales { get; set; }
        public int PaginasIlegibles { get; set; }
    }
}
