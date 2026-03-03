using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Compartido.Entidades.BaseDatosCliente
{
    [Table("recepcion_transaccion")]
    public partial class Recepcion_Transaccion
    {
        [Key]
        [Column("id")]
        public int id { get; set; }

        [Column("id_transaccion")]
        [StringLength(50)]
        public string id_transaccion { get; set; }

        [Column("orden_obj_origen")]
        public string orden_obj_origen { get; set; }

        [Column("fecha_creacion")]
        public DateTime? fecha_creacion { get; set; }
    }
}
