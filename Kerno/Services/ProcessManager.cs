using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;

namespace Kerno.Services
{
    public class ProcessManager
    {
        private Process? _process;

        public string Name { get; }
        public string ExecutablePath { get; }
        public string WorkingDirectory { get; }
        public string Arguments { get; }
        public int? Port { get; }

        public bool IsRunning => _process != null && !_process.HasExited;

        public ProcessManager(
            string name,
            string executablePath,
            string workingDirectory,
            string arguments = "",
            int? port = null)
        {
            Name = name;
            ExecutablePath = executablePath;
            WorkingDirectory = workingDirectory;
            Arguments = arguments;
            Port = port;
        }

        public (bool Ok, string Message) Start()
        {
            if (IsRunning)
                return (true, $"{Name} ya está en ejecución.");

            if (!File.Exists(ExecutablePath))
                return (false, $"No se encontró {Name} en:\n{ExecutablePath}");

            if (Port.HasValue && IsPortInUse(Port.Value))
                return (false, $"El puerto {Port.Value} ya está ocupado por otro programa.");

            try
            {
                _process = Process.Start(new ProcessStartInfo
                {
                    FileName = ExecutablePath,
                    WorkingDirectory = WorkingDirectory,
                    Arguments = Arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true
                });

                return (true, $"{Name} iniciado.");
            }
            catch (Exception ex)
            {
                return (false, $"Error al iniciar {Name}: {ex.Message}");
            }
        }

        public void Stop()
        {
            if (_process != null && !_process.HasExited)
            {
                try
                {
                    _process.Kill(entireProcessTree: true);
                    _process.WaitForExit(3000);
                }
                catch { }
                finally
                {
                    _process.Dispose();
                    _process = null;
                }
            }
        }

        public static bool IsPortInUse(int port)
        {
            var properties = IPGlobalProperties.GetIPGlobalProperties();
            return properties.GetActiveTcpListeners().Any(p => p.Port == port);
        }
    }
}