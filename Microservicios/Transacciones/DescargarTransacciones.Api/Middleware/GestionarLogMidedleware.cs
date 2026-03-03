using Compartido.LogicaNegocios;
using Compartido.Respaldo;

namespace DescargarTansaccionesRindeGastosV1.Api.Middleware
{
    public class GestionarLogMidedleware
    {
        private readonly RequestDelegate _next;

        public GestionarLogMidedleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task Invoke(HttpContext context, IContextoSistemaService contextoSistemaService, RespaldoAdministrar respaldo)
        {
            // Permitir que el controlador procese la solicitud primero
            await _next(context);

            // Ahora que el controlador ha finalizado, ejecutamos el log
            var contexto = contextoSistemaService.Contexto ?? throw new InvalidOperationException("El contexto del sistema no está configurado.");

            if (contexto.idInterfaz != 0)
            {
                respaldo.GenerarLogs(contexto.idInterfaz,
                    contexto.IdCompania,
                    contexto.ConniKey,
                    contexto.ConniToken);
            }
        }
    }
}
