using System.Drawing;
using System.Windows.Forms;

namespace Kerno.Services
{
    public sealed class TrayIconService : IDisposable
    {
        private readonly NotifyIcon _notifyIcon;
        private readonly ToolStripMenuItem _toggleAllItem;
        private readonly ToolStripMenuItem _sitesMenuItem;
        private readonly Action<string> _onOpenSite;
        private bool _disposed;

        public TrayIconService(
            Action onShowWindow,
            Action onToggleAll,
            Action onOpenWeb,
            Action<string> onOpenSite,
            Action onOpenWww,
            Action onOpenTerminal,
            Action onExit)
        {
            _onOpenSite = onOpenSite;
            _toggleAllItem = new ToolStripMenuItem("Iniciar todo", null, (_, _) => onToggleAll());
            _sitesMenuItem = new ToolStripMenuItem("Sitios (.test)");

            var menu = new ContextMenuStrip();
            var showItem = new ToolStripMenuItem("Mostrar Kerno", null, (_, _) => onShowWindow())
            {
                Font = new Font(menu.Font, FontStyle.Bold)
            };

            menu.Items.Add(showItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(_toggleAllItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Web (localhost)", null, (_, _) => onOpenWeb()));
            menu.Items.Add(_sitesMenuItem);
            menu.Items.Add(new ToolStripMenuItem("Carpeta www", null, (_, _) => onOpenWww()));
            menu.Items.Add(new ToolStripMenuItem("Terminal", null, (_, _) => onOpenTerminal()));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Salir", null, (_, _) => onExit()));

            Icon appIcon = SystemIcons.Application;
            if (!string.IsNullOrEmpty(Environment.ProcessPath))
            {
                appIcon = Icon.ExtractAssociatedIcon(Environment.ProcessPath) ?? SystemIcons.Application;
            }

            _notifyIcon = new NotifyIcon
            {
                Icon = appIcon,
                Text = "Kerno",
                ContextMenuStrip = menu,
                Visible = true
            };

            _notifyIcon.DoubleClick += (_, _) => onShowWindow();
        }

        public void UpdateState(bool allRunning, IReadOnlyList<string> domains)
        {
            _toggleAllItem.Text = allRunning ? "Detener todo" : "Iniciar todo";
            _notifyIcon.Text = allRunning ? "Kerno (Activo)" : "Kerno (Detenido)";

            _sitesMenuItem.DropDownItems.Clear();
            if (domains.Count == 0)
            {
                var emptyItem = new ToolStripMenuItem("(ninguno detectado)") { Enabled = false };
                _sitesMenuItem.DropDownItems.Add(emptyItem);
                return;
            }

            foreach (string domain in domains)
            {
                string targetDomain = domain;
                _sitesMenuItem.DropDownItems.Add(new ToolStripMenuItem(targetDomain, null, (_, _) => _onOpenSite(targetDomain)));
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _notifyIcon.Visible = false;
            _notifyIcon.ContextMenuStrip?.Dispose();
            _notifyIcon.Dispose();
        }
    }
}
