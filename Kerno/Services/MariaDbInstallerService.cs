using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;

namespace Kerno.Services
{
    public class MariaDbInstallerService
    {
        private const string MajorReleasesUrl = "https://downloads.mariadb.org/rest-api/mariadb/";

        private static readonly HttpClient HttpClient = CreateHttpClient();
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
            string tempExtractDir = Path.Combine(Path.GetTempPath(), $"kerno-mariadb-extract-{Guid.NewGuid():N}");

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
                await DownloadFileAsync(downloadUrl, tempZip, version, progress, cancellationToken);

                progress?.Report($"Extrayendo MariaDB {version}...");
                Directory.CreateDirectory(tempExtractDir);
                await Task.Run(() => ZipFile.ExtractToDirectory(tempZip, tempExtractDir, overwriteFiles: true), cancellationToken);

                string sourceRoot = ResolveExtractedRoot(tempExtractDir);
                Directory.CreateDirectory(Path.GetDirectoryName(TargetDirectory)!);

                if (Directory.Exists(TargetDirectory))
                {
                    Directory.Delete(TargetDirectory, recursive: true);
                }

                Directory.Move(sourceRoot, TargetDirectory);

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
                TryDeleteFile(tempZip);
                TryDeleteDirectory(tempExtractDir);
            }
        }

        private static async Task<(string Version, string DownloadUrl)?> ResolveLatestWindowsZipAsync(CancellationToken cancellationToken)
        {
            using var majorDoc = await GetJsonAsync(MajorReleasesUrl, cancellationToken);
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

            using var seriesDoc = await GetJsonAsync($"{MajorReleasesUrl}{stableSeries}/", cancellationToken);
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

        private static async Task<JsonDocument> GetJsonAsync(string url, CancellationToken cancellationToken)
        {
            using var stream = await HttpClient.GetStreamAsync(url, cancellationToken);
            return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        }

        private static async Task DownloadFileAsync(
            string url,
            string destinationPath,
            string version,
            IProgress<string>? progress,
            CancellationToken cancellationToken)
        {
            using var response = await HttpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();

            long? totalBytes = response.Content.Headers.ContentLength;
            await using var contentStream = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using var fileStream = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

            byte[] buffer = new byte[81920];
            long totalRead = 0;
            int lastReportedPercent = -1;
            int bytesRead;

            while ((bytesRead = await contentStream.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
                totalRead += bytesRead;

                if (totalBytes.HasValue && totalBytes.Value > 0)
                {
                    int percent = (int)(totalRead * 100 / totalBytes.Value);
                    if (percent != lastReportedPercent && (percent % 5 == 0 || percent == 100))
                    {
                        lastReportedPercent = percent;
                        progress?.Report($"Descargando MariaDB {version}... {percent}%");
                    }
                }
            }
        }

        private static string ResolveExtractedRoot(string extractDir)
        {
            string[] subDirs = Directory.GetDirectories(extractDir);
            string[] files = Directory.GetFiles(extractDir);
            return subDirs.Length == 1 && files.Length == 0 ? subDirs[0] : extractDir;
        }

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Kerno/0.1");
            return client;
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch { }
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, recursive: true);
                }
            }
            catch { }
        }
    }
}
