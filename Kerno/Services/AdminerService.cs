using System.IO;
using System.Text;

namespace Kerno.Services
{
    public class AdminerService
    {
        private const string AdminerDownloadUrl = "https://www.adminer.org/latest.php";

        private readonly string _baseDirectory;

        public AdminerService(string? baseDirectory = null)
        {
            _baseDirectory = baseDirectory ?? AppContext.BaseDirectory;
        }

        public string WebRootPath => Path.Combine(_baseDirectory, "www");
        public string AdminerPath => Path.Combine(WebRootPath, "adminer.php");
        public string AdminerPluginsPath => Path.Combine(WebRootPath, "adminer-plugins.php");
        public bool IsInstalled => File.Exists(AdminerPath) && new FileInfo(AdminerPath).Length > 10_000;

        public async Task<(bool Ok, string Message)> EnsureInstalledAsync(
            IProgress<string>? progress = null,
            CancellationToken cancellationToken = default)
        {
            if (IsInstalled)
            {
                await EnsurePasswordlessLoginPluginAsync(cancellationToken);
                return (true, "Adminer listo.");
            }

            Directory.CreateDirectory(WebRootPath);
            string tempFile = Path.Combine(Path.GetTempPath(), $"kerno-adminer-{Guid.NewGuid():N}.php");

            try
            {
                progress?.Report("Descargando Adminer...");
                await PackageDownloadHelper.DownloadFileAsync(AdminerDownloadUrl, tempFile, "Adminer", progress, cancellationToken);

                string header = await ReadHeaderAsync(tempFile, cancellationToken);
                if (!header.StartsWith("<?php", StringComparison.OrdinalIgnoreCase))
                {
                    return (false, "El archivo descargado no parece un script válido de Adminer.");
                }

                File.Move(tempFile, AdminerPath, overwrite: true);
                await EnsurePasswordlessLoginPluginAsync(cancellationToken);
                return (true, "Adminer instalado correctamente.");
            }
            catch (Exception ex)
            {
                return (false, $"Error al descargar Adminer: {ex.Message}");
            }
            finally
            {
                PackageDownloadHelper.TryDeleteFile(tempFile);
            }
        }

        private async Task EnsurePasswordlessLoginPluginAsync(CancellationToken cancellationToken)
        {
            if (File.Exists(AdminerPluginsPath))
            {
                return;
            }

            const string pluginContent = """
                <?php
                return array(
                    new class {
                        public function login($login, $password) {
                            return true;
                        }
                    }
                );
                """;

            await File.WriteAllTextAsync(AdminerPluginsPath, pluginContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), cancellationToken);
        }

        private static async Task<string> ReadHeaderAsync(string path, CancellationToken cancellationToken)
        {
            byte[] buffer = new byte[16];
            await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            int read = await fs.ReadAsync(buffer, cancellationToken);
            return Encoding.ASCII.GetString(buffer, 0, read).TrimStart();
        }
    }
}
