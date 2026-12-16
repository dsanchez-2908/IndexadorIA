using System.Configuration;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using IndexadorIA.Entidades;

namespace IndexadorIA.Negocio.Api
{
    /// <summary>
    /// Cliente HTTP para consumir IndexadorIA.Api desde la aplicación WinForms.
    /// Lee la URL base y la API Key desde App.config (claves "UrlApi" y "ApiKeyApi").
    /// </summary>
    public class ApiClienteServicio
    {
        private readonly HttpClient _httpClient;

        public ApiClienteServicio()
        {
            string urlApi = ConfigurationManager.AppSettings["UrlApi"] ?? "http://localhost:5090/";
            string apiKey = ConfigurationManager.AppSettings["ApiKeyApi"] ?? string.Empty;

            _httpClient = new HttpClient
            {
                BaseAddress = new Uri(urlApi)
            };
            _httpClient.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
        }

        /// <summary>
        /// Aplica el token JWT actual (si existe) a las próximas solicitudes.
        /// </summary>
        private void AplicarToken()
        {
            if (!string.IsNullOrEmpty(SesionApi.Token))
            {
                _httpClient.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", SesionApi.Token);
            }
        }

        /// <summary>
        /// Llama a POST /api/auth/login. Lanza ApiException con el mensaje de error si falla.
        /// </summary>
        public async Task<LoginApiResponseDto> LoginAsync(string dsUsuario, string dsClave)
        {
            var request = new LoginApiRequestDto { DsUsuario = dsUsuario, DsClave = dsClave };

            HttpResponseMessage respuesta = await _httpClient.PostAsJsonAsync("api/auth/login", request).ConfigureAwait(false);

            if (!respuesta.IsSuccessStatusCode)
            {
                string mensaje = await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false);
                throw new ApiException(mensaje);
            }

            var resultado = await respuesta.Content.ReadFromJsonAsync<LoginApiResponseDto>().ConfigureAwait(false);
            return resultado ?? throw new ApiException("Respuesta vacía del servidor.");
        }

        /// <summary>
        /// Llama a POST /api/auth/cambiar-clave-temporal. Lanza ApiException con el mensaje de error si falla.
        /// </summary>
        public async Task<LoginApiResponseDto> CambiarClaveTemporalAsync(
            string dsUsuario, string claveTemporal, string nuevaClave, string confirmarClave)
        {
            var request = new CambiarClaveTemporalApiRequestDto
            {
                DsUsuario = dsUsuario,
                ClaveTemporal = claveTemporal,
                NuevaClave = nuevaClave,
                ConfirmarClave = confirmarClave
            };

            HttpResponseMessage respuesta = await _httpClient.PostAsJsonAsync("api/auth/cambiar-clave-temporal", request).ConfigureAwait(false);

            if (!respuesta.IsSuccessStatusCode)
            {
                string mensaje = await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false);
                throw new ApiException(mensaje);
            }

