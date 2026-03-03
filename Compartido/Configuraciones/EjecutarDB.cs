using Microsoft.Data.SqlClient;
using System.Data;

namespace Compartido.Configuraciones
{
    public class EjecutarDB
    {
        public async Task<string> ExecuteQueryAsync(string query, string connectionString)
        {
            try
            {
                Console.WriteLine($"[DEBUG EjecutarDB] Usando connection string: {connectionString.Substring(0, Math.Min(80, connectionString.Length))}...");
                
                using var conn = new SqlConnection(connectionString);
                using var command = conn.CreateCommand();
                command.CommandText = query;
                command.CommandType = CommandType.Text;
                command.CommandTimeout = 99999999;

                Console.WriteLine($"[DEBUG EjecutarDB] Abriendo conexión a SQL Server...");
                if (conn.State != ConnectionState.Open)
                {
                    await conn.OpenAsync();
                }
                Console.WriteLine($"[DEBUG EjecutarDB] Conexión abierta exitosamente");

                Console.WriteLine($"[DEBUG EjecutarDB] Ejecutando query...");
                using var reader = await command.ExecuteReaderAsync();

                // Leer la primera fila y obtener la columna (convertir a string sin importar el tipo)
                if (await reader.ReadAsync())
                {
                    var value = reader.GetValue(0);
                    var result = value?.ToString() ?? string.Empty;
                    Console.WriteLine($"[DEBUG EjecutarDB] Query ejecutado exitosamente, tipo: {value?.GetType().Name ?? "NULL"}, resultado length: {result?.Length ?? 0}");
                    return result;
                }
                
                Console.WriteLine($"[DEBUG EjecutarDB] Query ejecutado pero no retornó resultados");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ERROR EjecutarDB] Error ejecutando el query: {ex.Message}");
                Console.WriteLine($"[ERROR EjecutarDB] StackTrace: {ex.StackTrace}");
                throw;
            }

            return string.Empty;
        }
    }
}
