using Compartido.Configuraciones;
using Compartido.Respaldo;
using Compartido.UnidadTrabajo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Polly;
using RestSharp;
using System.Net;
using System.Text;

namespace Compartido.LogicaNegocios.Orders
{
    public class ImportTransactionRequest
    {
        private readonly IContextoSistemaService _contextoSistemaService;
        private readonly UnitOfWork _unitOfWork;
        private readonly RespaldoAdministrar _respaldoAdministrar;
        private readonly ILogger<ImportTransactionRequest> _logger;
        private Api _Api = new Api();
        RestClient client = new(Configuracion.AmbienteConnekta());

        public ImportTransactionRequest(IContextoSistemaService contextoSistemaService, UnitOfWork unitOfWork, ILogger<ImportTransactionRequest> logger, RespaldoAdministrar respaldoAdministrar)
        {
            _contextoSistemaService = contextoSistemaService;
            _unitOfWork = unitOfWork;
            _logger = logger;
            _respaldoAdministrar = respaldoAdministrar;
        }

        public async Task ImportarTransacionesERP(CancellationToken cancellationToken)
        {
            Console.WriteLine("[DEBUG] INICIANDO ImportarTransacionesERP");
            var contexto = _contextoSistemaService.Contexto;
            Console.WriteLine($"[DEBUG] Contexto obtenido - IdCompania: {contexto.IdCompania}, IdSistema: {contexto.IdSistema}, idInterfaz: {contexto.idInterfaz}");
            
            var parametros = await _respaldoAdministrar.ObtenerParametrosSistema(contexto.IdCompania, contexto.IdSistema, contexto.ConniKey, contexto.ConniToken);
            Console.WriteLine($"[DEBUG] Parametros obtenidos: {parametros?.Detalle?.Conexiones?.Count ?? 0} conexiones");
            
            var queries = await _respaldoAdministrar.ObtenerQuerysInterface(contexto.IdCompania, contexto.IdSistema, contexto.ConniKey, contexto.ConniToken);
            Console.WriteLine($"[DEBUG] Queries obtenidos: {queries?.detalle?.Count ?? 0} interfaces");

            try
            {
                // Mostrar todas las interfaces disponibles
                Console.WriteLine($"[DEBUG] INTERFACES DISPONIBLES:");
                foreach (var detalle in queries.detalle)
                {
                    Console.WriteLine($"[DEBUG]   - ID: {detalle.id}, Queries: {detalle.querys?.Count ?? 0}");
                    if (detalle.querys != null)
                    {
                        foreach (var q in detalle.querys)
                        {
                            Console.WriteLine($"[DEBUG]     * {q.descripcion} (ejecutable: {q.ejecutable})");
                        }
                    }
                }
                
                var resultQuerys = queries.detalle.Where(i => i.id == contexto.idInterfaz).SelectMany(d => d.querys).Where(q => q.ejecutable).ToList().OrderBy(q => q.orderBy);
                Console.WriteLine($"[DEBUG] Para idInterfaz {contexto.idInterfaz} - Queries ejecutables encontrados: {resultQuerys.Count()}");
                foreach (var q in resultQuerys)
                {
                    Console.WriteLine($"[DEBUG] Query: {q.descripcion}, Order: {q.orderBy}, Ejecutable: {q.ejecutable}");
                }

                var conexion = parametros.Detalle.Conexiones.Where(x => x.Descripcion == Configuracion.NombreConexionBD).Select(x => x.Conexion).FirstOrDefault();
                Console.WriteLine($"[DEBUG] Conexión BD encontrada: {(!string.IsNullOrEmpty(conexion) ? "SÍ" : "NO")}");

                foreach (var query in resultQuerys)
                {
                    Console.WriteLine($"[DEBUG] ======== PROCESANDO QUERY: {query.descripcion} ========");
                    if (cancellationToken.IsCancellationRequested) { LogTransaccion(Configuracion.MsjCancellationToken, false); return; }

                    // Ejecutar el script SQL para transformar JSON y preparar transacciones
                    Console.WriteLine($"[DEBUG] Ejecutando script SQL...");
                    Console.WriteLine($"[DEBUG] Script SQL: {query.query.Substring(0, Math.Min(100, query.query.Length))}...");
                    
                    // IMPORTANTE: Usar la conexión del UnitOfWork actual (que tiene el override correcto)
                    // en lugar de la conexión de SIESA Cloud que puede tener una IP incorrecta
                    string connectionStringToUse = _unitOfWork.CurrentConnectionString;
                    Console.WriteLine($"[DEBUG] Usando connection string del UnitOfWork actual");
                    
                    EjecutarDB bd = new();
                    var queryResult = await bd.ExecuteQueryAsync(query.query, connectionStringToUse);
                    Console.WriteLine($"[DEBUG] Query ejecutado exitosamente - Resultado length: {queryResult?.Length ?? 0}");
                    Console.WriteLine($"[DEBUG] Query resultado preview: {(queryResult?.Substring(0, Math.Min(200, queryResult?.Length ?? 0)) ?? "NULL")}");
                    
                    LogTransaccion($"Query {query.descripcion} - Script SQL ejecutado, buscando transacciones preparadas", true);

                    var descripcionEstado = await _unitOfWork.estadosTransaciones.FirstOrDefaultAsync(e => e.descripcion == query.descripcion);

                    if (descripcionEstado is null)
                    {
                        LogTransaccion($"El nombre del query {query.descripcion} no coincide con ningun nombre de la tabla de estados, por favor verifique", true);
                        return;
                    }

                    int page = 1;
                    int pageSize = 50;

                    Console.WriteLine($"[DEBUG] Buscando transacciones en estado: {query.descripcion}");
                    
                    // Buscar todas las transacciones en el estado correspondiente
                    var transacciones = await _unitOfWork.transaciones.Table
                        .Include(o => o.Estado)
                        .Where(o => o.Estado.descripcion == query.descripcion)
                        .OrderBy(o => o.id)
                        .ToListAsync();
                        
                    Console.WriteLine($"[DEBUG] TRANSACCIONES ENCONTRADAS: {transacciones.Count}");
                    LogTransaccion($"Encontradas {transacciones.Count} transacciones en estado {query.descripcion}", true);
                    
                    // Mostrar detalles de las primeras transacciones
                    foreach (var t in transacciones.Take(2))
                    {
                        Console.WriteLine($"[DEBUG] Transacción - ID: {t.id}, id_transaccion: {t.id_transaccion}, endpoint: {t.endpoint ?? "NULL"}, orden_obj_destino: {(t.orden_obj_destino != null ? "TIENE JSON" : "NULL")}, intentos: {t.intentos}, id_estado: {t.id_estado}");
                        LogTransaccion($"  - ID: {t.id}, id_transaccion: {t.id_transaccion}, endpoint: {t.endpoint ?? "NULL"}, orden_obj_destino: {(t.orden_obj_destino != null ? "TIENE JSON" : "NULL")}, intentos: {t.intentos}", true);
                    }

                    if (!transacciones.Any())
                    {
                        Console.WriteLine($"[DEBUG] SIN TRANSACCIONES para estado {query.descripcion} - CONTINUANDO al siguiente query");
                        LogTransaccion($"No se encontraron transacciones pendientes en el estado {query.descripcion}", true);
                        continue;
                    }

                    bool esConcurrente = transacciones.FirstOrDefault()?.Estado.IntegracionConcurrente ?? false;
                    Console.WriteLine($"[DEBUG] IntegracionConcurrente: {esConcurrente}");

                    int tamañoPaquete = esConcurrente ? Convert.ToInt32(await ObtenerParametro("TamañoPaquetesERP") ?? "1") : 1;
                    Console.WriteLine($"[DEBUG] Tamaño de paquete: {tamañoPaquete}");

                    var paquetes = transacciones
                        .Select((transaccion, index) => new { transaccion, index })
                        .GroupBy(x => x.index / tamañoPaquete)
                        .Select(grupo => grupo.Select(x => x.transaccion).ToList());
                    Console.WriteLine($"[DEBUG] Paquetes creados: {paquetes.Count()}");

                    var retryPolicy = Policy.Handle<Exception>().WaitAndRetryAsync(5, retryAttempt => TimeSpan.FromSeconds(10),
                        (exception, timeSpan, retryCount, context) =>
                        {
                            LogTransaccion($"Error al el estado de las transacciones - Reintento {retryCount}: {exception.Message}", false);
                            _respaldoAdministrar.GenerarLogs(contexto.idInterfaz, contexto.IdCompania, contexto.ConniKey, contexto.ConniToken);
                        });

                    int paqueteIndex = 0;
                    foreach (var paquete in paquetes)
                    {
                        paqueteIndex++;
                        Console.WriteLine($"[DEBUG] ======== PROCESANDO PAQUETE {paqueteIndex} con {paquete.Count} transacciones ========");
                        if (cancellationToken.IsCancellationRequested) { LogTransaccion(Configuracion.MsjCancellationToken, false); return; }

                        var transaccionesActualizadas = new List<Entidades.BaseDatosCliente.Transacciones>();

                        var tareas = paquete.Select(async transaccion =>
                        {
                            try
                            {
                                Console.WriteLine($"[DEBUG] Enviando request HTTP - ID: {transaccion.id}, Endpoint: {transaccion.endpoint}, JSON Length: {transaccion.orden_obj_destino?.Length ?? 0}");
                                var response = await client.ExecuteAsync(_Api.RequestPost(
                                    transaccion.endpoint,
                                    transaccion.orden_obj_destino,
                                    contexto.IdCompania,
                                    contexto.ConniKey,
                                    contexto.ConniToken));
                                Console.WriteLine($"[DEBUG] Response recibido - ID: {transaccion.id}, StatusCode: {response.StatusCode}, Content Length: {response.Content?.Length ?? 0}");

                                lock (transaccionesActualizadas)
                                {
                                    if (response.StatusCode == HttpStatusCode.OK)
                                    {
                                        LogTransaccion($"La transaccion: {transaccion.id_transaccion}, del proceso: {transaccion.Estado.descripcion}, ha finalizado exitosamente en el ERP ", true);
                                        LogTransaccionRindeGastos(0,"Importacion exitosa",Convert.ToInt32(transaccion.id_transaccion));
                                        transaccion.fecha_sincronizacion = DateTime.Now;
                                        transaccion.id_estado++;
                                        transaccion.intentos = 0;
                                        transaccion.Estado = null;
                                        transaccion.orden_obj_destino = null;  // Limpia JSON solo si es exitoso
                                        transaccion.endpoint = null;           // Limpia endpoint solo si es exitoso
                                    }
                                    else
                                    {
                                        LogTransaccion($"La transaccion: {transaccion.id_transaccion}, ha fallado para el proceso: {transaccion.Estado.descripcion}, Errores: {response.Content} ", false);
                                        LogTransaccionRindeGastos(1,transaccion.Estado.descripcion,Convert.ToInt32(transaccion.id_transaccion));
                                        transaccion.intentos++;
                                        transaccion.fecha_sincronizacion = DateTime.Now;
                                        transaccion.Estado = null;
                                        // NO limpiar orden_obj_destino ni endpoint para permitir reintento
                                        // NO incrementar id_estado en caso de fallo
                                    }

                                    transaccionesActualizadas.Add(transaccion);
                                }
                            }
                            catch (Exception ex)
                            {
                                LogTransaccion($"Error al procesar transaccion {transaccion.id}: {ex.Message}", false);
                                _respaldoAdministrar.GenerarLogs(contexto.idInterfaz, contexto.IdCompania, contexto.ConniKey, contexto.ConniToken);
                            }
                        });

                        await Task.WhenAll(tareas);

                        if (transaccionesActualizadas.Any())
                        {
                            Console.WriteLine($"[DEBUG] Guardando {transaccionesActualizadas.Count} transacciones actualizadas");
                            await retryPolicy.ExecuteAsync(async () =>
                            {
                                await _unitOfWork.transaciones.UpdateRangeAsync(transaccionesActualizadas);
                                await _unitOfWork.SaveChangesAsync();
                            });
                            Console.WriteLine($"[DEBUG] Transacciones guardadas exitosamente");
                        }
                        else
                        {
                            Console.WriteLine($"[DEBUG] No hay transacciones para guardar en este paquete");
                        }
                    }
                }
                Console.WriteLine($"[DEBUG] ======== FINALIZANDO PROCESAMIENTO DE QUERIES ========");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[DEBUG] ERROR GENERAL: {ex.Message}");
                Console.WriteLine($"[DEBUG] StackTrace: {ex.StackTrace}");
                
                // Mostrar inner exceptions para diagnosticar problemas de conexión
                var innerEx = ex.InnerException;
                int level = 1;
                while (innerEx != null)
                {
                    Console.WriteLine($"[DEBUG] InnerException [{level}]: {innerEx.Message}");
                    innerEx = innerEx.InnerException;
                    level++;
                }
                
                LogTransaccion($"Error importar las transacciones al erp: {ex.Message}", false);
                _respaldoAdministrar.GenerarLogs(contexto.idInterfaz, contexto.IdCompania, contexto.ConniKey, contexto.ConniToken);
            }
            Console.WriteLine($"[DEBUG] FINALIZANDO ImportarTransacionesERP");
        }

