using Compartido.Datos;
using Compartido.LogicaNegocios;
using Compartido.LogicaNegocios.TransaccionesServices;
using Compartido.Respaldo;
using Compartido.UnidadTrabajo;
using Compartido.Utilidades;
using DescargarTansaccionesRindeGastosV1.Api.Middleware;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddMemoryCache();
builder.Services.AddControllers();
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowIntegrador", policy =>
    {
        policy.WithOrigins("https://integradorqa.siesacloud.com", "https://integrador.siesacloud.com", "https://localhost:44352", "https://localhost:7286")
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});


builder.Services.AddScoped<UnitOfWork>(provider =>
{
    var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
    return new UnitOfWork(optionsBuilder.Options);
});
builder.Services.AddScoped<IContextoSistemaService, ContextoSistemaService>();
builder.Services.AddScoped<RespaldoSincronizar>();
builder.Services.AddScoped<RespaldoAdministrar>();
builder.Services.AddScoped<DownloadTransactionRequest>();
builder.Services.AddScoped<RespuestaGenerica>();

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();


app.UseHttpsRedirection();
app.UseRouting();
app.UseCors("AllowIntegrador");

app.UseMiddleware<ContextoSistemaMiddleware>();
app.UseMiddleware<ConexionMiddleware>();

app.UseAuthorization();

app.MapControllers();

app.UseMiddleware<GestionarLogMidedleware>();

app.Run();
