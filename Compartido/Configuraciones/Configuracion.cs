namespace Compartido.Configuraciones
{
    public static class Configuracion
    {
        public static string parametrosporsistema = "parametrosporsistema";
        public static string interfacesqueriesporsistema = "interfacesqueriesporsistema";
        public static DateTime fechaInicioProceso { get; } = DateTime.Now;
        public const string NombreConexionBD = "Conexion Proveedores";
        public const string MsjCancellationToken = "Transaccion finalizada por parte del usuario mediate CancellationToken";

        public static string AmbienteConnekta()
        {
            return Ambiente(Conexiones.Qa);
        }

        public enum Conexiones
        {
            Qa,
            Produccion
        }

        public static string Ambiente(Conexiones conexiones)
        {
            switch (conexiones)
            {
                case Conexiones.Qa: return "https://serviciosqa.siesacloud.com";

                default: return "https://servicios.siesacloud.com";
            }
        }
    }
}
