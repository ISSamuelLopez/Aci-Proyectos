using Compartido.Configuraciones;
using Compartido.Respaldo;
using Newtonsoft.Json;
using RestSharp;

namespace Compartido.Entidades.Configuraciones
{
    public class ParametrosPorSistemaRs
    {
        public int Codigo { get; set; }
        public string Mensaje { get; set; }
        public DetalleParam Detalle { get; set; }
    }

    public class Conexiones
    {
        public string Descripcion { get; set; }
        public string Tipo { get; set; }
        public string Conexion { get; set; }
    }
    public class Parametro
    {
        public string Nombre { get; set; }
        public string Valor { get; set; }
    }
    public class ParametroEcosistema
    {
        public string Nombre { get; set; }
        public string Valor { get; set; }
    }
    public class DetalleParam
    {
        public List<Conexiones> Conexiones { get; set; }
        public List<Parametro> Parametros { get; set; }
    }
    public class InterfacesQueriesPorSiestemaRs
    {
        public int codigo { get; set; }
        public string mensaje { get; set; }
        public List<DetalleQueries> detalle { get; set; }
    }
    public class Query
    {
        public int id { get; set; }
        public string descripcion { get; set; }
        public string query { get; set; }
        public bool ejecutable { get; set; }
        public int orderBy { get; set; }
    }
    public class DetalleQueries
    {
        public int id { get; set; }
        public string descripcion { get; set; }
        public List<Query> querys { get; set; }
    }

    public class GestionarLogRq
    {
        public int idinterface { get; set; }
        public bool error { get; set; }
        public List<Transaccion> transacciones { get; set; }
    }

    public class Transaccion
    {
        public int idinterface { get; set; }
        public string descripcion { get; set; }
        public DateTime fecha_inicio { get; set; }
        public DateTime fecha_fin { get; set; }
        public bool transaccion_exitosa { get; set; }
    }

    public class Logs
    {
        RestClient client = new RestClient(Configuracion.AmbienteConnekta());

        public void GestionarLog(int idInterfaz, int compania, string connikey, string connitoken, List<Transaccion> transaccions)
        {
            GestionarLogRq _GestionarLogRq = new()
            {
                idinterface = idInterfaz,
                error = IdentificarErrorLog(transaccions),
                transacciones = transaccions.Where(t => t.idinterface == idInterfaz).ToList()
            };

            Api api = new();
            var bodyRq = JsonConvert.SerializeObject(_GestionarLogRq);

            var gestionarLog = client.Execute(api.RequestInsertGet($"/api/connekta/v3/gestionarlog?idCompania={compania}", bodyRq, Method.Post, compania, connikey, connitoken));

            transaccions.RemoveAll(t => t.idinterface == idInterfaz);
        }

        private bool IdentificarErrorLog(List<Transaccion> transaccions)
        {
            var error = transaccions.FirstOrDefault(transaccion => transaccion.transaccion_exitosa == false);

            return error != null ? true : false;
        }
    }
}
