using Compartido.Datos;
using Compartido.Entidades.BaseDatosCliente;
using Compartido.Repositorio;
using Microsoft.EntityFrameworkCore;

namespace Compartido.UnidadTrabajo
{
    public class UnitOfWork : IDisposable
    {
        private AppDbContext _context;
        private DbContextOptions<AppDbContext> _options;
        private string _currentConnectionString;
        private IRepository<EstadosTransacciones> _estadosTransacionesRepository;
        private IRepository<Transacciones> _transacionesRepository;
        private IRepository<Recepcion_Transaccion> _recepcionTransaccionRepository;
        
        public string CurrentConnectionString => _currentConnectionString;
        
        public UnitOfWork(DbContextOptions<AppDbContext> options)
        {
            _options = options;
            _context = new AppDbContext(_options);
        }

        public void ConfigureConnection(string connectionString)
        {
            Console.WriteLine($"[DEBUG UNITOFWORK] ConfigureConnection llamado");
            Console.WriteLine($"[DEBUG UNITOFWORK] Connection string: {connectionString.Substring(0, Math.Min(100, connectionString.Length))}...");
            
            // Guardar la connection string actual
            _currentConnectionString = connectionString;
            
            var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
            optionsBuilder.UseSqlServer(connectionString, sqlOptions =>
            {
                sqlOptions.CommandTimeout(600);
                sqlOptions.EnableRetryOnFailure(
                    maxRetryCount: 3,
                    maxRetryDelay: TimeSpan.FromSeconds(15),
                    errorNumbersToAdd: null
                );

            });
            _options = optionsBuilder.Options;
            
            // Dispose del contexto anterior si existe
            _context?.Dispose();
            
            // Crear nuevo contexto con la conexión configurada
            _context = new AppDbContext(_options);
            Console.WriteLine($"[DEBUG UNITOFWORK] Nuevo AppDbContext creado");
            
            // Resetear los repositorios para que usen el nuevo contexto
            _estadosTransacionesRepository = null;
            _transacionesRepository = null;
            _recepcionTransaccionRepository = null;
            Console.WriteLine($"[DEBUG UNITOFWORK] Repositorios reseteados");
        }
        public IRepository<EstadosTransacciones> estadosTransaciones
        {
            get { return _estadosTransacionesRepository ??= new Repository<EstadosTransacciones>(_context); }
        }

        public IRepository<Transacciones> transaciones
        {
            get { return _transacionesRepository ??= new Repository<Transacciones>(_context); }
        }

        public IRepository<Recepcion_Transaccion> recepcionTransacion
        {
            get { return _recepcionTransaccionRepository ??= new Repository<Recepcion_Transaccion>(_context); }
        }

        public async Task<int> SaveChangesAsync()
        {
            return await _context.SaveChangesAsync();
        }
        public void Dispose()
        {
            _context.Dispose();
        }
        public async Task ExecuteTransactionAsync(Func<Task> action)
        {
            using (var transaction = await _context.Database.BeginTransactionAsync())
            {
                try
                {
                    await action();
                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();
                }
                catch (Exception)
                {
                    await transaction.RollbackAsync();
                    throw;
                }
            }
        }
        public async Task<T> ExecuteScalarAsync<T>(string query, params object[] parameters)
        {
            using (var command = _context.Database.GetDbConnection().CreateCommand())
            {
                command.CommandText = query;

                if (command.Connection.State != System.Data.ConnectionState.Open)
                {
                    await command.Connection.OpenAsync();
                }

                foreach (var param in parameters)
                {
                    var dbParameter = command.CreateParameter();
                    dbParameter.Value = param ?? DBNull.Value;
                    command.Parameters.Add(dbParameter);
                }

                var result = await command.ExecuteScalarAsync();
                return result != null && result != DBNull.Value ? (T)Convert.ChangeType(result, typeof(T)) : default!;
            }
        }
        public string GetConnectionString()
        {
            return _context.Database.GetDbConnection().ConnectionString;
        }
        public DbContext DbContext => _context;
    }
}
