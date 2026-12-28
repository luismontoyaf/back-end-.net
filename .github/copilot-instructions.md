# Instrucciones para GitHub Copilot — Backend Lumo

## Contexto del proyecto

Lumo es una plataforma SaaS de gestión comercial que incluye ventas, clientes, inventarios, productos, facturación, reportes y funcionalidades POS.

- Backend: ASP.NET Core con .NET 8.
- Base de datos: PostgreSQL.
- Arquitectura multiempresa (multi-tenant).
- Proyecto principal: `BackendApp.csproj`.
- Solución: `BackendApp.sln`.

## Arquitectura y estructura

El backend contiene un único proyecto .NET. Las carpetas `BackendApp.Core`, `BackendApp.Application`, `BackendApp.Data` y `BackendApp.Infrastructure` son carpetas internas del proyecto, no proyectos independientes.

- `Controllers`: endpoints y controladores HTTP.
- `BackendApp.Core`: lógica y componentes centrales del dominio.
- `BackendApp.Application`: servicios y lógica de aplicación.
- `BackendApp.Data`: acceso y persistencia de datos.
- `BackendApp.Infrastructure`: integraciones y detalles de infraestructura.
- `Database` y `Scripts`: recursos y scripts relacionados con la base de datos.
- `Uploads`: archivos persistidos por la aplicación.

Respeta la organización existente. No conviertas las carpetas internas en proyectos independientes ni reorganices la solución sin una solicitud explícita.

## Reglas de desarrollo

1. Antes de modificar una funcionalidad, revisa su implementación actual y reutiliza los patrones existentes.
2. Mantén separadas las responsabilidades de controladores, lógica de negocio y persistencia, respetando la estructura real del proyecto.
3. Usa inyección de dependencias y las abstracciones existentes cuando corresponda.
4. Prioriza Entity Framework Core si ya es el mecanismo utilizado en el contexto que estás modificando. No introduzcas otra estrategia de acceso a datos sin justificación.
5. Mantén compatibilidad con .NET 8 y PostgreSQL.
6. Evita cambios no solicitados, refactorizaciones masivas y dependencias innecesarias.
7. No inventes entidades, columnas, relaciones, endpoints ni reglas de negocio. Verifica el código y el esquema existentes.
8. No expongas contraseñas, tokens, cadenas de conexión ni otros secretos.
9. Conserva la configuración de producción. No sobrescribas `appsettings.Production.json` ni modifiques el proceso de despliegue sin autorización explícita.
10. No elimines ni alteres archivos de `Uploads` como parte de tareas de mantenimiento o despliegue sin autorización explícita.

## Multi-tenancy y seguridad

- Respeta el aislamiento de datos por empresa (`tenant_id`) donde corresponda.
- Obtén el contexto de empresa mediante los mecanismos existentes del proyecto.
- Nunca permitas que un usuario acceda a información de otra empresa manipulando identificadores o parámetros de una petición.
- Valida las entradas y aplica autorización en los endpoints según los patrones existentes.
- No asumas que un identificador recibido del cliente autoriza el acceso al recurso.

## Base de datos

- Revisa las entidades, consultas, scripts y estructura existentes antes de cambiar el esquema.
- Evita consultas que omitan el aislamiento por empresa.
- No ejecutes migraciones, cambios destructivos ni operaciones sobre producción sin autorización explícita.
- Considera la integridad de los datos y el impacto de los cambios en los reportes existentes.

## Pruebas y entrega

- Añade o actualiza pruebas cuando existan pruebas o infraestructura apropiada.
- Explica los archivos modificados, las decisiones relevantes y los riesgos.
- No afirmes que una prueba, compilación o despliegue fue exitoso si no se ejecutó y verificó.
- Si una instrucción requiere ejecutar una operación destructiva o desplegar a producción, solicita confirmación antes de realizarla.