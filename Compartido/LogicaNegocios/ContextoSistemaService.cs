using Compartido.Entidades;

namespace Compartido.LogicaNegocios
{
    public class ContextoSistemaService : IContextoSistemaService
    {
        public ContextoSistema Contexto { get; set; } = new ContextoSistema();
    }
}