            var resultado = await respuesta.Content.ReadFromJsonAsync<LoginApiResponseDto>().ConfigureAwait(false);
            return resultado ?? throw new ApiException("Respuesta vacía del servidor.");
        }

        /// <summary>
        /// Llama a POST /api/auth/cambiar-clave (usuario ya autenticado, sesión normal).
        /// Lanza ApiException con el mensaje de error si falla.
        /// </summary>
        public async Task CambiarClaveAsync(string claveActual, string nuevaClave, string confirmarClave)
        {
            AplicarToken();

            var request = new CambiarClaveApiRequestDto
            {
                ClaveActual = claveActual,
                NuevaClave = nuevaClave,
                ConfirmarClave = confirmarClave
            };

            HttpResponseMessage respuesta = await _httpClient.PostAsJsonAsync("api/auth/cambiar-clave", request).ConfigureAwait(false);

            if (!respuesta.IsSuccessStatusCode)
            {
                string mensaje = await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false);
                throw new ApiException(mensaje);
            }
        }

        /// <summary>
        /// Llama a GET /api/lotes con los filtros indicados (equivalente remoto de FrmControlFinalizacion.CargarLotes()).
        /// </summary>
        public async Task<List<LoteResumenApiDto>> ObtenerLotesEnControlAsync(
            string? dsNombreLote, DateTime? feAltaDesde, DateTime? feAltaHasta)
        {
            AplicarToken();

            var query = new List<string>();
            if (!string.IsNullOrWhiteSpace(dsNombreLote))
                query.Add($"dsNombreLote={Uri.EscapeDataString(dsNombreLote)}");
            if (feAltaDesde.HasValue)
                query.Add($"feAltaDesde={Uri.EscapeDataString(feAltaDesde.Value.ToString("o"))}");
            if (feAltaHasta.HasValue)
                query.Add($"feAltaHasta={Uri.EscapeDataString(feAltaHasta.Value.ToString("o"))}");

            string url = "api/lotes" + (query.Count > 0 ? "?" + string.Join("&", query) : string.Empty);

            HttpResponseMessage respuesta = await _httpClient.GetAsync(url).ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            var resultado = await respuesta.Content.ReadFromJsonAsync<List<LoteResumenApiDto>>().ConfigureAwait(false);
            return resultado ?? new List<LoteResumenApiDto>();
        }

        /// <summary>
        /// Llama a GET /api/lotes/{cdLote}/detalle (equivalente remoto de FrmVerLote.CargarEncabezadoLote() + CargarDatosGrilla()).
        /// </summary>
        public async Task<LoteDetalleApiDto> ObtenerDetalleLoteAsync(int cdLote, bool mostrarTodos = true)
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.GetAsync($"api/lotes/{cdLote}/detalle?mostrarTodos={mostrarTodos}").ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            var resultado = await respuesta.Content.ReadFromJsonAsync<LoteDetalleApiDto>().ConfigureAwait(false);
            return resultado ?? throw new ApiException("Respuesta vacía del servidor.");
        }

        /// <summary>
        /// Llama a PUT /api/resultados/{cdResultado}/datos (equivalente remoto de la corrección de datos en FrmVerLote).
        /// </summary>
        public async Task ActualizarDatosResultadoAsync(int cdResultado, ActualizarResultadoApiRequestDto request)
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.PutAsJsonAsync($"api/resultados/{cdResultado}/datos", request).ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));
        }

        /// <summary>
        /// Llama a PUT /api/resultados/{cdResultado}/estado-control (equivalente remoto de FrmVerLote.MarcarEstadoControl(...)).
        /// </summary>
        public async Task ActualizarEstadoControlResultadoAsync(int cdResultado, ActualizarEstadoControlApiRequestDto request)
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.PutAsJsonAsync($"api/resultados/{cdResultado}/estado-control", request).ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));
        }

        /// <summary>
        /// Llama a POST /api/resultados/{cdResultado}/correcciones (equivalente remoto de
        /// FrmVerLote.RegistrarCorreccionesSiCorresponde(...)).
        /// </summary>
        public async Task RegistrarCorreccionesResultadoAsync(int cdResultado, RegistrarCorreccionesApiRequestDto request)
        {
            if (request.Correcciones.Count == 0)
                return;

            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.PostAsJsonAsync($"api/resultados/{cdResultado}/correcciones", request).ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));
        }

        /// <summary>
        /// Llama a GET /api/archivos/lotes/{cdLote}/paginas/{cdArchivoPagina}/pdf y devuelve los bytes del PDF.
        /// </summary>
        public async Task<byte[]> ObtenerPdfAsync(int cdLote, int cdArchivoPagina)
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.GetAsync($"api/archivos/lotes/{cdLote}/paginas/{cdArchivoPagina}/pdf").ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            return await respuesta.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        }

        /// <summary>
        /// Llama a GET /api/archivos/lotes/{cdLote}/paginas/{cdArchivoPagina}/jpg y devuelve los bytes del JPG.
        /// </summary>
        public async Task<byte[]> ObtenerJpgAsync(int cdLote, int cdArchivoPagina)
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.GetAsync($"api/archivos/lotes/{cdLote}/paginas/{cdArchivoPagina}/jpg").ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            return await respuesta.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        }

        /// <summary>
        /// Llama a PUT /api/lotes/{cdLote}/pendiente-finalizar (equivalente remoto de
        /// FrmVerLote.btnMarcarLoteCompletado_Click, solo el cambio de estado del lote).
        /// </summary>
        public async Task MarcarLotePendienteFinalizarAsync(int cdLote)
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.PutAsync($"api/lotes/{cdLote}/pendiente-finalizar", null).ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));
        }

        #region Finalizacion de Planos (api/lotes-finales)

        private async Task<T> GetFinalAsync<T>(string url) where T : new()
        {
            AplicarToken();
            HttpResponseMessage respuesta = await _httpClient.GetAsync(url).ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));
            return await respuesta.Content.ReadFromJsonAsync<T>().ConfigureAwait(false) ?? new T();
        }

        private async Task EnviarFinalAsync(HttpMethod metodo, string url, object? cuerpo = null)
        {
            AplicarToken();
            using var req = new HttpRequestMessage(metodo, url);
            if (cuerpo != null) req.Content = JsonContent.Create(cuerpo);
            HttpResponseMessage respuesta = await _httpClient.SendAsync(req).ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));
        }

        public Task<List<LoteFinalDto>> ObtenerMisLotesFinalesAsync() => GetFinalAsync<List<LoteFinalDto>>("api/lotes-finales/mis-lotes");

        public Task<List<ArchivoLoteFinalDto>> ObtenerArchivosLoteFinalAsync(int cdLoteFinal) =>
            GetFinalAsync<List<ArchivoLoteFinalDto>>($"api/lotes-finales/{cdLoteFinal}/archivos");

        public Task<List<EstadoControlItem>> ObtenerEstadosControlFinalAsync() =>
            GetFinalAsync<List<EstadoControlItem>>("api/lotes-finales/estados-control");

        public Task<List<PaginaFinalDto>> ObtenerPaginasFinalAsync(int cdLoteFinal, int cdArchivo) =>
            GetFinalAsync<List<PaginaFinalDto>>($"api/lotes-finales/{cdLoteFinal}/archivos/{cdArchivo}/paginas");

        public async Task<byte[]> ObtenerPdfPaginaFinalAsync(int cdLoteFinal, int cdArchivo, int cdArchivoPagina)
        {
            AplicarToken();
            HttpResponseMessage respuesta = await _httpClient.GetAsync($"api/lotes-finales/{cdLoteFinal}/archivos/{cdArchivo}/paginas/{cdArchivoPagina}/pdf").ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));
            return await respuesta.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        }

        /// <summary>JPG liviano de la pagina; null si todavia no fue generado (404).</summary>
        public async Task<byte[]?> ObtenerJpgPaginaFinalAsync(int cdLoteFinal, int cdArchivo, int cdArchivoPagina)
        {
            AplicarToken();
            HttpResponseMessage respuesta = await _httpClient.GetAsync($"api/lotes-finales/{cdLoteFinal}/archivos/{cdArchivo}/paginas/{cdArchivoPagina}/jpg").ConfigureAwait(false);
            if (respuesta.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));
            return await respuesta.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        }

        public async Task<SmpValidacion?> ObtenerValidacionSmpFinalAsync(int cdResultado)
        {
            AplicarToken();
            HttpResponseMessage respuesta = await _httpClient.GetAsync($"api/lotes-finales/resultados/{cdResultado}/validacion-smp").ConfigureAwait(false);
            if (respuesta.StatusCode == System.Net.HttpStatusCode.NoContent) return null;
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));
            return await respuesta.Content.ReadFromJsonAsync<SmpValidacion>().ConfigureAwait(false);
        }

        public Task GuardarPaginasFinalAsync(int cdLoteFinal, IEnumerable<PaginaFinalDto> paginas) =>
            EnviarFinalAsync(HttpMethod.Put, $"api/lotes-finales/{cdLoteFinal}/paginas", new { Paginas = paginas.ToList() });

        public async Task<string> FinalizarPlanoFinalAsync(int cdLoteFinal, int cdArchivo, IEnumerable<int> cdArchivoPaginas)
        {
            AplicarToken();
            HttpResponseMessage respuesta = await _httpClient.PostAsJsonAsync(
                $"api/lotes-finales/{cdLoteFinal}/archivos/{cdArchivo}/finalizar-plano",
                new { CdArchivoPaginas = cdArchivoPaginas.ToList() }).ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));
            var r = await respuesta.Content.ReadFromJsonAsync<Dictionary<string, string>>().ConfigureAwait(false);
            return r != null && r.TryGetValue("nombreNuevo", out var n) ? n : string.Empty;
        }

        public Task ProcesarParcelasMultiplesFinalAsync(int cdLoteFinal, int cdArchivo, int cdArchivoPagina) =>
            EnviarFinalAsync(HttpMethod.Post, $"api/lotes-finales/{cdLoteFinal}/archivos/{cdArchivo}/paginas/{cdArchivoPagina}/parcelas-multiples");

        public Task DevolverParaSmpFinalAsync(int cdLoteFinal, int cdArchivo) =>
            EnviarFinalAsync(HttpMethod.Put, $"api/lotes-finales/{cdLoteFinal}/archivos/{cdArchivo}/devolver-smp");

        public Task<List<MonitorLoteFinalUsuarioDto>> ObtenerResumenMonitorFinalAsync() =>
            GetFinalAsync<List<MonitorLoteFinalUsuarioDto>>("api/lotes-finales/monitor/resumen");

        public Task<List<LoteFinalDto>> ObtenerLotesFinalesPorUsuarioAsync(int cdUsuario) =>
            GetFinalAsync<List<LoteFinalDto>>($"api/lotes-finales/monitor/usuarios/{cdUsuario}/lotes");

        public Task<List<ArchivoLoteFinalDto>> ObtenerArchivosMonitorFinalAsync(int cdLoteFinal) =>
            GetFinalAsync<List<ArchivoLoteFinalDto>>($"api/lotes-finales/monitor/lotes/{cdLoteFinal}/archivos");

        public Task<List<Usuario>> ObtenerUsuariosMonitorFinalAsync() =>
            GetFinalAsync<List<Usuario>>("api/lotes-finales/monitor/usuarios");

        public Task ReasignarLotesFinalesAsync(IEnumerable<int> cdLotes, int cdUsuarioNuevo) =>
            EnviarFinalAsync(HttpMethod.Put, "api/lotes-finales/monitor/reasignar", new { CdLotes = cdLotes.ToList(), CdUsuarioNuevo = cdUsuarioNuevo });

        /// <summary>Reubica N archivos pendientes del lote en un lote nuevo asignado al Admin. Devuelve el cdLoteFinal nuevo.</summary>
        public async Task<int> ReubicarPendientesFinalAsync(int cdLoteFinal, int cantidad)
        {
            AplicarToken();
            HttpResponseMessage respuesta = await _httpClient.PostAsJsonAsync(
                $"api/lotes-finales/monitor/lotes/{cdLoteFinal}/reubicar-pendientes", new { Cantidad = cantidad }).ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));
            var r = await respuesta.Content.ReadFromJsonAsync<Dictionary<string, int>>().ConfigureAwait(false);
            return r != null && r.TryGetValue("cdLoteFinal", out var cd) ? cd : 0;
        }

        #endregion

        /// <summary>
        /// Llama a GET /api/combos/categorias-plano.
        /// </summary>
        public async Task<List<CategoriaPlanoApiDto>> ObtenerCategoriasPlanoAsync()
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.GetAsync("api/combos/categorias-plano").ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            var resultado = await respuesta.Content.ReadFromJsonAsync<List<CategoriaPlanoApiDto>>().ConfigureAwait(false);
            return resultado ?? new List<CategoriaPlanoApiDto>();
        }

        /// <summary>
        /// Llama a GET /api/combos/tipos-plano.
        /// </summary>
        public async Task<List<TipoPlanoApiDto>> ObtenerTiposPlanoAsync()
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.GetAsync("api/combos/tipos-plano").ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            var resultado = await respuesta.Content.ReadFromJsonAsync<List<TipoPlanoApiDto>>().ConfigureAwait(false);
            return resultado ?? new List<TipoPlanoApiDto>();
        }

        /// <summary>
        /// Llama a GET /api/combos/reparticiones.
        /// </summary>
        public async Task<List<ReparticionApiDto>> ObtenerReparticionesAsync()
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.GetAsync("api/combos/reparticiones").ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            var resultado = await respuesta.Content.ReadFromJsonAsync<List<ReparticionApiDto>>().ConfigureAwait(false);
            return resultado ?? new List<ReparticionApiDto>();
        }

        /// <summary>
        /// Llama a GET /api/resultados/resumen-produccion (equivalente remoto del panel
        /// de encabezado de producción en FrmVerLote).
        /// </summary>
        public async Task<ResumenProduccionUsuarioApiDto> ObtenerResumenProduccionAsync()
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.GetAsync("api/resultados/resumen-produccion").ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            var resultado = await respuesta.Content.ReadFromJsonAsync<ResumenProduccionUsuarioApiDto>().ConfigureAwait(false);
            return resultado ?? throw new ApiException("Respuesta vacía del servidor.");
        }

        /// <summary>
        /// Llama a GET /api/ayuda-control para obtener el texto de ayuda de los 9 campos
        /// del panel de detalle de FrmVerLote.
        /// </summary>
        public async Task<AyudaControlApiDto> ObtenerAyudaControlAsync()
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.GetAsync("api/ayuda-control").ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            var resultado = await respuesta.Content.ReadFromJsonAsync<AyudaControlApiDto>().ConfigureAwait(false);
            return resultado ?? throw new ApiException("Respuesta vacía del servidor.");
        }

        /// <summary>
        /// Llama a PUT /api/ayuda-control para guardar el texto de ayuda configurado por
        /// el administrador (pantalla FrmAyudaControl).
        /// </summary>
        public async Task GuardarAyudaControlAsync(AyudaControlApiDto ayuda)
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.PutAsJsonAsync("api/ayuda-control", ayuda).ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));
        }

        /// <summary>
        /// Llama a GET /api/auditoria/lotes (equivalente remoto de FrmAuditar.CargarLotes()).
        /// </summary>
        public async Task<List<LoteAuditoriaApiDto>> ObtenerLotesAuditoriaAsync(
            string? dsNombreLote, DateTime? feAltaDesde, DateTime? feAltaHasta)
        {
            AplicarToken();

            var query = new List<string>();
            if (!string.IsNullOrWhiteSpace(dsNombreLote))
                query.Add($"dsNombreLote={Uri.EscapeDataString(dsNombreLote)}");
            if (feAltaDesde.HasValue)
                query.Add($"feAltaDesde={Uri.EscapeDataString(feAltaDesde.Value.ToString("o"))}");
            if (feAltaHasta.HasValue)
                query.Add($"feAltaHasta={Uri.EscapeDataString(feAltaHasta.Value.ToString("o"))}");

            string url = "api/auditoria/lotes" + (query.Count > 0 ? "?" + string.Join("&", query) : string.Empty);

            HttpResponseMessage respuesta = await _httpClient.GetAsync(url).ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            var resultado = await respuesta.Content.ReadFromJsonAsync<List<LoteAuditoriaApiDto>>().ConfigureAwait(false);
            return resultado ?? new List<LoteAuditoriaApiDto>();
        }

        /// <summary>
        /// Llama a GET /api/auditoria/lotes/{cdLote} (equivalente remoto de
        /// FrmAuditarLote.CargarUsuarioControlador()).
        /// </summary>
        public async Task<LoteAuditoriaApiDto> ObtenerLoteAuditoriaAsync(int cdLote)
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.GetAsync($"api/auditoria/lotes/{cdLote}").ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            var resultado = await respuesta.Content.ReadFromJsonAsync<LoteAuditoriaApiDto>().ConfigureAwait(false);
            return resultado ?? throw new ApiException("Respuesta vacía del servidor.");
        }

        /// <summary>
        /// Llama a GET /api/auditoria/lotes/{cdLote}/registros (equivalente remoto de
        /// FrmAuditarLote.CargarRegistros()).
        /// </summary>
        public async Task<List<RegistroAuditoriaApiDto>> ObtenerRegistrosAuditoriaAsync(int cdLote, List<int>? cdEstadosControl)
        {
            AplicarToken();

            string url = $"api/auditoria/lotes/{cdLote}/registros";
            if (cdEstadosControl != null && cdEstadosControl.Count > 0)
                url += $"?cdEstadosControl={Uri.EscapeDataString(string.Join(",", cdEstadosControl))}";

            HttpResponseMessage respuesta = await _httpClient.GetAsync(url).ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            var resultado = await respuesta.Content.ReadFromJsonAsync<List<RegistroAuditoriaApiDto>>().ConfigureAwait(false);
            return resultado ?? new List<RegistroAuditoriaApiDto>();
        }

        /// <summary>
        /// Llama a GET /api/auditoria/estados-control (equivalente remoto de
        /// ResultadoIADAL.ObtenerEstadosControlParaFiltro()).
        /// </summary>
        public async Task<List<EstadoControlApiDto>> ObtenerEstadosControlAuditoriaAsync()
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.GetAsync("api/auditoria/estados-control").ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            var resultado = await respuesta.Content.ReadFromJsonAsync<List<EstadoControlApiDto>>().ConfigureAwait(false);
            return resultado ?? new List<EstadoControlApiDto>();
        }

        /// <summary>
        /// Llama a GET /api/auditoria/lotes/{cdLote}/posibles-errores (equivalente remoto de
        /// ResultadoIADAL.ObtenerPosiblesErrores(cdLote), usado por
        /// FrmAuditarLote.btnAnalizar_Click). Devuelve un diccionario cdResultado -> lista
        /// de posibles errores.
        /// </summary>
        public async Task<Dictionary<int, List<string>>> ObtenerPosiblesErroresAuditoriaAsync(int cdLote)
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.GetAsync($"api/auditoria/lotes/{cdLote}/posibles-errores").ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            var resultado = await respuesta.Content.ReadFromJsonAsync<List<PosibleErrorAuditoriaApiDto>>().ConfigureAwait(false);
            return (resultado ?? new List<PosibleErrorAuditoriaApiDto>())
                .ToDictionary(x => x.CdResultado, x => x.PosiblesErrores);
        }

        /// <summary>
        /// Llama a GET /api/auditoria/lotes/{cdLote}/pendientes-control (equivalente
        /// remoto de ResultadoIADAL.ContarPendientesControl(cdLote)), usado por
        /// FrmAuditarLote.btnMarcarLoteAuditado_Click para bloquear la finalizacion de la
        /// auditoria mientras queden registros sin controlar.
        /// </summary>
        public async Task<int> ContarPendientesControlAsync(int cdLote)
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.GetAsync($"api/auditoria/lotes/{cdLote}/pendientes-control").ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            var resultado = await respuesta.Content.ReadFromJsonAsync<ControladosIncompletosApiDto>().ConfigureAwait(false);
            return resultado?.Cantidad ?? 0;
        }

        /// <summary>
        /// Llama a PUT /api/auditoria/lotes/{cdLote}/marcar-auditado (equivalente remoto
        /// de FrmAuditarLote.btnMarcarLoteAuditado_Click).
        /// </summary>
        public async Task MarcarLoteAuditadoAsync(int cdLote)
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.PutAsync($"api/auditoria/lotes/{cdLote}/marcar-auditado", null).ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));
        }

        /// <summary>
        /// Llama a GET /api/auditoria/lotes/{cdLote}/controlados-incompletos (equivalente
        /// remoto de ResultadoIADAL.ContarControladosConCamposIncompletos(cdLote)), usado
        /// por FrmAuditarLote.btnMarcarLoteAuditado_Click para advertir al auditor antes
        /// de finalizar la auditoria.
        /// </summary>
        public async Task<int> ContarControladosIncompletosAuditoriaAsync(int cdLote)
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.GetAsync($"api/auditoria/lotes/{cdLote}/controlados-incompletos").ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            var resultado = await respuesta.Content.ReadFromJsonAsync<ControladosIncompletosApiDto>().ConfigureAwait(false);
            return resultado?.Cantidad ?? 0;
        }

        /// <summary>
        /// Llama a PUT /api/auditoria/resultados/{cdResultado}/datos (equivalente remoto
        /// de la actualización de datos en FrmVerRegistroAuditoria.btnGuardar_Click).
        /// </summary>
        public async Task ActualizarDatosResultadoAuditoriaAsync(int cdResultado, ActualizarResultadoApiRequestDto request)
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.PutAsJsonAsync($"api/auditoria/resultados/{cdResultado}/datos", request).ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));
        }

        /// <summary>
        /// Llama a PUT /api/auditoria/resultados/{cdResultado}/estado-control (equivalente
        /// remoto del cambio de estado en FrmVerRegistroAuditoria.btnGuardar_Click).
        /// </summary>
        public async Task ActualizarEstadoControlResultadoAuditoriaAsync(int cdResultado, ActualizarEstadoControlApiRequestDto request)
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.PutAsJsonAsync($"api/auditoria/resultados/{cdResultado}/estado-control", request).ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));
        }

        /// <summary>
        /// Llama a POST /api/auditoria/resultados/{cdResultado}/correcciones (equivalente
        /// remoto de FrmVerRegistroAuditoria.RegistrarCorreccionesDeAuditoriaSiCorresponde(...)).
        /// </summary>
        public async Task RegistrarCorreccionesAuditoriaAsync(int cdResultado, RegistrarCorreccionesApiRequestDto request)
        {
            if (request.Correcciones.Count == 0)
                return;

            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.PostAsJsonAsync($"api/auditoria/resultados/{cdResultado}/correcciones", request).ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));
        }

        /// <summary>
        /// Llama a PUT /api/auditoria/resultados/{cdResultado}/propagar-direccion (equivalente
        /// remoto de ResultadoIADAL.ActualizarDireccionPorExpedienteEnLote(...)).
        /// </summary>
        public async Task PropagarDireccionAuditoriaAsync(int cdResultado, PropagarDireccionApiRequestDto request)
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.PutAsJsonAsync($"api/auditoria/resultados/{cdResultado}/propagar-direccion", request).ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));
        }

        /// <summary>
        /// Llama a GET /api/estado-x-entrega/resumen (equivalente remoto de
        /// EstadoXEntregaDAL.ObtenerResumenPorEntrega()), usado por FrmEstadoXEntrega.
        /// </summary>
        public async Task<List<EstadoXEntregaDto>> ObtenerResumenEstadoXEntregaAsync()
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.GetAsync("api/estado-x-entrega/resumen").ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            var resultado = await respuesta.Content.ReadFromJsonAsync<List<EstadoXEntregaDto>>().ConfigureAwait(false);
            return resultado ?? new List<EstadoXEntregaDto>();
        }

        /// <summary>
        /// Llama a GET /api/estado-x-entrega/lotes-pendientes-por-estado (equivalente
        /// remoto de EstadoXEntregaDAL.ObtenerLotesPendientesPorEstado()), usado por
        /// FrmLotesPendientesEntrega.
        /// </summary>
        public async Task<List<LoteEstadoAgrupadoDto>> ObtenerLotesPendientesPorEstadoAsync(string dsEntrega)
        {
            AplicarToken();

            string url = $"api/estado-x-entrega/lotes-pendientes-por-estado?dsEntrega={Uri.EscapeDataString(dsEntrega)}";

            HttpResponseMessage respuesta = await _httpClient.GetAsync(url).ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            var resultado = await respuesta.Content.ReadFromJsonAsync<List<LoteEstadoAgrupadoDto>>().ConfigureAwait(false);
            return resultado ?? new List<LoteEstadoAgrupadoDto>();
        }

        /// <summary>
        /// Llama a GET /api/estado-x-entrega/detalle-lotes (equivalente remoto de
        /// EstadoXEntregaDAL.ObtenerDetalleLotesPorEntregaYEstado()), usado por
        /// FrmLotesPendientesEntrega.
        /// </summary>
        public async Task<List<LoteDetalleEstadoDto>> ObtenerDetalleLotesPorEntregaYEstadoAsync(string dsEntrega, int cdEstadoLote)
        {
            AplicarToken();

            string url = $"api/estado-x-entrega/detalle-lotes?dsEntrega={Uri.EscapeDataString(dsEntrega)}&cdEstadoLote={cdEstadoLote}";

            HttpResponseMessage respuesta = await _httpClient.GetAsync(url).ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            var resultado = await respuesta.Content.ReadFromJsonAsync<List<LoteDetalleEstadoDto>>().ConfigureAwait(false);
            return resultado ?? new List<LoteDetalleEstadoDto>();
        }

        private static async Task<string> ObtenerMensajeErrorAsync(HttpResponseMessage respuesta)
        {
            try
            {
                var error = await respuesta.Content.ReadFromJsonAsync<ApiMensajeDto>().ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(error?.Mensaje))
                    return error!.Mensaje!;
            }
            catch
            {
                // Ignorado: se usa el mensaje por defecto basado en el código de estado.
            }

            return respuesta.StatusCode switch
            {
                System.Net.HttpStatusCode.Unauthorized => "Usuario o contraseña incorrectos.",
                System.Net.HttpStatusCode.Forbidden => "El usuario no tiene permitido el ingreso remoto.",
                _ => $"Error de comunicación con la API ({(int)respuesta.StatusCode})."
            };
        }

        /// <summary>
        /// Llama a POST /api/planos-consulta/buscar (equivalente remoto de
        /// PlanoConsultaDAL.Consultar(), usado por FrmConsultaPlanos.Buscar()).
        /// </summary>
        public async Task<List<PlanoConsultaApiDto>> BuscarPlanosConsultaAsync(PlanoConsultaFiltroApiRequestDto filtro)
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.PostAsJsonAsync("api/planos-consulta/buscar", filtro).ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            var resultado = await respuesta.Content.ReadFromJsonAsync<List<PlanoConsultaApiDto>>().ConfigureAwait(false);
            return resultado ?? new List<PlanoConsultaApiDto>();
        }

        /// <summary>
        /// Llama a GET /api/planos-consulta/estados-lote (equivalente remoto de
        /// PlanoConsultaDAL.ObtenerEstadosLoteParaFiltro()).
        /// </summary>
        public async Task<List<EstadoLoteFiltroApiDto>> ObtenerEstadosLoteParaFiltroAsync()
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.GetAsync("api/planos-consulta/estados-lote").ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            var resultado = await respuesta.Content.ReadFromJsonAsync<List<EstadoLoteFiltroApiDto>>().ConfigureAwait(false);
            return resultado ?? new List<EstadoLoteFiltroApiDto>();
        }

        /// <summary>
        /// Llama a GET /api/planos-consulta/estados-control (equivalente remoto de
        /// PlanoConsultaDAL.ObtenerEstadosControlParaFiltro()).
        /// </summary>
        public async Task<List<EstadoLoteFiltroApiDto>> ObtenerEstadosControlParaFiltroAsync()
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.GetAsync("api/planos-consulta/estados-control").ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            var resultado = await respuesta.Content.ReadFromJsonAsync<List<EstadoLoteFiltroApiDto>>().ConfigureAwait(false);
            return resultado ?? new List<EstadoLoteFiltroApiDto>();
        }

        /// <summary>
        /// Llama a GET /api/planos-consulta/max-registros (equivalente remoto de
        /// FrmConsultaPlanos.CargarMaxRegistrosResultado()).
        /// </summary>
        public async Task<int> ObtenerMaxRegistrosConsultaPlanosAsync()
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.GetAsync("api/planos-consulta/max-registros").ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            var resultado = await respuesta.Content.ReadFromJsonAsync<MaxRegistrosApiDto>().ConfigureAwait(false);
            return resultado?.MaxRegistros ?? 50000;
        }

        /// <summary>
        /// Llama a GET /api/calles/nombres (equivalente remoto de
        /// CalleDAL.ObtenerNombresCalles()), usado por FrmVerLote para validar el
        /// campo Direccion contra TV_CALLES.
        /// </summary>
        public async Task<HashSet<string>> ObtenerNombresCallesAsync()
        {
            AplicarToken();

            HttpResponseMessage respuesta = await _httpClient.GetAsync("api/calles/nombres").ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                throw new ApiException(await ObtenerMensajeErrorAsync(respuesta).ConfigureAwait(false));

            var resultado = await respuesta.Content.ReadFromJsonAsync<List<string>>().ConfigureAwait(false);
            return resultado != null
                ? new HashSet<string>(resultado, StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public class ApiException : Exception
    {
        public ApiException(string mensaje) : base(mensaje) { }
    }
}
