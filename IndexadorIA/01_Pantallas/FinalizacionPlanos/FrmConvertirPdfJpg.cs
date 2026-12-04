using IndexadorIA.Datos;
using IndexadorIA.Utilidades;

namespace IndexadorIA.Pantallas.FinalizacionPlanos
{
    /// <summary>
    /// Convierte PDF a JPG liviano (150 DPI, calidad configurable) las paginas de TD_ARCHIVOS_PAGINAS, por partes.
    /// Genera "nombre_ctrl.jpg" junto al PDF (no pisa los .jpg antiguos). Prioriza lo pendiente de Control Final.
    /// </summary>
    public class FrmConvertirPdfJpg : Form
    {
        private const int Dpi = 150;
        private readonly NumericUpDown nudCalidad = new() { Minimum = 1, Maximum = 100, Value = 60, Width = 60 };

        private readonly NumericUpDown nudCantidad = new() { Minimum = 1, Maximum = 1000000, Value = 5000, Width = 100, ThousandsSeparator = true };
        private readonly NumericUpDown nudTotalPcs = new() { Minimum = 1, Maximum = 20, Value = 1, Width = 50 };
        private readonly NumericUpDown nudNroPc = new() { Minimum = 1, Maximum = 1, Value = 1, Width = 50 };
        private readonly Button btnIniciar = new() { Text = "Convertir siguiente bloque" };
        private readonly Button btnDetener = new() { Text = "Detener", Enabled = false };
        private readonly Button btnReiniciar = new() { Text = "Reiniciar recorrido" };
        private readonly Label lblTotales = new() { Dock = DockStyle.Top, AutoSize = false, Height = 150, ForeColor = Color.White, Font = new Font("Segoe UI", 11F), Padding = new Padding(12) };
        private readonly ProgressBar barra = new() { Dock = DockStyle.Top, Height = 22, Minimum = 0, Maximum = 100 };
        private readonly ConversionJpgDAL _dal = new();

        private CancellationTokenSource? _cts;
        private int _totalPaginas, _totalPrioritarias;
        private int _cursorPrio, _cursorId;
        private long _convertidos, _yaExistian, _errores, _procesados;
        private string _ultimoError = string.Empty;

        public FrmConvertirPdfJpg()
        {
            Text = "Convertir PDF a JPG";
            EstiloOscuro.Formulario(this);
            EstiloOscuro.Boton(btnIniciar);
            EstiloOscuro.Boton(btnDetener, EstiloOscuro.Rojo);
            EstiloOscuro.Boton(btnReiniciar);
            EstiloOscuro.Campo(nudCantidad);
            EstiloOscuro.Campo(nudCalidad);
            EstiloOscuro.Campo(nudTotalPcs);
            EstiloOscuro.Campo(nudNroPc);

            var etiqueta = new Label { Text = "Cantidad de archivos a convertir en este bloque:", AutoSize = true, ForeColor = Color.White, Padding = new Padding(0, 8, 0, 0) };
            var panel = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8), BackColor = EstiloOscuro.Fondo };
            panel.Controls.AddRange(new Control[] { etiqueta, nudCantidad, new Label { Text = "Calidad JPG (1-100):", AutoSize = true, ForeColor = Color.White, Padding = new Padding(10, 8, 0, 0) }, nudCalidad, new Label { Text = "Total de PC:", AutoSize = true, ForeColor = Color.White, Padding = new Padding(10, 8, 0, 0) }, nudTotalPcs, new Label { Text = "Esta es la PC N°:", AutoSize = true, ForeColor = Color.White, Padding = new Padding(10, 8, 0, 0) }, nudNroPc, btnIniciar, btnDetener, btnReiniciar });

            Controls.Add(lblTotales);
            Controls.Add(barra);
            Controls.Add(panel);

            btnIniciar.Click += async (_, _) => await IniciarAsync();
            btnDetener.Click += (_, _) => _cts?.Cancel();
            btnReiniciar.Click += (_, _) => { ReiniciarContadores(); Refrescar(); };
            FormClosing += (_, e) =>
            {
                if (_cts != null && !_cts.IsCancellationRequested)
                {
                    MessageBox.Show("Hay una conversion en curso. Detengala antes de cerrar.", "Atencion", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    e.Cancel = true;
                }
            };
            nudTotalPcs.ValueChanged += async (_, _) => { nudNroPc.Maximum = nudTotalPcs.Value; await CambiarParticionAsync(); };
            nudNroPc.ValueChanged += async (_, _) => await CambiarParticionAsync();
            Load += async (_, _) => await CargarTotalesAsync();
        }

        private async Task CambiarParticionAsync()
        {
            ReiniciarContadores();
            await CargarTotalesAsync();
        }

