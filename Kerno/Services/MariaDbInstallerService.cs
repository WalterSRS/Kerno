using System.IO;

namespace Kerno.Services
{
    public class MariaDbInstallerService
    {
        private const string MajorReleasesUrl = "https://downloads.mariadb.org/rest-api/mariadb/";

        private readonly string _baseDirectory;

        public MariaDbInstallerService(string? baseDirectory = null)
        {
            _baseDirectory = baseDirectory ?? AppContext.BaseDirectory;
        }

        public string TargetDirectory => Path.Combine(_baseDirectory, "bin", "mariadb");

        public async Task<(bool Ok, string Message)> InstallLatestStableAsync(
            IProgress<string>? progress = null,
            CancellationToken cancellationToken = default)
        {
            string tempZip = Path.Combine(Path.GetTempPath(), $"kerno-mariadb-{Guid.NewGuid():N}.zip");

            try
            {
                progress?.Report("Consultando última versión estable de MariaDB...");
                var releaseInfo = await ResolveLatestWindowsZipAsync(cancellationToken);
                if (releaseInfo == null)
                {
                    return (false, "No se pudo encontrar el paquete ZIP de MariaDB para Windows x64.");
                }

                var (version, downloadUrl) = releaseInfo.Value;

                progress?.Report($"Descargando MariaDB {version}...");
                await PackageDownloadHelper.DownloadFileAsync(downloadUrl, tempZip, $"MariaDB {version}", progress, cancellationToken);

                progress?.Report($"Extrayendo MariaDB {version}...");
                await PackageDownloadHelper.ExtractZipToDirectoryAsync(tempZip, TargetDirectory, cancellationToken);

                progress?.Report("Inicializando base de datos...");
                var (initOk, initMessage) = await Task.Run(() => DatabaseService.EnsureInitialized(_baseDirectory), cancellationToken);
                if (!initOk)
                {
                    return (false, initMessage);
                }

                return (true, $"MariaDB {version} instalado y listo en el puerto {DatabaseService.DefaultPort}.");
            }
            catch (OperationCanceledException)
            {
                return (false, "Instalación de MariaDB cancelada.");
            }
            catch (Exception ex)
            {
                return (false, $"Error al instalar MariaDB: {ex.Message}");
            }
            finally
            {
                PackageDownloadHelper.TryDeleteFile(tempZip);
            }
        }

        private static async Task<(string Version, string DownloadUrl)?> ResolveLatestWindowsZipAsync(CancellationToken cancellationToken)
        {
            using var majorDoc = await PackageDownloadHelper.GetJsonAsync(MajorReleasesUrl, cancellationToken);
            if (!majorDoc.RootElement.TryGetProperty("major_releases", out var majorReleases))
            {
                return null;
            }

            string? stableSeries = null;
            foreach (var item in majorReleases.EnumerateArray())
            {
                if (item.TryGetProperty("release_status", out var statusProp) &&
                    string.Equals(statusProp.GetString(), "Stable", StringComparison.OrdinalIgnoreCase) &&
                    item.TryGetProperty("release_id", out var idProp))
                {
                    stableSeries = idProp.GetString();
                    break;
                }
            }

            if (string.IsNullOrWhiteSpace(stableSeries))
            {
                return null;
            }

            using var seriesDoc = await PackageDownloadHelper.GetJsonAsync($"{MajorReleasesUrl}{stableSeries}/", cancellationToken);
            if (!seriesDoc.RootElement.TryGetProperty("releases", out var releases))
            {
                return null;
            }

            foreach (var releaseProp in releases.EnumerateObject())
            {
                string version = releaseProp.Name;
                if (!releaseProp.Value.TryGetProperty("files", out var files))
                {
                    continue;
                }

                foreach (var file in files.EnumerateArray())
                {
                    string os = file.TryGetProperty("os", out var osProp) ? osProp.GetString() ?? string.Empty : string.Empty;
                    string cpu = file.TryGetProperty("cpu", out var cpuProp) ? cpuProp.GetString() ?? string.Empty : string.Empty;
                    string pkgType = file.TryGetProperty("package_type", out var pkgProp) ? pkgProp.GetString() ?? string.Empty : string.Empty;
                    string fileName = file.TryGetProperty("file_name", out var nameProp) ? nameProp.GetString() ?? string.Empty : string.Empty;
                    string url = file.TryGetProperty("file_download_url", out var urlProp) ? urlProp.GetString() ?? string.Empty : string.Empty;

                    if (string.Equals(os, "windows", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(cpu, "x86_64", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(pkgType, "ZIP file", StringComparison.OrdinalIgnoreCase) &&
                        !fileName.Contains("debugsymbols", StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrWhiteSpace(url))
                    {
                        if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                        {
                            url = "https://" + url["http://".Length..];
                        }

                        return (version, url);
                    }
                }
            }

            return null;
        }
    }
}
