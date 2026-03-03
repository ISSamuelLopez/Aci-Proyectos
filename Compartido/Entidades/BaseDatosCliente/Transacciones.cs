using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Compartido.Entidades.BaseDatosCliente;

[Table("transacciones")]
public partial class Transacciones
{
    [Key]
    [Column("id")]
    public int id { get; set; }

    [Column("id_transaccion")]
    [StringLength(50)]
    public string id_transaccion { get; set; }

    [Column("id_estado")]
    public int? id_estado { get; set; }

    [Column("orden_obj_origen")]
    public string orden_obj_origen { get; set; }

    [Column("orden_obj_destino")]
    public string orden_obj_destino { get; set; }

    [Column("endpoint")]
    [StringLength(500)]
    public string endpoint { get; set; }

    [Column("intentos")]
    public int? intentos { get; set; }

    [Column("fecha_creacion")]
    public DateTime? fecha_creacion { get; set; }

    [Column("fecha_sincronizacion")]
    public DateTime? fecha_sincronizacion { get; set; }

    [ForeignKey("id_estado")]
    public virtual EstadosTransacciones Estado { get; set; }
}
