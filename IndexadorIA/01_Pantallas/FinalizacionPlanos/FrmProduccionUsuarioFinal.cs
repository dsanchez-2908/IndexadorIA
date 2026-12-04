using ClosedXML.Excel;
using IndexadorIA.Datos;
using IndexadorIA.Entidades;

namespace IndexadorIA.Pantallas.FinalizacionPlanos
{
    /// <summary>
    /// Reporte "Produccion Usuario Final" (solo ADMIN, solo local): archivos madre y planos/paginas
    /// finalizados en el Control Final por usuario, con detalle opcional por dia.
    /// </summary>
    public class FrmProduccionUsuarioFinal : Form
    {
        private sealed class UsuarioFiltro
        {
            public int CdUsuario { get; set; }
            public string DsUsuario { get; set; } = string.Empty;
        }

        private readonly DataGridView dgv = new() { Dock = DockStyle.Fill };
        private readonly ComboBox cboUsuarios = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 240 };
        private readonly DateTimePicker dtpDesde = new() { Format = DateTimePickerFormat.Short, Width = 110 };
        private readonly DateTimePicker dtpHasta = new() { Format = DateTimePickerFormat.Short, Width = 110 };
        private readonly CheckBox chkDetallePorFecha = new() { Text = "Detalle por fecha", AutoSize = true, Checked = true, Padding = new Padding(10, 6, 0, 0) };
        private readonly Button btnBuscar = new() { Text = "Buscar" };
        private readonly Button btnExportar = new() { Text = "Exportar a Excel" };
        private readonly Button btnCerrar = new() { Text = "Cerrar" };
        private readonly Label lblTotales = new() { Dock = DockStyle.Top, Height = 28, Padding = new Padding(0, 6, 0, 0), ForeColor = Color.Gainsboro };
        private readonly ProduccionFinalDAL _dal = new();

