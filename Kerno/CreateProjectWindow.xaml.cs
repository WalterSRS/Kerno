using System.Windows;
using System.Windows.Controls;
using Kerno.Services;

namespace Kerno
{
    public partial class CreateProjectWindow : Window
    {
        private readonly string _scheme;

        public string ProjectName => TxtProjectName.Text;
        public ProjectTemplate SelectedTemplate => RbLaravel.IsChecked == true ? ProjectTemplate.Laravel : ProjectTemplate.PhpBasic;

        public CreateProjectWindow(string scheme, bool composerAvailable)
        {
            InitializeComponent();
            _scheme = scheme;

            if (!composerAvailable)
            {
                RbLaravel.IsEnabled = false;
                RbLaravel.Content = "Laravel (requiere Composer en bin/composer o PATH)";
            }

            UpdatePreview();
            Loaded += (_, _) => TxtProjectName.Focus();
        }

        private void TxtProjectName_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdatePreview();
        }

        private void UpdatePreview()
        {
            string slug = ProjectScaffoldService.SanitizeProjectSlug(TxtProjectName.Text);
            TxtDomainPreview.Text = string.IsNullOrEmpty(slug)
                ? $"URL: {_scheme}://<nombre>.test"
                : $"URL: {_scheme}://{slug}.test";
        }

        private void BtnCreate_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(ProjectScaffoldService.SanitizeProjectSlug(TxtProjectName.Text)))
            {
                System.Windows.MessageBox.Show(
                    "Ingresa un nombre de proyecto válido.",
                    "Kerno",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning
                );
                return;
            }

            DialogResult = true;
        }
    }
}
