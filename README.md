# Connekta Estandar - Importación ERP / RindeGastos

Integración compuesta por 3 microservicios .NET 8 para:
- Descargar transacciones desde RindeGastos.
- Importar transacciones hacia ERP.
- Sincronizar parámetros y respaldos desde servicios Connekta.

## 1) Arquitectura del repositorio

- `Importador.sln`: solución principal.
- `Compartido/`: librería de dominio, datos, repositorios, utilidades y lógica de negocio compartida.
- `Microservicios/Transacciones/DescargarTransacciones.Api/`: API de descarga de transacciones.
- `Microservicios/Transacciones/ImportarTransacciones.API/`: API de importación al ERP.
- `Microservicios/Respaldo/Respaldo.Api/`: API de respaldo/sincronización.
- `publicacionfinal/`, `publish-importar/`, `publish-respaldo/`, `publishDescargar/`: artefactos de publicación generados.

## 2) Stack técnico

- .NET: `net8.0`
- ASP.NET Core Web API
- Entity Framework Core (SQL Server)
- RestSharp
- Polly (reintentos)
- Newtonsoft.Json
- Serilog (en `Respaldo.Api`)
- Swagger (Swashbuckle)

## 3) Flujo funcional de alto nivel

1. **Contexto de sistema**: middleware toma `idCompania`, `idSistema`, `idInterfaz`, `conniKey`, `conniToken`.
2. **Conexión dinámica BD**: middleware consulta parámetros en Connekta y configura `UnitOfWork`.
3. **Descarga**: obtiene transacciones/anticipos/terceros desde RindeGastos y guarda en BD.
4. **Importación**: ejecuta queries configuradas por interfaz y envía transacciones al ERP.
5. **Respaldo**: sincroniza parámetros y genera soporte de logs.

## 4) Requisitos previos

- SDK .NET 8 instalado.
- Acceso de red a servicios Connekta (`serviciosqa.siesacloud.com` o `servicios.siesacloud.com`).
- Base de datos SQL Server alcanzable desde donde corre la API.
- Parámetros configurados en Connekta para compañía/sistema/interfaz.

## 5) Configuración importante

### Ambiente Connekta

En `Compartido/Configuraciones/Configuracion.cs` el método `AmbienteConnekta()` está actualmente en **QA**:

- `Conexiones.Qa` → `https://serviciosqa.siesacloud.com`
- `Conexiones.Produccion` → `https://servicios.siesacloud.com`

Si el despliegue es productivo, ajustar el ambiente antes de publicar.

### Parámetros críticos esperados

- `Conexion Proveedores`
- `ApiLegalizacionGastosEncabezado`
- `ApiLegalizacionGastosDetalle`
- `DiasInicioDescargaTransacciones`
- Parámetros de importación/query por interfaz según configuración de Connekta.

### Headers y query comunes

**Headers requeridos**
- `conniKey`
- `conniToken`

**Query params comunes**
- `idCompania`
- `idSistema`
- `idInterfaz` (según endpoint)

## 6) APIs y endpoints

## 6.1 Descargar transacciones
Proyecto: `Microservicios/Transacciones/DescargarTransacciones.Api`

Base local (launch settings):
- HTTP: `http://localhost:5100`
- HTTPS: `https://localhost:5101`

Endpoints:
- `GET /` → ejecuta descarga de transacciones.
- `GET /debug` → diagnóstico de conexión/estado de BD.
- `GET /query?ids=...` → consulta registros críticos por IDs.
- `GET /debug-expensereports` → diagnóstico específico de flujo ExpenseReports.

## 6.2 Importar transacciones ERP
Proyecto: `Microservicios/Transacciones/ImportarTransacciones.API`

Base local:
- HTTP: `http://localhost:5102`
- HTTPS: `https://localhost:7097`

Endpoint:
- `POST /api/importar-transacciones` → ejecuta importación al ERP según queries configuradas.

## 6.3 Respaldo
Proyecto: `Microservicios/Respaldo/Respaldo.Api`

Base local:
- HTTP: `http://localhost:5281`
- HTTPS: `https://localhost:7050`

Endpoint:
- `POST /` → sincroniza respaldo por compañía/sistema.

## 7) Ejecutar en local

Desde la raíz del repositorio:

```powershell
dotnet restore .\Importador.sln
dotnet build .\Importador.sln -c Debug
```

Ejecutar cada microservicio (terminal independiente):

```powershell
dotnet run --project .\Microservicios\Transacciones\DescargarTransacciones.Api\DescargarTansaccionesRindeGastosV1.Api.csproj
dotnet run --project .\Microservicios\Transacciones\ImportarTransacciones.API\ImportarTransaccionesV1.Api.csproj
dotnet run --project .\Microservicios\Respaldo\Respaldo.Api\Respaldo.Api.csproj
```

Swagger:
- Descargar: `https://localhost:5101/swagger`
- Importar: `https://localhost:7097/swagger`
- Respaldo: `https://localhost:7050/swagger`

## 8) Publicación

Comando base por proyecto:

```powershell
dotnet publish <ruta-csproj> -c Release -o <carpeta-salida>
```

Ejemplos:

```powershell
dotnet publish .\Microservicios\Transacciones\DescargarTransacciones.Api\DescargarTansaccionesRindeGastosV1.Api.csproj -c Release -o .\publishDescargar
dotnet publish .\Microservicios\Transacciones\ImportarTransacciones.API\ImportarTransaccionesV1.Api.csproj -c Release -o .\publish-importar
dotnet publish .\Microservicios\Respaldo\Respaldo.Api\Respaldo.Api.csproj -c Release -o .\publish-respaldo
```

## 9) Troubleshooting

Existe guía operativa en:
- `publicacionfinal/TROUBLESHOOTING.md`

Casos frecuentes:
- Ambiente incorrecto (QA vs Producción).
- Parámetros faltantes en Connekta.
- Conexión de BD sin permisos de escritura.
- Variables de entorno de ASP.NET Core incorrectas.

## 10) Subir a Git (primera vez)

```powershell
git init
git add .
git commit -m "docs: documentación completa del proyecto"
git branch -M main
git remote add origin <URL_DEL_REPOSITORIO>
git push -u origin main
```

## 11) Recomendaciones antes de producción

- Mover llaves/secretos a variables de entorno o gestor de secretos.
- Revisar y limpiar logs de debug en consola si ya no son necesarios.
- Validar parámetros por interfaz en Connekta antes de cada despliegue.
- Documentar los scripts SQL críticos asociados a `interfacesqueriesporsistema`.
