using Compartido.Configuraciones;
using Compartido.Entidades.BaseDatosCliente;
using Compartido.Entidades.Configuraciones;
using Compartido.LogicaNegocios.Orders;
using Compartido.Respaldo;
using Compartido.UnidadTrabajo;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Polly;
using RestSharp;

namespace Compartido.LogicaNegocios.TransaccionesServices
{
    public class DownloadTransactionRequest
    {
        // 🚦 SEMÁFORO GLOBAL: Controla el acceso concurrente a la API de RindeGastos
        // Solo permite 1 llamada a la vez para evitar rate limiting (429)
        private static readonly SemaphoreSlim _apiSemaphore = new SemaphoreSlim(1, 1);
        
        // 📇 CACHÉ DE TERCEROS: Almacena EmployeeId -> Datos del tercero
        private Dictionary<string, dynamic> _cacheTermerceros = new Dictionary<string, dynamic>();
        
        private readonly IContextoSistemaService _contextoSistemaService;
        private readonly UnitOfWork _unitOfWork;
        private readonly RespaldoAdministrar _respaldoAdministrar;
        private readonly ILogger<ImportTransactionRequest> _logger;
        private Api _Api = new Api();
        RestClient client = new(Configuracion.AmbienteConnekta());


        public DownloadTransactionRequest(
            IContextoSistemaService contextoSistemaService,
            UnitOfWork unitOfWork,
            ILogger<ImportTransactionRequest> logger,
            RespaldoAdministrar respaldoAdministrar)
        {
            _contextoSistemaService = contextoSistemaService;
            _unitOfWork = unitOfWork;
            _logger = logger;
            _respaldoAdministrar = respaldoAdministrar;
        }

        public async Task DescargarTransaccionesRindeGastos(CancellationToken cancellationToken)
        {
            var contexto = _contextoSistemaService.Contexto;
            LogTransaccion($"=== INICIO DESCARGA TRANSACCIONES === Compania:{contexto.IdCompania}, Sistema:{contexto.IdSistema}, Interfaz:{contexto.idInterfaz}", true);
            
            // CRÍTICO: Verificar valores del contexto
            Console.WriteLine($"CONTEXTO RECIBIDO: IdCompania={contexto.IdCompania}, IdSistema={contexto.IdSistema}, IdInterfaz={contexto.idInterfaz}");
            Console.WriteLine($"CONTEXTO KEYS: ConniKey={contexto.ConniKey?.Length ?? 0} chars, ConniToken={contexto.ConniToken?.Length ?? 0} chars");
            
            // Intentar obtener parámetros del sistema
            ParametrosPorSistemaRs parametros;
            try
            {
                Console.WriteLine($"Llamando a ObtenerParametrosSistema con: {contexto.IdCompania}, {contexto.IdSistema}");
                parametros = await _respaldoAdministrar.ObtenerParametrosSistema(contexto.IdCompania, contexto.IdSistema, contexto.ConniKey, contexto.ConniToken);
                Console.WriteLine($"PARÁMETROS OBTENIDOS: {parametros?.Detalle?.Parametros?.Count ?? 0} parámetros");
                Console.WriteLine($"PARÁMETROS DETALLE: {(parametros?.Detalle != null ? "SÍ" : "NO")}");
                LogTransaccion($"Parámetros obtenidos: {parametros?.Detalle?.Parametros?.Count ?? 0} parámetros encontrados", true);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"EXCEPCIÓN EN PARÁMETROS: {ex.Message}");
                LogTransaccion($"ERROR CRÍTICO: No se pudieron obtener los parámetros del sistema: {ex.Message}", false);
                _logger.LogError($"Id: {contexto.IdCompania}-{contexto.IdSistema}-{contexto.idInterfaz}, Mensaje: Error crítico al obtener parámetros: {ex.Message}");
                throw; // Re-lanzar la excepción para que el controller la maneje
            }

            // Descargar terceros PRIMERO (necesarios para enriquecer Funds y ExpenseReports)
            Console.WriteLine("=== INICIANDO DESCARGA DE TERCEROS ===");
            LogTransaccion("Descargando catálogo de terceros...", true);
            await DescargarTerceros(cancellationToken);
            Console.WriteLine($"=== TERCEROS COMPLETADOS: {_cacheTermerceros.Count} terceros en caché ===");
            LogTransaccion($"Descarga de terceros completada: {_cacheTermerceros.Count} terceros", true);

            // Descargar y almacenar anticipos (Fund) antes de procesar transacciones
            Console.WriteLine("=== INICIANDO DESCARGA DE ANTICIPOS ===");
            LogTransaccion("Iniciando descarga de anticipos...", true);
            await DescargarAnticiposFund(cancellationToken);
            Console.WriteLine("=== ANTICIPOS COMPLETADOS ===");
            LogTransaccion("Descarga de anticipos completada", true);

            var retryPolicy = Policy.Handle<Exception>().WaitAndRetryAsync(2, retryAttempt => TimeSpan.FromSeconds(10),
                (exception, timeSpan, retryCount, context) =>
                {
                    LogTransaccion($"Error al el estado de las ordenes - Reintento {retryCount}: {exception.Message}", false);
                    _respaldoAdministrar.GenerarLogs(contexto.idInterfaz, contexto.IdCompania, contexto.ConniKey, contexto.ConniToken);
                });

            bool hayRegistros = true;
            int pagina = 1;

            Console.WriteLine("=== CALCULANDO FECHA INICIAL ===");
            var diasParam = parametros.Detalle.Parametros.FirstOrDefault(p => p.Nombre == "DiasInicioDescargaTransacciones")?.Valor;
            Console.WriteLine($"Días parámetro encontrado: {diasParam}");
            var fechaInicial = DateTime.Now.AddDays(-Convert.ToInt32(diasParam)).ToString("yyyy-MM-dd");
            Console.WriteLine($"Fecha inicial calculada: {fechaInicial}");

