using Compartido.Entidades;
using Compartido.LogicaNegocios;

namespace DescargarTansaccionesRindeGastosV1.Api.Middleware
{
    public class ContextoSistemaMiddleware
    {
        private readonly RequestDelegate _next;

        public ContextoSistemaMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task Invoke(HttpContext context, IContextoSistemaService contextoSistemaService)
        {
            if (context.Request.Query.TryGetValue("idCompania", out var idCompania) &&
                context.Request.Query.TryGetValue("idSistema", out var idSistema) &&
                context.Request.Headers.TryGetValue("conniKey", out var conniKey) &&
                context.Request.Headers.TryGetValue("conniToken", out var conniToken))
            {

                var idInterfazValue = context.Request.Query.TryGetValue("idInterfaz", out var interfazValue) ? int.Parse(interfazValue) : 0;

                contextoSistemaService.Contexto = new ContextoSistema
                {
                    IdCompania = int.Parse(idCompania),
                    IdSistema = int.Parse(idSistema),
                    idInterfaz = idInterfazValue,
                    ConniKey = conniKey,
                    ConniToken = conniToken
                };
            }

            await _next(context);
        }
    }
}
