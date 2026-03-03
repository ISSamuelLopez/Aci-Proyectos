using Compartido.Datos;
using Compartido.LogicaNegocios;
using Compartido.LogicaNegocios.Orders;
using Compartido.Respaldo;
using Compartido.UnidadTrabajo;
using Compartido.Utilidades;
using ImportarTransaccionesV1.Api.Middleware;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddMemoryCache();
builder.Services.AddControllers();
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddScoped<UnitOfWork>(provider =>
{
    var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
    return new UnitOfWork(optionsBuilder.Options);
});
builder.Services.AddScoped<IContextoSistemaService, ContextoSistemaService>();
builder.Services.AddScoped<RespaldoSincronizar>();
builder.Services.AddScoped<RespaldoAdministrar>();
builder.Services.AddScoped<ImportTransactionRequest>();
builder.Services.AddScoped<RespuestaGenerica>();

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();

app.UseHttpsRedirection();

app.UseMiddleware<ContextoSistemaMiddleware>();
app.UseMiddleware<ConexionMiddleware>();

app.UseAuthorization();

app.MapControllers();

app.UseMiddleware<GestionarLogMidedleware>();

app.Run();
