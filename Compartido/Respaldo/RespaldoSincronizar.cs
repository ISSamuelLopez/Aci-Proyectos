using Compartido.Configuraciones;
using Compartido.Utilidades;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Newtonsoft.Json;
using RestSharp;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Compartido.Respaldo
{
    public class RespaldoSincronizar
    {
        Api api = new();
        RestClient client = new(Configuracion.AmbienteConnekta());
        private RespuestaGenerica _respuesta = new RespuestaGenerica();
        private readonly IMemoryCache _memoryCache;
        private readonly string _respaldoRutaFisica;

        public RespaldoSincronizar(IMemoryCache memoryCache, IConfiguration configuration)
        {
            _memoryCache = memoryCache;
            _respaldoRutaFisica = configuration["RutaRespaldoFisica"];
        }

        public async Task<Generica<object>> SincronizarRespaldoCompania(int idCompania, int idSistema, string conniKey, string conniToken)
        {
            try
            {
                var requestParametros = await client.ExecuteAsync(api.RequestInsertGet(
                    $"/api/connekta/v3/parametrosporsistema?idCompania={idCompania}&idSistema={idSistema}", conniKey, conniToken, Method.Get));

                if (!requestParametros.IsSuccessStatusCode)
                    return DeserializeResponse<Generica<object>>(requestParametros.Content);

                var parametrosResult = requestParametros.Content;
                await ProcesarRespuestaAsync(parametrosResult.ToString(), Configuracion.parametrosporsistema, idCompania, idSistema);

                var requestQueries = await client.ExecuteAsync(api.RequestInsertGet(
                    $"/api/connekta/v3/interfacesqueriesporsistema?idCompania={idCompania}&idSistema={idSistema}", conniKey, conniToken, Method.Get));

                if (!requestQueries.IsSuccessStatusCode)
                    return DeserializeResponse<Generica<object>>(requestQueries.Content);

                var queriesResult = requestQueries.Content;
                await ProcesarRespuestaAsync(queriesResult.ToString(), Configuracion.interfacesqueriesporsistema, idCompania, idSistema);

                return _respuesta.Exitosa();
            }
            catch (Exception ex)
            {
                return _respuesta.Excepcion(ex.Message);
            }
        }

        private async Task ProcesarRespuestaAsync(string result, string nombreArchivo, int idCompania, int idSistema)
        {
            string carpetaRespaldo = Path.Combine(_respaldoRutaFisica ?? Directory.GetCurrentDirectory(), "respaldo");
            string archivoTmpPath = Path.Combine(carpetaRespaldo, $"{nombreArchivo}-{idCompania}-{idSistema}.encrypted");

            CrearCarpetaSiNoExiste(carpetaRespaldo);

            if (File.Exists(archivoTmpPath))
                File.Delete(archivoTmpPath);

            var contenidoEncriptado = Seguridad.Encriptar(result);

            await File.WriteAllTextAsync(archivoTmpPath, contenidoEncriptado);

            ConfigurarPermisos(archivoTmpPath, carpetaRespaldo);
        }

        private void CrearCarpetaSiNoExiste(string carpetaRespaldo)
        {
            if (!Directory.Exists(carpetaRespaldo))
            {
                Directory.CreateDirectory(carpetaRespaldo);

                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    var directoryInfo = new DirectoryInfo(carpetaRespaldo);
                    var directorySecurity = directoryInfo.GetAccessControl();
                    directorySecurity.AddAccessRule(new FileSystemAccessRule(
                        new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
                    directoryInfo.SetAccessControl(directorySecurity);
                }
            }
        }

        private void ConfigurarPermisos(string archivoTmpPath, string carpetaRespaldo)
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                var fileInfo = new FileInfo(archivoTmpPath);
                var fileSecurity = fileInfo.GetAccessControl();
                fileSecurity.AddAccessRule(new FileSystemAccessRule(
                    new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
                fileInfo.SetAccessControl(fileSecurity);
            }

            var carpetaInfo = new DirectoryInfo(carpetaRespaldo);
            carpetaInfo.Attributes |= FileAttributes.Hidden;

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                var fileInfo = new FileInfo(archivoTmpPath);
                fileInfo.Attributes |= FileAttributes.Hidden;
            }
        }

        private T DeserializeResponse<T>(string content)
        {
            return JsonConvert.DeserializeObject<T>(content);
        }
    }
}
