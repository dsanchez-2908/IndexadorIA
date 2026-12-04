using IndexadorIA.Pantallas;

namespace IndexadorIA
{
    internal static class Program
    {
        /// <summary>
        ///  The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            // To customize application configuration such as set high DPI settings or default font,
            // see https://aka.ms/applicationconfiguration.
            ApplicationConfiguration.Initialize();
            IndexadorIA.Negocio.Api.TempRemoto.Limpiar(TimeSpan.FromHours(1));
            Application.ApplicationExit += (_, _) => IndexadorIA.Negocio.Api.TempRemoto.Limpiar();
            Application.Run(new FrmLogin());
        }
    }
}