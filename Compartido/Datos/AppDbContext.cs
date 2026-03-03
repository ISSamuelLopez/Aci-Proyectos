using Compartido.Entidades.BaseDatosCliente;
using Microsoft.EntityFrameworkCore;

namespace Compartido.Datos;

public partial class AppDbContext : DbContext
{
    public AppDbContext()
    {
    }

    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public virtual DbSet<EstadosTransacciones> EstadosOrdenes { get; set; }
    public virtual DbSet<Transacciones> Ordenes { get; set; }
    public virtual DbSet<Recepcion_Transaccion> Recepcion_Transaccion { get; set; }


    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Transacciones>(entity =>
        {
            entity.ToTable("transacciones");

            entity.HasKey(e => e.id)
                  .HasName("PK_ordenes");

            entity.Property(e => e.id)
                  .HasColumnName("id")
                  .ValueGeneratedOnAdd();

            entity.Property(e => e.id_transaccion)
                  .HasColumnName("id_transaccion")
                  .HasMaxLength(50)
                  .IsRequired();

            entity.Property(e => e.id_estado)
                  .HasColumnName("id_estado")
                  .IsRequired();

            entity.Property(e => e.orden_obj_origen)
                  .HasColumnName("orden_obj_origen")
                  .IsRequired();

            entity.Property(e => e.orden_obj_destino)
                  .HasColumnName("orden_obj_destino");

            entity.Property(e => e.endpoint)
                  .HasColumnName("endpoint")
                  .HasMaxLength(500);

            entity.Property(e => e.intentos)
                  .HasColumnName("intentos")
                  .HasDefaultValue(0);

            entity.Property(e => e.fecha_creacion)
                  .HasColumnName("fecha_creacion")
                  .HasDefaultValueSql("getdate()");

            entity.Property(e => e.fecha_sincronizacion)
                  .HasColumnName("fecha_sincronizacion");

            entity.HasOne(d => d.Estado)
                  .WithMany(p => p.Transacciones)
                  .HasForeignKey(d => d.id_estado)
                  .OnDelete(DeleteBehavior.Restrict)
                  .HasConstraintName("FK_transacciones_estadosTransacciones");
        });


        modelBuilder.Entity<Recepcion_Transaccion>(entity =>
        {
            entity.ToTable("recepcion_transaccion");

            entity.HasKey(e => e.id)
                  .HasName("PK_recepcion_transaccion");

            entity.Property(e => e.id)
                  .HasColumnName("id")
                  .ValueGeneratedOnAdd();

            entity.Property(e => e.id_transaccion)
                  .HasColumnName("id_transaccion")
                  .HasMaxLength(50)
                  .IsRequired();

            entity.Property(e => e.orden_obj_origen)
                  .HasColumnName("orden_obj_origen")
                  .IsRequired();

            entity.Property(e => e.fecha_creacion)
                  .HasColumnName("fecha_creacion")
                  .HasDefaultValueSql("getdate()");
        });

        modelBuilder.Entity<EstadosTransacciones>(entity =>
        {
            entity.ToTable("estados_transacciones");

            entity.HasKey(e => e.id)
                  .HasName("PK_estados_ordenes");

            entity.Property(e => e.id)
                  .HasColumnName("id")
                  .ValueGeneratedOnAdd();

            entity.Property(e => e.descripcion)
                  .HasColumnName("descripcion");

            entity.Property(e => e.IntegraERP)
                  .HasColumnName("IntegraERP");

            entity.Property(e => e.IntegracionConcurrente)
                  .HasColumnName("IntegracionConcurrente");
        });
    }


    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
