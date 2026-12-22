# Kerno

Entorno de desarrollo local ligero y portátil para Windows, inspirado en Laragon y construido en **C# / WPF (.NET 10.0)**.

## Características principales

- **Gestión de procesos sin consola:** Inicia y detiene **Nginx** (puerto `80`), **PHP FastCGI** (puerto `9000`) y opcionalmente **MariaDB / MySQL** (puerto `3306`) de forma individual o conjunta con **Iniciar todo / Detener todo**, deteniendo todos los procesos limpiamente al cerrar.
- **Configuración dinámica de Nginx:** Genera `bin/nginx/conf/nginx.conf` automáticamente a partir de `AppContext.BaseDirectory` usando rutas con barras `/` para compatibilidad con `php-cgi.exe`.
- **Virtual Hosts automáticos (`*.test`):** Escanea las subcarpetas de `www/` (usando `public/` como `root` cuando existe, como en Laravel), sincroniza un bloque delimitado en el archivo `hosts` de Windows y permite recargar Nginx en caliente (`nginx -s reload`).
- **HTTPS local opcional (`mkcert`):** Si detecta `mkcert.exe` en `bin/mkcert/`, `bin/` o el `PATH`, genera certificados locales en `bin/nginx/ssl/` para `localhost` y los dominios `*.test`, habilitando el puerto `443 ssl`.
- **Auto-inicialización de MariaDB / MySQL:** Detecta instalaciones portátiles en `bin/mariadb/` o `bin/mysql/` e inicializa `data/` automáticamente en el primer arranque si está vacía.
- **Creador rápido de proyectos:** Botón **Nuevo sitio** para crear proyectos PHP básicos o Laravel (si `composer` está en `bin/composer/` o `PATH`), actualizando Nginx, `hosts` y abriendo el navegador automáticamente.
- **Accesos rápidos:** Apertura directa de `localhost`, carpeta `www/`, `bin/nginx/logs/error.log` y una terminal PowerShell en `www/` con los binarios de `bin/` inyectados en el `PATH` de la sesión.
- **Bandeja del sistema (System Tray):** Al minimizar se oculta en el área de notificaciones con menú contextual y submenú clickeable **Sitios (.test)**.
- **Tema Claro / Oscuro:** Cambio instantáneo desde la interfaz con preferencia guardada en `theme.cfg`.

## Estructura del repositorio

```text
Kerno/
├── Kerno.slnx
├── publish-portable.ps1              # Genera paquete portátil autocontenido en dist/Kerno/
└── Kerno/
    ├── App.xaml / App.xaml.cs        # Estilos globales y carga de tema
    ├── MainWindow.xaml / .cs         # Ventana principal en 2 columnas
    ├── CreateProjectWindow.xaml / .cs# Diálogo para crear nuevos sitios
    ├── Kerno.csproj                  # Proyecto WPF (.NET 10.0, win-x64)
    ├── Assets/                       # Icono de aplicación (kerno.ico / kerno.png)
    ├── Properties/PublishProfiles/   # Perfil Portable-win-x64.pubxml
    └── Services/
        ├── ProcessManager.cs         # Ciclo de vida de procesos y verificación de puertos
        ├── NginxConfigService.cs     # Generación de nginx.conf, Virtual Hosts y reload
        ├── HostsFileService.cs       # Sincronización segura del archivo hosts de Windows
        ├── SslCertificateService.cs  # Certificados locales opcionales con mkcert
        ├── DatabaseService.cs        # Detección e inicialización de MariaDB / MySQL
        ├── ProjectScaffoldService.cs # Creación rápida de sitios PHP y Laravel
        ├── QuickActionsService.cs    # Navegador, Explorador, Terminal y Logs
        ├── TrayIconService.cs        # Icono y menú en la bandeja del sistema
        └── ThemeService.cs           # Cambio y persistencia de tema Claro / Oscuro
```

## Estructura portátil esperada en ejecución

En la carpeta junto a `Kerno.exe` (por ejemplo `Kerno/bin/Debug/net10.0-windows/` en desarrollo o `dist/Kerno/` en Release):

```text
├── Kerno.exe
├── www/                  # Carpeta raíz web (cada subcarpeta genera <nombre>.test)
└── bin/
    ├── nginx/            # nginx.exe, conf/, logs/
    ├── php/              # php-cgi.exe, php.exe, php.ini
    ├── mariadb/          # (Opcional) bin/mariadbd.exe o mysqld.exe
    ├── mysql/            # (Opcional) bin/mysqld.exe
    ├── composer/         # (Opcional) composer.bat o composer.phar
    └── mkcert/           # (Opcional) mkcert.exe para HTTPS local
```

## Ejecución en desarrollo

- **Visual Studio 2026 / Antigravity IDE:** Abrir la solución o carpeta y presionar **F5**.
- **CLI (.NET 10 SDK):**
  ```powershell
  dotnet run --project Kerno/Kerno.csproj
  ```

## Empaquetado portátil (Release)

Para generar una carpeta autocontenida (`win-x64`) lista para copiar a otro equipo Windows sin Visual Studio:

```powershell
powershell -ExecutionPolicy Bypass -File .\publish-portable.ps1
```

Esto publicará la aplicación en `dist\Kerno\` copiando `bin/` y `www/`.
