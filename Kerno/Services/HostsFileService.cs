using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace Kerno.Services
{
    public class HostsFileService
    {
        private const string BeginMarker = "# >>> Kerno Virtual Hosts >>>";
        private const string EndMarker = "# <<< Kerno Virtual Hosts <<<";

        private static readonly string HostsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "drivers",
            "etc",
            "hosts"
        );

        /// <summary>
        /// Sincroniza el bloque de Virtual Hosts de Kerno en el archivo hosts de Windows.
        /// Solo modifica hosts si existen cambios respecto a los dominios actuales.
        /// </summary>
        public (bool Ok, string Message) SyncVirtualHosts(IEnumerable<string> domains)
        {
            if (!File.Exists(HostsPath))
            {
                return (false, $"No se encontró el archivo hosts en:\n{HostsPath}");
            }

            var domainList = domains
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            string currentContent = File.ReadAllText(HostsPath, Encoding.UTF8);
            string updatedContent = BuildUpdatedHostsContent(currentContent, domainList);

            if (string.Equals(NormalizeLineEndings(currentContent), NormalizeLineEndings(updatedContent), StringComparison.Ordinal))
            {
                return (true, "Archivo hosts actualizado.");
            }

            try
            {
                File.WriteAllText(HostsPath, updatedContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                return (true, "Archivo hosts actualizado.");
            }
            catch (UnauthorizedAccessException)
            {
                return WriteWithElevation(updatedContent);
            }
            catch (Exception ex)
            {
                return (false, $"Error al actualizar hosts: {ex.Message}");
            }
        }

        private static (bool Ok, string Message) WriteWithElevation(string updatedContent)
        {
            string tempFile = Path.GetTempFileName();
            try
            {
                File.WriteAllText(tempFile, updatedContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

                var process = Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c copy /Y \"{tempFile}\" \"{HostsPath}\"",
                    Verb = "runas",
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                });

                process?.WaitForExit(10000);

                if (process != null && process.ExitCode == 0)
                {
                    return (true, "Archivo hosts actualizado con permisos de administrador.");
                }

                return (false, "No se pudo actualizar el archivo hosts.");
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                return (false, "Se canceló el permiso de administrador; los dominios .test no se registraron en hosts.");
            }
            catch (Exception ex)
            {
                return (false, $"Error al actualizar hosts: {ex.Message}");
            }
            finally
            {
                try
                {
                    if (File.Exists(tempFile))
                    {
                        File.Delete(tempFile);
                    }
                }
                catch { }
            }
        }

        private static string BuildUpdatedHostsContent(string currentContent, IReadOnlyList<string> domains)
        {
            var lines = NormalizeLineEndings(currentContent).Split('\n').ToList();
            var cleanedLines = new List<string>(lines.Count);

            bool insideKernoBlock = false;
            foreach (string line in lines)
            {
                string trimmed = line.Trim();
                if (trimmed == BeginMarker)
                {
                    insideKernoBlock = true;
                    continue;
                }

                if (trimmed == EndMarker)
                {
                    insideKernoBlock = false;
                    continue;
                }

                if (!insideKernoBlock)
                {
                    cleanedLines.Add(line);
                }
            }

            while (cleanedLines.Count > 0 && string.IsNullOrWhiteSpace(cleanedLines[^1]))
            {
                cleanedLines.RemoveAt(cleanedLines.Count - 1);
            }

            if (domains.Count > 0)
            {
                if (cleanedLines.Count > 0)
                {
                    cleanedLines.Add(string.Empty);
                }

                cleanedLines.Add(BeginMarker);
                foreach (string domain in domains)
                {
                    cleanedLines.Add($"127.0.0.1 {domain}");
                }
                cleanedLines.Add(EndMarker);
            }

            return string.Join(Environment.NewLine, cleanedLines) + Environment.NewLine;
        }

        private static string NormalizeLineEndings(string text)
        {
            return text.Replace("\r\n", "\n").Replace("\r", "\n");
        }
    }
}
