using Compartido.LogicaNegocios;
using Compartido.LogicaNegocios.TransaccionesServices;
using Compartido.Utilidades;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;

namespace DescargarOrdenes.Api.Controllers
{
    [ApiController]
    [Route("/")]
    public class DescargarTransaccionesController : ControllerBase
    {
        private readonly DownloadTransactionRequest _request;
        private readonly IContextoSistemaService _contextoSistemaService;
        private readonly RespuestaGenerica _respuesta;

        public DescargarTransaccionesController(DownloadTransactionRequest request, IContextoSistemaService contextoSistemaService, RespuestaGenerica respuesta)
        {
            _request = request;
            _contextoSistemaService = contextoSistemaService;
            _respuesta = respuesta;
        }

        [HttpGet]
        public async Task<IActionResult> DescargarOrdenes([FromQuery][Required] int idCompania, [FromQuery][Required] int idSistema,
         [FromQuery][Required] int idInterfaz, [FromHeader][Required] string conniKey, [FromHeader][Required] string conniToken, CancellationToken cancellationToken)
        {
            Console.WriteLine($"=== CONTROLLER INICIO === idCompania:{idCompania}, idSistema:{idSistema}, idInterfaz:{idInterfaz}");
            try
            {
                Console.WriteLine("Llamando a DescargarTransaccionesRindeGastos...");
                await _request.DescargarTransaccionesRindeGastos(cancellationToken);
                Console.WriteLine("DescargarTransaccionesRindeGastos completado exitosamente");

                return Ok(_respuesta.Exitosa());
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR EN CONTROLLER: {ex.Message}");
                Console.WriteLine($"STACK TRACE: {ex.StackTrace}");
                return StatusCode(500, _respuesta.Excepcion(ex.Message.ToString()));
            }
        }

        [HttpGet("debug")]
        public async Task<IActionResult> DebugBD([FromQuery][Required] int idCompania, [FromQuery][Required] int idSistema,
         [FromQuery][Required] int idInterfaz, [FromHeader][Required] string conniKey, [FromHeader][Required] string conniToken)
        {
            Console.WriteLine($"=== DEBUG BD === idCompania:{idCompania}, idSistema:{idSistema}, idInterfaz:{idInterfaz}");
            
            try
            {
                Console.WriteLine("Iniciando debug de BD...");
                var result = await _request.DebugBaseDatos();
                Console.WriteLine("Debug de BD completado");
                return Ok(result);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR EN DEBUG: {ex.Message}");
                return StatusCode(500, new { error = ex.Message, stackTrace = ex.StackTrace });
            }
        }

        [HttpGet("query")]
        public async Task<IActionResult> QueryRegistros([FromQuery][Required] string ids, [FromHeader][Required] string conniKey, [FromHeader][Required] string conniToken)
        {
            Console.WriteLine($"=== QUERY REGISTROS === ids: {ids}");
            
            try
            {
                Console.WriteLine("Iniciando query de registros críticos...");
                var result = await _request.QueryRegistrosCriticos(ids);
                Console.WriteLine("Query completado");
                return Ok(result);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR EN QUERY: {ex.Message}");
                return StatusCode(500, new { error = ex.Message, stackTrace = ex.StackTrace });
            }
        }

        [HttpGet("debug-expensereports")]
        public async Task<IActionResult> DebugExpenseReports([FromQuery][Required] int idCompania, [FromQuery][Required] int idSistema,
         [FromQuery][Required] int idInterfaz, [FromHeader][Required] string conniKey, [FromHeader][Required] string conniToken)
        {
            Console.WriteLine($"=== DEBUG EXPENSE REPORTS === idCompania:{idCompania}, idSistema:{idSistema}, idInterfaz:{idInterfaz}");
            
            try
            {
                Console.WriteLine("Iniciando debug específico de ExpenseReports...");
                var result = await _request.DebugExpenseReportsFlow();
                Console.WriteLine("Debug ExpenseReports completado");
                return Ok(result);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR EN DEBUG EXPENSE REPORTS: {ex.Message}");
                return StatusCode(500, new { error = ex.Message, stackTrace = ex.StackTrace });
            }
        }


    }
}
