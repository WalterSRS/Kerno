using System.Diagnostics;
using System.IO;

namespace Kerno.Services
{
    public static class DatabaseService
    {
        public const int DefaultPort = 3306;

        private sealed record DatabaseInstallation(string Name, string ExecutablePath, string BinDirectory, string RootDirectory);

        /// <summary>
        /// Detecta si existe una instalación portátil de MariaDB o MySQL en bin/mariadb o bin/mysql
        /// y devuelve un ProcessManager configurado en el puerto 3306, o null si no se encuentra.
        /// </summary>
        public static ProcessManager? CreateIfInstalled(string? baseDirectory = null)
        {
            var installation = FindInstallation(baseDirectory);
            if (installation == null)
            {
                return null;
            }

            return new ProcessManager(
                installation.Name,
                installation.ExecutablePath,
                installation.BinDirectory,
                port: DefaultPort
            );
        }

        /// <summary>
        /// Verifica si existe la carpeta data/ con contenido; si está vacía o no existe,
        /// inicializa MariaDB (mariadb-install-db / mysql_install_db) o MySQL (--initialize-insecure).
        /// </summary>
        public static (bool Ok, string Message) EnsureInitialized(string? baseDirectory = null)
        {
            var installation = FindInstallation(baseDirectory);
            if (installation == null)
            {
                return (false, "No se encontró ninguna instalación de MariaDB o MySQL.");
            }

            string dataDir = Path.Combine(installation.RootDirectory, "data");
            if (Directory.Exists(dataDir) && Directory.EnumerateFileSystemEntries(dataDir).Any())
            {
                return (true, $"{installation.Name} ya está inicializado.");
            }

            Directory.CreateDirectory(dataDir);

            (string InstallerExe, string Arguments) = ResolveInitializer(installation, dataDir);

            try
            {
                using var process = Process.Start(new ProcessStartInfo
                {
                    FileName = InstallerExe,
                    WorkingDirectory = installation.BinDirectory,
                    Arguments = Arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true
                });

                if (process == null)
                {
                    return (false, $"No se pudo iniciar la inicialización de {installation.Name}.");
                }

                string errorOutput = process.StandardError.ReadToEnd();
                if (!process.WaitForExit(30000))
                {
                    return (false, $"La inicialización de {installation.Name} excedió el tiempo de espera.");
                }

                if (process.ExitCode == 0 && Directory.EnumerateFileSystemEntries(dataDir).Any())
                {
                    return (true, $"{installation.Name} inicializado correctamente.");
                }

                string detail = string.IsNullOrWhiteSpace(errorOutput)
                    ? $"Código de salida: {process.ExitCode}"
                    : errorOutput.Trim();
                return (false, $"Error al inicializar {installation.Name}:\n{detail}");
            }
            catch (Exception ex)
            {
                return (false, $"Error al inicializar {installation.Name}: {ex.Message}");
            }
        }

        private static (string InstallerExe, string Arguments) ResolveInitializer(DatabaseInstallation installation, string dataDir)
        {
            if (installation.Name == "MariaDB")
            {
                string mariaInstall = Path.Combine(installation.BinDirectory, "mariadb-install-db.exe");
                if (File.Exists(mariaInstall))
                {
                    return (mariaInstall, $"--datadir=\"{dataDir}\"");
                }

                string mysqlInstall = Path.Combine(installation.BinDirectory, "mysql_install_db.exe");
                if (File.Exists(mysqlInstall))
                {
                    return (mysqlInstall, $"--datadir=\"{dataDir}\"");
                }
            }

            return (installation.ExecutablePath, $"--initialize-insecure --datadir=\"{dataDir}\"");
        }

        private static DatabaseInstallation? FindInstallation(string? baseDirectory)
        {
            string baseDir = baseDirectory ?? AppContext.BaseDirectory;

            var candidates = new (string Name, string RelativeExePath, string RelativeRootPath)[]
            {
                ("MariaDB", Path.Combine("bin", "mariadb", "bin", "mariadbd.exe"), Path.Combine("bin", "mariadb")),
                ("MariaDB", Path.Combine("bin", "mariadb", "bin", "mysqld.exe"), Path.Combine("bin", "mariadb")),
                ("MariaDB", Path.Combine("bin", "mariadb", "mariadbd.exe"), Path.Combine("bin", "mariadb")),
                ("MariaDB", Path.Combine("bin", "mariadb", "mysqld.exe"), Path.Combine("bin", "mariadb")),
                ("MySQL", Path.Combine("bin", "mysql", "bin", "mysqld.exe"), Path.Combine("bin", "mysql")),
                ("MySQL", Path.Combine("bin", "mysql", "mysqld.exe"), Path.Combine("bin", "mysql"))
            };

            foreach (var (name, relativeExe, relativeRoot) in candidates)
            {
                string fullExePath = Path.Combine(baseDir, relativeExe);
                if (File.Exists(fullExePath))
                {
                    string binDir = Path.GetDirectoryName(fullExePath)!;
                    string rootDir = Path.Combine(baseDir, relativeRoot);
                    return new DatabaseInstallation(name, fullExePath, binDir, rootDir);
                }
            }

            return null;
        }
    }
}
