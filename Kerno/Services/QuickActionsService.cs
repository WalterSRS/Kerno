using System.Diagnostics;
using System.IO;

namespace Kerno.Services
{
    public class QuickActionsService
    {
        private readonly string _baseDirectory;

        public QuickActionsService(string? baseDirectory = null)
        {
            _baseDirectory = baseDirectory ?? AppContext.BaseDirectory;
        }

        public string WebRootPath => Path.Combine(_baseDirectory, "www");

        public void OpenBrowser(string url = "http://localhost")
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }

        public void OpenWebRoot()
        {
            Directory.CreateDirectory(WebRootPath);

            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{WebRootPath}\"",
                UseShellExecute = true
            });
        }

        public void OpenTerminal()
        {
            Directory.CreateDirectory(WebRootPath);

            var binPaths = new[]
            {
                Path.Combine(_baseDirectory, "bin", "php"),
                Path.Combine(_baseDirectory, "bin", "composer"),
                Path.Combine(_baseDirectory, "bin", "mariadb", "bin"),
                Path.Combine(_baseDirectory, "bin", "mysql", "bin"),
                Path.Combine(_baseDirectory, "bin", "nginx")
            }
            .Where(Directory.Exists)
            .ToList();

            var startInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoExit",
                WorkingDirectory = WebRootPath,
                UseShellExecute = false
            };

            if (binPaths.Count > 0)
            {
                string currentPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
                startInfo.Environment["PATH"] = string.Join(Path.PathSeparator, binPaths) + Path.PathSeparator + currentPath;
            }

            Process.Start(startInfo);
        }

        public (bool Ok, string Message) OpenNginxErrorLog(string errorLogPath)
        {
            if (!File.Exists(errorLogPath))
            {
                return (false, "Aún no existe el archivo error.log de Nginx (inicia Nginx primero).");
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = errorLogPath,
                UseShellExecute = true
            });

            return (true, "Log abierto.");
        }

        public (bool Ok, string Message) OpenPhpIni(string phpIniPath)
        {
            if (!File.Exists(phpIniPath))
            {
                return (false, "No se encontró php.ini en bin/php/ (instala PHP primero).");
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = phpIniPath,
                UseShellExecute = true
            });

            return (true, "php.ini abierto.");
        }
    }
}
