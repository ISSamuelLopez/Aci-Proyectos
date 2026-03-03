using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Compartido.Entidades.BaseDatosCliente;

[Table("estados_transacciones")]
public partial class EstadosTransacciones
{
    [Key]
    [Column("id")]
    public int id { get; set; }

    [Column("descripcion")]
    public string descripcion { get; set; }

    [Column("IntegraERP")]
    public bool? IntegraERP { get; set; }

    [Column("IntegracionConcurrente")]
    public bool? IntegracionConcurrente { get; set; }

    public virtual ICollection<Transacciones> Transacciones { get; set; } = new List<Transacciones>();
}
