using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Kerno.Services
{
    public enum ProjectTemplate
    {
        PhpBasic,
        Laravel
    }

    public partial class ProjectScaffoldService
    {
        private readonly string _baseDirectory;

        public ProjectScaffoldService(string? baseDirectory = null)
        {
            _baseDirectory = baseDirectory ?? AppContext.BaseDirectory;
        }

        public string WebRootPath => Path.Combine(_baseDirectory, "www");
        public bool IsComposerAvailable => FindComposerCommand() != null;

        [GeneratedRegex("[^a-z0-9-]")]
        private static partial Regex InvalidSlugCharsRegex();

        [GeneratedRegex("-{2,}")]
        private static partial Regex MultipleDashesRegex();

        public static string SanitizeProjectSlug(string projectName)
        {
            string lowered = projectName.Trim().ToLowerInvariant().Replace('_', '-').Replace(' ', '-');
            string cleaned = InvalidSlugCharsRegex().Replace(lowered, "");
            return MultipleDashesRegex().Replace(cleaned, "-").Trim('-');
        }

        public async Task<(bool Ok, string? Domain, string Message)> CreateProjectAsync(string projectName, ProjectTemplate template)
        {
            string slug = SanitizeProjectSlug(projectName);
            if (string.IsNullOrEmpty(slug))
            {
                return (false, null, "Ingresa un nombre de proyecto válido (letras, números o guiones).");
            }

            Directory.CreateDirectory(WebRootPath);

            string projectDir = Path.Combine(WebRootPath, slug);
            if (Directory.Exists(projectDir))
            {
                return (false, null, $"Ya existe una carpeta llamada \"{slug}\" en www/.");
            }

            string domain = $"{slug}.test";

            if (template == ProjectTemplate.Laravel)
            {
                return await CreateLaravelProjectAsync(slug, domain);
            }

            Directory.CreateDirectory(projectDir);
            string indexPath = Path.Combine(projectDir, "index.php");
            string indexContent = $$"""
                <!DOCTYPE html>
                <html lang="es">
                <head>
                    <meta charset="UTF-8">
                    <title>{{slug}} · Kerno</title>
                    <style>
                        body { font-family: system-ui, sans-serif; margin: 3rem; color: #0f172a; background: #f8fafc; }
                        .card { background: #fff; border: 1px solid #e2e8f0; border-radius: 8px; padding: 1.5rem; max-width: 520px; }
                        code { background: #f1f5f9; padding: 0.15rem 0.35rem; border-radius: 4px; }
                    </style>
                </head>
                <body>
                    <div class="card">
                        <h1>{{slug}}</h1>
                        <p>Sitio creado con <strong>Kerno</strong> en <code>{{domain}}</code>.</p>
                        <p>PHP <?= phpversion() ?></p>
                    </div>
                </body>
                </html>
                """;

            await File.WriteAllTextAsync(indexPath, indexContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return (true, domain, $"Proyecto \"{slug}\" creado.");
        }

        private async Task<(bool Ok, string? Domain, string Message)> CreateLaravelProjectAsync(string slug, string domain)
        {
            var composer = FindComposerCommand();
            if (composer == null)
            {
                return (false, null, "No se encontró Composer en bin/composer/ ni en el PATH del sistema.");
            }

            var (fileName, baseArgs) = composer.Value;
            string arguments = $"{baseArgs} create-project laravel/laravel \"{slug}\"";

            var startInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                WorkingDirectory = WebRootPath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            string phpDir = Path.Combine(_baseDirectory, "bin", "php");
            if (Directory.Exists(phpDir))
            {
                string currentPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
                startInfo.Environment["PATH"] = phpDir + Path.PathSeparator + currentPath;
            }

            try
            {
                using var process = Process.Start(startInfo);
                if (process == null)
                {
                    return (false, null, "No se pudo iniciar Composer.");
                }

                string stdErr = await process.StandardError.ReadToEndAsync();
                await process.WaitForExitAsync();

                if (process.ExitCode != 0)
                {
                    string detail = string.IsNullOrWhiteSpace(stdErr) ? $"Código de salida: {process.ExitCode}" : stdErr.Trim();
                    return (false, null, $"Error al crear el proyecto Laravel:\n{detail}");
                }

                return (true, domain, $"Proyecto Laravel \"{slug}\" creado.");
            }
            catch (Exception ex)
            {
                return (false, null, $"Error al ejecutar Composer: {ex.Message}");
            }
        }

        private (string FileName, string BaseArgs)? FindComposerCommand()
        {
            string composerDir = Path.Combine(_baseDirectory, "bin", "composer");
            string composerBat = Path.Combine(composerDir, "composer.bat");
            if (File.Exists(composerBat))
            {
                return (composerBat, string.Empty);
            }

            string composerPhar = Path.Combine(composerDir, "composer.phar");
            string phpExe = Path.Combine(_baseDirectory, "bin", "php", "php.exe");
            if (File.Exists(composerPhar) && File.Exists(phpExe))
            {
                return (phpExe, $"\"{composerPhar}\"");
            }

            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            foreach (string dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    string bat = Path.Combine(dir.Trim(), "composer.bat");
                    if (File.Exists(bat))
                    {
                        return (bat, string.Empty);
                    }
                }
                catch { }
            }

            return null;
        }
    }
}