            Console.WriteLine("=== INICIANDO WHILE LOOP ===");
            while (hayRegistros)
            {
                Console.WriteLine($"=== PÁGINA {pagina} ===");
                try
                {
                    Console.WriteLine("Buscando parámetro ApiLegalizacionGastosEncabezado...");
                    var paramEncabezado = parametros.Detalle.Parametros.FirstOrDefault(p => p.Nombre == "ApiLegalizacionGastosEncabezado");
                    Console.WriteLine($"Parámetro encontrado: {(paramEncabezado != null ? "SÍ" : "NO")}");
                    
                    if (paramEncabezado?.Valor == null)
                    {
                        Console.WriteLine("ERROR: Parámetro ApiLegalizacionGastosEncabezado no encontrado o tiene valor null");
                        LogTransaccion("ERROR: No se encontró el parámetro ApiLegalizacionGastosEncabezado", false);
                        hayRegistros = false;
                        return;
                    }

                    // Inicio descarga del encabezado
                    var endpointEncabezado = paramEncabezado.Valor
                        .Replace("{FechaInicial}", fechaInicial)
                        .Replace("{pagina}", pagina.ToString());
                    
                    Console.WriteLine($"Endpoint construido: {endpointEncabezado}");

                    if (cancellationToken.IsCancellationRequested)
                    {
                        LogTransaccion(Configuracion.MsjCancellationToken, false);
                        hayRegistros = false;
                        return;
                    }

                    // Respuesta del encabezado
                    Console.WriteLine($"=== EJECUTANDO REQUEST ENCABEZADO ===");
                    LogTransaccion($"Consultando endpoint encabezado página {pagina}: {endpointEncabezado}", true);
                    
                    Console.WriteLine("Llamando a retryPolicy.ExecuteAsync...");
                    // Agregar delay para evitar rate limiting
                    if (pagina > 1) 
                    {
                        Console.WriteLine("⏳ Delay de 3 segundos para evitar rate limiting...");
                        await Task.Delay(3000);
                    }
                    var responseEncabezado = await retryPolicy.ExecuteAsync(() => EjecutarRequest(endpointEncabezado, Method.Get, null));
                    Console.WriteLine($"Request completado. StatusCode: {responseEncabezado.StatusCode}");

                    if (!responseEncabezado.IsSuccessStatusCode)
                    {
                        hayRegistros = false;
                        LogTransaccion($"Error al consumir el servicio {responseEncabezado.Content}", false);
                        return;
                    }
                    LogTransaccion($"Respuesta exitosa del endpoint encabezado, status: {responseEncabezado.StatusCode}", true);
                    
                    Console.WriteLine($"=== PROCESANDO RESPUESTA JSON ===");
                    Console.WriteLine($"Contenido de respuesta (primeros 500 chars): {responseEncabezado.Content?.ToString().Substring(0, Math.Min(500, responseEncabezado.Content?.ToString().Length ?? 0))}");
                    
                    Console.WriteLine("Deserializando JSON...");
                    dynamic jsonResponseEcabezado = JsonConvert.DeserializeObject<dynamic>(responseEncabezado.Content.ToString());
                    Console.WriteLine("JSON deserializado exitosamente");

                    // Obtener la sección de ExpenseReports
                    Console.WriteLine("Obteniendo ExpenseReports...");
                    var expenseReports = jsonResponseEcabezado.ExpenseReports;
                    Console.WriteLine($"ExpenseReports obtenidos - Count: {expenseReports?.Count ?? 0}");
                    LogTransaccion($"ExpenseReports obtenidos: {expenseReports?.Count ?? 0} registros en página {pagina}", true);

                    if (expenseReports == null || expenseReports.Count == 0)
                    {
                        LogTransaccion("Transacción finalizada. No hay más registros por descargar.", true);
                        hayRegistros = false;
                        return;
                    }

                    // Obtener los IDs de esta página
                    Console.WriteLine("Obteniendo IDs de ExpenseReports...");
                    var idsApi = ((IEnumerable<dynamic>)expenseReports).Select(r => r.Id.ToString()).ToList();
                    Console.WriteLine($"IDs obtenidos: {string.Join(", ", idsApi)}");

                    // Consultar los IDs que ya están en la base de datos
                    Console.WriteLine("Consultando IDs existentes en base de datos...");
                    
                    // DEBUG: Primero contar TODOS los registros en la tabla
                    var totalRegistros = await _unitOfWork.transaciones.CountAsync();
                    Console.WriteLine($"TOTAL registros en tabla transacciones: {totalRegistros}");
                    
                    // DEBUG: Consultar todos los id_transaccion que NO son nulos
                    var todosLosIds = await _unitOfWork.transaciones.WhereAsync(o => o.id_transaccion != null);
                    Console.WriteLine($"Registros con id_transaccion no nulo: {todosLosIds.Count()}");
                    if (todosLosIds.Any())
                    {
                        var idsEnBD = todosLosIds.Select(t => t.id_transaccion).Take(10).ToList();
                        Console.WriteLine($"Primeros 10 IDs en BD: {string.Join(", ", idsEnBD)}");
                    }
                    
                    var idsExistentes = await _unitOfWork.transaciones.WhereAsync(o => o.id_transaccion != null && idsApi.Contains(o.id_transaccion));
                    Console.WriteLine($"IDs existentes encontrados: {idsExistentes.Count()}");
                    
                    // DEBUG: Mostrar qué IDs específicos se encontraron
                    var idsExistentesLista = idsExistentes.Select(e => e.id_transaccion).ToList();
                    Console.WriteLine($"IDs existentes específicos: {string.Join(", ", idsExistentesLista)}");
                    Console.WriteLine($"IDs de API: {string.Join(", ", idsApi)}");

                    var idsExistentesSet = new HashSet<string>(idsExistentesLista);

                    // Filtrar los nuevos
                    Console.WriteLine("Filtrando transacciones nuevas...");
                    var encabezadoTransacciones = ((IEnumerable<dynamic>)expenseReports).Where(r => !idsExistentesSet.Contains(r.Id.ToString())).ToList();
                    Console.WriteLine($"Transacciones nuevas a procesar: {encabezadoTransacciones.Count}");

                    if (!encabezadoTransacciones.Any())
                    {
                        LogTransaccion($"No se encontraro transacciones pendientes en la pagina {pagina}.", true);
                        pagina++;
                        return;
                    }

                    List<Transacciones> transacciones = new();
                    int tamanoPaquete = Convert.ToInt32(await ObtenerParametro("TamañoPaquetesRindeGastos") ?? "10");

                    // ✅ Procesar en paralelo con control de concurrencia
                    for (int i = 0; i < encabezadoTransacciones.Count; i += tamanoPaquete)
                    {
                        if (cancellationToken.IsCancellationRequested)
                        {
                            LogTransaccion(Configuracion.MsjCancellationToken, false);
                            hayRegistros = false;
                            return;
                        }

                        var batch = encabezadoTransacciones.Skip(i).Take(tamanoPaquete).ToList();

                        var tasks = batch.Select(async encabezado =>
                        {
                            try
                            {
                                // Obtener el ID y FundID del encabezado
                                var id = ((JObject)encabezado)["Id"]?.ToString();
                                var fundId = ((JObject)encabezado)["FundId"]?.ToString();

                                if (string.IsNullOrWhiteSpace(id))
                                {
                                    LogTransaccion($"ID inválido en encabezado: {JsonConvert.SerializeObject(encabezado)}", false);
                                    return null;
                                }
                                
                                // Determinar si la legalización tiene anticipo asociado
                                bool tieneAnticipo = !string.IsNullOrWhiteSpace(fundId) && fundId != "0" && fundId.ToLower() != "null";
                                // IMPORTANTE: Estado inicial depende de si el anticipo ya existe o no
                                // - Estado 1: Anticipo + Legalización creados juntos (descarga inicial)
                                // - Estado 3: Legalización vinculada a anticipo existente (vinculación posterior)
                                int estadoInicial = tieneAnticipo ? 1 : 2; // Se ajustará después según existencia del anticipo
                                
                                LogTransaccion($"Legalizacion {id}: FundId='{fundId}' -> TieneAnticipo={tieneAnticipo}, EstadoInicial={estadoInicial}", true);

                                // Obtener el Detalle
                                string endpointDetalle = parametros.Detalle.Parametros
                                    .FirstOrDefault(p => p.Nombre == "ApiLegalizacionGastosDetalle")?.Valor
                                    .Replace("{ReportId}", id);

                                // Respuesta del detalle
                                var responseDetalle = await retryPolicy.ExecuteAsync(() =>
                                    EjecutarRequest(endpointDetalle, Method.Get, null));

                                if (!responseDetalle.IsSuccessStatusCode)
                                {
                                    LogTransaccion($"Error al consumir el servicio para ID {id}: {responseDetalle.Content}", false);
                                    return null;
                                }

                                dynamic jsonResponseDetalle = JsonConvert.DeserializeObject<dynamic>(responseDetalle.Content.ToString());

                                // Obtener la sección de Expenses
                                var expenses = jsonResponseDetalle.Expenses;

                                if (expenses == null || expenses.Count == 0)
                                {
                                    LogTransaccion($"No se encontraron detalles para el ID {id}", false);
                                }

                                // === ARQUITECTURA SIMPLIFICADA: DESCARGA ===
                                // 1. Anticipos se descargan SEPARADOS en DescargarAnticiposFund()
                                // 2. Legalizaciones se descargan AQUÍ (con o sin FundId)
                                // 3. El CRUCE se hace en el query DOCUMENTO_CRUCE_MEJORADO.sql
                                
                                Console.WriteLine($"Legalización {id} - TieneAnticipo: {tieneAnticipo}, FundId: '{fundId}'");
                                
                                if (tieneAnticipo)
                                {
                                    Console.WriteLine($"=== LEGALIZACIÓN {id} CON ANTICIPO {fundId} ===");
                                    
                                    // ✅ SIMPLIFICADO: Solo verificar si el anticipo YA fue descargado
                                    var anticipoExistente = await _unitOfWork.transaciones
                                        .WhereAsync(t => t.id_transaccion == fundId && t.endpoint == "Fund");
                                    
                                    if (anticipoExistente.Any())
                                    {
                                        Console.WriteLine($"✅ Anticipo {fundId} YA fue descargado - se guardará referencia");
                                        LogTransaccion($"Anticipo {fundId} existe - legalización {id} lo referenciará para cruce", true);
                                    }
                                    else
                                    {
                                        Console.WriteLine($"⚠️  Anticipo {fundId} NO fue descargado aún - se descargará en siguiente ejecución");
                                        LogTransaccion($"Anticipo {fundId} pendiente - legalización {id} espera descarga", true);
                                    }
                                }
                                
                                // === GUARDAR LEGALIZACIÓN (CON O SIN ANTICIPO) ===
                                Console.WriteLine($"=== GUARDANDO LEGALIZACIÓN {id} ===");
                                
                                // 🔍 ENRIQUECER CON DATOS DEL TERCERO
                                string employeeId = encabezado["EmployeeId"]?.ToString();
                                string employeeIdentification = null;
                                string employeeName = encabezado["EmployeeName"]?.ToString();
                                
                                if (!string.IsNullOrEmpty(employeeId) && _cacheTermerceros.ContainsKey(employeeId))
                                {
                                    var tercero = _cacheTermerceros[employeeId];
                                    employeeIdentification = tercero.Identification?.ToString(); // 🔥 CAMBIADO: Identification en lugar de EmployeeIdentification
                                    Console.WriteLine($"  📇 Tercero encontrado: ID={employeeId}, NIT={employeeIdentification}, Nombre={employeeName}");
                                }
                                else
                                {
                                    Console.WriteLine($"  ⚠️  Tercero NO encontrado en caché: EmployeeId={employeeId}");
                                }
                                
                                dynamic jsonOrigen = new JObject
                                {
                                    new JProperty("ExpenseReport", encabezado),
                                    new JProperty("Expenses", expenses),
                                    new JProperty("TipoTransaccion", tieneAnticipo ? "LegalizacionConAnticipo" : "LegalizacionSinAnticipo"),
                                    new JProperty("FundId", tieneAnticipo ? fundId : null),
                                    new JProperty("FechaProcesamiento", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")),
                                    // 🔥 NUEVO: Datos del tercero enriquecidos
                                    new JProperty("Tercero", new JObject
                                    {
                                        new JProperty("EmployeeId", employeeId),
                                        new JProperty("EmployeeIdentification", employeeIdentification),
                                        new JProperty("EmployeeName", employeeName)
                                    })
                                };
                                
                                Console.WriteLine($"✅ Legalización {id} - Tipo: {(tieneAnticipo ? $"Con anticipo {fundId}" : "Sin anticipo")}");
                                LogTransaccion($"Legalización {id} guardada - {(tieneAnticipo ? $"Con anticipo {fundId}" : "Sin anticipo")}", true);
                                
                                return new Transacciones
                                {
                                    id_transaccion = id,
                                    orden_obj_origen = JsonConvert.SerializeObject(jsonOrigen, Formatting.Indented),
                                    id_estado = 1, // Estado 1: Descargada, pendiente de procesar
                                    intentos = 0,
                                    fecha_creacion = DateTime.Now,
                                    fecha_sincronizacion = DateTime.Now,
                                    endpoint = "ExpenseReport"
                                };
                            }
                            catch (Exception ex)
                            {
                                LogTransaccion($"Error en detalle de encabezado: {ex.Message}", false);
                                _logger.LogWarning($"Error encabezado: {ex.Message}");
                                return null;
                            }
                        });

                    // 🔧 CRÍTICO: Limpiar contexto Entity Framework antes de procesamiento secuencial
                    Console.WriteLine($"🧹 LIMPIANDO CONTEXTO ENTITY FRAMEWORK después de procesar {batch.Count} registros...");
                    
                    // Descartar cambios pendientes y limpiar tracking
                    _unitOfWork.DbContext.ChangeTracker.Clear();

                    // 🔧 CRÍTICO: Limpiar contexto Entity Framework antes de procesamiento secuencial
                    Console.WriteLine($"🧹 LIMPIANDO CONTEXTO ENTITY FRAMEWORK después de procesar {batch.Count} registros...");
                    
                    // Descartar cambios pendientes y limpiar tracking
                    _unitOfWork.DbContext.ChangeTracker.Clear();
                    
                    Console.WriteLine($"✅ Contexto Entity Framework limpiado - ChangeTracker.Clear() ejecutado");
                    
                    // ✅ CORRECCIÓN DE CONCURRENCIA: Procesamiento SECUENCIAL para evitar conflictos de Entity Framework
                    var taskTransacciones = new List<Transacciones>();
                    foreach (var task in tasks)
                    {
                        try 
                        {
                            var resultado = await task;
                            if (resultado != null)
                            {
                                taskTransacciones.Add(resultado);
                                Console.WriteLine($"✅ Transacción procesada secuencialmente: {resultado.id_transaccion}");
                            }
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"❌ Error en procesamiento secuencial: {ex.Message}");
                            LogTransaccion($"Error en procesamiento secuencial: {ex.Message}", false);
                        }
                    }

                    // Agregar a la lista principal
                    transacciones.AddRange(taskTransacciones);
                        
                        // 🚦 DELAY ENTRE BATCHES: Dar tiempo a la API para recuperarse
                        Console.WriteLine($"⏳ Delay de 2 segundos después de procesar batch de {taskTransacciones.Count} registros...");
                        await Task.Delay(2000);
                    }

                    // Añadir las nuevas transacciones a la base de datos
                    await _unitOfWork.transaciones.AddRangeAsync(transacciones);

                    // Guardar los cambios en la base de datos
                    await _unitOfWork.SaveChangesAsync();

                    LogTransaccion($"Se han descargado un total de {transacciones.Count} transacciones exitosamente.", true);
                    pagina++;
                }
                catch (OperationCanceledException)
                {
                    LogTransaccion("Proceso cancelado por el usuario.", false);
                    _logger.LogInformation($"Id: {contexto.IdCompania}-{contexto.IdSistema}-{contexto.idInterfaz}, Mensaje: Proceso cancelado por el usuario.");
                    _respaldoAdministrar.GenerarLogs(contexto.idInterfaz, contexto.IdCompania, contexto.ConniKey, contexto.ConniToken);
                    hayRegistros = false;
                    return;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"EXCEPCIÓN EN WHILE LOOP: {ex.Message}");
                    Console.WriteLine($"STACK TRACE: {ex.StackTrace}");
                    LogTransaccion($"Error general al descargar las transacciones: {ex.Message}", false);
                    _logger.LogWarning($"Id: {contexto.IdCompania}-{contexto.IdSistema}-{contexto.idInterfaz}, Mensaje: Error general al descargar las transacciones: {ex.Message}");
                    _respaldoAdministrar.GenerarLogs(contexto.idInterfaz, contexto.IdCompania, contexto.ConniKey, contexto.ConniToken);
                    hayRegistros = false;
                }
            }
        }

        /// <summary>
        /// DESCARGA DE ANTICIPOS CON ARQUITECTURA FUND-CENTRIC
        /// 
        /// ARQUITECTURA:
        /// - Los Funds (anticipos) son registros PRIMARIOS con id_transaccion = Fund.Id
        /// - Los ExpenseReports con FundId se VINCULAN a Funds existentes (no duplican)
        /// - Los ExpenseReports sin FundId son registros INDEPENDIENTES
        /// 
        /// ESCENARIO EJEMPLO:
        /// - 78 Funds creados → 78 registros primarios
        /// - 11 ExpenseReports con FundId → se vinculan a 11 Funds existentes
        /// - 1 ExpenseReport sin FundId → 1 registro independiente
        /// - TOTAL: 79 registros (78 Funds + 1 ExpenseReport independiente)
        /// </summary>
        public async Task DescargarAnticiposFund(CancellationToken cancellationToken)
        {
            var contexto = _contextoSistemaService.Contexto;
            
            Console.WriteLine($"=== INICIO DESCARGA INTELIGENTE DE ANTICIPOS ===");
            Console.WriteLine($"ANTICIPOS: Obteniendo parámetros para {contexto.IdCompania}-{contexto.IdSistema}");
            
            // Intentar obtener parámetros del sistema
            ParametrosPorSistemaRs parametros;
            try
            {
                parametros = await _respaldoAdministrar.ObtenerParametrosSistema(contexto.IdCompania, contexto.IdSistema, contexto.ConniKey, contexto.ConniToken);
                Console.WriteLine($"ANTICIPOS: Parámetros obtenidos exitosamente");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ANTICIPOS: ERROR al obtener parámetros: {ex.Message}");
                LogTransaccion($"ERROR en DescargarAnticiposFund: No se pudieron obtener los parámetros del sistema: {ex.Message}", false);
                _logger.LogError($"Id: {contexto.IdCompania}-{contexto.IdSistema}-{contexto.idInterfaz}, Mensaje: Error en anticipos al obtener parámetros: {ex.Message}");
                throw; // Re-lanzar la excepción
            }

            var retryPolicy = Policy.Handle<Exception>().WaitAndRetryAsync(2, retryAttempt => TimeSpan.FromSeconds(10),
                (exception, timeSpan, retryCount, context) =>
                {
                    LogTransaccion($"Error al descargar anticipos - Reintento {retryCount}: {exception.Message}", false);
                    _respaldoAdministrar.GenerarLogs(contexto.idInterfaz, contexto.IdCompania, contexto.ConniKey, contexto.ConniToken);
                });

            // PASO 1: Obtener TODOS los anticipos desde la API (esto incluye ~78 anticipos)
            Console.WriteLine($"PASO 1: Buscando endpoint para anticipos...");
            
            // DEBUG: Listar TODOS los parámetros disponibles para encontrar el correcto
            Console.WriteLine($"PARÁMETROS DISPONIBLES:");
            foreach (var param in parametros.Detalle.Parametros)
            {
                Console.WriteLine($"  - {param.Nombre}: {param.Valor}");
            }
            
            var endpointFund = parametros.Detalle.Parametros.FirstOrDefault(p => p.Nombre == "ApiLegalizacionAnticipos")?.Valor;
            Console.WriteLine($"Endpoint descarga masiva encontrado: '{endpointFund}'");
            
            if (string.IsNullOrWhiteSpace(endpointFund))
            {
                Console.WriteLine("⚠️  PARÁMETRO 'ApiLegalizacionAnticipos' NO ENCONTRADO EN CONFIGURACIÓN");
                Console.WriteLine("🔧 USANDO ENDPOINT TEMPORAL HARDCODEADO para obtener los anticipos");
                
                // TEMPORAL: Usar el endpoint correcto hasta que se configure en BD
                endpointFund = "/v2/getFundsRequest?Status=1&IntegrationStatus=0";
                
                Console.WriteLine($"✅ Endpoint temporal configurado: {endpointFund}");
                LogTransaccion($"TEMPORAL: Usando endpoint hardcodeado para anticipos: {endpointFund}", true);
            }
            
            // VERIFICACIÓN: El endpoint correcto para obtener TODOS los anticipos (sin placeholder)
            string endpointFinalAnticipos = endpointFund;
            
            Console.WriteLine($"✅ ENDPOINT DESCARGA MASIVA CONFIRMADO: {endpointFinalAnticipos}");
            Console.WriteLine($"   - Este endpoint NO debe contener placeholders como {{FundId}}");
            Console.WriteLine($"   - Debe devolver TODOS los anticipos en una sola llamada");
            
            if (endpointFund.Contains("{FundId}"))
            {
                Console.WriteLine($"❌ ERROR CRÍTICO: El endpoint contiene {{FundId}} pero se usa para descarga masiva");
                LogTransaccion("ERROR: Endpoint 'ApiLegalizacionAnticipos' contiene {FundId} - debe ser /v2/getFundsRequest para descarga masiva", false);
                throw new Exception("Configuración incorrecta: ApiLegalizacionAnticipos debe ser endpoint de descarga masiva sin placeholders");
            }

            Console.WriteLine($"PASO 1: Descargando TODOS los anticipos desde: {endpointFinalAnticipos}");
            Console.WriteLine($"🔄 EJECUTANDO REQUEST A LA API DE ANTICIPOS...");
            
            // Descargar TODOS los anticipos de la API
            var responseFund = await retryPolicy.ExecuteAsync(() => EjecutarRequest(endpointFinalAnticipos, Method.Get, null));
            
            Console.WriteLine($"Response Status: {responseFund.StatusCode}");
            Console.WriteLine($"Response Content Length: {responseFund.Content?.ToString().Length ?? 0} chars");
            
            if (!responseFund.IsSuccessStatusCode)
            {
                string errorMsg = $"❌ ERROR AL LLAMAR API DE ANTICIPOS: Status={responseFund.StatusCode}, Content={responseFund.Content}";
                Console.WriteLine(errorMsg);
                LogTransaccion(errorMsg, false);
                
                // Manejo específico para Rate Limiting (HTTP 429)
                if (responseFund.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
                {
                    Console.WriteLine("🚨 RATE LIMITING DETECTADO (HTTP 429 - Too Many Requests)");
                    Console.WriteLine("📈 DIAGNÓSTICO:");
                    Console.WriteLine("   - La API de Rinde Gastos está limitando las peticiones");
                    Console.WriteLine("   - Esto explica por qué no llegan todos los datos");
                    Console.WriteLine("   - Los ExpenseReports SÍ se descargan pero los Funds NO");
                    Console.WriteLine("🔧 SOLUCIONES RECOMENDADAS:");
                    Console.WriteLine("   1. Implementar delays entre requests (2-5 segundos)");
                    Console.WriteLine("   2. Reducir el paralelismo en las llamadas");
                    Console.WriteLine("   3. Implementar retry con backoff exponencial");
                    Console.WriteLine("   4. Coordinar con proveedor API sobre límites de rate");
                    Console.WriteLine("⏸️  CONTINUANDO SIN ANTICIPOS - solo ExpenseReports se procesarán");
                    LogTransaccion("PROBLEMA IDENTIFICADO: Rate limiting (429) impide descarga de anticipos", false);
                    return; // Salir graciosamente en lugar de crashear
                }
                
                throw new Exception($"API de anticipos falló: {responseFund.StatusCode}");
            }

            Console.WriteLine($"✅ API de anticipos respondió exitosamente");
            Console.WriteLine($"Contenido de respuesta (primeros 500 chars): {responseFund.Content?.ToString().Substring(0, Math.Min(500, responseFund.Content?.ToString().Length ?? 0))}");

            dynamic jsonResponseFund = JsonConvert.DeserializeObject<dynamic>(responseFund.Content.ToString());
            
            // ANÁLISIS DETALLADO: Estructura de respuesta de /v2/getFundsRequest
            Console.WriteLine($"ANÁLISIS DE ESTRUCTURA DE RESPUESTA:");
            Console.WriteLine($"Propiedades de nivel superior:");
            
            if (jsonResponseFund is JObject jobj)
            {
                foreach (var prop in jobj.Properties())
                {
                    Console.WriteLine($"  - {prop.Name}: {(prop.Value != null ? prop.Value.Type.ToString() : "NULL")}");
                }
            }
            
            // Intentar diferentes estructuras de respuesta de la API
            var funds = jsonResponseFund.FundsRequest ?? jsonResponseFund.Funds ?? jsonResponseFund.funds ?? jsonResponseFund;
            
            Console.WriteLine($"Estructura de respuesta detectada:");
            Console.WriteLine($"  - jsonResponseFund.FundsRequest: {(jsonResponseFund.FundsRequest != null ? "✅ EXISTE" : "❌ NULL")}");
            Console.WriteLine($"  - jsonResponseFund.Funds: {(jsonResponseFund.Funds != null ? "✅ EXISTE" : "❌ NULL")}");
            Console.WriteLine($"  - jsonResponseFund.funds: {(jsonResponseFund.funds != null ? "✅ EXISTE" : "❌ NULL")}");
            
            if (funds == null)
            {
                string errorMsg = "❌ ERROR CRÍTICO: La respuesta de la API no contiene anticipos en ningún formato esperado";
                Console.WriteLine(errorMsg);
                Console.WriteLine($"Respuesta completa (primeros 1000 chars): {JsonConvert.SerializeObject(jsonResponseFund, Formatting.Indented).Substring(0, Math.Min(1000, JsonConvert.SerializeObject(jsonResponseFund, Formatting.Indented).Length))}");
                LogTransaccion(errorMsg, false);
                
                // No lanzar excepción aún, intentar usar la respuesta completa como array
                if (jsonResponseFund is JArray jarr)
                {
                    Console.WriteLine($"🔧 INTENTO ALTERNATIVO: La respuesta completa es un array con {jarr.Count} elementos");
                    funds = jsonResponseFund;
                }
                else
                {
                    throw new Exception("Respuesta de API de anticipos no tiene el formato esperado");
                }
            }

            if (funds.Count == 0)
            {
                string warningMsg = "⚠️  ADVERTENCIA: La API devolvió 0 anticipos - ¿Es correcto? Se esperaban ~78 anticipos";
                Console.WriteLine(warningMsg);
                LogTransaccion(warningMsg, true);
                return;
            }

            int totalAnticiposAPI = funds.Count;
            Console.WriteLine($"PASO 1 COMPLETADO: {totalAnticiposAPI} anticipos obtenidos desde la API");
            LogTransaccion($"Se obtuvieron {totalAnticiposAPI} anticipos desde la API", true);

            // PASO 2: Obtener FundIds NUMÉRICOS de anticipos que YA EXISTEN en la base de datos
            Console.WriteLine($"PASO 2: Consultando anticipos existentes en BD (búsqueda dual: id_transaccion + FundId en JSON)...");
            var fundIdsAnticiposAPI = ((IEnumerable<dynamic>)funds)
                .Where(f => f.FundId != null)
                .Select(f => f.FundId.ToString()).ToList();
            
            Console.WriteLine($"FundIds numéricos encontrados en API: {string.Join(", ", fundIdsAnticiposAPI.Take(10))}");
            
            // BÚSQUEDA DUAL: Obtener TODOS los registros que podrían ser Funds (incluyendo vinculados)
            // ✅ ARREGLADO: NO filtrar por endpoint porque el query SQL lo cambia
            var todosLosRegistros = await _unitOfWork.transaciones.WhereAsync(t => 
                t.id_transaccion != null);
            
            var fundIdsYaExistentes = new HashSet<string>();
            
            foreach (var registro in todosLosRegistros)
            {
                // Opción 1: Buscar por id_transaccion directo (Funds independientes)
                if (fundIdsAnticiposAPI.Contains(registro.id_transaccion))
                {
                    fundIdsYaExistentes.Add(registro.id_transaccion);
                    Console.WriteLine($"🔍 Fund {registro.id_transaccion} encontrado por id_transaccion directo");
                }
                
                // Opción 2: Buscar por FundId en JSON (Funds vinculados que cambiaron id_transaccion)
                if (!string.IsNullOrEmpty(registro.orden_obj_origen))
                {
                    try
                    {
                        dynamic jsonObj = JsonConvert.DeserializeObject(registro.orden_obj_origen);
                        
                        // ✅ MEJORADO: Búsqueda más robusta de FundId
                        var fundIdEnJson = jsonObj?.Fund?.FundId?.ToString() ?? 
                                         jsonObj?.Fund?.Id?.ToString() ??
                                         jsonObj?.FundIdNumerico?.ToString() ?? 
                                         jsonObj?.FundIdOriginal?.ToString();
                        
                        // ✅ NUEVO: Verificar que realmente es un Fund (contiene estructura Fund)
                        bool esFund = jsonObj?.Fund != null;
                        
                        if (!string.IsNullOrEmpty(fundIdEnJson) && fundIdsAnticiposAPI.Contains(fundIdEnJson) && esFund)
                        {
                            fundIdsYaExistentes.Add(fundIdEnJson);
                            Console.WriteLine($"🔍 Fund {fundIdEnJson} encontrado por FundId en JSON (registro id_transaccion: {registro.id_transaccion})");
                        }
                    }
                    catch (Exception ex)
                    {
                        // Ignorar errores de parsing JSON
                        Console.WriteLine($"⚠️ Error parsing JSON para registro {registro.id_transaccion}: {ex.Message}");
                    }
                }
            }
            
            var idsExistentesEnBD = fundIdsYaExistentes;
            
            Console.WriteLine($"PASO 2 COMPLETADO: {idsExistentesEnBD.Count} anticipos ya existen en BD");
            Console.WriteLine($"Anticipos existentes: {string.Join(", ", idsExistentesEnBD.Take(10))}");

            // PASO 3: Identificar cuáles son NUEVOS vs cuáles necesitan ACTUALIZACIÓN (usando FundIds numéricos)
            var anticiposNuevos = fundIdsAnticiposAPI.Where(id => !idsExistentesEnBD.Contains(id)).ToList();
            var anticiposParaActualizar = fundIdsAnticiposAPI.Where(id => idsExistentesEnBD.Contains(id)).ToList();
            
            Console.WriteLine($"PASO 3 COMPLETADO:");
            Console.WriteLine($"  - Anticipos NUEVOS: {anticiposNuevos.Count}");
            Console.WriteLine($"  - Anticipos para ACTUALIZAR: {anticiposParaActualizar.Count}");
            
            // IMPORTANTE: Los anticipos SIEMPRE deben procesarse, ya sean nuevos o existentes
            // porque necesitan estar actualizados con los datos más recientes de la API
            if (anticiposNuevos.Count == 0)
            {
                Console.WriteLine("No hay anticipos nuevos, pero procesaremos los existentes para actualizarlos");
            }
            
            if (anticiposParaActualizar.Count == 0)
            {
                Console.WriteLine("No hay anticipos existentes para actualizar");
            }

            List<Transacciones> anticiposParaInsertar = new();

            // PASO 4: PROCESAR TODOS LOS ANTICIPOS (son documentos primarios obligatorios)
            Console.WriteLine($"PASO 4: Procesamiento COMPLETO de TODOS los anticipos...");
            Console.WriteLine($"=== PROCESANDO {totalAnticiposAPI} ANTICIPOS TOTALES ===");
            Console.WriteLine($"Anticipos nuevos para insertar: {anticiposNuevos.Count}");
            Console.WriteLine($"Anticipos existentes para actualizar: {anticiposParaActualizar.Count}");
            
            int anticiposNuevosProcesados = 0;
            int anticiposActualizados = 0;
            
            // Procesar anticipos NUEVOS (solo estos se insertan)
            if (anticiposNuevos.Any())
            {
                Console.WriteLine($"=== PROCESANDO {anticiposNuevos.Count} ANTICIPOS NUEVOS ===");
                
                foreach (var fundId in anticiposNuevos)
                {
                    var fund = ((IEnumerable<dynamic>)funds).FirstOrDefault(f => f.FundId?.ToString() == fundId);
                    if (fund == null) 
                    {
                        Console.WriteLine($"⚠️  Fund con FundId {fundId} no encontrado en API");
                        continue;
                    }

                    string hashId = fund["Id"]?.ToString() ?? "Unknown";
                    string tipoAnticipo = fund["Type"]?.ToString() ?? "Unknown";
                    string estado = fund["Status"]?.ToString() ?? "Unknown";
                    decimal monto = Convert.ToDecimal(fund["Amount"] ?? 0);
                    string moneda = fund["Currency"]?.ToString() ?? "Unknown";
                    string employeeId = fund["EmployeeId"]?.ToString();
                    
                    Console.WriteLine($"  NUEVO Fund: FundId={fundId}, Hash={hashId}, Tipo: {tipoAnticipo}, Estado: {estado}, Monto: {monto} {moneda}");

                    // 🔍 ENRIQUECER CON DATOS DEL TERCERO
                    string employeeIdentification = null;
                    string employeeName = fund["EmployeeName"]?.ToString();
                    
                    if (!string.IsNullOrEmpty(employeeId) && _cacheTermerceros.ContainsKey(employeeId))
                    {
                        var tercero = _cacheTermerceros[employeeId];
                        employeeIdentification = tercero.Identification?.ToString(); // 🔥 CAMBIADO: Identification en lugar de EmployeeIdentification
                        Console.WriteLine($"  📇 Tercero encontrado: ID={employeeId}, NIT={employeeIdentification}, Nombre={employeeName}");
                    }
                    else
                    {
                        Console.WriteLine($"  ⚠️  Tercero NO encontrado en caché: EmployeeId={employeeId}");
                    }

                    // Crear JSON para anticipo independiente usando FundId como clave primaria
                    dynamic jsonOrigen = new JObject
                    {
                        new JProperty("Fund", fund),
                        new JProperty("TipoTransaccion", "Anticipo"),
                        new JProperty("EsAnticipoIndependiente", true),
                        new JProperty("EstadoVinculacion", "Independiente"),
                        new JProperty("FundIdNumerico", fundId),
                        new JProperty("HashOriginal", hashId),
                        new JProperty("FechaProcesamientoAnticipo", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")),
                        // 🔥 NUEVO: Datos del tercero enriquecidos
                        new JProperty("Tercero", new JObject
                        {
                            new JProperty("EmployeeId", employeeId),
                            new JProperty("EmployeeIdentification", employeeIdentification),
                            new JProperty("EmployeeName", employeeName)
                        })
                    };

                    anticiposParaInsertar.Add(new Transacciones
                    {
                        id_transaccion = fundId, // Usar FundId numérico como clave primaria
                        orden_obj_origen = JsonConvert.SerializeObject(jsonOrigen, Formatting.Indented),
                        id_estado = 1, // ✅ Estado 1: Anticipo descargado (pendiente de procesar en ERP)
                        intentos = 0,
                        fecha_creacion = DateTime.Now,
                        fecha_sincronizacion = DateTime.Now,
                        orden_obj_destino = null,
                        endpoint = "Fund"
                    });
                    
                    Console.WriteLine($"  ✅ Anticipo {fundId} creado en Estado 1 (pendiente de procesar)");
                    anticiposNuevosProcesados++;
                }
            }

            // Procesar anticipos EXISTENTES (solo actualizar si es necesario)
            if (anticiposParaActualizar.Any())
            {
                Console.WriteLine($"=== ACTUALIZANDO {anticiposParaActualizar.Count} ANTICIPOS EXISTENTES ===");
                
                foreach (var fundId in anticiposParaActualizar)
                {
                    var fund = ((IEnumerable<dynamic>)funds).FirstOrDefault(f => f.FundId?.ToString() == fundId);
                    if (fund == null) 
                    {
                        Console.WriteLine($"⚠️  Fund con FundId {fundId} no encontrado en API para actualización");
                        continue;
                    }

                    // Buscar TODOS los registros relacionados con este FundId
                    var registrosRelacionados = todosLosRegistros.Where(t => 
                    {
                        // 1. Buscar por id_transaccion directo (Funds independientes)
                        if (t.id_transaccion == fundId) return true;
                        
                        // 2. Buscar por FundIdOriginal o FundIdNumerico en JSON (Funds vinculados)
                        try
                        {
                            if (!string.IsNullOrEmpty(t.orden_obj_origen))
                            {
                                var jsonObj = JObject.Parse(t.orden_obj_origen);
                                var fundIdOriginal = jsonObj["FundIdOriginal"]?.ToString();
                                var fundIdNumerico = jsonObj["FundIdNumerico"]?.ToString();
                                
                                return fundIdOriginal == fundId || fundIdNumerico == fundId;
                            }
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"    ⚠️  Error parsing JSON para Fund {fundId}: {ex.Message}");
                        }
                        
                        return false;
                    }).ToList();

                    if (!registrosRelacionados.Any()) 
                    {
                        Console.WriteLine($"⚠️  Fund con FundId {fundId} no encontrado en BD para actualización");
                        continue;
                    }

                    // DETECTAR DUPLICADOS y priorizar registros vinculados
                    var registroVinculado = registrosRelacionados.FirstOrDefault(t => 
                        t.id_transaccion != fundId && // No es el registro independiente
                        !string.IsNullOrEmpty(t.orden_obj_origen) &&
                        (t.orden_obj_origen.Contains("ExpenseReports") || t.orden_obj_origen.Contains("Expenses"))
                    );
                    
                    var registroIndependiente = registrosRelacionados.FirstOrDefault(t => t.id_transaccion == fundId);
                    
                    // Seleccionar el registro apropiado
                    var existente = registroVinculado ?? registroIndependiente;
                    
                    // Log de detección de duplicados
                    if (registrosRelacionados.Count() > 1)
                    {
                        Console.WriteLine($"    🔍 DUPLICADOS DETECTADOS para Fund {fundId}: {registrosRelacionados.Count()} registros");
                        Console.WriteLine($"        - Independiente: {(registroIndependiente != null ? $"id={registroIndependiente.id_transaccion}" : "NO")}");
                        Console.WriteLine($"        - Vinculado: {(registroVinculado != null ? $"id={registroVinculado.id_transaccion}" : "NO")}");
                        Console.WriteLine($"        - Seleccionado: {existente.id_transaccion} ({(registroVinculado != null ? "VINCULADO" : "INDEPENDIENTE")})");
                    }
                    
                    if (existente == null) 
                    {
                        Console.WriteLine($"⚠️  Fund con FundId {fundId} no encontrado en BD para actualización");
                        continue;
                    }

                    string hashId = fund["Id"]?.ToString() ?? "Unknown";
                    string idTransaccionActual = existente.id_transaccion;
                    bool esFundVinculado = idTransaccionActual != fundId;
                    
                    Console.WriteLine($"  ACTUALIZANDO Fund: FundId={fundId}, Hash={hashId}");
                    if (esFundVinculado)
                    {
                        Console.WriteLine($"    📎 Fund vinculado encontrado con id_transaccion={idTransaccionActual}");
                    }

                    // Actualizar JSON manteniendo ExpenseReports y Expenses si existen
                    JObject objExistente = JObject.Parse(existente.orden_obj_origen);
                    objExistente["Fund"] = fund; // Actualizar datos del Fund
                    objExistente["FundIdNumerico"] = fundId; // Asegurar que esté presente
                    objExistente["HashOriginal"] = hashId; // Mantener referencia al hash
                    objExistente["FechaActualizacionAnticipo"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                    
                    // Verificar estado de vinculación
                    bool tieneExpenseReport = objExistente["ExpenseReports"] != null;
                    bool tieneExpenses = objExistente["Expenses"] != null;
                    
                    Console.WriteLine($"    🔍 ANÁLISIS VINCULACIÓN Fund {fundId}:");
                    Console.WriteLine($"        - ExpenseReports: {(tieneExpenseReport ? "✅ SÍ" : "❌ NO")}");
                    Console.WriteLine($"        - Expenses: {(tieneExpenses ? "✅ SÍ" : "❌ NO")}");
                    Console.WriteLine($"        - id_transaccion actual: {existente.id_transaccion}");
                    Console.WriteLine($"        - FundId: {fundId}");
                    Console.WriteLine($"        - IdLegalizacion en JSON: {objExistente["IdLegalizacion"]}");
                    
                    if (tieneExpenseReport || tieneExpenses)
                    {
                        objExistente["EsAnticipoIndependiente"] = false;
                        objExistente["EstadoVinculacion"] = "VinculadoPosterior";
                        objExistente["EsVinculacionPosterior"] = true;
                        
                        string idLegalizacion = objExistente["IdLegalizacion"]?.ToString();
                        Console.WriteLine($"    -> VINCULADO a legalización {idLegalizacion}");
                        
                        // MANTENER el id_transaccion como ExpenseReport.Id para Funds vinculados
                        if (!string.IsNullOrEmpty(idLegalizacion) && existente.id_transaccion == idLegalizacion)
                        {
                            Console.WriteLine($"    -> Fund {fundId} mantiene id_transaccion={idLegalizacion} (ExpenseReport.Id)");
                        }
                        else
                        {
                            Console.WriteLine($"    -> ⚠️  INCONSISTENCIA: Fund {fundId} vinculado pero id_transaccion={existente.id_transaccion} ≠ ExpenseReport.Id={idLegalizacion}");
                        }
                    }
                    else
                    {
                        objExistente["EsAnticipoIndependiente"] = true;
                        objExistente["EstadoVinculacion"] = "Independiente";
                        objExistente["EsVinculacionPosterior"] = false;
                        Console.WriteLine($"    -> INDEPENDIENTE");
                        
                        // Para Funds independientes, asegurar que id_transaccion sea el FundId
                        if (existente.id_transaccion != fundId)
                        {
                            Console.WriteLine($"    -> ⚠️  CORRIGIENDO: id_transaccion={existente.id_transaccion} → {fundId} (FundId)");
                            existente.id_transaccion = fundId;
                        }
                    }
                    
                    existente.orden_obj_origen = JsonConvert.SerializeObject(objExistente, Formatting.Indented);
                    existente.fecha_sincronizacion = DateTime.Now;
                    
                    await _unitOfWork.transaciones.UpdateAsync(existente);
                    anticiposActualizados++;

                    // TODO: ELIMINAR DUPLICADOS cuando se implemente correctamente
                    if (registrosRelacionados.Count() > 1 && registroVinculado != null && registroIndependiente != null)
                    {
                        Console.WriteLine($"    � DUPLICADO DETECTADO pero no eliminado por ahora: Registro independiente id={registroIndependiente.id_transaccion}");
                        // TODO: Implementar eliminación de duplicados cuando se resuelvan los problemas de Entity Framework
                    }
                }
            }

            // PASO 5: Guardar nuevos anticipos en la base de datos
            if (anticiposParaInsertar.Any())
            {
                Console.WriteLine($"PASO 5: Guardando {anticiposParaInsertar.Count} anticipos nuevos en BD...");
                await _unitOfWork.transaciones.AddRangeAsync(anticiposParaInsertar);
                await _unitOfWork.SaveChangesAsync();
            }

            // VALIDACIÓN CRÍTICA: Verificar que TODOS los anticipos fueron procesados
            int totalProcesados = anticiposNuevosProcesados + anticiposActualizados;
            
            Console.WriteLine($"=== RESUMEN PROCESAMIENTO ANTICIPOS ===");
            Console.WriteLine($"Total anticipos en API: {totalAnticiposAPI}");
            Console.WriteLine($"Anticipos nuevos insertados: {anticiposNuevosProcesados}");
            Console.WriteLine($"Anticipos existentes actualizados: {anticiposActualizados}");
            Console.WriteLine($"TOTAL PROCESADOS: {totalProcesados}");
            
            // VALIDACIÓN CRÍTICA: Todos los anticipos DEBEN ser procesados
            if (totalProcesados != totalAnticiposAPI)
            {
                string mensaje = $"ALERTA CRÍTICA: NO TODOS LOS ANTICIPOS FUERON PROCESADOS! API={totalAnticiposAPI}, Procesados={totalProcesados}";
                Console.WriteLine($"❌ {mensaje}");
                LogTransaccion(mensaje, false);
                throw new Exception(mensaje);
            }
            else
            {
                string mensaje = $"✅ TODOS LOS ANTICIPOS PROCESADOS EXITOSAMENTE: {totalProcesados}/{totalAnticiposAPI}";
                Console.WriteLine(mensaje);
                LogTransaccion(mensaje, true);
            }
            
            LogTransaccion($"Procesamiento completo finalizado: {anticiposNuevosProcesados} nuevos + {anticiposActualizados} actualizados = {totalProcesados} de {totalAnticiposAPI}", true);
        }

        private async Task<string> ObtenerParametro(string nombreParametro)
        {
            var contexto = _contextoSistemaService.Contexto;
            var parametros = await _respaldoAdministrar.ObtenerParametrosSistema(contexto.IdCompania, contexto.IdSistema, contexto.ConniKey, contexto.ConniToken);
            return parametros.Detalle.Parametros.FirstOrDefault(p => p.Nombre == nombreParametro)?.Valor;
        }

        private async Task<RestResponse> EjecutarRequest(string apiUrl, Method metodo, string jsonData)
        {
            Console.WriteLine("");
            Console.WriteLine("╔═══════════════════════════════════════════════════════════════════════════════════");
            Console.WriteLine("║ 📡 HTTP REQUEST");
            Console.WriteLine("╠═══════════════════════════════════════════════════════════════════════════════════");
            
            RestClient client = new RestClient(await ObtenerParametro("ApiCliente"));
            var baseUrl = await ObtenerParametro("ApiCliente");
            var fullUrl = baseUrl + apiUrl;
            
            Console.WriteLine($"║ URL Base:    {baseUrl}");
            Console.WriteLine($"║ Endpoint:    {apiUrl}");
            Console.WriteLine($"║ URL Completa: {fullUrl}");
            Console.WriteLine($"║ Método:      {metodo}");
            Console.WriteLine($"║ Timestamp:   {DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}");
            
            RestRequest request = new RestRequest(apiUrl, metodo);

            var authHeader = await ObtenerParametro("Authorization");
            request.AddHeader("Authorization", authHeader);
            request.AddHeader("Content-Type", "application/json");
            
            Console.WriteLine($"║ Auth Header: {(string.IsNullOrEmpty(authHeader) ? "NO" : "SÍ (length=" + authHeader.Length + ")")}");

            if (!string.IsNullOrEmpty(jsonData))
            {
                request.AddParameter("application/json", jsonData, ParameterType.RequestBody);
                Console.WriteLine($"║ Body:        SÍ (length={jsonData.Length})");
                Console.WriteLine($"║ Body Preview: {jsonData.Substring(0, Math.Min(200, jsonData.Length))}...");
            }
            else
            {
                Console.WriteLine($"║ Body:        NO");
            }
            
            Console.WriteLine("╠═══════════════════════════════════════════════════════════════════════════════════");
            Console.WriteLine("║ ⏳ Ejecutando request...");
            
            var response = await client.ExecuteAsync(request);
            
            Console.WriteLine("╠═══════════════════════════════════════════════════════════════════════════════════");
            Console.WriteLine("║ 📥 HTTP RESPONSE");
            Console.WriteLine("╠═══════════════════════════════════════════════════════════════════════════════════");
            Console.WriteLine($"║ Status Code:  {(int)response.StatusCode} {response.StatusCode}");
            Console.WriteLine($"║ Success:      {response.IsSuccessStatusCode}");
            Console.WriteLine($"║ Content Size: {response.Content?.Length ?? 0} bytes");
            Console.WriteLine($"║ Content Type: {response.ContentType ?? "N/A"}");
            
            if (!response.IsSuccessStatusCode)
            {
                Console.WriteLine($"║ ❌ ERROR:     {response.ErrorMessage}");
                Console.WriteLine($"║ Error Detail: {response.Content?.Substring(0, Math.Min(500, response.Content?.Length ?? 0))}");
            }
            else
            {
                Console.WriteLine($"║ ✅ SUCCESS");
                var preview = response.Content?.Substring(0, Math.Min(300, response.Content?.Length ?? 0));
                Console.WriteLine($"║ Content Preview: {preview}...");
            }
            
            Console.WriteLine("╚═══════════════════════════════════════════════════════════════════════════════════");
            Console.WriteLine("");

            return response;
        }

        /// <summary>
        /// Descarga TODOS los terceros de la API y los almacena en caché
        /// para enriquecer los Funds y ExpenseReports con el número de identificación
        /// </summary>
        public async Task DescargarTerceros(CancellationToken cancellationToken)
        {
            var contexto = _contextoSistemaService.Contexto;
            Console.WriteLine($"=== INICIO DESCARGA TERCEROS ===");
            
            try
            {
                // Obtener parámetros del sistema
                var parametros = await _respaldoAdministrar.ObtenerParametrosSistema(contexto.IdCompania, contexto.IdSistema, contexto.ConniKey, contexto.ConniToken);
                
                // Buscar el endpoint de terceros
                var endpointTerceros = parametros.Detalle.Parametros.FirstOrDefault(p => p.Nombre == "ApiTerceros")?.Valor;
                
                if (string.IsNullOrWhiteSpace(endpointTerceros))
                {
                    Console.WriteLine("⚠️  PARÁMETRO 'ApiTerceros' NO ENCONTRADO - Usando endpoint por defecto");
                    endpointTerceros = "/v1/getUsers";
                }
                
                Console.WriteLine($"📡 Endpoint terceros: {endpointTerceros}");
                
                var retryPolicy = Policy.Handle<Exception>().WaitAndRetryAsync(2, retryAttempt => TimeSpan.FromSeconds(10));
                
                // Llamar a la API para obtener todos los terceros
                var response = await retryPolicy.ExecuteAsync(() => EjecutarRequest(endpointTerceros, Method.Get, null));
                
                if (!response.IsSuccessStatusCode)
                {
                    Console.WriteLine($"❌ ERROR AL DESCARGAR TERCEROS: {response.StatusCode}");
                    LogTransaccion($"Error al descargar terceros: {response.StatusCode}", false);
                    return;
                }
                
                Console.WriteLine($"✅ API de terceros respondió exitosamente");
                
                dynamic jsonResponse = JsonConvert.DeserializeObject<dynamic>(response.Content.ToString());
                
                // La API puede devolver { "Users": [...] } o directamente [...]
                var users = jsonResponse.Users ?? jsonResponse;
                
                if (users == null)
                {
                    Console.WriteLine("⚠️  No se encontraron terceros en la respuesta");
                    return;
                }
                
                Console.WriteLine($"📋 Lista obtenida: {users.Count} usuarios. Descargando datos completos...");
                
                // PASO 2: Consultar CADA usuario individualmente para obtener Identification
                int contador = 0;
                int errores = 0;
                
                foreach (var user in users)
                {
                    try
                    {
                        string employeeId = user.Id?.ToString();
                        
                        if (string.IsNullOrEmpty(employeeId))
                            continue;

                        // Consultar individualmente: /v1/getUser?Id=300947
                        string endpointIndividual = $"/v1/getUser?Id={employeeId}";
                        
                        var responseIndividual = await retryPolicy.ExecuteAsync(() => 
                            EjecutarRequest(endpointIndividual, Method.Get, null));

                        if (responseIndividual.IsSuccessStatusCode)
                        {
                            dynamic userCompleto = JsonConvert.DeserializeObject<dynamic>(responseIndividual.Content.ToString());
                            
                            // 🔍 LOG DETALLADO: Ver qué devuelve la API
                            if (contador == 0 && employeeId == "300947")
                            {
                                Console.WriteLine($"🔍 DEBUG - Respuesta API para empleado {employeeId}:");
                                Console.WriteLine($"   JSON completo: {responseIndividual.Content.ToString()}");
                                Console.WriteLine($"   Tipo de objeto: {userCompleto.GetType().Name}");
                                
                                // Intentar acceder a los campos
                                try { Console.WriteLine($"   userCompleto.Id = {userCompleto.Id}"); } catch { Console.WriteLine("   ❌ No existe userCompleto.Id"); }
                                try { Console.WriteLine($"   userCompleto.Identification = {userCompleto.Identification}"); } catch { Console.WriteLine("   ❌ No existe userCompleto.Identification"); }
                                try { Console.WriteLine($"   userCompleto.FirstName = {userCompleto.FirstName}"); } catch { Console.WriteLine("   ❌ No existe userCompleto.FirstName"); }
                                try { Console.WriteLine($"   userCompleto.LastName = {userCompleto.LastName}"); } catch { Console.WriteLine("   ❌ No existe userCompleto.LastName"); }
                            }
                            
                            _cacheTermerceros[employeeId] = userCompleto;
                            contador++;
                            
                            // Log cada 10 usuarios
                            if (contador % 10 == 0)
                            {
                                Console.WriteLine($"   📥 Descargados {contador} terceros con Identification...");
                            }
                        }
                        else
                        {
                            errores++;
                            if (errores <= 3)
                            {
                                Console.WriteLine($"⚠️  Error al descargar tercero {employeeId}: {responseIndividual.StatusCode}");
                            }
                        }

                        // Pequeña pausa para no saturar la API (50ms entre llamadas)
                        await Task.Delay(50, cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        errores++;
                        if (errores <= 3)
                        {
                            Console.WriteLine($"⚠️  Excepción al procesar tercero: {ex.Message}");
                        }
                    }
                }
                
                Console.WriteLine($"✅ TERCEROS CARGADOS: {contador} exitosos, {errores} errores");
                LogTransaccion($"Terceros cargados: {contador} (errores: {errores})", true);
                
                // Mostrar algunos ejemplos
                if (_cacheTermerceros.Any())
                {
                    var primerTercero = _cacheTermerceros.First();
                    Console.WriteLine($"📋 Ejemplo de tercero cacheado:");
                    Console.WriteLine($"   EmployeeId (Key): {primerTercero.Key}");
                    Console.WriteLine($"   Identification: {primerTercero.Value.Identification}"); // 🔥 CAMBIADO
                    Console.WriteLine($"   Name: {primerTercero.Value.FirstName} {primerTercero.Value.LastName}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ EXCEPCIÓN EN DESCARGA DE TERCEROS: {ex.Message}");
                Console.WriteLine($"StackTrace: {ex.StackTrace}");
                LogTransaccion($"ERROR en DescargarTerceros: {ex.Message}", false);
                // No lanzar excepción, permitir que continúe sin terceros
            }
        }

        private void LogTransaccion(string mensaje, bool exito)
        {
            var contexto = _contextoSistemaService.Contexto;
            _respaldoAdministrar.AgregarTransaccionLog(mensaje, Configuracion.fechaInicioProceso, exito, contexto.idInterfaz, contexto.IdCompania, contexto.ConniKey, contexto.ConniToken);
        }

        public async Task<object> DebugBaseDatos()
        {
            try
            {
                Console.WriteLine("=== INICIANDO DEBUG BASE DE DATOS ===");
                
                // Contar registros totales
                var totalRegistros = await _unitOfWork.transaciones.CountAsync();
                Console.WriteLine($"Total registros en transacciones: {totalRegistros}");
                
                // Contar registros con id_transaccion no nulo
                var conIdTransaccion = await _unitOfWork.transaciones.WhereAsync(t => t.id_transaccion != null);
                Console.WriteLine($"Registros con id_transaccion no nulo: {conIdTransaccion.Count()}");
                
                // Obtener algunos registros de ejemplo
                var ejemplos = await _unitOfWork.transaciones.GetAllAsync();
                var primerosRegistros = ejemplos.Take(5).Select(t => new { 
                    t.id, 
                    t.id_transaccion, 
                    t.orden_obj_origen,
                    fechaCreacion = t.fecha_creacion?.ToString("yyyy-MM-dd HH:mm:ss")
                }).ToList();
                
                Console.WriteLine($"Primeros 5 registros: {string.Join(", ", primerosRegistros.Select(r => $"ID:{r.id}, IdTrans:{r.id_transaccion}"))}");
                
                var idsConTransaccion = conIdTransaccion.Select(t => t.id_transaccion).Take(10).ToList();
                Console.WriteLine($"Primeros 10 IDs de transacción: {string.Join(", ", idsConTransaccion)}");
                
                return new {
                    TotalRegistros = totalRegistros,
                    ConIdTransaccion = conIdTransaccion.Count(),
                    PrimerosRegistros = primerosRegistros,
                    IdsConIdTransaccion = idsConTransaccion,
                    BaseDatos = "Connekta-Proveedores"
                };
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR EN DEBUG BD: {ex.Message}");
                throw;
            }
        }

        public async Task<object> QueryRegistrosCriticos(string ids)
        {
            Console.WriteLine($"=== QUERY REGISTROS CRÍTICOS === ids: {ids}");
            
            try
            {
                // Parsear los IDs separados por coma
                var idsList = ids.Split(',').Select(id => id.Trim()).ToList();
                Console.WriteLine($"IDs parseados: {string.Join(", ", idsList)}");

                var todosLosRegistros = await _unitOfWork.transaciones.GetAllAsync();
                var registrosFiltrados = todosLosRegistros
                    .Where(t => idsList.Contains(t.id_transaccion))
                    .Select(t => new { 
                        t.id_transaccion,
                        t.id_estado,
                        json_preview = t.orden_obj_origen != null && t.orden_obj_origen.Length > 300 ? t.orden_obj_origen.Substring(0, 300) + "..." : t.orden_obj_origen,
                        json_length = t.orden_obj_origen?.Length ?? 0,
                        tiene_fund = t.orden_obj_origen?.Contains("\"FundId\"") ?? false,
                        tiene_expensereports = t.orden_obj_origen?.Contains("\"ExpenseReports\"") ?? false,
                        tiene_expenses = t.orden_obj_origen?.Contains("\"Expenses\"") ?? false,
                        t.fecha_creacion,
                        t.fecha_sincronizacion
                    })
                    .OrderBy(t => t.id_transaccion)
                    .ToList();
                
                Console.WriteLine($"Registros encontrados: {registrosFiltrados.Count}");
                foreach (var registro in registrosFiltrados)
                {
                    Console.WriteLine($"ID: {registro.id_transaccion}, Estado: {registro.id_estado}, JSON Length: {registro.json_length}");
                    Console.WriteLine($"   Fund: {registro.tiene_fund}, ExpenseReports: {registro.tiene_expensereports}, Expenses: {registro.tiene_expenses}");
                    Console.WriteLine($"   Creación: {registro.fecha_creacion}, Sincronización: {registro.fecha_sincronizacion}");
                }

                return new
                {
                    IdsConsultados = idsList,
                    RegistrosEncontrados = registrosFiltrados.Count,
                    Registros = registrosFiltrados
                };
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR en QueryRegistrosCriticos: {ex.Message}");
                throw;
            }
        }

        public async Task<object> DebugExpenseReportsFlow()
        {
            Console.WriteLine("=== DEBUG EXPENSE REPORTS FLOW ===");
            
            try
            {
                var contexto = _contextoSistemaService.Contexto;
                
                // 1. Verificar parámetros
                Console.WriteLine("PASO 1: Obteniendo parámetros del sistema...");
                var parametros = await _respaldoAdministrar.ObtenerParametrosSistema(contexto.IdCompania, contexto.IdSistema, contexto.ConniKey, contexto.ConniToken);
                
                var paramEncabezado = parametros.Detalle.Parametros.FirstOrDefault(p => p.Nombre == "ApiLegalizacionGastosEncabezado");
                var paramDetalle = parametros.Detalle.Parametros.FirstOrDefault(p => p.Nombre == "ApiLegalizacionGastosDetalle");
                var paramDias = parametros.Detalle.Parametros.FirstOrDefault(p => p.Nombre == "DiasInicioDescargaTransacciones");
                
                Console.WriteLine($"Parámetro ApiLegalizacionGastosEncabezado: {(paramEncabezado != null ? "✅ ENCONTRADO" : "❌ NO ENCONTRADO")}");
                Console.WriteLine($"Valor: {paramEncabezado?.Valor ?? "NULL"}");
                
                Console.WriteLine($"Parámetro ApiLegalizacionGastosDetalle: {(paramDetalle != null ? "✅ ENCONTRADO" : "❌ NO ENCONTRADO")}");
                Console.WriteLine($"Valor: {paramDetalle?.Valor ?? "NULL"}");
                
                Console.WriteLine($"Parámetro DiasInicioDescargaTransacciones: {(paramDias != null ? "✅ ENCONTRADO" : "❌ NO ENCONTRADO")}");
                Console.WriteLine($"Valor: {paramDias?.Valor ?? "NULL"}");
                
                if (paramEncabezado?.Valor == null)
                {
                    return new
                    {
                        Error = "Parámetro ApiLegalizacionGastosEncabezado no encontrado o es NULL",
                        Parametros = parametros.Detalle.Parametros.Select(p => new { p.Nombre, p.Valor }).ToList()
                    };
                }
                
                // 2. Construir endpoint y probar
                var fechaInicial = DateTime.Now.AddDays(-Convert.ToInt32(paramDias?.Valor ?? "30")).ToString("yyyy-MM-dd");
                var endpointEncabezado = paramEncabezado.Valor
                    .Replace("{FechaInicial}", fechaInicial)
                    .Replace("{pagina}", "1");
                    
                Console.WriteLine($"PASO 2: Probando endpoint construido: {endpointEncabezado}");
                
                // 3. Ejecutar request de prueba
                Console.WriteLine("PASO 3: Ejecutando request de prueba...");
                var response = await EjecutarRequest(endpointEncabezado, Method.Get, null);
                
                Console.WriteLine($"Status Code: {response.StatusCode}");
                Console.WriteLine($"Is Success: {response.IsSuccessStatusCode}");
                Console.WriteLine($"Content Length: {response.Content?.Length ?? 0}");
                
                if (!response.IsSuccessStatusCode)
                {
                    return new
                    {
                        Error = "Request falló",
                        StatusCode = response.StatusCode.ToString(),
                        ErrorMessage = response.ErrorMessage,
                        Content = response.Content?.ToString()?.Substring(0, Math.Min(1000, response.Content?.ToString()?.Length ?? 0))
                    };
                }
                
                // 4. Parsear respuesta
                Console.WriteLine("PASO 4: Parseando respuesta JSON...");
                dynamic jsonResponse = JsonConvert.DeserializeObject<dynamic>(response.Content.ToString());
                
                var expenseReports = jsonResponse.ExpenseReports;
                var expenseReportsCount = expenseReports?.Count ?? 0;
                
                Console.WriteLine($"ExpenseReports encontrados: {expenseReportsCount}");
                
                // 5. Estado actual en BD
                Console.WriteLine("PASO 5: Revisando estado actual en BD...");
                var totalRegistrosBD = await _unitOfWork.transaciones.CountAsync();
                var registrosConId = await _unitOfWork.transaciones.WhereAsync(t => t.id_transaccion != null);
                
                return new
                {
                    Diagnostico = "Flujo ExpenseReports",
                    Parametros = new
                    {
                        ApiLegalizacionGastosEncabezado = paramEncabezado?.Valor,
                        ApiLegalizacionGastosDetalle = paramDetalle?.Valor,
                        DiasInicioDescargaTransacciones = paramDias?.Valor,
                        FechaInicialCalculada = fechaInicial,
                        EndpointConstruido = endpointEncabezado
                    },
                    RequestTest = new
                    {
                        StatusCode = response.StatusCode.ToString(),
                        IsSuccess = response.IsSuccessStatusCode,
                        ContentLength = response.Content?.Length ?? 0,
                        ExpenseReportsEncontrados = expenseReportsCount,
                        PrimerosIds = expenseReportsCount > 0 ? 
                            string.Join(", ", ((IEnumerable<dynamic>)expenseReports).Take(5).Select(r => r.Id?.ToString() ?? "")) : 
                            "Sin registros"
                    },
                    EstadoBD = new
                    {
                        TotalRegistros = totalRegistrosBD,
                        RegistrosConIdTransaccion = registrosConId.Count(),
                        UltimosRegistros = registrosConId.OrderByDescending(r => r.fecha_creacion).Take(3)
                            .Select(r => new { r.id_transaccion, r.fecha_creacion, TipoDetectado = 
                                r.orden_obj_origen?.Contains("ExpenseReports") == true ? "ExpenseReport" :
                                r.orden_obj_origen?.Contains("Fund") == true ? "Fund" : "Desconocido" }).ToList()
                    }
                };
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR en DebugExpenseReportsFlow: {ex.Message}");
                Console.WriteLine($"StackTrace: {ex.StackTrace}");
                return new
                {
                    Error = ex.Message,
                    StackTrace = ex.StackTrace,
                    Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                };
            }
        }
    }
}