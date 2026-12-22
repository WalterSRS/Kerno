using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Kerno.Services
{
    public record VirtualHostEntry(string Domain, string RootPath);

    public partial class NginxConfigService
    {
        private readonly string _baseDirectory;

        public NginxConfigService(string? baseDirectory = null)
        {
            _baseDirectory = baseDirectory ?? AppContext.BaseDirectory;
        }

        public string ConfigPath => Path.Combine(_baseDirectory, "bin", "nginx", "conf", "nginx.conf");
        public string DocumentRootPath => Path.Combine(_baseDirectory, "www");
        public string NginxDirectory => Path.Combine(_baseDirectory, "bin", "nginx");
        public string NginxExecutablePath => Path.Combine(NginxDirectory, "nginx.exe");
        public string ErrorLogPath => Path.Combine(NginxDirectory, "logs", "error.log");

        [GeneratedRegex("[^a-z0-9-]")]
        private static partial Regex InvalidHostCharsRegex();

        [GeneratedRegex("-{2,}")]
        private static partial Regex MultipleDashesRegex();

        /// <summary>
        /// Escanea las subcarpetas de www/ y construye dominios *.test.
        /// Si la carpeta contiene un subdirectorio public/, lo usa como DocumentRoot (Laravel, etc.).
        /// </summary>
        public IReadOnlyList<VirtualHostEntry> GetVirtualHosts()
        {
            Directory.CreateDirectory(DocumentRootPath);

            var hosts = new List<VirtualHostEntry>();
            var seenDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string dir in Directory.GetDirectories(DocumentRootPath))
            {
                string folderName = Path.GetFileName(dir);
                if (string.IsNullOrWhiteSpace(folderName) || folderName.StartsWith('.'))
                {
                    continue;
                }

                string slug = SanitizeHostLabel(folderName);
                if (string.IsNullOrEmpty(slug))
                {
                    continue;
                }

                string domain = $"{slug}.test";
                if (!seenDomains.Add(domain))
                {
                    continue;
                }

                string publicDir = Path.Combine(dir, "public");
                string rootPath = Directory.Exists(publicDir) ? publicDir : dir;
                hosts.Add(new VirtualHostEntry(domain, rootPath));
            }

            return hosts;
        }

        /// <summary>
        /// Genera o actualiza nginx.conf usando rutas dinámicas basadas en AppContext.BaseDirectory
        /// con barras normales (/) para compatibilidad con php-cgi.exe, incluyendo los Virtual Hosts *.test
        /// y soporte SSL opcional si se proporcionan certificados.
        /// </summary>
        public IReadOnlyList<VirtualHostEntry> EnsureConfig(SslCertificatePaths? sslCerts = null)
        {
            Directory.CreateDirectory(DocumentRootPath);

            string? confDir = Path.GetDirectoryName(ConfigPath);
            if (!string.IsNullOrEmpty(confDir))
            {
                Directory.CreateDirectory(confDir);
            }

            var virtualHosts = GetVirtualHosts();
            var serverBlocks = new StringBuilder();
            serverBlocks.AppendLine(BuildServerBlock("localhost", DocumentRootPath, sslCerts));

            foreach (var vhost in virtualHosts)
            {
                serverBlocks.AppendLine();
                serverBlocks.AppendLine(BuildServerBlock(vhost.Domain, vhost.RootPath, sslCerts));
            }

            string configContent = $$"""
                worker_processes  1;

                events {
                    worker_connections  1024;
                }

                http {
                    include       mime.types;
                    default_type  application/octet-stream;

                    sendfile        on;
                    keepalive_timeout  65;

                {{serverBlocks.ToString().TrimEnd()}}
                }
                """;

            File.WriteAllText(ConfigPath, configContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return virtualHosts;
        }

        /// <summary>
        /// Recarga la configuración de Nginx en caliente ejecutando "nginx -s reload".
        /// </summary>
        public (bool Ok, string Message) ReloadNginx()
        {
            if (!File.Exists(NginxExecutablePath))
            {
                return (false, $"No se encontró nginx.exe en:\n{NginxExecutablePath}");
            }

            try
            {
                using var process = Process.Start(new ProcessStartInfo
                {
                    FileName = NginxExecutablePath,
                    WorkingDirectory = NginxDirectory,
                    Arguments = "-s reload",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true
                });

                if (process == null)
                {
                    return (false, "No se pudo iniciar la recarga de Nginx.");
                }

                string errorOutput = process.StandardError.ReadToEnd();
                process.WaitForExit(5000);

                if (process.ExitCode == 0)
                {
                    return (true, "Nginx recargado.");
                }

                string detail = string.IsNullOrWhiteSpace(errorOutput) ? $"Código de salida: {process.ExitCode}" : errorOutput.Trim();
                return (false, $"Error al recargar Nginx:\n{detail}");
            }
            catch (Exception ex)
            {
                return (false, $"Error al recargar Nginx: {ex.Message}");
            }
        }

        private static string BuildServerBlock(string serverName, string rootPath, SslCertificatePaths? sslCerts)
        {
            string normalizedRoot = NormalizeNginxPath(rootPath);

            string sslDirectives = string.Empty;
            if (sslCerts != null &&
                File.Exists(sslCerts.CertificatePath) &&
                File.Exists(sslCerts.PrivateKeyPath))
            {
                string certPath = NormalizeNginxPath(sslCerts.CertificatePath);
                string keyPath = NormalizeNginxPath(sslCerts.PrivateKeyPath);
                sslDirectives = $$"""

                        listen       443 ssl;
                        ssl_certificate      "{{certPath}}";
                        ssl_certificate_key  "{{keyPath}}";
                """;
            }

            return $$"""
                    server {
                        listen       80;{{sslDirectives}}
                        server_name  {{serverName}};

                        root   "{{normalizedRoot}}";
                        index  index.php index.html index.htm;

                        location / {
                            try_files $uri $uri/ /index.php?$query_string;
                        }

                        location ~ \.php$ {
                            fastcgi_pass   127.0.0.1:9000;
                            fastcgi_index  index.php;
                            fastcgi_param  SCRIPT_FILENAME  $document_root$fastcgi_script_name;
                            include        fastcgi_params;
                        }

                        error_page   500 502 503 504  /50x.html;
                        location = /50x.html {
                            root   html;
                        }
                    }
                """;
        }

        private static string NormalizeNginxPath(string path)
        {
            return path
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Replace('\\', '/');
        }

        private static string SanitizeHostLabel(string folderName)
        {
            string lowered = folderName.Trim().ToLowerInvariant().Replace('_', '-').Replace(' ', '-');
            string cleaned = InvalidHostCharsRegex().Replace(lowered, "");
            return MultipleDashesRegex().Replace(cleaned, "-").Trim('-');
        }
    }
}
