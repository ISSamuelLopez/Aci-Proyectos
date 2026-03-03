using Compartido.Configuraciones;
using Compartido.LogicaNegocios;
using Compartido.Respaldo;
using Compartido.UnidadTrabajo;
using Newtonsoft.Json;

namespace Respaldo.Api.Middleware
{
    public class ConexionMiddleware
    {
        private readonly RequestDelegate _next;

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

                // Configurar la conexión en UnitOfWork
                unitOfWork.ConfigureConnection(conn);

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
