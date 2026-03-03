using Compartido.Configuraciones;
using Compartido.Entidades.Configuraciones;
using Compartido.Utilidades;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using System.Text.RegularExpressions;

namespace Compartido.Respaldo
{
    public class RespaldoAdministrar
    {
        public static List<Transaccion> _Transacciones { get; } = new List<Transaccion>();
        private readonly RespaldoSincronizar respaldoSincronizar;
        private readonly IMemoryCache memoryCache;
        private readonly ILogger<RespaldoAdministrar> _logger;
        private static string _respaldoRutaFisica;

        public RespaldoAdministrar(RespaldoSincronizar respaldoSincronizar, IMemoryCache memoryCache, IConfiguration configuration, ILogger<RespaldoAdministrar> logger)
        {
            this.respaldoSincronizar = respaldoSincronizar;
            this.memoryCache = memoryCache;
            _respaldoRutaFisica = configuration["RutaRespaldoFisica"];
            _logger = logger;
        }

        public async Task<ParametrosPorSistemaRs> ObtenerParametrosSistema(int idCompania, int idSistema, string conniKey, string conniToken)
        {
            try
            {
                return await ObtenerParametrosSistemaCache(idCompania, idSistema, conniKey, conniToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, $"Id: {idCompania-idSistema}, Mensaje: Error al obtener los parámetros del sistema desde el cahche.");
                return await ObtenerParametrosSistemaDisco(idCompania, idSistema, conniKey, conniToken);
            }

        }

        public async Task<InterfacesQueriesPorSiestemaRs> ObtenerQuerysInterface(int idCompania, int idSistema, string conniKey, string conniToken)
        {

            try
            {
                return await ObtenerQuerysInterfaceCache(idCompania, idSistema, conniKey, conniToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, $"Id: {idCompania-idSistema}, Mensaje: Error al obtener los parámetros del sistema desde el cahche.");
                return await ObtenerQuerysInterfaceDisco(idCompania, idSistema, conniKey, conniToken);
            }
        }

        public string ObtenerValorParametro(List<Parametro> parametros, string nombreParametro)
        {
            return parametros.FirstOrDefault(p => p.Nombre == nombreParametro)?.Valor;
        }

        public string ObtenerValorParametro(List<ParametroEcosistema> parametrosEcosistema, string nombreParametro)
        {
            return parametrosEcosistema.FirstOrDefault(p => p.Nombre == nombreParametro)?.Valor;
        }

        public void AgregarTransaccionLog(string descripcion, DateTime fecha_inicio, bool transaccion_exitosa, int idInterfaz, int compania, string connikey, string connitoken)
        {
            if (_Transacciones.Count >= 99)
            {
                Logs _Logs = new();
                _Logs.GestionarLog(idInterfaz, compania, connikey, connitoken, _Transacciones);
            }

            _Transacciones.Add(
                new Transaccion
                {
                    idinterface = idInterfaz,
                    descripcion = EliminarCaracteresEspeciales(descripcion),
                    fecha_inicio = fecha_inicio.ToUniversalTime(),
                    fecha_fin = DateTime.Now.ToUniversalTime(),
                    transaccion_exitosa = transaccion_exitosa
                });
        }

        public void GenerarLogs(int idInterfaz, int compania, string connikey, string connitoken)
        {
            Logs _Logs = new();
            _Logs.GestionarLog(idInterfaz, compania, connikey, connitoken, _Transacciones);
        }

        private string EliminarCaracteresEspeciales(string mensaje)
        {
            return Regex.Replace(mensaje, "[\"'.{}\\r\\n]", " ");
        }

