using IndexadorIA.Datos;
using IndexadorIA.Entidades;
using IndexadorIA.Negocio;
using IndexadorIA.Negocio.Api;
using IndexadorIA.Utilidades;

namespace IndexadorIA.Pantallas.PlanosGCBA
{
    /// <summary>
    /// Pantalla de detalle de un lote: permite revisar/corregir los datos extraídos por IA,
    /// controlar rotación/legibilidad de páginas y visualizar la imagen recortada con zoom.
    /// Parte 2: layout y binding de datos. La funcionalidad de los botones se implementa en la Parte 3.
    /// </summary>
    public partial class FrmVerLote : Form
    {
        private readonly int _cdLote;
        private List<FilaArchivoPagina> _filasCompletas = new();
        private List<CategoriaPlano> _categoriasPlano = new();
        private List<TipoPlano> _tiposPlano = new();
        private List<Reparticion> _reparticiones = new();
        private AyudaControl? _ayudaControl;
        private FilaArchivoPagina? _filaSeleccionada;
        private ResultadoIA? _valoresOriginalesResultado;
        private float _factorZoom = 1.0f;
        private bool _arrastrandoImagen = false;
        private Point _puntoInicialArrastre;
        private readonly ApiClienteServicio? _apiCliente;
        private LoteDetalleApiDto? _detalleRemoto;
        private string? _ultimaSeccion;
        private string? _ultimaManzana;
        private string? _ultimaParcela;
        private string? _ultimaDireccion;
        private HashSet<string> _nombresCalles = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Combina la información de ArchivoPagina + ResultadoIA para mostrar en la grilla
        /// y en el panel de detalle.
        /// </summary>
        private class FilaArchivoPagina
        {
            public ArchivoPagina Archivo { get; set; } = null!;
            public ResultadoIA? Resultado { get; set; }

            public string DsNombreArchivoPagina => Archivo.DsNombreArchivoPagina;
            public string DsCategoriaPlano => Resultado?.DsCategoriaPlano ?? string.Empty;
            public string DsTipoPlano => Resultado?.DsTipoPlano ?? string.Empty;
            public string DsNumeroPlano => Resultado?.DsNumeroPlano ?? string.Empty;
            public string DsExpediente => Resultado?.DsExpediente ?? string.Empty;
            public string DsSeccion => Resultado?.DsSeccion ?? string.Empty;
            public string DsManzana => Resultado?.DsManzana ?? string.Empty;
            public string DsParcela => Resultado?.DsParcela ?? string.Empty;
            public string DsDireccion => Resultado?.DsDireccion ?? string.Empty;

            public decimal ExactitudPromedio
            {
                get
                {
                    if (Resultado == null) return 0;
                    var valores = new[]
                    {
                        Resultado.NuConfianzaCategoriaPlano,
                        Resultado.NuConfianzaTipoPlano,
                        Resultado.NuConfianzaNumeroPlano,
                        Resultado.NuConfianzaExpediente,
                        Resultado.NuConfianzaSeccion,
                        Resultado.NuConfianzaManzana,
                        Resultado.NuConfianzaParcela,
                        Resultado.NuConfianzaDireccion
                    }.Where(v => v.HasValue).Select(v => v!.Value).ToList();

                    return valores.Count == 0 ? 0 : Math.Round(valores.Average() * 100m, 1);
                }
            }
        }

        public FrmVerLote(int cdLote)
        {
            InitializeComponent();
            _cdLote = cdLote;
            _apiCliente = SesionApi.ModoRemoto ? new ApiClienteServicio() : null;

            pictureBoxImagen.MouseDown += pictureBoxImagen_MouseDown;
            pictureBoxImagen.MouseMove += pictureBoxImagen_MouseMove;
            pictureBoxImagen.MouseUp += pictureBoxImagen_MouseUp;
            panelImagenScroll.MouseDown += pictureBoxImagen_MouseDown;
            panelImagenScroll.MouseMove += pictureBoxImagen_MouseMove;
            panelImagenScroll.MouseUp += pictureBoxImagen_MouseUp;
            // Ajuste 2 (posicionar imagen en esquina inferior derecha) comentado temporalmente.
            // panelImagenScroll.Resize += (s, e) => PosicionarImagenEnEsquinaInferiorDerecha();

            KeyPreview = true;
            KeyDown += FrmVerLote_KeyDown;
            FormClosed += FrmVerLote_FormClosed;
        }

        /// <summary>
        /// Libera el listado de calles cacheado en memoria al cerrar el formulario, para
        /// evitar que se acumule al abrir sucesivos lotes.
        /// </summary>
        private void FrmVerLote_FormClosed(object? sender, FormClosedEventArgs e)
        {
            _nombresCalles.Clear();
        }

