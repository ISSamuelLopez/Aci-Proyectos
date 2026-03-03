using Compartido.Configuraciones;
using Compartido.LogicaNegocios;
using Compartido.Respaldo;
using Compartido.UnidadTrabajo;
using Newtonsoft.Json;

namespace DescargarTansaccionesRindeGastosV1.Api.Middleware
{
    public class ConexionMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly List<string> _rutasExcluidas = new()
        {
            "/respaldo/download"
        };

        public ConexionMiddleware(RequestDelegate next)
        {
            _next = next;

        }

        public async Task Invoke(HttpContext context, IContextoSistemaService contextoSistemaService, UnitOfWork unitOfWork)
        {
            try
            {
                // Obtener los valores del contexto del sistema
                var contexto = contextoSistemaService.Contexto ?? throw new InvalidOperationException("El contexto del sistema no está configurado.");

                using var scope = context.RequestServices.CreateScope();
                var respaldo = scope.ServiceProvider.GetRequiredService<RespaldoAdministrar>();

                // Obtener parámetros y configurar la conexión
                var parametros = await respaldo.ObtenerParametrosSistema(contexto.IdCompania, contexto.IdSistema, contexto.ConniKey, contexto.ConniToken);
                var conexion = (parametros.Detalle.Conexiones.FirstOrDefault(x => x.Descripcion == Configuracion.NombreConexionBD)?.Conexion) ?? "";

                var conn = Seguridad.DesEncriptar(conexion);


                if (string.IsNullOrEmpty(conn))
                {
                    context.Response.Clear();
                    context.Response.StatusCode = 400;
                    context.Response.ContentType = "application/json";

                    var errorMessage = new { error = $"Error, la conexion {Configuracion.NombreConexionBD} no fue parametrizada, valor descargado en el resplado {conn}" };
                    await context.Response.WriteAsync(JsonConvert.SerializeObject(errorMessage));
                    return;
                }

                // Agregar TrustServerCertificate=True si no está presente
                if (!conn.Contains("TrustServerCertificate=True"))
                {
                    if (!conn.Trim().EndsWith(";"))
                        conn += ";";
                    conn += "TrustServerCertificate=True;";
                }

                // DEBUG: Mostrar información de la conexión
                Console.WriteLine($"=== CONEXIÓN BD ===");
                Console.WriteLine($"Nombre conexión buscada: {Configuracion.NombreConexionBD}");
                Console.WriteLine($"Cadena de conexión COMPLETA: {conn}");
                
                // Configurar la conexión en UnitOfWork
                unitOfWork.ConfigureConnection(conn);


                // OMITIR VALIDACIONES SI LA RUTA ESTÁ EXCLUIDA: No valida los errores
                var path = context.Request.Path.Value?.ToLower();

                if (_rutasExcluidas.Contains(path))
                {
                    await _next(context);
                    return;
                }

                var errores = new List<string>();

                //// VALIDACIÓN 1: Verificar que las tablas requeridas tengan datos
                //var tablasAValidar = new Dictionary<string, string>
                //{
                //    { "transacciones", "dbo.transacciones" },
                //    { "estados_transacciones", "dbo.estados_transacciones" }
                //};

                //foreach (var tabla in tablasAValidar)
                //{
                //    var count = await unitOfWork.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM {tabla.Value}");

                //    if (count == 0)
                //    {
                //        errores.Add($"La tabla {tabla.Key} no ha sido parametrizada, por favor verifique");
                //    }
                //}

                //// VALIDACIÓN 2: Verificar que los parámetros requeridos no sean placeholders `{NombreParametro}`
                //var parametrosAValidar = new Dictionary<string, string>
                //{
                //    { "IdCiaERP", parametros.Detalle.Parametros.FirstOrDefault(p => p.Nombre == "IdCiaERP")?.Valor },
                //    { "AppKey", parametros.Detalle.Parametros.FirstOrDefault(p => p.Nombre == "AppKey")?.Valor },
                //    { "AppToken", parametros.Detalle.Parametros.FirstOrDefault(p => p.Nombre == "AppToken")?.Valor },
                //    { "ApiCliente", parametros.Detalle.Parametros.FirstOrDefault(p => p.Nombre == "ApiCliente")?.Valor },
                //    { "Cliente", parametros.Detalle.Parametros.FirstOrDefault(p => p.Nombre == "Cliente")?.Valor }
                //};

                //foreach (var parametro in parametrosAValidar)
                //{
                //    if (string.IsNullOrEmpty(parametro.Value) || parametro.Value.StartsWith("{") && parametro.Value.EndsWith("}"))
                //    {
                //        errores.Add($"El parámetro {parametro.Key} no está configurado correctamente.");
                //    }
                //}

                // Si hay errores, detener la ejecución y devolver la respuesta
                if (errores.Any())
                {
                    context.Response.Clear();
                    context.Response.StatusCode = 400;
                    context.Response.ContentType = "application/json";
                    var errorResponse = new { errores };
                    await context.Response.WriteAsync(JsonConvert.SerializeObject(errorResponse));
                    return;
                }

                // Continuar con el siguiente middleware
                await _next(context);
            }
            catch (Exception ex)
            {
                context.Response.Clear();
                context.Response.StatusCode = 400;
                context.Response.ContentType = "application/json";

                var errorMessage = new { error = $"Error {ex.Message}" };
                await context.Response.WriteAsync(JsonConvert.SerializeObject(errorMessage));
            }
        }
    }
}