        public FrmProduccionUsuarioFinal()
        {
            Text = "Produccion Usuario Final";
            EstiloOscuro.Formulario(this);

            EstiloOscuro.Grilla(dgv);
            dgv.ReadOnly = true;
            dgv.AutoGenerateColumns = false;
            dgv.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;

            EstiloOscuro.Boton(btnBuscar);
            EstiloOscuro.Boton(btnExportar);
            EstiloOscuro.Boton(btnCerrar, EstiloOscuro.Rojo);
            EstiloOscuro.Campo(cboUsuarios);
            chkDetallePorFecha.ForeColor = Color.White;

            Label Etiqueta(string t) => new() { Text = t, AutoSize = true, Padding = new Padding(10, 8, 0, 0), ForeColor = Color.White };
            var barra = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8), BackColor = EstiloOscuro.Fondo };
            barra.Controls.AddRange(new Control[]
            {
                Etiqueta("Usuario:"), cboUsuarios, Etiqueta("Desde:"), dtpDesde, Etiqueta("Hasta:"), dtpHasta,
                chkDetallePorFecha, btnBuscar, btnExportar, btnCerrar
            });

            var grupo = new GroupBox { Text = "Produccion del Control Final", Dock = DockStyle.Fill, Padding = new Padding(9, 24, 9, 8), ForeColor = Color.White, BackColor = EstiloOscuro.Fondo };
            grupo.Controls.Add(dgv);
            grupo.Controls.Add(lblTotales);
            Controls.Add(grupo);
            Controls.Add(barra);

            btnBuscar.Click += (_, _) => Buscar();
            btnExportar.Click += (_, _) => Exportar();
            btnCerrar.Click += (_, _) => Close();
            Load += (_, _) =>
            {
                dtpDesde.Value = DateTime.Now.Date;
                dtpHasta.Value = DateTime.Now.Date;
                CargarUsuarios();
                Buscar();
            };
        }

        private void CargarUsuarios()
        {
            var usuarios = new UsuarioDAL().ObtenerTodos()
                .Select(u => new UsuarioFiltro { CdUsuario = u.CdUsuario, DsUsuario = u.DsNombreCompleto })
                .OrderBy(u => u.DsUsuario)
                .ToList();
            usuarios.Insert(0, new UsuarioFiltro { CdUsuario = 0, DsUsuario = "Todos" });
            cboUsuarios.DisplayMember = nameof(UsuarioFiltro.DsUsuario);
            cboUsuarios.ValueMember = nameof(UsuarioFiltro.CdUsuario);
            cboUsuarios.DataSource = usuarios;
            cboUsuarios.SelectedIndex = 0;
        }

        private void ConfigurarColumnas()
        {
            dgv.Columns.Clear();
            DataGridViewTextBoxColumn Col(string prop, string titulo, string? formato = null)
            {
                var c = new DataGridViewTextBoxColumn { DataPropertyName = prop, HeaderText = titulo, ReadOnly = true };
                if (formato != null) c.DefaultCellStyle = new DataGridViewCellStyle { Format = formato };
                return c;
            }
            if (chkDetallePorFecha.Checked) dgv.Columns.Add(Col(nameof(ProduccionFinalDto.Fecha), "Fecha", "dd/MM/yyyy"));
            dgv.Columns.Add(Col(nameof(ProduccionFinalDto.DsUsuario), "Usuario"));
            dgv.Columns.Add(Col(nameof(ProduccionFinalDto.ArchivosMadreFinalizados), "Archivos Madre Finalizados", "N0"));
            dgv.Columns.Add(Col(nameof(ProduccionFinalDto.PaginasFinalizadas), "Planos/Paginas Finalizados", "N0"));
            dgv.Columns.Add(Col(nameof(ProduccionFinalDto.PdfsFinales), "PDF Finales Generados", "N0"));
            dgv.Columns.Add(Col(nameof(ProduccionFinalDto.PaginasIlegibles), "Paginas Ilegibles", "N0"));
        }

        private void Buscar()
        {
            try
            {
                DateTime desde = dtpDesde.Value.Date;
                DateTime hasta = dtpHasta.Value.Date.AddDays(1).AddMilliseconds(-3);
                if (desde > hasta)
                {
                    MessageBox.Show("La fecha Desde no puede ser posterior a la fecha Hasta.", "Filtro invalido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                int? cd = cboUsuarios.SelectedValue is int v && v != 0 ? v : null;

                Cursor = Cursors.WaitCursor;
                var datos = _dal.ObtenerProduccion(cd, desde, hasta, chkDetallePorFecha.Checked);
                ConfigurarColumnas();
                dgv.DataSource = null;
                dgv.DataSource = datos;
                lblTotales.Text = $"Registros: {datos.Count:N0}  |  Archivos madre: {datos.Sum(x => x.ArchivosMadreFinalizados):N0}  |  " +
                                  $"Planos/Paginas: {datos.Sum(x => x.PaginasFinalizadas):N0}  |  PDF finales: {datos.Sum(x => x.PdfsFinales):N0}  |  " +
                                  $"Ilegibles: {datos.Sum(x => x.PaginasIlegibles):N0}";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error al buscar la produccion: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void Exportar()
        {
            if (dgv.Rows.Count == 0)
            {
                MessageBox.Show("No hay datos para exportar.", "Exportar a Excel", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using var dlg = new SaveFileDialog
            {
                Filter = "Archivos de Excel (*.xlsx)|*.xlsx",
                FileName = $"ProduccionUsuarioFinal_{DateTime.Now:yyyyMMdd_HHmm}.xlsx"
            };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                using var libro = new XLWorkbook();
                var hoja = libro.Worksheets.Add("Produccion Usuario Final");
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
                            DateTime fe => fe.ToString("dd/MM/yyyy"),
                            int n => n,
                            var o => o.ToString()
                        };
                    }
                }
                hoja.Columns().AdjustToContents();
                libro.SaveAs(dlg.FileName);
                MessageBox.Show("El archivo se exporto correctamente.", "Exportar a Excel", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error al exportar a Excel: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
