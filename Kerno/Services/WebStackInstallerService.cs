using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Kerno.Services
{
    public partial class WebStackInstallerService
    {
        private const string NginxDownloadPageUrl = "https://nginx.org/en/download.html";
        private const string PhpReleasesJsonUrl = "https://windows.php.net/downloads/releases/releases.json";
        private const string PhpReleasesBaseUrl = "https://windows.php.net/downloads/releases/";
        private const string ComposerStablePharUrl = "https://getcomposer.org/composer-stable.phar";

        private readonly string _baseDirectory;

        public WebStackInstallerService(string? baseDirectory = null)
        {
            _baseDirectory = baseDirectory ?? AppContext.BaseDirectory;
        }

        public string NginxDirectory => Path.Combine(_baseDirectory, "bin", "nginx");
        public string PhpDirectory => Path.Combine(_baseDirectory, "bin", "php");
        public string PhpIniPath => Path.Combine(PhpDirectory, "php.ini");
        public string ComposerDirectory => Path.Combine(_baseDirectory, "bin", "composer");

        public bool IsNginxInstalled => File.Exists(Path.Combine(NginxDirectory, "nginx.exe"));
        public bool IsPhpInstalled => File.Exists(Path.Combine(PhpDirectory, "php-cgi.exe"));
        public bool IsComposerInstalled =>
            File.Exists(Path.Combine(ComposerDirectory, "composer.phar")) ||
            File.Exists(Path.Combine(ComposerDirectory, "composer.bat"));

        [GeneratedRegex(@"/download/nginx-(\d+\.\d+\.\d+)\.zip")]
        private static partial Regex NginxZipRegex();

        public async Task<(bool Ok, string Message)> InstallNginxAsync(
            IProgress<string>? progress = null,
            CancellationToken cancellationToken = default)
        {
            string tempZip = Path.Combine(Path.GetTempPath(), $"kerno-nginx-{Guid.NewGuid():N}.zip");
            try
            {
                progress?.Report("Consultando última versión de Nginx...");
                string html = await PackageDownloadHelper.GetStringAsync(NginxDownloadPageUrl, cancellationToken);
                var matches = NginxZipRegex().Matches(html);
                if (matches.Count == 0)
                {
                    return (false, "No se pudo encontrar el enlace de descarga de Nginx para Windows.");
                }

                // El primer enlace corresponde a Mainline y el siguiente a Stable; usamos el segundo si existe (o el primero).
                var match = matches.Count > 1 ? matches[1] : matches[0];
                string version = match.Groups[1].Value;
                string downloadUrl = $"https://nginx.org{match.Value}";

                progress?.Report($"Descargando Nginx {version}...");
                await PackageDownloadHelper.DownloadFileAsync(downloadUrl, tempZip, $"Nginx {version}", progress, cancellationToken);

                progress?.Report($"Extrayendo Nginx {version}...");
                await PackageDownloadHelper.ExtractZipToDirectoryAsync(tempZip, NginxDirectory, cancellationToken);

                return (true, $"Nginx {version} instalado correctamente.");
            }
            catch (Exception ex)
            {
                return (false, $"Error al instalar Nginx: {ex.Message}");
            }
            finally
            {
                PackageDownloadHelper.TryDeleteFile(tempZip);
            }
        }

        public async Task<(bool Ok, string Message)> InstallPhpAsync(
            IProgress<string>? progress = null,
            CancellationToken cancellationToken = default)
        {
            string tempZip = Path.Combine(Path.GetTempPath(), $"kerno-php-{Guid.NewGuid():N}.zip");
            try
            {
                progress?.Report("Consultando última versión de PHP...");
                var phpRelease = await ResolveLatestPhpNtsX64Async(cancellationToken);
                if (phpRelease == null)
                {
                    return (false, "No se pudo encontrar el paquete ZIP NTS x64 de PHP para Windows.");
                }

                var (version, downloadUrl) = phpRelease.Value;

                progress?.Report($"Descargando PHP {version}...");
                await PackageDownloadHelper.DownloadFileAsync(downloadUrl, tempZip, $"PHP {version}", progress, cancellationToken);

                progress?.Report($"Extrayendo PHP {version}...");
                await PackageDownloadHelper.ExtractZipToDirectoryAsync(tempZip, PhpDirectory, cancellationToken);

                EnsurePhpIni();
                return (true, $"PHP {version} instalado correctamente.");
            }
            catch (Exception ex)
            {
                return (false, $"Error al instalar PHP: {ex.Message}");
            }
            finally
            {
                PackageDownloadHelper.TryDeleteFile(tempZip);
            }
        }

        public async Task<(bool Ok, string Message)> InstallComposerAsync(
            IProgress<string>? progress = null,
            CancellationToken cancellationToken = default)
        {
            Directory.CreateDirectory(ComposerDirectory);
            string tempPhar = Path.Combine(Path.GetTempPath(), $"kerno-composer-{Guid.NewGuid():N}.phar");
            string pharPath = Path.Combine(ComposerDirectory, "composer.phar");
            string batPath = Path.Combine(ComposerDirectory, "composer.bat");

            try
            {
                progress?.Report("Descargando Composer...");
                await PackageDownloadHelper.DownloadFileAsync(ComposerStablePharUrl, tempPhar, "Composer", progress, cancellationToken);

                if (new FileInfo(tempPhar).Length < 100_000)
                {
                    return (false, "El archivo descargado de Composer no es válido.");
                }

                File.Move(tempPhar, pharPath, overwrite: true);

                const string batContent = "@echo off\r\n\"%~dp0..\\php\\php.exe\" \"%~dp0composer.phar\" %*\r\n";
                await File.WriteAllTextAsync(batPath, batContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), cancellationToken);

                return (true, "Composer instalado correctamente en bin/composer/.");
            }
            catch (Exception ex)
            {
                return (false, $"Error al instalar Composer: {ex.Message}");
            }
            finally
            {
                PackageDownloadHelper.TryDeleteFile(tempPhar);
            }
        }

        private static async Task<(string Version, string DownloadUrl)?> ResolveLatestPhpNtsX64Async(CancellationToken cancellationToken)
        {
            using var doc = await PackageDownloadHelper.GetJsonAsync(PhpReleasesJsonUrl, cancellationToken);

            string? bestVersion = null;
            string? bestPath = null;
            Version? bestParsed = null;

            foreach (var seriesProp in doc.RootElement.EnumerateObject())
            {
                if (!seriesProp.Value.TryGetProperty("version", out var versionProp))
                {
                    continue;
                }

                string versionStr = versionProp.GetString() ?? string.Empty;
                if (!Version.TryParse(versionStr, out var parsedVersion))
                {
                    continue;
                }

                foreach (var buildProp in seriesProp.Value.EnumerateObject())
                {
                    if (!buildProp.Name.StartsWith("nts-", StringComparison.OrdinalIgnoreCase) ||
                        !buildProp.Name.EndsWith("-x64", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (buildProp.Value.TryGetProperty("zip", out var zipProp) &&
                        zipProp.TryGetProperty("path", out var pathProp))
                    {
                        string? zipPath = pathProp.GetString();
                        if (!string.IsNullOrWhiteSpace(zipPath) && (bestParsed == null || parsedVersion > bestParsed))
                        {
                            bestParsed = parsedVersion;
                            bestVersion = versionStr;
                            bestPath = zipPath;
                        }
                    }
                }
            }

            if (bestVersion == null || bestPath == null)
            {
                return null;
            }

            return (bestVersion, $"{PhpReleasesBaseUrl}{bestPath.TrimStart('/')}");
        }

        private void EnsurePhpIni()
        {
            string iniPath = Path.Combine(PhpDirectory, "php.ini");
            if (File.Exists(iniPath))
            {
                return;
            }

            string devIni = Path.Combine(PhpDirectory, "php.ini-development");
            if (!File.Exists(devIni))
            {
                return;
            }

            string content = File.ReadAllText(devIni, Encoding.UTF8);
            content = content.Replace(";extension_dir = \"ext\"", "extension_dir = \"ext\"");

            foreach (string ext in new[] { "curl", "fileinfo", "mbstring", "mysqli", "openssl", "pdo_mysql", "pdo_sqlite", "zip" })
            {
                content = content.Replace($";extension={ext}", $"extension={ext}");
            }

            File.WriteAllText(iniPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
    }
}
