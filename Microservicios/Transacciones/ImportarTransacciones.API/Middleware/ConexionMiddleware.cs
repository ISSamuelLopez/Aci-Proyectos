using Compartido.Configuraciones;
using Compartido.LogicaNegocios;
using Compartido.Respaldo;
using Compartido.UnidadTrabajo;
using Newtonsoft.Json;

namespace ImportarTransaccionesV1.Api.Middleware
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

        public async Task Invoke(HttpContext context, IContextoSistemaService contextoSistemaService)
        {
            try
            {
                // Obtener los valores del contexto del sistema
                var contexto = contextoSistemaService.Contexto ?? throw new InvalidOperationException("El contexto del sistema no está configurado.");

                var respaldo = context.RequestServices.GetRequiredService<RespaldoAdministrar>();

                // Obtener parámetros y configurar la conexión
                var parametros = await respaldo.ObtenerParametrosSistema(contexto.IdCompania, contexto.IdSistema, contexto.ConniKey, contexto.ConniToken);
                var conexion = (parametros.Detalle.Conexiones.FirstOrDefault(x => x.Descripcion == Configuracion.NombreConexionBD)?.Conexion) ?? "";

                var conn = Seguridad.DesEncriptar(conexion);
                Console.WriteLine($"[DEBUG MIDDLEWARE] Cadena conexión desde SIESA Cloud: {conn.Substring(0, Math.Min(100, conn.Length))}...");
                
                // OVERRIDE TEMPORAL: Usar la cadena de conexión correcta para VPN
                // TODO: Eliminar este override cuando se corrija la conexión en SIESA Cloud (cambiar 10.161.1.87 por 192.168.2.22)
                conn = "Data Source=192.168.2.22;Database=Integracion-AciProyectos-RindeGastos;User Id=conecrin;Password=Un0pu3d33l3g1rp0r*;TrustServerCertificate=True";
                Console.WriteLine($"[DEBUG MIDDLEWARE] OVERRIDE: Usando cadena de conexión VPN correcta (192.168.2.22)");

                // Configurar la conexión en el UnitOfWork del request actual
                var unitOfWork = context.RequestServices.GetRequiredService<UnitOfWork>();
                unitOfWork.ConfigureConnection(conn);
                Console.WriteLine($"[DEBUG MIDDLEWARE] UnitOfWork.ConfigureConnection llamado exitosamente");


                // OMITIR VALIDACIONES SI LA RUTA ESTÁ EXCLUIDA: No valida los errores
                var path = context.Request.Path.Value?.ToLower();

                if (_rutasExcluidas.Contains(path))
                {
                    await _next(context);
                    return;
                }

                var errores = new List<string>();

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