        private async Task<string> ObtenerParametro(string nombreParametro)
        {
            var contexto = _contextoSistemaService.Contexto;
            var parametros = await _respaldoAdministrar.ObtenerParametrosSistema(contexto.IdCompania, contexto.IdSistema, contexto.ConniKey, contexto.ConniToken);
            return parametros.Detalle.Parametros.FirstOrDefault(p => p.Nombre == nombreParametro)?.Valor;
        }

        private void LogTransaccion(string mensaje, bool exito)
        {
            var contexto = _contextoSistemaService.Contexto;
            _respaldoAdministrar.AgregarTransaccionLog(mensaje, Configuracion.fechaInicioProceso, exito, contexto.idInterfaz, contexto.IdCompania, contexto.ConniKey, contexto.ConniToken);
        }


         private async void LogTransaccionRindeGastos(int peticion,string mensaje, int idTransaccion = 0)
{
    try
    {
        string ApiCliente = Convert.ToString(await ObtenerParametro("ApiCliente") ?? "1");
        string TokenCliente = Convert.ToString(await ObtenerParametro("Authorization") ?? "1");

        // 1 exitoso , 0 fallo    
                if (peticion == 0 && idTransaccion != 0)
                {
                    using (var client = new HttpClient())
                    {
                        var request = new HttpRequestMessage(
                            HttpMethod.Put, 
                            $"{ApiCliente}/v1/setExpenseReportIntegration"
                        );
                        request.Headers.Add("Authorization",TokenCliente);

                        var json = @"{
                            ""Id"": " + idTransaccion + @",
                            ""IntegrationStatus"": 1,
                            ""IntegrationCode"": " + idTransaccion + @",
                            ""IntegrationDate"": """ + DateTime.UtcNow.ToString("o") + @"""
                        }";
                        
                        request.Content = new StringContent(json, Encoding.UTF8, "application/json");

                        try
                        {
                            var response = await client.SendAsync(request);
                            var responseBody = await response.Content.ReadAsStringAsync();
                            Console.WriteLine("Respuesta API:");
                            Console.WriteLine(responseBody);
                            response.EnsureSuccessStatusCode();
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"Error al llamar la API (exitoso): {ex.Message}");
                        }
                    }
                }
                else
                {
                    using (var client = new HttpClient())
                    {
                       
                        var request = new HttpRequestMessage(
                            HttpMethod.Put, 
                            $"{ApiCliente}/v1/setExpenseReportCustomStatus"
                        );

                        request.Headers.Add("Authorization",TokenCliente);

                        var safeMensaje = mensaje.Replace("\"", "\\\"");

                        var json = @"{
                            ""Id"": " + idTransaccion + @",
                            ""IdAdmin"":300947,
                            ""CustomStatus"": ""Error Siesa"",
                            ""CustomMessage"":  """ + safeMensaje + @"""
                        }";

                        request.Content = new StringContent(json, Encoding.UTF8, "application/json");

                        try
                        {
                            var response = await client.SendAsync(request);
                            var responseBody = await response.Content.ReadAsStringAsync();
                            Console.WriteLine("Respuesta API:");
                            Console.WriteLine(responseBody);
                            response.EnsureSuccessStatusCode();
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"Error al llamar la API (fallo): {ex.Message}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error general en LogTransaccionRindeGastos: {ex.Message}");
            }
        }

    }
}
