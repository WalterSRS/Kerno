using System.Windows;
using Kerno.Services;

namespace Kerno
{
    public partial class App : System.Windows.Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            ThemeService.LoadAndApply(AppContext.BaseDirectory);
        }
    }
}