        private void FrmVerLote_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.G && e.Alt)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                btnGuardarControlada_Click(this, EventArgs.Empty);
            }
        }

        private void FrmVerLote_Load(object sender, EventArgs e)
        {
            try
            {
                if (SesionApi.ModoRemoto)
                {
                    _detalleRemoto = _apiCliente!.ObtenerDetalleLoteAsync(_cdLote, chkMostrarTodos.Checked)
                        .GetAwaiter().GetResult();
                    _nombresCalles = _apiCliente!.ObtenerNombresCallesAsync().GetAwaiter().GetResult();
                }
                else
                {
                    _nombresCalles = new CalleDAL().ObtenerNombresCalles();
                }

                CargarEncabezadoLote();
                CargarCategoriasYTiposPlano();
                LimpiarPanelDetalle();
                CargarDatosGrilla();
                ActualizarPanelProduccion();
                CargarAyudaControl();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error al inicializar la pantalla de Ver Lote: {ex.Message}",
                    "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// Actualiza el panel de producción (esquina superior derecha de panelEncabezado) con
        /// los totales de planos procesados hoy, asignados, procesados y pendientes del
        /// usuario logueado, funcionando tanto en modo local como remoto (API).
        /// </summary>
        private void ActualizarPanelProduccion()
        {
            try
            {
                ResumenProduccionUsuario resumen;

                if (SesionApi.ModoRemoto)
                {
                    var resumenApi = _apiCliente!.ObtenerResumenProduccionAsync().GetAwaiter().GetResult();
                    resumen = new ResumenProduccionUsuario
                    {
                        CantidadProcesadosHoy = resumenApi.CantidadProcesadosHoy,
                        CantidadAsignados = resumenApi.CantidadAsignados,
                        CantidadProcesados = resumenApi.CantidadProcesados,
                        CantidadPendientes = resumenApi.CantidadPendientes
                    };
                }
                else
                {
                    int cdUsuario = SesionActual.UsuarioActual?.CdUsuario ?? 0;
                    var resultadoIADAL = new ResultadoIADAL();
                    resumen = resultadoIADAL.ObtenerResumenProduccionUsuario(cdUsuario);
                }

                lblProcesadosHoy.Text = resumen.CantidadProcesadosHoy.ToString();
                lblAsignados.Text = resumen.CantidadAsignados.ToString();
                lblProcesados.Text = resumen.CantidadProcesados.ToString();
                lblPendientes.Text = resumen.CantidadPendientes.ToString();

                ConfigurarBarraProgreso(progressBarProduccion, resumen.CantidadProcesados, resumen.CantidadAsignados);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"No se pudo actualizar el panel de producción: {ex.Message}",
                    "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// Configura una barra de progreso mostrando <paramref name="valor"/> sobre
        /// <paramref name="total"/> (ambos con respecto al total de planos asignados).
        /// </summary>
        private static void ConfigurarBarraProgreso(ProgressBar progressBar, int valor, int total)
        {
            progressBar.Minimum = 0;
            progressBar.Maximum = total > 0 ? total : 1;
            progressBar.Value = Math.Max(0, Math.Min(valor, progressBar.Maximum));
        }

        #region Carga de datos

        private void CargarEncabezadoLote()
        {
            if (SesionApi.ModoRemoto)
            {
                var loteRemoto = _detalleRemoto?.Lote;
                if (loteRemoto == null)
                {
                    MessageBox.Show("No se encontró el lote solicitado.", "Aviso",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                lblNombreLote.Text = loteRemoto.DsNombreLote;
                lblCantidadArchivos.Text = loteRemoto.NuCantidadArchivos.ToString();
                lblFechaCreacion.Text = loteRemoto.FeAltaLote.ToString("dd/MM/yyyy HH:mm");
                lblFechaProcesamientoIA.Text = loteRemoto.FeProcesamientoIA.HasValue
                    ? loteRemoto.FeProcesamientoIA.Value.ToString("dd/MM/yyyy HH:mm")
                    : "N/D";
                return;
            }

            var loteDAL = new LoteDAL();
            var lote = loteDAL.ObtenerPorId(_cdLote);

            if (lote == null)
            {
                MessageBox.Show("No se encontró el lote solicitado.", "Aviso",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            lblNombreLote.Text = lote.DsNombreLote;
            lblCantidadArchivos.Text = lote.NuCantidadArchivos.ToString();
            lblFechaCreacion.Text = lote.FeAltaLote.ToString("dd/MM/yyyy HH:mm");

            var feProcesamientoIA = loteDAL.ObtenerFechaProcesamientoIA(_cdLote);
            lblFechaProcesamientoIA.Text = feProcesamientoIA.HasValue
                ? feProcesamientoIA.Value.ToString("dd/MM/yyyy HH:mm")
                : "N/D";
        }

        private void CargarCategoriasYTiposPlano()
        {
            if (SesionApi.ModoRemoto)
            {
                _categoriasPlano = _apiCliente!.ObtenerCategoriasPlanoAsync().GetAwaiter().GetResult()
                    .Select(c => new CategoriaPlano { CdCategoriaPlano = c.CdCategoriaPlano, DsCategoriaPlano = c.DsCategoriaPlano })
                    .ToList();
                _tiposPlano = _apiCliente!.ObtenerTiposPlanoAsync().GetAwaiter().GetResult()
                    .Select(t => new TipoPlano { CdTipoPlano = t.CdTipoPlano, CdCategoriaPlano = t.CdCategoriaPlano, DsTipoPlano = t.DsTipoPlano })
                    .ToList();
                _reparticiones = _apiCliente!.ObtenerReparticionesAsync().GetAwaiter().GetResult()
                    .Select(r => new Reparticion { CdReparticion = r.CdReparticion, DsReparticion = r.DsReparticion })
                    .ToList();
            }
            else
            {
                var categoriaPlanoDAL = new CategoriaPlanoDAL();
                var tipoPlanoDAL = new TipoPlanoDAL();
                var reparticionDAL = new ReparticionDAL();
                _categoriasPlano = categoriaPlanoDAL.ObtenerTodos();
                _tiposPlano = tipoPlanoDAL.ObtenerTodos();
                _reparticiones = reparticionDAL.ObtenerTodos();
            }

            cboCategoriaPlanoFiltro.DisplayMember = "DsCategoriaPlano";
            cboCategoriaPlanoFiltro.ValueMember = "CdCategoriaPlano";
            cboCategoriaPlanoFiltro.DataSource = new List<CategoriaPlano>
            {
                new CategoriaPlano { CdCategoriaPlano = 0, DsCategoriaPlano = "(Todos)" }
            }.Concat(_categoriasPlano).ToList();

            cboTipoPlanoFiltro.DisplayMember = "DsTipoPlano";
            cboTipoPlanoFiltro.ValueMember = "CdTipoPlano";
            cboTipoPlanoFiltro.DataSource = new List<TipoPlano>
            {
                new TipoPlano { CdTipoPlano = 0, DsTipoPlano = "(Todos)" }
            }.Concat(_tiposPlano).ToList();

            var autoCompleteTiposPlano = new AutoCompleteStringCollection();
            autoCompleteTiposPlano.AddRange(_tiposPlano.Select(t => t.DsTipoPlano).ToArray());
            cboTipoPlanoFiltro.AutoCompleteCustomSource = autoCompleteTiposPlano;
            cboTipoPlanoDetalle.AutoCompleteCustomSource = autoCompleteTiposPlano;

            var listaReparticiones = _reparticiones.Select(r => r.DsReparticion).ToList();
            txtExpedienteReparticion.DataSource = listaReparticiones;

            var autoCompleteReparticiones = new AutoCompleteStringCollection();
            autoCompleteReparticiones.AddRange(listaReparticiones.ToArray());
            txtExpedienteReparticion.AutoCompleteCustomSource = autoCompleteReparticiones;

            cboCategoriaPlanoDetalle.DisplayMember = "DsCategoriaPlano";
            cboCategoriaPlanoDetalle.ValueMember = "CdCategoriaPlano";
            cboCategoriaPlanoDetalle.DataSource = _categoriasPlano.ToList();

            ActualizarTiposPlanoDetalle(null);
        }

        /// <summary>
        /// Filtra el combo de Tipo de Plano del detalle según la categoría seleccionada.
        /// Si no se indica categoría, muestra todos los tipos.
        /// </summary>
        private void ActualizarTiposPlanoDetalle(int? cdCategoriaPlano)
        {
            var tiposFiltrados = cdCategoriaPlano.HasValue
                ? _tiposPlano.Where(t => t.CdCategoriaPlano == cdCategoriaPlano.Value).ToList()
                : _tiposPlano.ToList();

            cboTipoPlanoDetalle.DisplayMember = "DsTipoPlano";
            cboTipoPlanoDetalle.ValueMember = "CdTipoPlano";
            cboTipoPlanoDetalle.DataSource = tiposFiltrados;
        }

        private void cboCategoriaPlanoDetalle_SelectedIndexChanged(object sender, EventArgs e)
        {
            int? cdCategoriaPlano = cboCategoriaPlanoDetalle.SelectedValue is int cdCategoria && cdCategoria != 0
                ? cdCategoria
                : null;

            ActualizarTiposPlanoDetalle(cdCategoriaPlano);
        }

        private void CargarDatosGrilla()
        {
            if (SesionApi.ModoRemoto)
            {
                _detalleRemoto = _apiCliente!.ObtenerDetalleLoteAsync(_cdLote, chkMostrarTodos.Checked)
                    .GetAwaiter().GetResult();

                _filasCompletas = _detalleRemoto.Filas
                    .Where(f => f.Resultado != null)
                    .Select(f => new FilaArchivoPagina
                    {
                        Archivo = new ArchivoPagina
                        {
                            CdArchivoPagina = f.Archivo.CdArchivoPagina,
                            NuPagina = f.Archivo.NuPagina,
                            DsNombreArchivoPagina = f.Archivo.DsNombreArchivoPagina,
                            NombreArchivo = f.Archivo.NombreArchivo,
                            SnGirada = f.Archivo.SnGirada,
                            SnPosibleBlanca = f.Archivo.SnPosibleBlanca
                        },
                        Resultado = new ResultadoIA
                        {
                            CdResultado = f.Resultado!.CdResultado,
                            CdLote = f.Resultado.CdLote,
                            CdArchivoPagina = f.Resultado.CdArchivoPagina,
                            CdCategoriaPlano = f.Resultado.CdCategoriaPlano,
                            CdTipoPlano = f.Resultado.CdTipoPlano,
                            DsNumeroPlano = f.Resultado.DsNumeroPlano,
                            DsExpediente = f.Resultado.DsExpediente,
                            DsSeccion = f.Resultado.DsSeccion,
                            DsManzana = f.Resultado.DsManzana,
                            DsParcela = f.Resultado.DsParcela,
                            DsDireccion = f.Resultado.DsDireccion,
                            CdEstadoControl = f.Resultado.CdEstadoControl,
                            NuConfianzaCategoriaPlano = f.Resultado.NuConfianzaCategoriaPlano,
                            NuConfianzaTipoPlano = f.Resultado.NuConfianzaTipoPlano,
                            NuConfianzaNumeroPlano = f.Resultado.NuConfianzaNumeroPlano,
                            NuConfianzaExpediente = f.Resultado.NuConfianzaExpediente,
                            NuConfianzaSeccion = f.Resultado.NuConfianzaSeccion,
                            NuConfianzaManzana = f.Resultado.NuConfianzaManzana,
                            NuConfianzaParcela = f.Resultado.NuConfianzaParcela,
                            NuConfianzaDireccion = f.Resultado.NuConfianzaDireccion,
                            DsCategoriaPlano = _categoriasPlano.FirstOrDefault(c => c.CdCategoriaPlano == f.Resultado.CdCategoriaPlano)?.DsCategoriaPlano,
                            DsTipoPlano = _tiposPlano.FirstOrDefault(t => t.CdTipoPlano == f.Resultado.CdTipoPlano)?.DsTipoPlano,
                            DsObservaciones = f.Resultado.DsObservaciones
                        }
                    }).ToList();
            }
            else
            {
                var loteDAL = new LoteDAL();
                var resultadoIADAL = new ResultadoIADAL();

                var archivos = loteDAL.ObtenerArchivosPaginasPorLote(_cdLote);
                var resultados = resultadoIADAL.ObtenerPorLote(_cdLote, chkMostrarTodos.Checked);
                var resultadosPorPagina = resultados.ToDictionary(r => r.CdArchivoPagina, r => r);

                _filasCompletas = archivos
                    .Where(a => resultadosPorPagina.ContainsKey(a.CdArchivoPagina))
                    .Select(a => new FilaArchivoPagina
                    {
                        Archivo = a,
                        Resultado = resultadosPorPagina[a.CdArchivoPagina]
                    }).ToList();
            }

            ConfigurarDataGridView();
            AplicarFiltrosYRefrescar();
        }

        private void chkMostrarTodos_CheckedChanged(object sender, EventArgs e)
        {
            CargarDatosGrilla();
        }

        private void ConfigurarDataGridView()
        {
            if (dgvArchivos.Columns.Count > 0)
                return;

            dgvArchivos.AutoGenerateColumns = false;
            dgvArchivos.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "dsNombreArchivoPagina",
                DataPropertyName = "DsNombreArchivoPagina",
                HeaderText = "Archivo/Página"
            });
            dgvArchivos.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "dsCategoriaPlano",
                DataPropertyName = "DsCategoriaPlano",
                HeaderText = "Categoría de Plano"
            });
            dgvArchivos.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "dsTipoPlano",
                DataPropertyName = "DsTipoPlano",
                HeaderText = "Tipo de Plano"
            });
            dgvArchivos.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "dsNumeroPlano",
                DataPropertyName = "DsNumeroPlano",
                HeaderText = "Número de Plano"
            });
            dgvArchivos.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "dsExpediente",
                DataPropertyName = "DsExpediente",
                HeaderText = "Expediente"
            });
            dgvArchivos.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "dsSeccion",
                DataPropertyName = "DsSeccion",
                HeaderText = "Sección"
            });
            dgvArchivos.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "dsManzana",
                DataPropertyName = "DsManzana",
                HeaderText = "Manzana"
            });
            dgvArchivos.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "dsParcela",
                DataPropertyName = "DsParcela",
                HeaderText = "Parcela"
            });
            dgvArchivos.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "dsDireccion",
                DataPropertyName = "DsDireccion",
                HeaderText = "Dirección"
            });
        }

        #endregion

        #region Filtros

        private void btnAplicarFiltros_Click(object sender, EventArgs e)
        {
            AplicarFiltrosYRefrescar();
        }

        private void btnLimpiarFiltrosPagina_Click(object sender, EventArgs e)
        {
            cboCategoriaPlanoFiltro.SelectedIndex = 0;
            cboTipoPlanoFiltro.SelectedIndex = 0;
            chkFaltaCategoriaPlano.Checked = false;
            chkFaltaTipoPlano.Checked = false;
            chkFaltaNumeroPlano.Checked = false;
            chkFaltaExpediente.Checked = false;
            chkFaltaSeccion.Checked = false;
            chkFaltaManzana.Checked = false;
            chkFaltaParcela.Checked = false;
            chkFaltaDireccion.Checked = false;
            nudExactitudMinima.Value = 0;

            AplicarFiltrosYRefrescar();
        }

        private void AplicarFiltrosYRefrescar()
        {
            IEnumerable<FilaArchivoPagina> filas = _filasCompletas;

            if (cboCategoriaPlanoFiltro.SelectedItem is CategoriaPlano categoriaSeleccionada && categoriaSeleccionada.CdCategoriaPlano != 0)
            {
                filas = filas.Where(f => f.Resultado?.CdCategoriaPlano == categoriaSeleccionada.CdCategoriaPlano);
            }

            if (cboTipoPlanoFiltro.SelectedItem is TipoPlano tipoSeleccionado && tipoSeleccionado.CdTipoPlano != 0)
            {
                filas = filas.Where(f => f.Resultado?.CdTipoPlano == tipoSeleccionado.CdTipoPlano);
            }

            if (chkFaltaCategoriaPlano.Checked)
                filas = filas.Where(f => f.Resultado?.CdCategoriaPlano == null);

            if (chkFaltaTipoPlano.Checked)
                filas = filas.Where(f => f.Resultado?.CdTipoPlano == null);

            if (chkFaltaNumeroPlano.Checked)
                filas = filas.Where(f => string.IsNullOrWhiteSpace(f.DsNumeroPlano));

            if (chkFaltaExpediente.Checked)
                filas = filas.Where(f => !EsExpedienteValido(f.DsExpediente));

            if (chkFaltaSeccion.Checked)
                filas = filas.Where(f => string.IsNullOrWhiteSpace(f.DsSeccion));

            if (chkFaltaManzana.Checked)
                filas = filas.Where(f => string.IsNullOrWhiteSpace(f.DsManzana));

            if (chkFaltaParcela.Checked)
                filas = filas.Where(f => string.IsNullOrWhiteSpace(f.DsParcela));

            if (chkFaltaDireccion.Checked)
                filas = filas.Where(f => string.IsNullOrWhiteSpace(f.DsDireccion));

            if (nudExactitudMinima.Value > 0)
                filas = filas.Where(f => f.ExactitudPromedio >= nudExactitudMinima.Value);

            dgvArchivos.DataSource = filas.ToList();
        }

        private void dgvArchivos_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= dgvArchivos.Rows.Count)
                return;

            if (dgvArchivos.Rows[e.RowIndex].DataBoundItem is FilaArchivoPagina fila
                && fila.Resultado != null
                && (fila.Resultado.CdEstadoControl == ResultadoIA.EstadosControl.Controlado
                    || fila.Resultado.CdEstadoControl == ResultadoIA.EstadosControl.PaginaIlegible
                    || fila.Resultado.CdEstadoControl == ResultadoIA.EstadosControl.DatosIlegibles
                    || fila.Resultado.CdEstadoControl == ResultadoIA.EstadosControl.CasosEspeciales
                    || fila.Resultado.CdEstadoControl == ResultadoIA.EstadosControl.ParcelasMultiples))
            {
                dgvArchivos.Rows[e.RowIndex].DefaultCellStyle.BackColor = Color.FromArgb(30, 90, 30);
                dgvArchivos.Rows[e.RowIndex].DefaultCellStyle.ForeColor = Color.White;
                dgvArchivos.Rows[e.RowIndex].DefaultCellStyle.SelectionBackColor = Color.FromArgb(50, 130, 50);
            }
        }

        #endregion

        #region Selección de fila / panel de detalle

        private void dgvArchivos_SelectionChanged(object sender, EventArgs e)
        {
            if (dgvArchivos.CurrentRow?.DataBoundItem is FilaArchivoPagina fila)
            {
                _filaSeleccionada = fila;
                MostrarDetalle(fila);
            }
            else
            {
                _filaSeleccionada = null;
                LimpiarPanelDetalle();
            }
        }

        private void MostrarDetalle(FilaArchivoPagina fila)
        {
            lblCabeceraArchivo.Text = fila.Archivo.DsNombreArchivoPagina;
            lblNombreArchivoOriginal.Text = $"Archivo original: {fila.Archivo.NombreArchivo ?? fila.Archivo.DsArchivoOriginal}";
            lblNuPagina.Text = $"Página: {fila.Archivo.NuPagina}";
            lblSnGirada.Text = $"Girada: {fila.Archivo.SnGirada}";
            lblSnPosibleBlanca.Text = $"Posible Blanca: {fila.Archivo.SnPosibleBlanca}";

            var resultado = fila.Resultado;

            _valoresOriginalesResultado = resultado == null ? null : new ResultadoIA
            {
                CdResultado = resultado.CdResultado,
                CdCategoriaPlano = resultado.CdCategoriaPlano,
                CdTipoPlano = resultado.CdTipoPlano,
                DsNumeroPlano = resultado.DsNumeroPlano,
                DsExpediente = resultado.DsExpediente,
                DsSeccion = resultado.DsSeccion,
                DsManzana = resultado.DsManzana,
                DsParcela = resultado.DsParcela,
                DsDireccion = resultado.DsDireccion,
                DsObservaciones = resultado.DsObservaciones
            };

            cboCategoriaPlanoDetalle.SelectedValue = resultado?.CdCategoriaPlano ?? 0;
            ActualizarTiposPlanoDetalle(resultado?.CdCategoriaPlano);
            cboTipoPlanoDetalle.SelectedValue = resultado?.CdTipoPlano ?? 0;
            txtNumeroPlano.Text = resultado?.DsNumeroPlano ?? string.Empty;
            CargarExpedienteEnCampos(resultado?.DsExpediente);
            txtSeccion.Text = resultado?.DsSeccion ?? string.Empty;
            txtManzana.Text = resultado?.DsManzana ?? string.Empty;
            txtParcela.Text = resultado?.DsParcela ?? string.Empty;
            txtDireccion.Text = resultado?.DsDireccion ?? string.Empty;
            txtObservaciones.Text = resultado?.DsObservaciones ?? string.Empty;

            lblConfianzaCategoriaPlano.Text = FormatearConfianza(resultado?.NuConfianzaCategoriaPlano);
            lblConfianzaTipoPlano.Text = FormatearConfianza(resultado?.NuConfianzaTipoPlano);
            lblConfianzaNumeroPlano.Text = FormatearConfianza(resultado?.NuConfianzaNumeroPlano);
            lblConfianzaExpediente.Text = FormatearConfianza(resultado?.NuConfianzaExpediente);
            lblConfianzaSeccion.Text = FormatearConfianza(resultado?.NuConfianzaSeccion);
            lblConfianzaManzana.Text = FormatearConfianza(resultado?.NuConfianzaManzana);
            lblConfianzaParcela.Text = FormatearConfianza(resultado?.NuConfianzaParcela);
            lblConfianzaDireccion.Text = FormatearConfianza(resultado?.NuConfianzaDireccion);

            MostrarVisorJPG();
            CargarImagenDeFila(fila);
        }

        private void LimpiarPanelDetalle()
        {
            _valoresOriginalesResultado = null;
            lblCabeceraArchivo.Text = "(seleccione una página)";
            lblNombreArchivoOriginal.Text = "Archivo original: -";
            lblNuPagina.Text = "Página: -";
            lblSnGirada.Text = "Girada: -";
            lblSnPosibleBlanca.Text = "Posible Blanca: -";

            cboCategoriaPlanoDetalle.SelectedIndex = -1;
            ActualizarTiposPlanoDetalle(null);
            cboTipoPlanoDetalle.SelectedIndex = -1;
            txtNumeroPlano.Text = string.Empty;
            CargarExpedienteEnCampos(null);
            txtSeccion.Text = string.Empty;
            txtManzana.Text = string.Empty;
            txtParcela.Text = string.Empty;
            txtDireccion.Text = string.Empty;
            txtObservaciones.Text = string.Empty;

            lblConfianzaCategoriaPlano.Text = "-- %";
            lblConfianzaTipoPlano.Text = "-- %";
            lblConfianzaNumeroPlano.Text = "-- %";
            lblConfianzaExpediente.Text = "-- %";
            lblConfianzaSeccion.Text = "-- %";
            lblConfianzaManzana.Text = "-- %";
            lblConfianzaParcela.Text = "-- %";
            lblConfianzaDireccion.Text = "-- %";

            MostrarVisorJPG();
            LimpiarImagen();
        }

        private static string FormatearConfianza(decimal? confianza)
        {
            return confianza.HasValue ? $"{confianza.Value * 100m:0.#} %" : "-- %";
        }

        /// <summary>
        /// Valida que el expediente respete el formato EX-YYYY-NNNNNNNN-GCABA-REPARTICION
        /// (EX literal, anio de 4 digitos, numero de 8 digitos, GCABA literal y reparticion no vacia).
        /// Si no respeta este formato, se considera como si faltara el expediente.
        /// </summary>
        private static readonly System.Text.RegularExpressions.Regex _regexExpedienteValido =
            new(@"^EX-\d{4}-\d{8}-GCABA-.+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        private static bool EsExpedienteValido(string? dsExpediente)
        {
            if (string.IsNullOrWhiteSpace(dsExpediente))
                return false;

            return _regexExpedienteValido.IsMatch(dsExpediente.Trim());
        }

        /// <summary>
        /// Parsea el nombre del archivo original (formato EX-ANIO-NUMERO-XXX-REPARTICION-...)
        /// y vuelca el anio, numero y reparticion en los campos de expediente, siempre
        /// que las validaciones (anio entre 1900-2050, numero de 8 digitos) se cumplan.
        /// Si el parseo o alguna validacion falla, no realiza ningun cambio.
        /// </summary>
        /// <summary>
        /// Parsea el expediente desde el nombre del archivo original. Soporta dos formatos:
        /// - Forma 1: EX-ANIO-NUMERO-   -MGEYA-REPARTICION-PLANOS (la parte [3] viene vacia/solo espacios,
        ///   la reparticion esta en la parte [5]).
        /// - Forma 2: EX-ANIO-NUMERO-REPARTICION-PLANOS_PAGINA (la parte [3] no esta vacia,
        ///   la reparticion esta directamente en la parte [3]).
        /// </summary>
        private void btnParsearExpedienteDeArchivo_Click(object sender, EventArgs e)
        {
            if (_filaSeleccionada == null)
                return;

            string? nombreArchivoOriginal = _filaSeleccionada.Archivo.NombreArchivo ?? _filaSeleccionada.Archivo.DsArchivoOriginal;
            if (string.IsNullOrWhiteSpace(nombreArchivoOriginal))
                return;

            string nombreSinExtension = Path.GetFileNameWithoutExtension(nombreArchivoOriginal);
            string[] partes = nombreSinExtension.Split('-', StringSplitOptions.None);

            if (!TryParsearExpedienteDeArchivo(partes, out string ex, out string anio, out string numero, out string reparticion))
                return;

            txtExpedienteEx.Text = ex;
            txtExpedienteAnio.Text = anio;
            txtExpedienteNumero.Text = numero;
            txtExpedienteReparticion.Text = reparticion;
        }

        /// <summary>
        /// Logica compartida (tambien usada por FrmVerRegistroAuditoria) para interpretar las
        /// partes del nombre de archivo separadas por "-" y extraer Ex/Anio/Numero/Reparticion,
        /// soportando tanto el formato EX-ANIO-NUMERO-   -MGEYA-REPARTICION-PLANOS como el
        /// formato EX-ANIO-NUMERO-REPARTICION-PLANOS_PAGINA.
        /// </summary>
        internal static bool TryParsearExpedienteDeArchivo(string[] partes, out string ex, out string anio, out string numero, out string reparticion)
        {
            ex = string.Empty;
            anio = string.Empty;
            numero = string.Empty;
            reparticion = string.Empty;

            if (partes.Length < 4)
                return false;

            ex = partes[0].Trim();
            anio = partes[1].Trim();
            numero = partes[2].Trim();

            bool esFormaConEspacioEnParte3 = string.IsNullOrWhiteSpace(partes[3]);

            if (esFormaConEspacioEnParte3)
            {
                if (partes.Length < 6)
                    return false;

                reparticion = partes[5].Trim();
            }
            else
            {
                reparticion = partes[3].Trim();
            }

            if (string.IsNullOrWhiteSpace(ex))
                return false;

            if (!int.TryParse(anio, out int anioValor) || anioValor < 1900 || anioValor > 2050)
                return false;

            if (numero.Length != 8 || !numero.All(char.IsDigit))
                return false;

            if (string.IsNullOrWhiteSpace(reparticion))
                return false;

            return true;
        }

        /// <summary>
        /// Distribuye el expediente (formato EX-ANIO-NUMERO-GCABA-REPARTICION) en los
        /// 5 textbox del panel de detalle. Si no tiene exactamente 5 partes, se vuelca
        /// el valor completo en el 5to campo (Reparticion) para no perder informacion.
        /// </summary>
        private void CargarExpedienteEnCampos(string? dsExpediente)
        {
            txtExpedienteEx.Text = "EX";
            txtExpedienteGcaba.Text = "GCABA";

            if (string.IsNullOrWhiteSpace(dsExpediente))
            {
                txtExpedienteAnio.Text = string.Empty;
                txtExpedienteNumero.Text = string.Empty;
                txtExpedienteReparticion.Text = string.Empty;
                return;
            }

            string[] partes = dsExpediente.Split('-', StringSplitOptions.None);

            if (partes.Length == 5)
            {
                txtExpedienteAnio.Text = partes[1].Trim();
                txtExpedienteNumero.Text = partes[2].Trim();
                txtExpedienteReparticion.Text = partes[4].Trim();
            }
            else
            {
                txtExpedienteAnio.Text = string.Empty;
                txtExpedienteNumero.Text = string.Empty;
                txtExpedienteReparticion.Text = dsExpediente.Trim();
            }
        }

        /// <summary>
        /// Reconstruye el expediente concatenando los 5 campos con guiones, completando
        /// el numero de expediente con ceros a la izquierda hasta 8 digitos y validando
        /// que la reparticion exista en TD_REPARTICIONES.
        /// </summary>
        private string? ArmarExpedienteDesdeCampos(out bool reparticionValida)
        {
            reparticionValida = true;

            string ex = string.IsNullOrWhiteSpace(txtExpedienteEx.Text) ? "EX" : txtExpedienteEx.Text.Trim();
            string anio = txtExpedienteAnio.Text.Trim();
            string numero = txtExpedienteNumero.Text.Trim();
            const string gcaba = "GCABA";
            string reparticion = txtExpedienteReparticion.Text.Trim();

            if (string.IsNullOrEmpty(anio) && string.IsNullOrEmpty(numero) && string.IsNullOrEmpty(reparticion))
            {
                return null;
            }

            if (int.TryParse(numero, out int numeroExpediente))
            {
                numero = numeroExpediente.ToString("D8");
            }

            if (!string.IsNullOrEmpty(reparticion))
            {
                reparticionValida = _reparticiones.Any(r =>
                    string.Equals(r.DsReparticion, reparticion, StringComparison.OrdinalIgnoreCase));
            }

            return $"{ex}-{anio}-{numero}-{gcaba}-{reparticion}";
        }

        /// <summary>
        /// La ruta almacenada en DsRutaCompleta corresponde al archivo PDF original de la página;
        /// el recorte JPG usado por el visor se guarda con el mismo nombre y extensión .jpg.
        /// </summary>
        private static string ObtenerRutaImagenJPG(string rutaCompleta)
        {
            return string.IsNullOrWhiteSpace(rutaCompleta)
                ? string.Empty
                : Path.ChangeExtension(rutaCompleta, ".jpg");
        }

        #endregion

        #region Visor de imagen / zoom

        /// <summary>
        /// Carga la imagen JPG del visor para la fila indicada, obteniendo los bytes
        /// desde la API (modo remoto, ya que el cliente no tiene acceso al storage)
        /// o desde el archivo local (modo local).
        /// </summary>
        private void CargarImagenDeFila(FilaArchivoPagina fila)
        {
            if (SesionApi.ModoRemoto)
            {
                try
                {
                    byte[] bytes = _apiCliente!.ObtenerJpgAsync(_cdLote, fila.Archivo.CdArchivoPagina)
                        .GetAwaiter().GetResult();
                    CargarImagenDesdeBytes(bytes);
                }
                catch (Exception ex)
                {
                    LimpiarImagen();
                    MessageBox.Show($"No se pudo cargar la imagen desde la API: {ex.Message}", "Aviso",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            else
            {
                CargarImagen(ObtenerRutaImagenJPG(fila.Archivo.DsRutaCompleta));
            }
        }

        private void CargarImagen(string rutaImagen)
        {
            LimpiarImagen();

            if (string.IsNullOrWhiteSpace(rutaImagen) || !File.Exists(rutaImagen))
            {
                return;
            }

            try
            {
                CargarImagenDesdeBytes(File.ReadAllBytes(rutaImagen));
            }
            catch (Exception ex)
            {
                MessageBox.Show($"No se pudo cargar la imagen: {ex.Message}", "Aviso",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void CargarImagenDesdeBytes(byte[] bytes)
        {
            LimpiarImagen();

            if (bytes == null || bytes.Length == 0)
                return;

            try
            {
                using var stream = new MemoryStream(bytes);
                pictureBoxImagen.Image = Image.FromStream(stream);
                _factorZoom = 1.0f;
                AplicarZoom();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"No se pudo cargar la imagen: {ex.Message}", "Aviso",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void LimpiarImagen()
        {
            pictureBoxImagen.Image?.Dispose();
            pictureBoxImagen.Image = null;
            _factorZoom = 1.0f;
            lblZoom.Text = "100 %";
        }

        /// <summary>
        /// Muestra el visor de imagen JPG (recorte). El PDF original se abre con la
        /// aplicación predeterminada de Windows en lugar de mostrarse embebido en la pantalla.
        /// </summary>
        private void MostrarVisorJPG()
        {
            pictureBoxImagen.Visible = true;
        }

        /// <summary>
        /// Abre el PDF original de la página con la aplicación predeterminada de Windows
        /// (por ejemplo, Edge o el lector de PDF configurado por el usuario).
        /// </summary>
        private static void AbrirPdfConAplicacionPredeterminada(string rutaPdf)
        {
            if (string.IsNullOrWhiteSpace(rutaPdf) || !File.Exists(rutaPdf))
            {
                MessageBox.Show("No se encontró el archivo PDF original.", "Aviso",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo(rutaPdf)
                {
                    UseShellExecute = true
                };
                System.Diagnostics.Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"No se pudo abrir el PDF: {ex.Message}", "Aviso",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void AplicarZoom()
        {
            if (pictureBoxImagen.Image == null)
                return;

            int nuevoAncho = (int)(pictureBoxImagen.Image.Width * _factorZoom);
            int nuevoAlto = (int)(pictureBoxImagen.Image.Height * _factorZoom);

            pictureBoxImagen.Size = new Size(nuevoAncho, nuevoAlto);
            lblZoom.Text = $"{(int)(_factorZoom * 100)} %";
        }

        // Ajuste 2 (posicionar la imagen en la esquina inferior derecha) comentado temporalmente:
        // aun no se comporta como se espera en todos los casos (paginas con distinta resolucion),
        // se deja el codigo para retomarlo mas adelante.
        // /// <summary>
        // /// Ubica la imagen del visor en la esquina inferior derecha del area de scroll.
        // /// Si la imagen es mas chica que el area visible, se alinea el control ahi.
        // /// Si la imagen es mas grande (caso mas comun, con scrollbars), se desplaza el
        // /// scroll para que la vista inicial muestre la esquina inferior derecha de la
        // /// imagen, que es donde generalmente estan los datos a controlar.
        // /// </summary>
        // private void PosicionarImagenEnEsquinaInferiorDerecha()
        // {
        //     if (pictureBoxImagen.Image == null)
        //         return;
        //
        //     int x = Math.Max(0, panelImagenScroll.ClientSize.Width - pictureBoxImagen.Width);
        //     int y = Math.Max(0, panelImagenScroll.ClientSize.Height - pictureBoxImagen.Height);
        //
        //     pictureBoxImagen.Location = new Point(x, y);
        //
        //     int desplazamientoX = Math.Max(0, pictureBoxImagen.Width - panelImagenScroll.ClientSize.Width);
        //     int desplazamientoY = Math.Max(0, pictureBoxImagen.Height - panelImagenScroll.ClientSize.Height);
        //
        //     panelImagenScroll.AutoScrollPosition = new Point(desplazamientoX, desplazamientoY);
        // }

        private void btnZoomMas_Click(object sender, EventArgs e)
        {
            _factorZoom = Math.Min(_factorZoom + 0.25f, 5.0f);
            AplicarZoom();
        }

        private void btnZoomMenos_Click(object sender, EventArgs e)
        {
            _factorZoom = Math.Max(_factorZoom - 0.25f, 0.25f);
            AplicarZoom();
        }

        private void btnZoomAjustar_Click(object sender, EventArgs e)
        {
            if (pictureBoxImagen.Image == null)
                return;

            float factorAncho = (float)panelImagenScroll.ClientSize.Width / pictureBoxImagen.Image.Width;
            float factorAlto = (float)panelImagenScroll.ClientSize.Height / pictureBoxImagen.Image.Height;
            _factorZoom = Math.Min(factorAncho, factorAlto);
            AplicarZoom();
        }

        /// <summary>
        /// Permite arrastrar la imagen con el mouse para navegar cuando el zoom
        /// hace que sea más grande que el área visible de panelImagenScroll.
        /// Se engancha tanto en pictureBoxImagen como en panelImagenScroll (para que
        /// también funcione al hacer click en el fondo/borde negro alrededor de la imagen).
        /// Las coordenadas se convierten a pantalla para que el arrastre sea consistente
        /// sin importar cuál de los dos controles disparó el evento.
        /// </summary>
        private void pictureBoxImagen_MouseDown(object? sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || pictureBoxImagen.Image == null || sender is not Control control)
                return;

            _arrastrandoImagen = true;
            _puntoInicialArrastre = control.PointToScreen(e.Location);
            pictureBoxImagen.Cursor = Cursors.SizeAll;
        }

        private void pictureBoxImagen_MouseMove(object? sender, MouseEventArgs e)
        {
            if (!_arrastrandoImagen || sender is not Control control)
                return;

            Point puntoActual = control.PointToScreen(e.Location);
            int deltaX = puntoActual.X - _puntoInicialArrastre.X;
            int deltaY = puntoActual.Y - _puntoInicialArrastre.Y;
            _puntoInicialArrastre = puntoActual;

            var posicionActual = panelImagenScroll.AutoScrollPosition;
            int nuevoX = -posicionActual.X - deltaX;
            int nuevoY = -posicionActual.Y - deltaY;

            panelImagenScroll.AutoScrollPosition = new Point(nuevoX, nuevoY);
        }

        private void pictureBoxImagen_MouseUp(object? sender, MouseEventArgs e)
        {
            if (!_arrastrandoImagen)
                return;

            _arrastrandoImagen = false;
            pictureBoxImagen.Cursor = Cursors.Default;
        }

        #endregion

        #region Botones de acción (funcionalidad completa en Parte 3)

        private void btnVerImagenPDF_Click(object sender, EventArgs e)
        {
            if (_filaSeleccionada == null)
            {
                MessageBox.Show("Seleccione una página de la grilla.", "Aviso",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (SesionApi.ModoRemoto)
            {
                AbrirPdfRemoto(_filaSeleccionada.Archivo);
            }
            else
            {
                AbrirPdfConAplicacionPredeterminada(_filaSeleccionada.Archivo.DsRutaCompleta);
            }
        }

        /// <summary>
        /// Descarga el PDF de la página seleccionada desde la API y lo abre con la
        /// aplicación predeterminada de Windows, ya que el cliente no tiene acceso
        /// directo al storage del servidor en modo remoto.
        /// </summary>
        private void AbrirPdfRemoto(ArchivoPagina archivo)
        {
            try
            {
                byte[] bytes = _apiCliente!.ObtenerPdfAsync(_cdLote, archivo.CdArchivoPagina)
                    .GetAwaiter().GetResult();

                string rutaTemporal = IndexadorIA.Negocio.Api.TempRemoto.NuevaRuta($"{Guid.NewGuid():N}.pdf");
                File.WriteAllBytes(rutaTemporal, bytes);

                var psi = new System.Diagnostics.ProcessStartInfo(rutaTemporal)
                {
                    UseShellExecute = true
                };
                System.Diagnostics.Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"No se pudo obtener el PDF desde la API: {ex.Message}", "Aviso",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void btnGuardarControlada_Click(object sender, EventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(txtParcela.Text)
                && txtParcela.Text.Split('.', StringSplitOptions.None).Length > 1)
            {
                MessageBox.Show(
                    "Si la parcela tiene mas de un termino (separado por \".\"), se debe guardar como casos especiales",
                    "Parcela inválida", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!string.IsNullOrWhiteSpace(txtDireccion.Text) && txtDireccion.Text.Contains("CALLE", StringComparison.OrdinalIgnoreCase))
            {
                var confirmacionCalle = MessageBox.Show(
                    "El campo Dirección contiene la palabra \"CALLE\". ¿Desea guardar igualmente?",
                    "Dirección inválida", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);

                if (confirmacionCalle != DialogResult.Yes)
                    return;
            }

            GuardarControl(ResultadoIA.EstadosControl.Controlado, "guardar y marcar como controlada");
        }

        private void btnGuardarCasosEspeciales_Click(object sender, EventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(txtParcela.Text)
                && txtParcela.Text.Split('.', StringSplitOptions.None).Length <= 1)
            {
                MessageBox.Show(
                    "Si la parcela tiene un solo termino, se debe guardar como normal (Guardar y Marcar Controlada).",
                    "Parcela inválida", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!string.IsNullOrWhiteSpace(txtDireccion.Text) && txtDireccion.Text.Contains("CALLE", StringComparison.OrdinalIgnoreCase))
            {
                var confirmacionCalle = MessageBox.Show(
                    "El campo Dirección contiene la palabra \"CALLE\". ¿Desea guardar igualmente?",
                    "Dirección inválida", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);

                if (confirmacionCalle != DialogResult.Yes)
                    return;
            }

            GuardarControl(ResultadoIA.EstadosControl.CasosEspeciales, "guardar como casos especiales");
        }

        /// <summary>
        /// Realiza las validaciones y el guardado comunes a btnGuardarControlada_Click y
        /// btnGuardarCasosEspeciales_Click, difiriendo únicamente en el cdEstadoControl persistido.
        /// </summary>
        private void GuardarControl(int cdEstadoControl, string descripcionAccion)
        {
            if (_filaSeleccionada?.Resultado == null)
            {
                MessageBox.Show("Seleccione una página de la grilla.", "Aviso",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            bool categoriaCompleta = cboCategoriaPlanoDetalle.SelectedValue is int cdCategoriaPlanoValidar && cdCategoriaPlanoValidar != 0;
            bool tipoPlanoCompleto = cboTipoPlanoDetalle.SelectedValue is int cdTipoPlanoValidar && cdTipoPlanoValidar != 0;

            if (!categoriaCompleta
                || !tipoPlanoCompleto
                || string.IsNullOrWhiteSpace(txtSeccion.Text)
                || string.IsNullOrWhiteSpace(txtManzana.Text)
                || string.IsNullOrWhiteSpace(txtParcela.Text)
                || string.IsNullOrWhiteSpace(txtDireccion.Text))
            {
                MessageBox.Show(
                    "Para marcar el registro como Controlado debe completar los campos: Categoría de Plano, Tipo de Plano, Sección, Manzana, Parcela y Dirección.\n\nLos campos Expediente y Número de Plano pueden quedar incompletos.",
                    "Datos incompletos", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string? dsExpedienteArmado = ArmarExpedienteDesdeCampos(out bool reparticionValida);

            if (!reparticionValida)
            {
                MessageBox.Show(
                    $"La repartición \"{txtExpedienteReparticion.Text.Trim()}\" no existe en TD_REPARTICIONES. Corríjala antes de guardar.",
                    "Repartición inválida", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!string.IsNullOrWhiteSpace(txtDireccion.Text) && ContieneCaracteresInvalidos(txtDireccion.Text, out char caracterInvalido))
            {
                MessageBox.Show(
                    $"El campo Dirección no puede contener el carácter \"{caracterInvalido}\". Corríjalo antes de guardar.",
                    "Dirección inválida", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!string.IsNullOrWhiteSpace(txtNumeroPlano.Text) && !EsNumeroPlanoValido(txtNumeroPlano.Text, out string mensajeErrorNumeroPlano))
            {
                MessageBox.Show(
                    $"El campo Número de Plano no tiene un formato válido (M-9999-Año). {mensajeErrorNumeroPlano}",
                    "Número de Plano inválido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            bool seccionValida = ValidarSeccion(txtSeccion.Text.Trim(), out string mensajeErrorSeccion);
            if (!string.IsNullOrWhiteSpace(txtSeccion.Text) && !seccionValida)
            {
                var confirmacionSeccion = MessageBox.Show(
                    $"El campo Sección no tiene un formato válido: {mensajeErrorSeccion}\n\n¿Desea guardar igualmente?",
                    "Sección inválida", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);

                if (confirmacionSeccion != DialogResult.Yes)
                    return;
            }

            bool manzanaValida = ValidarManzana(txtManzana.Text.Trim(), out string manzanaNormalizada, out string mensajeErrorManzana);
            if (!string.IsNullOrWhiteSpace(txtManzana.Text) && !manzanaValida)
            {
                var confirmacionManzana = MessageBox.Show(
                    $"El campo Manzana no tiene un formato válido: {mensajeErrorManzana}\n\n¿Desea guardar igualmente?",
                    "Manzana inválida", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);

                if (confirmacionManzana != DialogResult.Yes)
                    return;
            }

            bool parcelaValida = ValidarParcela(txtParcela.Text.Trim(), out string parcelaNormalizada, out string mensajeErrorParcela);
            if (!string.IsNullOrWhiteSpace(txtParcela.Text) && !parcelaValida)
            {
                var confirmacionParcela = MessageBox.Show(
                    $"El campo Parcela no tiene un formato válido: {mensajeErrorParcela}\n\n¿Desea guardar igualmente?",
                    "Parcela inválida", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);

                if (confirmacionParcela != DialogResult.Yes)
                    return;
            }

            if (string.IsNullOrWhiteSpace(txtExpedienteAnio.Text)
                && string.IsNullOrWhiteSpace(txtExpedienteNumero.Text)
                && string.IsNullOrWhiteSpace(txtExpedienteReparticion.Text))
            {
                var confirmacionExpediente = MessageBox.Show(
                    "El campo expediente esta vacio, desea continuar?",
                    "Expediente vacío", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);

                if (confirmacionExpediente != DialogResult.Yes)
                    return;
            }

            if (!string.IsNullOrWhiteSpace(txtDireccion.Text) && ContieneNumeroDeMasDeCuatroDigitos(txtDireccion.Text))
            {
                var confirmacionDireccion = MessageBox.Show(
                    "Revise el campo Dirección. Esta seguro de continuar?",
                    "Verifique la Dirección", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);

                if (confirmacionDireccion != DialogResult.Yes)
                    return;
            }

            if (!string.IsNullOrWhiteSpace(txtDireccion.Text) && ContieneCalleDesconocida(txtDireccion.Text))
            {
                var confirmacionCalle = MessageBox.Show(
                    "Advertencia: Esta seguro que la calle ingresada es correcta?",
                    "Verifique la Dirección", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);

                if (confirmacionCalle != DialogResult.Yes)
                    return;
            }

            try
            {
                var resultado = _filaSeleccionada.Resultado;
                int cdUsuario = SesionActual.UsuarioActual?.CdUsuario ?? 0;

                resultado.CdCategoriaPlano = cboCategoriaPlanoDetalle.SelectedValue is int cdCategoriaPlano && cdCategoriaPlano != 0 ? cdCategoriaPlano : null;
                resultado.CdTipoPlano = cboTipoPlanoDetalle.SelectedValue is int cdTipoPlano && cdTipoPlano != 0 ? cdTipoPlano : null;
                resultado.DsNumeroPlano = txtNumeroPlano.Text;
                resultado.DsExpediente = dsExpedienteArmado;
                resultado.DsSeccion = string.IsNullOrWhiteSpace(txtSeccion.Text) ? txtSeccion.Text : txtSeccion.Text.Trim().Replace("-", ".");
                resultado.DsManzana = string.IsNullOrWhiteSpace(txtManzana.Text) ? txtManzana.Text : (manzanaValida ? manzanaNormalizada : txtManzana.Text.Trim().Replace("-", "."));
                resultado.DsParcela = string.IsNullOrWhiteSpace(txtParcela.Text) ? txtParcela.Text : (parcelaValida ? parcelaNormalizada : txtParcela.Text.Trim().Replace("-", "."));
                resultado.DsDireccion = txtDireccion.Text;

                _ultimaSeccion = txtSeccion.Text;
                _ultimaManzana = txtManzana.Text;
                _ultimaParcela = txtParcela.Text;
                _ultimaDireccion = txtDireccion.Text;

                bool modificoDatos = DatosFueronModificados(resultado);
                string? dsObservaciones = string.IsNullOrWhiteSpace(txtObservaciones.Text) ? null : txtObservaciones.Text.Trim();

                if (SesionApi.ModoRemoto)
                {
                    var requestDatos = new ActualizarResultadoApiRequestDto
                    {
                        CdCategoriaPlano = resultado.CdCategoriaPlano,
                        CdTipoPlano = resultado.CdTipoPlano,
                        DsNumeroPlano = resultado.DsNumeroPlano,
                        DsExpediente = resultado.DsExpediente,
                        DsSeccion = resultado.DsSeccion,
                        DsManzana = resultado.DsManzana,
                        DsParcela = resultado.DsParcela,
                        DsDireccion = resultado.DsDireccion
                    };

                    _apiCliente!.ActualizarDatosResultadoAsync(resultado.CdResultado, requestDatos)
                        .GetAwaiter().GetResult();

                    _apiCliente!.ActualizarEstadoControlResultadoAsync(resultado.CdResultado, new ActualizarEstadoControlApiRequestDto
                    {
                        CdEstadoControl = cdEstadoControl,
                        SnModificaDatos = modificoDatos ? "SI" : "NO",
                        DsObservaciones = dsObservaciones
                    }).GetAwaiter().GetResult();

                    var correccionesApi = ObtenerCorreccionesSiCorresponde(resultado);
                    if (correccionesApi.Count > 0)
                    {
                        _apiCliente!.RegistrarCorreccionesResultadoAsync(resultado.CdResultado, new RegistrarCorreccionesApiRequestDto
                        {
                            Correcciones = correccionesApi
                        }).GetAwaiter().GetResult();
                    }
                }
                else
                {
                    RegistrarCorreccionesSiCorresponde(resultado, cdUsuario);

                    var resultadoIADAL = new ResultadoIADAL();
                    resultadoIADAL.ActualizarDatos(resultado, cdUsuario);
                    resultadoIADAL.ActualizarEstadoControl(
                        resultado.CdResultado,
                        cdEstadoControl,
                        modificoDatos ? "SI" : "NO",
                        cdUsuario,
                        dsObservaciones);
                }

                CargarDatosGrilla();
                ActualizarPanelProduccion();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"No se pudo {descripcionAccion}: {ex.Message}", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// Verifica que la dirección no contenga los caracteres no permitidos: / - ° ,
        /// </summary>
        private static bool ContieneCaracteresInvalidos(string valor, out char caracterInvalido)
        {
            char[] caracteresInvalidos = { '/', '-', '°', ',' };

            foreach (char c in valor)
            {
                if (Array.IndexOf(caracteresInvalidos, c) >= 0)
                {
                    caracterInvalido = c;
                    return true;
                }
            }

            caracterInvalido = '\0';
            return false;
        }

        /// <summary>
        /// Recorre el texto buscando secuencias de dígitos consecutivos (números) y determina
        /// si alguna de ellas tiene más de 4 dígitos. Se usa para advertir sobre posibles
        /// direcciones mal escaneadas/tipeadas (por ejemplo "12345" en vez de "123.45").
        /// </summary>
        private static bool ContieneNumeroDeMasDeCuatroDigitos(string valor)
        {
            int longitudActual = 0;

            foreach (char c in valor)
            {
                if (char.IsDigit(c))
                {
                    longitudActual++;
                    if (longitudActual > 4)
                        return true;
                }
                else
                {
                    longitudActual = 0;
                }
            }

            return false;
        }

        /// <summary>
        /// Divide la direccion por espacios y, para cada valor que sea texto (sin digitos)
        /// de mas de 4 caracteres, verifica si aparece como parte (LIKE/Contains) de algun
        /// nombre de calle cacheado en _nombresCalles (TV_CALLES.nom_mapa), ya que los nombres
        /// de calle suelen tener varias palabras (ej. "CONCEPCION ARENAL"). Devuelve true si al
        /// menos uno de esos valores no aparece en ninguna calle, para advertir al usuario sobre
        /// una posible calle mal ingresada.
        /// </summary>
        private bool ContieneCalleDesconocida(string direccion)
        {
            var valores = direccion.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            foreach (var valor in valores)
            {
                bool esTexto = valor.All(c => !char.IsDigit(c));
                if (esTexto && valor.Length > 4 && !_nombresCalles.Any(nombreCalle => nombreCalle.Contains(valor, StringComparison.OrdinalIgnoreCase)))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Valida el campo Sección: si no está vacío, debe tener exactamente 3 caracteres,
        /// no puede contener letras ni espacios, y su valor numérico debe estar entre 0 y 99.
        /// </summary>
        internal static bool ValidarSeccion(string texto, out string mensajeError)
        {
            mensajeError = string.Empty;

            if (texto.Any(char.IsWhiteSpace))
            {
                mensajeError = "No puede contener espacios.";
                return false;
            }

            if (texto.Length != 3)
            {
                mensajeError = "Debe tener exactamente 3 caracteres.";
                return false;
            }

            if (!texto.All(char.IsDigit))
            {
                mensajeError = "No puede contener letras.";
                return false;
            }

            int valor = int.Parse(texto);
            if (valor < 0 || valor > 99)
            {
                mensajeError = "El valor numérico debe estar entre 0 y 99.";
                return false;
            }

            return true;
        }

        /// <summary>
        /// Valida el campo Manzana: si no está vacío, se parsea por "." y cada término debe
        /// tener 3 números solos (ej. 002) o 3 números seguidos de una letra (ej. 002B, se
        /// normaliza a mayúscula). El valor numérico de cada término debe estar entre 0 y 272.
        /// </summary>
        internal static bool ValidarManzana(string texto, out string textoNormalizado, out string mensajeError)
        {
            textoNormalizado = texto;
            mensajeError = string.Empty;

            var terminos = texto.Split('.', StringSplitOptions.None);
            var normalizados = new List<string>();

            foreach (var terminoOriginal in terminos)
            {
                string termino = terminoOriginal.Trim();

                if (termino.Length == 3 && termino.All(char.IsDigit))
                {
                    if (!int.TryParse(termino, out int valor) || valor < 0 || valor > 272)
                    {
                        mensajeError = $"El término \"{terminoOriginal}\" debe tener un valor numérico entre 000 y 272.";
                        return false;
                    }

                    normalizados.Add(termino);
                    continue;
                }

                if (termino.Length == 4 && termino[..3].All(char.IsDigit) && char.IsLetter(termino[3]))
                {
                    string digitos = termino[..3];
                    if (!int.TryParse(digitos, out int valor) || valor < 0 || valor > 272)
                    {
                        mensajeError = $"El término \"{terminoOriginal}\" debe tener un valor numérico entre 000 y 272.";
                        return false;
                    }

                    normalizados.Add(digitos + char.ToUpperInvariant(termino[3]));
                    continue;
                }

                mensajeError = $"El término \"{terminoOriginal}\" no tiene un formato válido (3 números, opcionalmente seguidos de una letra).";
                return false;
            }

            textoNormalizado = string.Join(".", normalizados);
            return true;
        }

        /// <summary>
        /// Valida el campo Parcela: si no está vacío, se parsea por "." y cada término debe
        /// tener 3 números solos (ej. 002) o 3 números seguidos de una letra (ej. 002c, se
        /// normaliza a minúscula). El valor numérico de cada término debe estar entre 0 y 272.
        /// Casos especiales: si la letra final es "ll", el término se compone de 2 números y
        /// "ll" en minúscula (ej. 01ll); si los 3 números son "000" y hay una letra final,
        /// esa letra se normaliza a mayúscula (ej. 000A).
        /// </summary>
        internal static bool ValidarParcela(string texto, out string textoNormalizado, out string mensajeError)
        {
            textoNormalizado = texto;
            mensajeError = string.Empty;

            var terminos = texto.Split('.', StringSplitOptions.None);
            var normalizados = new List<string>();

            foreach (var terminoOriginal in terminos)
            {
                string termino = terminoOriginal.Trim();

                if (termino.Length == 4 && termino[..2].All(char.IsDigit) && termino[2..].Equals("ll", StringComparison.OrdinalIgnoreCase))
                {
                    string digitosLl = termino[..2];
                    if (!int.TryParse(digitosLl, out int valorLl) || valorLl < 0 || valorLl > 99)
                    {
                        mensajeError = $"El término \"{terminoOriginal}\" (caso especial \"ll\") debe tener un número entre 00 y 99.";
                        return false;
                    }

                    normalizados.Add(digitosLl + "ll");
                    continue;
                }

                if (termino.Length == 3 && termino.All(char.IsDigit))
                {
                    if (!int.TryParse(termino, out int valor) || valor < 0 || valor > 272)
                    {
                        mensajeError = $"El término \"{terminoOriginal}\" debe tener un valor numérico entre 000 y 272.";
                        return false;
                    }

                    normalizados.Add(termino);
                    continue;
                }

                if (termino.Length == 4 && termino[..3].All(char.IsDigit) && char.IsLetter(termino[3]))
                {
                    string digitos = termino[..3];
                    if (!int.TryParse(digitos, out int valor) || valor < 0 || valor > 272)
                    {
                        mensajeError = $"El término \"{terminoOriginal}\" debe tener un valor numérico entre 000 y 272.";
                        return false;
                    }

                    char letra = digitos == "000"
                        ? char.ToUpperInvariant(termino[3])
                        : char.ToLowerInvariant(termino[3]);

                    normalizados.Add(digitos + letra);
                    continue;
                }

                mensajeError = $"El término \"{terminoOriginal}\" no tiene un formato válido (3 números, opcionalmente seguidos de una letra, o 2 números seguidos de \"ll\").";
                return false;
            }

            textoNormalizado = string.Join(".", normalizados);
            return true;
        }

        /// <summary>
        /// Valida que el número de plano tenga el formato M-9999-Año: 3 partes separadas por "-",
        /// la segunda parte de 4 dígitos numéricos y la tercera un año de 4 dígitos entre 1900 y 2030.
        /// </summary>
        private static bool EsNumeroPlanoValido(string valor, out string mensajeError)
        {
            var partes = valor.Trim().Split('-');

            if (partes.Length != 3)
            {
                mensajeError = "Debe tener el formato M-9999-Año (3 partes separadas por \"-\").";
                return false;
            }

            if (partes[1].Length != 4 || !partes[1].All(char.IsDigit))
            {
                mensajeError = "La segunda parte debe ser un número de 4 dígitos.";
                return false;
            }

            if (partes[2].Length != 4 || !partes[2].All(char.IsDigit) || !int.TryParse(partes[2], out int anio) || anio < 1900 || anio > 2030)
            {
                mensajeError = "La tercera parte debe ser un año de 4 dígitos entre 1900 y 2030.";
                return false;
            }

            mensajeError = string.Empty;
            return true;
        }

        private void btnPegarUltimaDireccion_Click(object sender, EventArgs e)
        {
            txtSeccion.Text = _ultimaSeccion ?? string.Empty;
            txtManzana.Text = _ultimaManzana ?? string.Empty;
            txtParcela.Text = _ultimaParcela ?? string.Empty;
            txtDireccion.Text = _ultimaDireccion ?? string.Empty;
        }

        /// <summary>
        /// Determina si los datos del panel de detalle difieren de los valores originales cargados
        /// desde la base de datos para el resultado seleccionado.
        /// </summary>
        private bool DatosFueronModificados(ResultadoIA resultadoActualizado)
        {
            if (_valoresOriginalesResultado == null)
                return false;

            var original = _valoresOriginalesResultado;
            return original.CdCategoriaPlano != resultadoActualizado.CdCategoriaPlano
                || original.CdTipoPlano != resultadoActualizado.CdTipoPlano
                || original.DsNumeroPlano != resultadoActualizado.DsNumeroPlano
                || original.DsExpediente != resultadoActualizado.DsExpediente
                || original.DsSeccion != resultadoActualizado.DsSeccion
                || original.DsManzana != resultadoActualizado.DsManzana
                || original.DsParcela != resultadoActualizado.DsParcela
                || original.DsDireccion != resultadoActualizado.DsDireccion;
        }

        /// <summary>
        /// Compara los valores originales contra los actualizados y registra en TD_CORRECIONES
        /// cada campo que haya sido modificado manualmente, con fines estadísticos.
        /// </summary>
        private void RegistrarCorreccionesSiCorresponde(ResultadoIA resultadoActualizado, int cdUsuario)
        {
            if (_valoresOriginalesResultado == null)
                return;

            var correccionDAL = new CorreccionDAL();
            foreach (var c in ObtenerCorreccionesSiCorresponde(resultadoActualizado))
            {
                correccionDAL.Insertar(new Correccion
                {
                    CdResultado = resultadoActualizado.CdResultado,
                    DsCampo = c.DsCampo,
                    DsValorAnterior = c.DsValorAnterior,
                    DsValorNuevo = c.DsValorNuevo,
                    CdUsuarioControl = cdUsuario
                });
            }
        }

        /// <summary>
        /// Compara los valores originales contra los actualizados y arma la lista de campos
        /// modificados manualmente, usada tanto en modo local (inserción directa en TD_CORRECIONES)
        /// como en modo remoto (envío al endpoint de la API).
        /// </summary>
        private List<CorreccionApiRequestDto> ObtenerCorreccionesSiCorresponde(ResultadoIA resultadoActualizado)
        {
            var correcciones = new List<CorreccionApiRequestDto>();

            if (_valoresOriginalesResultado == null)
                return correcciones;

            var original = _valoresOriginalesResultado;

            void AgregarSiDistinto(string dsCampo, string? valorAnterior, string? valorNuevo)
            {
                if (valorAnterior == valorNuevo)
                    return;

                correcciones.Add(new CorreccionApiRequestDto
                {
                    DsCampo = dsCampo,
                    DsValorAnterior = valorAnterior,
                    DsValorNuevo = valorNuevo
                });
            }

            AgregarSiDistinto(Correccion.Campos.Categoria,
                ObtenerDescripcionCategoria(original.CdCategoriaPlano),
                ObtenerDescripcionCategoria(resultadoActualizado.CdCategoriaPlano));

            AgregarSiDistinto(Correccion.Campos.TipoPlano,
                ObtenerDescripcionTipoPlano(original.CdTipoPlano),
                ObtenerDescripcionTipoPlano(resultadoActualizado.CdTipoPlano));

            AgregarSiDistinto(Correccion.Campos.Direccion, original.DsDireccion, resultadoActualizado.DsDireccion);
            AgregarSiDistinto(Correccion.Campos.Seccion, original.DsSeccion, resultadoActualizado.DsSeccion);
            AgregarSiDistinto(Correccion.Campos.Manzana, original.DsManzana, resultadoActualizado.DsManzana);
            AgregarSiDistinto(Correccion.Campos.Parcela, original.DsParcela, resultadoActualizado.DsParcela);
            AgregarSiDistinto(Correccion.Campos.Expediente, original.DsExpediente, resultadoActualizado.DsExpediente);
            AgregarSiDistinto(Correccion.Campos.NumeroPlano, original.DsNumeroPlano, resultadoActualizado.DsNumeroPlano);

            return correcciones;
        }

        private string? ObtenerDescripcionCategoria(int? cdCategoriaPlano)
        {
            if (!cdCategoriaPlano.HasValue)
                return null;

            return _categoriasPlano.FirstOrDefault(c => c.CdCategoriaPlano == cdCategoriaPlano.Value)?.DsCategoriaPlano
                ?? cdCategoriaPlano.Value.ToString();
        }

        private string? ObtenerDescripcionTipoPlano(int? cdTipoPlano)
        {
            if (!cdTipoPlano.HasValue)
                return null;

            return _tiposPlano.FirstOrDefault(t => t.CdTipoPlano == cdTipoPlano.Value)?.DsTipoPlano
                ?? cdTipoPlano.Value.ToString();
        }

        private void btnGirarIzquierda_Click(object sender, EventArgs e)
        {
            RotarPaginaActual(-90);
        }

        private void btnGirarDerecha_Click(object sender, EventArgs e)
        {
            RotarPaginaActual(90);
        }

        /// <summary>
        /// Rota tanto el recorte JPG como el PDF original de la página seleccionada,
        /// actualiza la vista y deja registro de la rotación manual en la base de datos.
        /// </summary>
        private void RotarPaginaActual(int grados)
        {
            if (SesionApi.ModoRemoto)
            {
                MessageBox.Show(
                    "Esta función no está disponible en modo remoto (requiere acceso directo al almacenamiento de archivos).",
                    "Función no disponible", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (_filaSeleccionada == null)
            {
                MessageBox.Show("Seleccione una página de la grilla.", "Aviso",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var archivo = _filaSeleccionada.Archivo;
            string rutaPdf = archivo.DsRutaCompleta;
            string rutaJpg = ObtenerRutaImagenJPG(rutaPdf);

            try
            {
                RotarArchivoPDF(rutaPdf, grados);
                RotarArchivoJPG(rutaJpg, grados);

                int gradosNormalizados = ((grados % 360) + 360) % 360;

                var rotacionDAL = new RotacionDAL();
                rotacionDAL.Insertar(new Rotacion
                {
                    CdArchivoPagina = archivo.CdArchivoPagina,
                    SnRotacionAutomatica = "NO",
                    NuRotacionAplicada = gradosNormalizados,
                    SnRotacionManual = "SI",
                    CdUsuario = SesionActual.UsuarioActual?.CdUsuario ?? 0
                });

                var archivoPaginaDAL = new ArchivoPaginaDAL();
                archivoPaginaDAL.ActualizarSnGirada(archivo.CdArchivoPagina, "SI");
                archivo.SnGirada = "SI";
                lblSnGirada.Text = $"Girada: {archivo.SnGirada}";

                MostrarVisorJPG();
                CargarImagen(rutaJpg);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"No se pudo rotar la página: {ex.Message}", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void RotarArchivoPDF(string rutaPdf, int grados)
        {
            if (string.IsNullOrWhiteSpace(rutaPdf) || !File.Exists(rutaPdf))
                return;

            string rutaTemporal = Path.Combine(
                Path.GetDirectoryName(rutaPdf) ?? string.Empty,
                $"{Path.GetFileNameWithoutExtension(rutaPdf)}_tmp_{Guid.NewGuid():N}.pdf");

            try
            {
                ProcesamientoPaginas.ExtraerYRotarPaginaPorCopiaYEliminacion(rutaPdf, 1, rutaTemporal, grados);

                File.Delete(rutaPdf);
                File.Move(rutaTemporal, rutaPdf);
            }
            finally
            {
                if (File.Exists(rutaTemporal))
                {
                    try { File.Delete(rutaTemporal); } catch { }
                }
            }
        }

        private static void RotarArchivoJPG(string rutaJpg, int grados)
        {
            if (string.IsNullOrWhiteSpace(rutaJpg) || !File.Exists(rutaJpg))
                return;

            int gradosNormalizados = ((grados % 360) + 360) % 360;
            var rotateFlip = gradosNormalizados switch
            {
                90 => RotateFlipType.Rotate90FlipNone,
                180 => RotateFlipType.Rotate180FlipNone,
                270 => RotateFlipType.Rotate270FlipNone,
                _ => RotateFlipType.RotateNoneFlipNone
            };

            using (var imagenOriginal = Image.FromFile(rutaJpg))
            using (var imagenRotada = new Bitmap(imagenOriginal))
            {
                imagenRotada.RotateFlip(rotateFlip);
                imagenOriginal.Dispose();
                imagenRotada.Save(rutaJpg, System.Drawing.Imaging.ImageFormat.Jpeg);
            }
        }

        private void btnMarcarPaginaIlegible_Click(object sender, EventArgs e)
        {
            var confirmacion = MessageBox.Show(
                "¿Confirma que desea marcar la página como ILEGIBLE?",
                "Marcar Página como ILEGIBLE", MessageBoxButtons.YesNo, MessageBoxIcon.Question);

            if (confirmacion != DialogResult.Yes)
                return;

            cboCategoriaPlanoDetalle.SelectedValue = 0;
            cboTipoPlanoDetalle.SelectedValue = 0;
            txtExpedienteAnio.Text = string.Empty;
            txtExpedienteNumero.Text = string.Empty;
            txtExpedienteReparticion.Text = string.Empty;
            txtSeccion.Text = string.Empty;
            txtManzana.Text = string.Empty;
            txtParcela.Text = string.Empty;
            txtDireccion.Text = string.Empty;
            txtNumeroPlano.Text = string.Empty;

            MarcarEstadoControl(ResultadoIA.EstadosControl.PaginaIlegible, "Marcar Página como ILEGIBLE");
        }

        private void btnMarcarDatosIlegible_Click(object sender, EventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(txtSeccion.Text)
                && !string.IsNullOrWhiteSpace(txtManzana.Text)
                && !string.IsNullOrWhiteSpace(txtParcela.Text)
                && !string.IsNullOrWhiteSpace(txtDireccion.Text))
            {
                MessageBox.Show(
                    "No se puede marcar Datos ILEGIBLE: los campos Sección, Manzana, Parcela y Dirección ya están completos.",
                    "Marcar Datos ILEGIBLE", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var confirmacion = MessageBox.Show(
                "¿Confirma que desea marcar los datos como ILEGIBLES?",
                "Marcar Datos ILEGIBLE", MessageBoxButtons.YesNo, MessageBoxIcon.Question);

            if (confirmacion != DialogResult.Yes)
                return;

            MarcarEstadoControl(ResultadoIA.EstadosControl.DatosIlegibles, "Marcar Datos ILEGIBLE");
        }

        /// <summary>
        /// Marca el registro seleccionado con el estado de control indicado (Página Ilegible o Datos Ilegibles),
        /// registrando fecha y usuario de control, y además actualiza los campos editables por el usuario
        /// (categoría, tipo de plano, expediente, sección, manzana, parcela, dirección, número de plano y
        /// observaciones), de forma similar a btnGuardarControlada_Click pero sin sus validaciones.
        /// </summary>
        private void MarcarEstadoControl(int cdEstadoControl, string tituloAccion)
        {
            if (_filaSeleccionada?.Resultado == null)
            {
                MessageBox.Show("Seleccione una página de la grilla.", "Aviso",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                var resultado = _filaSeleccionada.Resultado;
                int cdUsuario = SesionActual.UsuarioActual?.CdUsuario ?? 0;

                string? dsExpedienteArmado = ArmarExpedienteDesdeCampos(out _);

                resultado.CdCategoriaPlano = cboCategoriaPlanoDetalle.SelectedValue is int cdCategoriaPlano && cdCategoriaPlano != 0 ? cdCategoriaPlano : null;
                resultado.CdTipoPlano = cboTipoPlanoDetalle.SelectedValue is int cdTipoPlano && cdTipoPlano != 0 ? cdTipoPlano : null;
                resultado.DsNumeroPlano = txtNumeroPlano.Text;
                resultado.DsExpediente = dsExpedienteArmado;
                resultado.DsSeccion = txtSeccion.Text;
                resultado.DsManzana = txtManzana.Text;
                resultado.DsParcela = txtParcela.Text;
                resultado.DsDireccion = txtDireccion.Text;

                _ultimaSeccion = txtSeccion.Text;
                _ultimaManzana = txtManzana.Text;
                _ultimaParcela = txtParcela.Text;
                _ultimaDireccion = txtDireccion.Text;

                string? dsObservaciones = string.IsNullOrWhiteSpace(txtObservaciones.Text) ? null : txtObservaciones.Text.Trim();

                if (SesionApi.ModoRemoto)
                {
                    var requestDatos = new ActualizarResultadoApiRequestDto
                    {
                        CdCategoriaPlano = resultado.CdCategoriaPlano,
                        CdTipoPlano = resultado.CdTipoPlano,
                        DsNumeroPlano = resultado.DsNumeroPlano,
                        DsExpediente = resultado.DsExpediente,
                        DsSeccion = resultado.DsSeccion,
                        DsManzana = resultado.DsManzana,
                        DsParcela = resultado.DsParcela,
                        DsDireccion = resultado.DsDireccion
                    };

                    _apiCliente!.ActualizarDatosResultadoAsync(resultado.CdResultado, requestDatos)
                        .GetAwaiter().GetResult();

                    _apiCliente!.ActualizarEstadoControlResultadoAsync(resultado.CdResultado, new ActualizarEstadoControlApiRequestDto
                    {
                        CdEstadoControl = cdEstadoControl,
                        SnModificaDatos = "NO",
                        DsObservaciones = dsObservaciones
                    }).GetAwaiter().GetResult();

                    var correccionesApi = ObtenerCorreccionesSiCorresponde(resultado);
                    if (correccionesApi.Count > 0)
                    {
                        _apiCliente!.RegistrarCorreccionesResultadoAsync(resultado.CdResultado, new RegistrarCorreccionesApiRequestDto
                        {
                            Correcciones = correccionesApi
                        }).GetAwaiter().GetResult();
                    }
                }
                else
                {
                    RegistrarCorreccionesSiCorresponde(resultado, cdUsuario);

                    var resultadoIADAL = new ResultadoIADAL();
                    resultadoIADAL.ActualizarDatos(resultado, cdUsuario);
                    resultadoIADAL.ActualizarEstadoControl(resultado.CdResultado, cdEstadoControl, "NO", cdUsuario, dsObservaciones);
                }

                MessageBox.Show("Registro actualizado correctamente.", tituloAccion,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);

                CargarDatosGrilla();
                ActualizarPanelProduccion();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"No se pudo actualizar el estado: {ex.Message}", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void btnMarcarLoteCompletado_Click(object sender, EventArgs e)
        {
            try
            {
                var loteFinalizacionBL = new LoteFinalizacionBL();

                List<LoteFinalizacionBL.FilaFinalizacion> filas;

                if (SesionApi.ModoRemoto)
                {
                    // Se vuelve a pedir el detalle con mostrarTodos=true para no depender
                    // del estado del checkbox "Mostrar Todos" (si está destildado, la
                    // grilla puede no incluir los registros ya controlados).
                    var detalleCompleto = _apiCliente!.ObtenerDetalleLoteAsync(_cdLote, mostrarTodos: true)
                        .GetAwaiter().GetResult();

                    filas = detalleCompleto.Filas
                        .Where(f => f.Resultado != null)
                        .Select(f => new LoteFinalizacionBL.FilaFinalizacion
                        {
                            Archivo = new ArchivoPagina
                            {
                                CdArchivoPagina = f.Archivo.CdArchivoPagina,
                                NuPagina = f.Archivo.NuPagina,
                                DsNombreArchivoPagina = f.Archivo.DsNombreArchivoPagina,
                                NombreArchivo = f.Archivo.NombreArchivo,
                                SnGirada = f.Archivo.SnGirada,
                                SnPosibleBlanca = f.Archivo.SnPosibleBlanca
                            },
                            Resultado = new ResultadoIA
                            {
                                CdResultado = f.Resultado!.CdResultado,
                                CdLote = f.Resultado.CdLote,
                                CdArchivoPagina = f.Resultado.CdArchivoPagina,
                                CdCategoriaPlano = f.Resultado.CdCategoriaPlano,
                                CdTipoPlano = f.Resultado.CdTipoPlano,
                                DsNumeroPlano = f.Resultado.DsNumeroPlano,
                                DsExpediente = f.Resultado.DsExpediente,
                                DsSeccion = f.Resultado.DsSeccion,
                                DsManzana = f.Resultado.DsManzana,
                                DsParcela = f.Resultado.DsParcela,
                                DsDireccion = f.Resultado.DsDireccion,
                                CdEstadoControl = f.Resultado.CdEstadoControl
                            }
                        }).ToList();
                }
                else
                {
                    var loteDAL = new LoteDAL();
                    var resultadoIADAL = new ResultadoIADAL();

                    var resultados = resultadoIADAL.ObtenerPorLote(_cdLote, mostrarTodos: true);
                    var archivosPorPagina = loteDAL.ObtenerArchivosPaginasPorLote(_cdLote)
                        .ToDictionary(a => a.CdArchivoPagina, a => a);

                    filas = resultados
                        .Where(r => archivosPorPagina.ContainsKey(r.CdArchivoPagina))
                        .Select(r => new LoteFinalizacionBL.FilaFinalizacion
                        {
                            Archivo = archivosPorPagina[r.CdArchivoPagina],
                            Resultado = r
                        }).ToList();
                }

                if (filas.Count == 0)
                {
                    MessageBox.Show("No hay registros en el lote para procesar.", "Aviso",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                // Control 1: campos obligatorios completos para estados Pendiente de Control y Controlado
                var faltantes = loteFinalizacionBL.ValidarCamposObligatorios(filas);
                if (faltantes.Count > 0)
                {
                    MessageBox.Show(
                        $"Existen {faltantes.Count} registro(s) sin completar los campos obligatorios " +
                        "(Tipo de Plano, Sección, Manzana, Parcela, Dirección).\n\n" +
                        "Complete los datos faltantes antes de marcar el lote como completado.",
                        "Datos incompletos", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                // Control 2: no se permite marcar el lote como completado si quedan
                // registros sin controlar (Pendiente de Control). Se valida tambien en la
                // capa de negocio (LoteFinalizacionBL.MarcarLotePendienteFinalizar), tanto
                // en modo local como remoto (API), para evitar inconsistencias.
                int cantidadPendientes = loteFinalizacionBL.ContarPendientesControl(filas);
                if (cantidadPendientes > 0)
                {
                    MessageBox.Show(
                        $"No se puede marcar el lote como completado: quedan {cantidadPendientes} registro(s) " +
                        "sin controlar (Pendiente de Control).\n\n" +
                        "Complete el control de todos los registros antes de continuar.",
                        "Registros sin controlar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                var confirmacion = MessageBox.Show(
                    $"El lote tiene {filas.Count} registro(s) listo(s). " +
                    "El lote quedará marcado como \"Pendiente de Finalizar\" y su finalización " +
                    "(movimiento de archivos y generación del CSV) se realizará desde la pantalla de finalización.\n\n" +
                    "¿Desea continuar?",
                    "Marcar Lote Pendiente de Finalizar", MessageBoxButtons.YesNo, MessageBoxIcon.Question);

                if (confirmacion != DialogResult.Yes)
                    return;

                if (SesionApi.ModoRemoto)
                {
                    _apiCliente!.MarcarLotePendienteFinalizarAsync(_cdLote).GetAwaiter().GetResult();
                }
                else
                {
                    int cdUsuario = SesionActual.UsuarioActual?.CdUsuario ?? 0;
                    loteFinalizacionBL.MarcarLotePendienteFinalizar(_cdLote, cdUsuario);
                }

                MessageBox.Show("El lote fue marcado como Pendiente de Finalizar.", "Marcar Lote Pendiente de Finalizar",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);

                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"No se pudo completar el lote: {ex.Message}", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void btnCerrar_Click(object sender, EventArgs e)
        {
            Close();
        }

        #endregion

        #region Ayuda Control

        /// <summary>
        /// Carga en memoria (una sola vez, al abrir el formulario) el texto de ayuda de
        /// control configurado por el administrador (TD_AYUDA_CONTROL), para que los 9
        /// botones "?" del panel de detalle puedan mostrarlo sin llamadas adicionales a
        /// la API. Funciona tanto en modo local como remoto.
        /// </summary>
        private void CargarAyudaControl()
        {
            try
            {
                if (SesionApi.ModoRemoto)
                {
                    var ayudaApi = _apiCliente!.ObtenerAyudaControlAsync().GetAwaiter().GetResult();
                    _ayudaControl = new AyudaControl
                    {
                        DsCategoriaPlano = ayudaApi.DsCategoriaPlano,
                        DsTipoPlano = ayudaApi.DsTipoPlano,
                        DsExpediente = ayudaApi.DsExpediente,
                        DsSeccion = ayudaApi.DsSeccion,
                        DsManzana = ayudaApi.DsManzana,
                        DsParcela = ayudaApi.DsParcela,
                        DsDireccion = ayudaApi.DsDireccion,
                        DsNumeroPlano = ayudaApi.DsNumeroPlano,
                        DsObservaciones = ayudaApi.DsObservaciones
                    };
                }
                else
                {
                    var ayudaControlDAL = new AyudaControlDAL();
                    _ayudaControl = ayudaControlDAL.Obtener();
                }
            }
            catch
            {
                // La ayuda es un complemento informativo: si falla su carga, no debe
                // impedir el uso normal de la pantalla de control.
                _ayudaControl = null;
            }
        }

        private void MostrarAyuda(string titulo, string? texto)
        {
            string mensaje = string.IsNullOrWhiteSpace(texto)
                ? "No hay ayuda configurada para este campo."
                : texto;

            MessageBox.Show(mensaje, $"Ayuda - {titulo}", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void btnAyudaCategoriaPlano_Click(object sender, EventArgs e)
        {
            MostrarAyuda("Categoría de Plano", _ayudaControl?.DsCategoriaPlano);
        }

        private void btnAyudaTipoPlano_Click(object sender, EventArgs e)
        {
            MostrarAyuda("Tipo de Plano", _ayudaControl?.DsTipoPlano);
        }

        private void btnAyudaExpediente_Click(object sender, EventArgs e)
        {
            MostrarAyuda("Expediente", _ayudaControl?.DsExpediente);
        }

        private void btnAyudaSeccion_Click(object sender, EventArgs e)
        {
            MostrarAyuda("Sección", _ayudaControl?.DsSeccion);
        }

        private void btnAyudaManzana_Click(object sender, EventArgs e)
        {
            MostrarAyuda("Manzana", _ayudaControl?.DsManzana);
        }

        private void btnAyudaParcela_Click(object sender, EventArgs e)
        {
            MostrarAyuda("Parcela", _ayudaControl?.DsParcela);
        }

        private void btnAyudaDireccion_Click(object sender, EventArgs e)
        {
            MostrarAyuda("Dirección", _ayudaControl?.DsDireccion);
        }

        private void btnAyudaNumeroPlano_Click(object sender, EventArgs e)
        {
            MostrarAyuda("Número de Plano", _ayudaControl?.DsNumeroPlano);
        }

        private void btnAyudaObservaciones_Click(object sender, EventArgs e)
        {
            MostrarAyuda("Observaciones", _ayudaControl?.DsObservaciones);
        }

        #endregion
    }
}
