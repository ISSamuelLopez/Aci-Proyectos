using Compartido.Respaldo;
using Compartido.Utilidades;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;

namespace Respaldo.Api.Controllers
{
    [ApiController]
    [Route("/")]
    public class RespaldoController : ControllerBase
    {
        private readonly RespaldoSincronizar sincronizar;

        public RespaldoController(RespaldoSincronizar sincronizar)
        {
            this.sincronizar = sincronizar;
        }

        [HttpPost]
        public async Task<IActionResult> SincronizacionRespaldo([FromQuery][Required] int idCompania, [FromQuery][Required] int idSistema, [FromHeader][Required] string conniKey, [FromHeader][Required] string conniToken)
        {
            var response = await sincronizar.SincronizarRespaldoCompania(idCompania, idSistema, conniKey, conniToken);

            if (response.codigo == 0) return Ok(response);

            if (response.codigo == 1 && response.detalle.ToString().Contains(RespuestaGenerica.MsjNoAutorizado)) return Unauthorized(response);

            if (response.codigo == 1) return BadRequest(response);

            return StatusCode(500, response);
        }
    }
}
