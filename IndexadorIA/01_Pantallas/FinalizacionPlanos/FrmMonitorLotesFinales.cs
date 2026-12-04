using ClosedXML.Excel;
using IndexadorIA.Negocio.Api;
using IndexadorIA.Datos;
using IndexadorIA.Entidades;

namespace IndexadorIA.Pantallas.FinalizacionPlanos
{
    /// <summary>Monitor de Lotes Finales (solo ADMIN): resumen por usuario con acceso al detalle y reasignacion.</summary>
    public class FrmMonitorLotesFinales : Form
    {
        private readonly DataGridView dgv = new() { Dock = DockStyle.Fill };
        private readonly Label lblTotal = new() { Dock = DockStyle.Top, Height = 26, Padding = new Padding(0, 4, 0, 4) };
        private readonly Button btnVer = new() { Text = "Ver Detalle" };
        private readonly Button btnActualizar = new() { Text = "Actualizar" };
        private readonly Button btnExportar = new() { Text = "Exportar a Excel" };
        private readonly Label lblResumen = new() { AutoSize = true, ForeColor = Color.White, Padding = new Padding(16, 8, 0, 0) };
        private readonly LoteFinalControlDAL _dal = new();

        public FrmMonitorLotesFinales()
        {
            Text = "Monitor de Lotes Finales";
            EstiloOscuro.Formulario(this);

            EstiloOscuro.Grilla(dgv);
            dgv.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            dgv.MultiSelect = false;
            dgv.ReadOnly = true;
            dgv.Columns.Add(Col("DsUsuario", "Usuario"));
            dgv.Columns.Add(Col("NuLotes", "Total Lotes"));
            dgv.Columns.Add(Col("NuLotesAsignados", "Lotes Asignados"));
            dgv.Columns.Add(Col("NuArchivos", "Total Archivos"));
            dgv.Columns.Add(Col("NuPendientes", "Pendientes"));
            dgv.Columns.Add(Col("NuFinalizados", "Finalizados"));
            dgv.Columns.Add(Col("NuDevueltosSmp", "Devueltos SMP"));
            dgv.Columns.Add(Col("NuPaginas", "Total Planos"));
            dgv.Columns.Add(Col("NuPaginasPendientes", "Planos Pendientes"));
            dgv.Columns.Add(Col("NuPaginasFinalizadas", "Planos Finalizados"));

            EstiloOscuro.Boton(btnVer);
            EstiloOscuro.Boton(btnActualizar);
            var barra = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8), BackColor = EstiloOscuro.Fondo };
            EstiloOscuro.Boton(btnExportar);
            barra.Controls.AddRange(new Control[] { btnVer, btnActualizar, btnExportar, lblResumen });
            btnExportar.Click += (_, _) => Exportar();

            var grupo = new GroupBox { Text = "Lotes finales por usuario", Dock = DockStyle.Fill, Padding = new Padding(9, 24, 9, 8), ForeColor = Color.White, BackColor = EstiloOscuro.Fondo };
            grupo.Controls.Add(dgv);
            grupo.Controls.Add(lblTotal);
            Controls.Add(grupo);
            Controls.Add(barra);

            btnVer.Click += (_, _) => Abrir();
            btnActualizar.Click += (_, _) => Cargar();
            dgv.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) Abrir(); };
            Load += (_, _) => Cargar();
        }

        private static DataGridViewTextBoxColumn Col(string prop, string titulo) =>
            new() { DataPropertyName = prop, HeaderText = titulo, ReadOnly = true };

        private void Cargar()
        {
            try
            {
                var datos = SesionApi.ModoRemoto
                    ? Task.Run(() => new IndexadorIA.Negocio.Api.ApiClienteServicio().ObtenerResumenMonitorFinalAsync()).GetAwaiter().GetResult()
                    : _dal.ObtenerResumenPorUsuario();
                dgv.DataSource = datos;
                lblTotal.Text = $"Total: {datos.Count}";
                lblResumen.Text = $"Usuarios: {datos.Count:N0}  |  Lotes: {datos.Sum(x => x.NuLotes):N0}  |  Lotes asignados: {datos.Sum(x => x.NuLotesAsignados):N0}  |  " +
                    $"Archivos: {datos.Sum(x => x.NuArchivos):N0} (Pend. {datos.Sum(x => x.NuPendientes):N0} / Final. {datos.Sum(x => x.NuFinalizados):N0} / Dev. SMP {datos.Sum(x => x.NuDevueltosSmp):N0})  |  " +
                    $"Planos: {datos.Sum(x => x.NuPaginas):N0} (Pend. {datos.Sum(x => x.NuPaginasPendientes):N0} / Final. {datos.Sum(x => x.NuPaginasFinalizadas):N0})";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error al cargar el resumen: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void Exportar()
        {
            if (dgv.Rows.Count == 0)
            {
                MessageBox.Show("No hay datos para exportar.", "Exportar a Excel", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using var dlg = new SaveFileDialog { Filter = "Archivos de Excel (*.xlsx)|*.xlsx", FileName = $"MonitorLotesFinales_{DateTime.Now:yyyyMMdd_HHmm}.xlsx" };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                using var libro = new XLWorkbook();
                var hoja = libro.Worksheets.Add("Monitor Lotes Finales");
                for (int c = 0; c < dgv.Columns.Count; c++)
                {
                    hoja.Cell(1, c + 1).Value = dgv.Columns[c].HeaderText;
                    hoja.Cell(1, c + 1).Style.Font.Bold = true;
                }
                for (int f = 0; f < dgv.Rows.Count; f++)
                {
                    for (int c = 0; c < dgv.Columns.Count; c++)
                    {
                        hoja.Cell(f + 2, c + 1).Value = dgv.Rows[f].Cells[c].Value switch
                        {
                            null => string.Empty,
                            int n => n,
                            var o => o.ToString()
                        };
                    }
                }
                hoja.Cell(dgv.Rows.Count + 3, 1).Value = lblResumen.Text;
                hoja.Columns().AdjustToContents();
                libro.SaveAs(dlg.FileName);
                MessageBox.Show("El archivo se exporto correctamente.", "Exportar a Excel", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error al exportar a Excel: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void Abrir()
        {
            if (dgv.CurrentRow?.DataBoundItem is not MonitorLoteFinalUsuarioDto u)
            {
                MessageBox.Show("Seleccione un usuario para ver el detalle de sus lotes.", "Informacion", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using var frm = new FrmMonitorLotesFinalesDetalle(u.CdUsuario, u.DsUsuario);
            frm.ShowDialog(this);
            Cargar();
        }
    }
}