        private async Task CargarTotalesAsync()
        {
            try
            {
                Cursor = Cursors.WaitCursor;
                int tp = (int)nudTotalPcs.Value, np = (int)nudNroPc.Value;
                _totalPaginas = await Task.Run(() => _dal.ContarPaginas(tp, np));
                _totalPrioritarias = await Task.Run(() => _dal.ContarPrioritarias());
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error al leer totales: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { Cursor = Cursors.Default; }
            Refrescar();
        }

        private void ReiniciarContadores()
        {
            _cursorPrio = 0; _cursorId = 0;
            _convertidos = _yaExistian = _errores = _procesados = 0;
            _ultimoError = string.Empty;
        }

        private void Refrescar()
        {
            lblTotales.Text =
                $"Paginas de esta PC (TD_ARCHIVOS_PAGINAS): {_totalPaginas:N0}\r\n" +
                $"Prioritarias de esta PC (pendientes de Control Final): {_totalPrioritarias:N0}\r\n" +
                $"Recorridas en esta sesion: {_procesados:N0}   |   Convertidas: {_convertidos:N0}   |   Ya existian: {_yaExistian:N0}   |   Con error: {_errores:N0}\r\n" +
                (_ultimoError.Length > 0 ? $"Ultimo error: {_ultimoError}" : string.Empty);
            barra.Value = _totalPaginas > 0 ? (int)Math.Min(100, _procesados * 100L / _totalPaginas) : 0;
        }

        private async Task IniciarAsync()
        {
            int objetivo = (int)nudCantidad.Value;
            int calidad = (int)nudCalidad.Value;
            int totalPcs = (int)nudTotalPcs.Value, nroPc = (int)nudNroPc.Value;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            btnIniciar.Enabled = false; btnReiniciar.Enabled = false; btnDetener.Enabled = true; nudCantidad.Enabled = false; nudCalidad.Enabled = false; nudTotalPcs.Enabled = false; nudNroPc.Enabled = false;

            var timer = new System.Windows.Forms.Timer { Interval = 700 };
            timer.Tick += (_, _) => Refrescar();
            timer.Start();
            try
            {
                await Task.Run(() => Procesar(objetivo, calidad, totalPcs, nroPc, token), token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                _ultimoError = ex.Message;
            }
            finally
            {
                timer.Stop(); timer.Dispose();
                _cts.Dispose(); _cts = null;
                btnIniciar.Enabled = true; btnReiniciar.Enabled = true; btnDetener.Enabled = false; nudCantidad.Enabled = true; nudCalidad.Enabled = true; nudTotalPcs.Enabled = true; nudNroPc.Enabled = true;
                Refrescar();
            }
        }

        private void Procesar(int objetivo, int calidad, int totalPcs, int nroPc, CancellationToken token)
        {
            long convertidosBloque = 0;
            while (convertidosBloque < objetivo)
            {
                token.ThrowIfCancellationRequested();
                var bloque = _dal.ObtenerBloque(_cursorPrio, _cursorId, 1000, totalPcs, nroPc);
                if (bloque.Count == 0) break;

                foreach (var item in bloque)
                {
                    token.ThrowIfCancellationRequested();
                    if (convertidosBloque >= objetivo) return;

                    _cursorPrio = item.Prioridad;
                    _cursorId = item.CdArchivoPagina;
                    Interlocked.Increment(ref _procesados);

                    try
                    {
                        if (!string.Equals(Path.GetExtension(item.DsRutaCompleta), ".pdf", StringComparison.OrdinalIgnoreCase))
                        {
                            Interlocked.Increment(ref _errores);
                            _ultimoError = $"No es PDF: {item.DsRutaCompleta}";
                            continue;
                        }

                        string destino = RutaJpgControl.Desde(item.DsRutaCompleta);
                        if (File.Exists(destino))
                        {
                            Interlocked.Increment(ref _yaExistian);
                            continue;
                        }

                        string temporal = destino + ".tmp";
                        using (var bmp = ProcesamientoImagenes.ConvertirPDFaBitmap(item.DsRutaCompleta, Dpi))
                        {
                            if (bmp == null) throw new InvalidOperationException("No se pudo renderizar el PDF.");
                            ProcesamientoImagenes.GuardarJPG(bmp, temporal, calidad);
                        }
                        File.Move(temporal, destino, true);
                        Interlocked.Increment(ref _convertidos);
                        convertidosBloque++;
                    }
                    catch (Exception ex)
                    {
                        Interlocked.Increment(ref _errores);
                        _ultimoError = $"{item.DsRutaCompleta}: {ex.Message}";
                        try { File.Delete(RutaJpgControl.Desde(item.DsRutaCompleta) + ".tmp"); } catch { }
                    }
                }
            }
        }
    }
}