        private async Task<ParametrosPorSistemaRs> ObtenerParametrosSistemaDisco(int idCompania, int idSistema, string conniKey, string conniToken)
        {
            string filePath = Path.Combine(Path.Combine(_respaldoRutaFisica ?? Directory.GetCurrentDirectory(), "respaldo"), $"{Configuracion.parametrosporsistema}-{idCompania}-{idSistema}.encrypted");

            if (!File.Exists(filePath))
            {

                await respaldoSincronizar.SincronizarRespaldoCompania(idCompania, idSistema, conniKey, conniToken);

                if (!File.Exists(filePath))
                {
                    throw new FileNotFoundException($"No se pudo encontrar o descargar el archivo: {Configuracion.parametrosporsistema}-{idCompania}-{idSistema}.encrypted");
                }
            }

            var encryptedData = File.ReadAllText(filePath);

            var data = Seguridad.DesEncriptarV2(encryptedData);

            return JsonConvert.DeserializeObject<ParametrosPorSistemaRs>(data);
        }
        private async Task<ParametrosPorSistemaRs> ObtenerParametrosSistemaCache(int idCompania, int idSistema, string conniKey, string conniToken)
        {
            string filePath = Path.Combine(_respaldoRutaFisica ?? Directory.GetCurrentDirectory(), "respaldo", $"{Configuracion.parametrosporsistema}-{idCompania}-{idSistema}.encrypted");
            string claveCache = $"{Configuracion.parametrosporsistema}-{idCompania}-{idSistema}";

            if (!File.Exists(filePath))
            {
                await respaldoSincronizar.SincronizarRespaldoCompania(idCompania, idSistema, conniKey, conniToken);
            }

            if (!File.Exists(filePath))
            {
                throw new FileNotFoundException($"No se pudo encontrar o descargar el archivo: {Configuracion.parametrosporsistema}-{idCompania}-{idSistema}.encrypted");
            }

            var fechaArchivo = File.GetLastWriteTime(filePath);

            if (!memoryCache.TryGetValue(claveCache, out ArchivoCacheado contenidoEncriptado) || contenidoEncriptado.FileDate != fechaArchivo)
            {
                var encryptedData = File.ReadAllText(filePath);
                var data = Seguridad.DesEncriptarV2(encryptedData);

                contenidoEncriptado = new ArchivoCacheado
                {
                    Data = data,
                    FileDate = fechaArchivo
                };

                memoryCache.Set(claveCache, contenidoEncriptado, TimeSpan.FromHours(1));
            }

            return JsonConvert.DeserializeObject<ParametrosPorSistemaRs>(contenidoEncriptado.Data);
        }
        private async Task<InterfacesQueriesPorSiestemaRs> ObtenerQuerysInterfaceDisco(int idCompania, int idSistema, string conniKey, string conniToken)
        {
            string filePath = Path.Combine(Path.Combine(_respaldoRutaFisica ?? Directory.GetCurrentDirectory(), "respaldo"), $"{Configuracion.interfacesqueriesporsistema}-{idCompania}-{idSistema}.encrypted");

            if (!File.Exists(filePath))
            {
                await respaldoSincronizar.SincronizarRespaldoCompania(idCompania, idSistema, conniKey, conniToken);

                if (!File.Exists(filePath))
                {
                    throw new FileNotFoundException($"No se pudo encontrar o descargar el archivo: {Configuracion.interfacesqueriesporsistema}-{idCompania}-{idSistema}.encrypted");
                }
            }

            var encryptedData = File.ReadAllText(filePath);

            var data = Seguridad.DesEncriptarV2(encryptedData);

            return JsonConvert.DeserializeObject<InterfacesQueriesPorSiestemaRs>(data);
        }
        private async Task<InterfacesQueriesPorSiestemaRs> ObtenerQuerysInterfaceCache(int idCompania, int idSistema, string conniKey, string conniToken)
        {
            string filePath = Path.Combine(_respaldoRutaFisica ?? Directory.GetCurrentDirectory(), "respaldo", $"{Configuracion.interfacesqueriesporsistema}-{idCompania}-{idSistema}.encrypted");
            string claveCache = $"{Configuracion.interfacesqueriesporsistema}-{idCompania}-{idSistema}";

            if (!File.Exists(filePath))
            {
                await respaldoSincronizar.SincronizarRespaldoCompania(idCompania, idSistema, conniKey, conniToken);
            }

            if (!File.Exists(filePath))
            {
                throw new FileNotFoundException($"No se pudo encontrar o descargar el archivo: {Configuracion.interfacesqueriesporsistema}-{idCompania}-{idSistema}.encrypted");
            }

            var fechaArchivo = File.GetLastWriteTime(filePath);

            if (!memoryCache.TryGetValue(claveCache, out ArchivoCacheado contenidoEncriptado) || contenidoEncriptado.FileDate != fechaArchivo)
            {
                var encryptedData = File.ReadAllText(filePath);
                var data = Seguridad.DesEncriptarV2(encryptedData);

                contenidoEncriptado = new ArchivoCacheado
                {
                    Data = data,
                    FileDate = fechaArchivo
                };

                memoryCache.Set(claveCache, contenidoEncriptado, TimeSpan.FromHours(1));
            }

            return JsonConvert.DeserializeObject<InterfacesQueriesPorSiestemaRs>(contenidoEncriptado.Data);
        }
    }
}
