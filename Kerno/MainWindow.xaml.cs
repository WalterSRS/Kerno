using System.IO;
using System.Windows;
using System.Windows.Media;
using Kerno.Services;
using MessageBox = System.Windows.MessageBox;

namespace Kerno
{
    public partial class MainWindow : Window
    {
        private static readonly System.Windows.Media.Brush ActiveBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x22, 0xC5, 0x5E));
        private static readonly System.Windows.Media.Brush StoppedBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x9C, 0xA3, 0xAF));

        private readonly NginxConfigService _nginxConfig;
        private readonly SslCertificateService _sslService;
        private readonly HostsFileService _hostsFile;
        private readonly ProjectScaffoldService _projectScaffold;
        private readonly WebStackInstallerService _webStackInstaller;
        private readonly MariaDbInstallerService _mariaDbInstaller;
        private readonly AdminerService _adminerService;
        private readonly QuickActionsService _quickActions;
        private readonly TrayIconService _trayIcon;
        private readonly ProcessManager _nginx;
        private readonly ProcessManager _php;
        private ProcessManager? _database;
        private bool _isInstallingNginx;
        private bool _isInstallingPhp;
        private bool _isInstallingDatabase;

        public MainWindow()
        {
            InitializeComponent();

            string baseDir = AppContext.BaseDirectory;

            _nginxConfig = new NginxConfigService(baseDir);
            _sslService = new SslCertificateService(baseDir);
            _nginxConfig.EnsureConfig(_sslService.GetExistingCertificates());
            _hostsFile = new HostsFileService();
            _projectScaffold = new ProjectScaffoldService(baseDir);
            _webStackInstaller = new WebStackInstallerService(baseDir);
            _mariaDbInstaller = new MariaDbInstallerService(baseDir);
            _adminerService = new AdminerService(baseDir);
            _quickActions = new QuickActionsService(baseDir);

            string nginxDir = Path.Combine(baseDir, "bin", "nginx");
            _nginx = new ProcessManager("Nginx", Path.Combine(nginxDir, "nginx.exe"), nginxDir, port: 80);

            string phpDir = Path.Combine(baseDir, "bin", "php");
            _php = new ProcessManager(
                "PHP",
                Path.Combine(phpDir, "php-cgi.exe"),
                phpDir,
                arguments: "-b 127.0.0.1:9000",
                port: 9000
            );

            _database = DatabaseService.CreateIfInstalled(baseDir);

            _trayIcon = new TrayIconService(
                onShowWindow: RestoreFromTray,
                onToggleAll: ToggleAllFromTray,
                onOpenWeb: () => RunQuickAction(() => _quickActions.OpenBrowser($"{ActiveWebScheme}://localhost")),
                onOpenSite: domain => RunQuickAction(() => _quickActions.OpenBrowser($"{ActiveWebScheme}://{domain}")),
                onOpenWww: () => RunQuickAction(() => _quickActions.OpenWebRoot()),
                onOpenTerminal: () => RunQuickAction(() => _quickActions.OpenTerminal()),
                onExit: Close
            );

            StateChanged += (_, _) =>
            {
                if (WindowState == WindowState.Minimized)
                {
                    ShowInTaskbar = false;
                    Hide();
                }
            };

            Closing += (_, _) =>
            {
                StopAllServices();
                _trayIcon.Dispose();
            };

            UpdateUiState();
        }

        private bool AreAllAvailableServicesRunning =>
            _nginx.IsRunning &&
            _php.IsRunning &&
            (_database == null || _database.IsRunning);

        private async void BtnNginx_Click(object sender, RoutedEventArgs e)
        {
            if (!_webStackInstaller.IsNginxInstalled)
            {
                await InstallNginxAsync(showSuccessMessage: true);
                return;
            }

            ToggleService(_nginx, beforeStart: PrepareNginxAndHosts);
        }

        private async void BtnPhp_Click(object sender, RoutedEventArgs e)
        {
            if (!_webStackInstaller.IsPhpInstalled)
            {
                await InstallPhpAsync(showSuccessMessage: true);
                return;
            }

            ToggleService(_php);
        }

        private async void BtnDatabase_Click(object sender, RoutedEventArgs e)
        {
            if (_database == null)
            {
                await InstallMariaDbAsync();
                return;
            }

            if (!_database.IsRunning)
            {
                var (initOk, initMessage) = DatabaseService.EnsureInitialized();
                if (!initOk)
                {
                    MessageBox.Show(initMessage, "Kerno", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }

            ToggleService(_database);
        }

        private async Task InstallMariaDbAsync()
        {
            if (_isInstallingDatabase)
            {
                return;
            }

            _isInstallingDatabase = true;
            BtnDatabase.IsEnabled = false;
            BtnDatabase.Content = "Instalando...";

            var progress = new Progress<string>(status => TxtDatabaseStatus.Text = status);

            try
            {
                var (ok, message) = await _mariaDbInstaller.InstallLatestStableAsync(progress);
                _database = DatabaseService.CreateIfInstalled();

                if (ok)
                {
                    MessageBox.Show(message, "Kerno", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show(message, "Kerno", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            finally
            {
                _isInstallingDatabase = false;
                UpdateUiState();
            }
        }

        private async void BtnMaster_Click(object sender, RoutedEventArgs e)
        {
            if (AreAllAvailableServicesRunning)
            {
                StopAllServices();
            }
            else
            {
                await StartAllServicesAsync();
            }

            UpdateUiState();
        }

        private void BtnTheme_Click(object sender, RoutedEventArgs e)
        {
            ThemeService.ToggleTheme(AppContext.BaseDirectory);
            UpdateUiState();
        }

        private string ActiveWebScheme => _sslService.HasCertificates ? "https" : "http";

        private void BtnOpenWeb_Click(object sender, RoutedEventArgs e)
        {
            RunQuickAction(() => _quickActions.OpenBrowser($"{ActiveWebScheme}://localhost"));
        }

        private void BtnOpenWww_Click(object sender, RoutedEventArgs e)
        {
            RunQuickAction(() => _quickActions.OpenWebRoot());
        }

        private void BtnOpenTerminal_Click(object sender, RoutedEventArgs e)
        {
            RunQuickAction(() => _quickActions.OpenTerminal());
        }

        private async void BtnNewSite_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new CreateProjectWindow(ActiveWebScheme, _projectScaffold.IsComposerAvailable)
            {
                Owner = this
            };

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            BtnNewSite.IsEnabled = false;
            try
            {
                var (ok, domain, message) = await _projectScaffold.CreateProjectAsync(dialog.ProjectName, dialog.SelectedTemplate);
                if (!ok || string.IsNullOrEmpty(domain))
                {
                    MessageBox.Show(message, "Kerno", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                PrepareNginxAndHosts();

                if (_nginx.IsRunning)
                {
                    var (reloadOk, reloadMessage) = _nginxConfig.ReloadNginx();
                    if (!reloadOk)
                    {
                        MessageBox.Show(reloadMessage, "Kerno", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                }

                UpdateUiState();
                RunQuickAction(() => _quickActions.OpenBrowser($"{ActiveWebScheme}://{domain}"));
            }
            finally
            {
                BtnNewSite.IsEnabled = true;
            }
        }

        private void BtnReloadSites_Click(object sender, RoutedEventArgs e)
        {
            PrepareNginxAndHosts();

            if (_nginx.IsRunning)
            {
                var (ok, message) = _nginxConfig.ReloadNginx();
                if (!ok)
                {
                    MessageBox.Show(message, "Kerno", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }

            UpdateUiState();
        }

        private void BtnOpenLogs_Click(object sender, RoutedEventArgs e)
        {
            RunQuickAction(() =>
            {
                var (ok, message) = _quickActions.OpenNginxErrorLog(_nginxConfig.ErrorLogPath);
                if (!ok)
                {
                    MessageBox.Show(message, "Kerno", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            });
        }

        private async void BtnOpenDbAdmin_Click(object sender, RoutedEventArgs e)
        {
            if (!_nginx.IsRunning || !_php.IsRunning)
            {
                MessageBox.Show(
                    "Inicia Nginx y PHP primero (con 'Iniciar todo') para abrir Adminer.",
                    "Kerno",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information
                );
                return;
            }

            BtnOpenDbAdmin.IsEnabled = false;
            BtnOpenDbAdmin.Content = "Abriendo...";
            try
            {
                var (ok, message) = await _adminerService.EnsureInstalledAsync();
                if (!ok)
                {
                    MessageBox.Show(message, "Kerno", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                RunQuickAction(() => _quickActions.OpenBrowser($"{ActiveWebScheme}://localhost/adminer.php?server=127.0.0.1&username=root"));
            }
            finally
            {
                BtnOpenDbAdmin.Content = "Administrar BD";
                BtnOpenDbAdmin.IsEnabled = true;
            }
        }

        private void BtnOpenPhpIni_Click(object sender, RoutedEventArgs e)
        {
            RunQuickAction(() =>
            {
                var (ok, message) = _quickActions.OpenPhpIni(_webStackInstaller.PhpIniPath);
                if (!ok)
                {
                    MessageBox.Show(message, "Kerno", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            });
        }

        private async void BtnComposer_Click(object sender, RoutedEventArgs e)
        {
            BtnComposer.IsEnabled = false;
            var progress = new Progress<string>(status => BtnComposer.Content = status);

            try
            {
                var (ok, message) = await _webStackInstaller.InstallComposerAsync(progress);
                MessageBox.Show(
                    message,
                    "Kerno",
                    MessageBoxButton.OK,
                    ok ? MessageBoxImage.Information : MessageBoxImage.Warning
                );
            }
            finally
            {
                UpdateUiState();
            }
        }

        private void LstVirtualHosts_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (LstVirtualHosts.SelectedItem is string domain && !string.IsNullOrWhiteSpace(domain))
            {
                RunQuickAction(() => _quickActions.OpenBrowser($"{ActiveWebScheme}://{domain}"));
            }
        }

        private static void RunQuickAction(Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"No se pudo ejecutar la acción: {ex.Message}", "Kerno", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ToggleService(ProcessManager service, Action? beforeStart = null)
        {
            if (!service.IsRunning)
            {
                beforeStart?.Invoke();
                var (ok, message) = service.Start();
                if (!ok)
                {
                    MessageBox.Show(message, "Kerno", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            else
            {
                service.Stop();
            }

            UpdateUiState();
        }

        private async Task<bool> InstallNginxAsync(bool showSuccessMessage)
        {
            if (_isInstallingNginx)
            {
                return false;
            }

            _isInstallingNginx = true;
            BtnNginx.IsEnabled = false;
            BtnNginx.Content = "Instalando...";

            var progress = new Progress<string>(status => TxtNginxStatus.Text = status);

            try
            {
                var (ok, message) = await _webStackInstaller.InstallNginxAsync(progress);
                if (ok)
                {
                    _nginxConfig.EnsureConfig(_sslService.GetExistingCertificates());
                    if (showSuccessMessage)
                    {
                        MessageBox.Show(message, "Kerno", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    return true;
                }

                MessageBox.Show(message, "Kerno", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            finally
            {
                _isInstallingNginx = false;
                UpdateUiState();
            }
        }

        private async Task<bool> InstallPhpAsync(bool showSuccessMessage)
        {
            if (_isInstallingPhp)
            {
                return false;
            }

            _isInstallingPhp = true;
            BtnPhp.IsEnabled = false;
            BtnPhp.Content = "Instalando...";

            var progress = new Progress<string>(status => TxtPhpStatus.Text = status);

            try
            {
                var (ok, message) = await _webStackInstaller.InstallPhpAsync(progress);
                if (ok)
                {
                    if (showSuccessMessage)
                    {
                        MessageBox.Show(message, "Kerno", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    return true;
                }

                MessageBox.Show(message, "Kerno", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            finally
            {
                _isInstallingPhp = false;
                UpdateUiState();
            }
        }

        private async Task StartAllServicesAsync()
        {
            BtnMaster.IsEnabled = false;
            try
            {
                if (!_webStackInstaller.IsNginxInstalled && !await InstallNginxAsync(showSuccessMessage: false))
                {
                    return;
                }

                if (!_webStackInstaller.IsPhpInstalled && !await InstallPhpAsync(showSuccessMessage: false))
                {
                    return;
                }

                PrepareNginxAndHosts();

                var services = new List<ProcessManager> { _nginx, _php };
                if (_database != null && !_database.IsRunning)
                {
                    var (initOk, initMessage) = DatabaseService.EnsureInitialized();
                    if (initOk)
                    {
                        services.Add(_database);
                    }
                    else
                    {
                        MessageBox.Show(initMessage, "Kerno", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                }

                foreach (var service in services)
                {
                    if (!service.IsRunning)
                    {
                        var (ok, message) = service.Start();
                        if (!ok)
                        {
                            MessageBox.Show(message, "Kerno", MessageBoxButton.OK, MessageBoxImage.Warning);
                        }
                    }
                }
            }
            finally
            {
                BtnMaster.IsEnabled = true;
            }
        }

        private void StopAllServices()
        {
            _nginx.Stop();
            _php.Stop();
            _database?.Stop();
        }

        private void UpdateUiState()
        {
            if (_webStackInstaller.IsNginxInstalled)
            {
                TxtNginxStatus.Text = "Puerto 80";
                StatusNginx.Fill = _nginx.IsRunning ? ActiveBrush : StoppedBrush;
                BtnNginx.Content = _nginx.IsRunning ? "Detener" : "Iniciar";
                BtnNginx.IsEnabled = true;
            }
            else
            {
                if (!_isInstallingNginx)
                {
                    TxtNginxStatus.Text = "No detectado (bin/nginx)";
                }
                StatusNginx.Fill = StoppedBrush;
                BtnNginx.Content = _isInstallingNginx ? "Instalando..." : "Instalar";
                BtnNginx.IsEnabled = !_isInstallingNginx;
            }

            if (_webStackInstaller.IsPhpInstalled)
            {
                TxtPhpStatus.Text = "Puerto 9000";
                StatusPhp.Fill = _php.IsRunning ? ActiveBrush : StoppedBrush;
                BtnPhp.Content = _php.IsRunning ? "Detener" : "Iniciar";
                BtnPhp.IsEnabled = true;
            }
            else
            {
                if (!_isInstallingPhp)
                {
                    TxtPhpStatus.Text = "No detectado (bin/php)";
                }
                StatusPhp.Fill = StoppedBrush;
                BtnPhp.Content = _isInstallingPhp ? "Instalando..." : "Instalar";
                BtnPhp.IsEnabled = !_isInstallingPhp;
            }

            if (_database != null)
            {
                TxtDatabaseName.Text = _database.Name;
                TxtDatabaseStatus.Text = $"Puerto {DatabaseService.DefaultPort}";
                StatusDatabase.Fill = _database.IsRunning ? ActiveBrush : StoppedBrush;
                BtnDatabase.Content = _database.IsRunning ? "Detener" : "Iniciar";
                BtnDatabase.IsEnabled = true;
            }
            else
            {
                TxtDatabaseName.Text = "MariaDB / MySQL";
                if (!_isInstallingDatabase)
                {
                    TxtDatabaseStatus.Text = "No detectado (bin/mariadb o bin/mysql)";
                }
                StatusDatabase.Fill = StoppedBrush;
                BtnDatabase.Content = _isInstallingDatabase ? "Instalando..." : "Instalar";
                BtnDatabase.IsEnabled = !_isInstallingDatabase;
            }

            bool allRunning = AreAllAvailableServicesRunning;
            var domains = _nginxConfig.GetVirtualHosts().Select(v => v.Domain).ToList();

            BtnMaster.Content = allRunning ? "Detener todo" : "Iniciar todo";
            BtnTheme.Content = ThemeService.CurrentTheme == AppTheme.Dark ? "Tema: Oscuro" : "Tema: Claro";
            BtnComposer.Content = _webStackInstaller.IsComposerInstalled ? "Actualizar Composer" : "Instalar Composer";
            BtnComposer.IsEnabled = true;
            _trayIcon.UpdateState(allRunning, domains);

            string sslTag = _sslService.HasCertificates ? " (HTTPS)" : string.Empty;
            TxtVirtualHostsHeader.Text = $"Virtual Hosts (.test){sslTag}";
            LstVirtualHosts.ItemsSource = domains;
            TxtNoVirtualHosts.Visibility = domains.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void PrepareNginxAndHosts()
        {
            var currentHosts = _nginxConfig.GetVirtualHosts();
            var domains = currentHosts.Select(v => v.Domain).ToList();

            var (sslOk, sslCerts, sslMessage) = _sslService.EnsureCertificates(domains);
            if (!sslOk)
            {
                MessageBox.Show(sslMessage, "Kerno", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            _nginxConfig.EnsureConfig(sslCerts);

            var (hostsOk, hostsMessage) = _hostsFile.SyncVirtualHosts(domains);
            if (!hostsOk)
            {
                MessageBox.Show(hostsMessage, "Kerno", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void RestoreFromTray()
        {
            ShowInTaskbar = true;
            Show();
            WindowState = WindowState.Normal;
            Activate();
        }

        private async void ToggleAllFromTray()
        {
            if (AreAllAvailableServicesRunning)
            {
                StopAllServices();
            }
            else
            {
                await StartAllServicesAsync();
            }

            UpdateUiState();
        }
    }
}
