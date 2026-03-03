using Compartido.LogicaNegocios;
using Compartido.LogicaNegocios.Orders;
using Compartido.Utilidades;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;

namespace ImportarOrdenes.API.Controllers
{
    [ApiController]
    [Route("/")]
    public class ImportarTransaccionesController : ControllerBase
    {
        private readonly ImportTransactionRequest _request;
        private readonly IContextoSistemaService _contextoSistemaService;
        private readonly RespuestaGenerica _respuesta;

        public ImportarTransaccionesController(ImportTransactionRequest request, IContextoSistemaService contextoSistemaService, RespuestaGenerica respuesta)
        {
            _request = request;
            _contextoSistemaService = contextoSistemaService;
            _respuesta = respuesta;
        }

        [HttpPost]
        [Route("api/importar-transacciones")]
        public async Task<IActionResult> ImportarTransacionesERP([FromQuery][Required] int idCompania, [FromQuery][Required] int idSistema,
        [FromQuery][Required] int idInterfaz, [FromHeader][Required] string conniKey, [FromHeader][Required] string conniToken, CancellationToken cancellationToken)
        {
            Console.WriteLine($"[DEBUG CONTROLLER] LLAMADA RECIBIDA - idCompania: {idCompania}, idSistema: {idSistema}, idInterfaz: {idInterfaz}");
            Console.WriteLine($"[DEBUG CONTROLLER] Headers - conniKey: {(!string.IsNullOrEmpty(conniKey) ? "PRESENTE" : "AUSENTE")}, conniToken: {(!string.IsNullOrEmpty(conniToken) ? "PRESENTE" : "AUSENTE")}");
            
            try
            {
                Console.WriteLine($"[DEBUG CONTROLLER] El middleware ya configuró el contexto del sistema");
                Console.WriteLine($"[DEBUG CONTROLLER] Llamando a ImportarTransacionesERP");
                await _request.ImportarTransacionesERP(cancellationToken);
                
                Console.WriteLine($"[DEBUG CONTROLLER] ImportarTransacionesERP completado exitosamente");
                return Ok(_respuesta.Exitosa());
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[DEBUG CONTROLLER] ERROR: {ex.Message}");
                Console.WriteLine($"[DEBUG CONTROLLER] StackTrace: {ex.StackTrace}");
                return BadRequest(_respuesta.Excepcion(ex.Message.ToString()));
            }
        }
    }
}
