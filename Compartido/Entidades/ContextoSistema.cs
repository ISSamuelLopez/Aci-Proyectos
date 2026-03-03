namespace Compartido.Entidades
{
    public class ContextoSistema
    {
        public int IdCompania { get; set; }
        public int IdSistema { get; set; }
        public int idInterfaz { get; set; }
        public string Identificador { get; set; }
        public string ConniKey { get; set; }
        public string ConniToken { get; set; }
    }
}
