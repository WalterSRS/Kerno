using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;

namespace Kerno.Services
{
    internal static class PackageDownloadHelper
    {
        public static readonly HttpClient HttpClient = CreateHttpClient();

        public static async Task<JsonDocument> GetJsonAsync(string url, CancellationToken cancellationToken)
        {
            using var stream = await HttpClient.GetStreamAsync(url, cancellationToken);
            return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        }

        public static async Task<string> GetStringAsync(string url, CancellationToken cancellationToken)
        {
            return await HttpClient.GetStringAsync(url, cancellationToken);
        }

        public static async Task DownloadFileAsync(
            string url,
            string destinationPath,
            string label,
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
                        progress?.Report($"Descargando {label}... {percent}%");
                    }
                }
            }
        }

        public static async Task ExtractZipToDirectoryAsync(string zipPath, string targetDirectory, CancellationToken cancellationToken)
        {
            string tempExtractDir = Path.Combine(Path.GetTempPath(), $"kerno-extract-{Guid.NewGuid():N}");
            try
            {
                Directory.CreateDirectory(tempExtractDir);
                await Task.Run(() => ZipFile.ExtractToDirectory(zipPath, tempExtractDir, overwriteFiles: true), cancellationToken);

                string sourceRoot = ResolveExtractedRoot(tempExtractDir);
                Directory.CreateDirectory(Path.GetDirectoryName(targetDirectory)!);

                if (Directory.Exists(targetDirectory))
                {
                    Directory.Delete(targetDirectory, recursive: true);
                }

                Directory.Move(sourceRoot, targetDirectory);
            }
            finally
            {
                TryDeleteDirectory(tempExtractDir);
            }
        }

        public static void TryDeleteFile(string path)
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

        private static string ResolveExtractedRoot(string extractDir)
        {
            string[] subDirs = Directory.GetDirectories(extractDir);
            string[] files = Directory.GetFiles(extractDir);
            return subDirs.Length == 1 && files.Length == 0 ? subDirs[0] : extractDir;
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

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Kerno/0.1");
            return client;
        }
    }
}
