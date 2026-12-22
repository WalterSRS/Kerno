using System.Diagnostics;
using System.IO;
using System.Text;

namespace Kerno.Services
{
    public record SslCertificatePaths(string CertificatePath, string PrivateKeyPath);

    public class SslCertificateService
    {
        private readonly string _baseDirectory;

        public SslCertificateService(string? baseDirectory = null)
        {
            _baseDirectory = baseDirectory ?? AppContext.BaseDirectory;
        }

        public string SslDirectory => Path.Combine(_baseDirectory, "bin", "nginx", "ssl");
        public string CertificatePath => Path.Combine(SslDirectory, "kerno.pem");
        public string PrivateKeyPath => Path.Combine(SslDirectory, "kerno-key.pem");
        private string DomainsManifestPath => Path.Combine(SslDirectory, "domains.txt");

        public bool IsAvailable => FindMkcertExecutable() != null;

        public bool HasCertificates =>
            File.Exists(CertificatePath) && File.Exists(PrivateKeyPath);

        public SslCertificatePaths? GetExistingCertificates() =>
            HasCertificates ? new SslCertificatePaths(CertificatePath, PrivateKeyPath) : null;

        /// <summary>
        /// Si mkcert.exe está disponible (en bin/mkcert/, bin/ o PATH), genera o actualiza
        /// el certificado local para localhost y los dominios *.test.
        /// Si mkcert no está instalado, devuelve Ok=true con Certs=null.
        /// </summary>
        public (bool Ok, SslCertificatePaths? Certs, string Message) EnsureCertificates(IEnumerable<string> virtualHostDomains)
        {
            string? mkcertExe = FindMkcertExecutable();
            if (mkcertExe == null)
            {
                return (true, null, "mkcert no detectado (HTTPS deshabilitado).");
            }

            var targetDomains = new List<string> { "localhost", "127.0.0.1", "::1" };
            targetDomains.AddRange(
                virtualHostDomains
                    .Where(d => !string.IsNullOrWhiteSpace(d))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
            );

            string manifestContent = string.Join(Environment.NewLine, targetDomains);
            if (HasCertificates &&
                File.Exists(DomainsManifestPath) &&
                string.Equals(File.ReadAllText(DomainsManifestPath, Encoding.UTF8).Trim(), manifestContent.Trim(), StringComparison.Ordinal))
            {
                return (true, new SslCertificatePaths(CertificatePath, PrivateKeyPath), "Certificados SSL actualizados.");
            }

            Directory.CreateDirectory(SslDirectory);

            var installResult = EnsureCaInstalled(mkcertExe);
            if (!installResult.Ok)
            {
                return (false, GetExistingCertificates(), installResult.Message);
            }

            string domainArgs = string.Join(" ", targetDomains.Select(d => $"\"{d}\""));
            string args = $"-cert-file \"{CertificatePath}\" -key-file \"{PrivateKeyPath}\" {domainArgs}";

            var (ok, _, error) = RunMkcert(mkcertExe, args, timeoutMs: 20000);
            if (!ok || !HasCertificates)
            {
                string detail = string.IsNullOrWhiteSpace(error) ? "Error desconocido al generar certificados." : error;
                return (false, GetExistingCertificates(), $"No se pudieron generar los certificados SSL con mkcert:\n{detail}");
            }

            File.WriteAllText(DomainsManifestPath, manifestContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return (true, new SslCertificatePaths(CertificatePath, PrivateKeyPath), "Certificados SSL generados.");
        }

        private static (bool Ok, string Message) EnsureCaInstalled(string mkcertExe)
        {
            var (caOk, caRootOutput, _) = RunMkcert(mkcertExe, "-CAROOT", timeoutMs: 5000);
            if (caOk && !string.IsNullOrWhiteSpace(caRootOutput))
            {
                string rootCa = Path.Combine(caRootOutput.Trim(), "rootCA.pem");
                if (File.Exists(rootCa))
                {
                    return (true, "CA local ya instalada.");
                }
            }

            var (installOk, _, error) = RunMkcert(mkcertExe, "-install", timeoutMs: 30000);
            if (!installOk)
            {
                return (false, $"No se pudo instalar la CA local de mkcert:\n{error}");
            }

            return (true, "CA local instalada.");
        }

        private static (bool Ok, string StdOut, string StdErr) RunMkcert(string mkcertExe, string arguments, int timeoutMs)
        {
            try
            {
                using var process = Process.Start(new ProcessStartInfo
                {
                    FileName = mkcertExe,
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                });

                if (process == null)
                {
                    return (false, string.Empty, "No se pudo iniciar mkcert.");
                }

                string stdout = process.StandardOutput.ReadToEnd();
                string stderr = process.StandardError.ReadToEnd();

                if (!process.WaitForExit(timeoutMs))
                {
                    return (false, stdout, "Tiempo de espera agotado al ejecutar mkcert.");
                }

                return (process.ExitCode == 0, stdout, stderr.Trim());
            }
            catch (Exception ex)
            {
                return (false, string.Empty, ex.Message);
            }
        }

        private string? FindMkcertExecutable()
        {
            var localCandidates = new[]
            {
                Path.Combine(_baseDirectory, "bin", "mkcert", "mkcert.exe"),
                Path.Combine(_baseDirectory, "bin", "mkcert.exe")
            };

            foreach (string candidate in localCandidates)
            {
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            foreach (string dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    string candidate = Path.Combine(dir.Trim(), "mkcert.exe");
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
                catch { }
            }

            return null;
        }
    }
}
