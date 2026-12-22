using System.IO;
using System.Windows;
using System.Windows.Media;
using Color = System.Windows.Media.Color;

namespace Kerno.Services
{
    public enum AppTheme
    {
        Light,
        Dark
    }

    public static class ThemeService
    {
        private const string ThemeFileName = "theme.cfg";

        public static AppTheme CurrentTheme { get; private set; } = AppTheme.Light;

        public static AppTheme LoadAndApply(string? baseDirectory = null)
        {
            string path = GetThemeFilePath(baseDirectory);
            AppTheme theme = AppTheme.Light;

            if (File.Exists(path))
            {
                string value = File.ReadAllText(path).Trim();
                if (Enum.TryParse<AppTheme>(value, ignoreCase: true, out var parsed))
                {
                    theme = parsed;
                }
            }

            ApplyTheme(theme);
            return theme;
        }

        public static AppTheme ToggleTheme(string? baseDirectory = null)
        {
            AppTheme next = CurrentTheme == AppTheme.Light ? AppTheme.Dark : AppTheme.Light;
            ApplyTheme(next);
            SaveTheme(next, baseDirectory);
            return next;
        }

        public static void ApplyTheme(AppTheme theme)
        {
            CurrentTheme = theme;
            var resources = System.Windows.Application.Current.Resources;

            if (theme == AppTheme.Dark)
            {
                SetBrush(resources, "WindowBackgroundBrush", 0x0F, 0x17, 0x2A);
                SetBrush(resources, "CardBackgroundBrush", 0x1E, 0x29, 0x3B);
                SetBrush(resources, "CardBorderBrush", 0x33, 0x41, 0x55);
                SetBrush(resources, "DividerBrush", 0x33, 0x41, 0x55);
                SetBrush(resources, "TextPrimaryBrush", 0xF8, 0xFA, 0xFC);
                SetBrush(resources, "TextSecondaryBrush", 0x94, 0xA3, 0xB8);
                SetBrush(resources, "TextMutedBrush", 0x64, 0x74, 0x8B);

                SetBrush(resources, "SecondaryButtonBackgroundBrush", 0x1E, 0x29, 0x3B);
                SetBrush(resources, "SecondaryButtonHoverBrush", 0x33, 0x41, 0x55);
                SetBrush(resources, "SecondaryButtonPressedBrush", 0x47, 0x55, 0x69);
                SetBrush(resources, "SecondaryButtonBorderBrush", 0x47, 0x55, 0x69);
                SetBrush(resources, "SecondaryButtonDisabledBackgroundBrush", 0x0F, 0x17, 0x2A);
                SetBrush(resources, "SecondaryButtonDisabledBorderBrush", 0x1E, 0x29, 0x3B);

                SetBrush(resources, "PrimaryButtonBackgroundBrush", 0x3B, 0x82, 0xF6);
                SetBrush(resources, "PrimaryButtonHoverBrush", 0x25, 0x63, 0xEB);
                SetBrush(resources, "PrimaryButtonPressedBrush", 0x1D, 0x4E, 0xD8);

                SetBrush(resources, "InputBackgroundBrush", 0x0F, 0x17, 0x2A);
                SetBrush(resources, "InputBorderBrush", 0x47, 0x55, 0x69);
            }
            else
            {
                SetBrush(resources, "WindowBackgroundBrush", 0xF8, 0xFA, 0xFC);
                SetBrush(resources, "CardBackgroundBrush", 0xFF, 0xFF, 0xFF);
                SetBrush(resources, "CardBorderBrush", 0xE2, 0xE8, 0xF0);
                SetBrush(resources, "DividerBrush", 0xF1, 0xF5, 0xF9);
                SetBrush(resources, "TextPrimaryBrush", 0x0F, 0x17, 0x2A);
                SetBrush(resources, "TextSecondaryBrush", 0x64, 0x74, 0x8B);
                SetBrush(resources, "TextMutedBrush", 0x94, 0xA3, 0xB8);

                SetBrush(resources, "SecondaryButtonBackgroundBrush", 0xFF, 0xFF, 0xFF);
                SetBrush(resources, "SecondaryButtonHoverBrush", 0xF1, 0xF5, 0xF9);
                SetBrush(resources, "SecondaryButtonPressedBrush", 0xE2, 0xE8, 0xF0);
                SetBrush(resources, "SecondaryButtonBorderBrush", 0xCB, 0xD5, 0xE1);
                SetBrush(resources, "SecondaryButtonDisabledBackgroundBrush", 0xF8, 0xFA, 0xFC);
                SetBrush(resources, "SecondaryButtonDisabledBorderBrush", 0xE2, 0xE8, 0xF0);

                SetBrush(resources, "PrimaryButtonBackgroundBrush", 0x25, 0x63, 0xEB);
                SetBrush(resources, "PrimaryButtonHoverBrush", 0x1D, 0x4E, 0xD8);
                SetBrush(resources, "PrimaryButtonPressedBrush", 0x1E, 0x40, 0xAF);

                SetBrush(resources, "InputBackgroundBrush", 0xFF, 0xFF, 0xFF);
                SetBrush(resources, "InputBorderBrush", 0xCB, 0xD5, 0xE1);
            }
        }

        private static void SaveTheme(AppTheme theme, string? baseDirectory)
        {
            try
            {
                File.WriteAllText(GetThemeFilePath(baseDirectory), theme.ToString());
            }
            catch { }
        }

        private static string GetThemeFilePath(string? baseDirectory)
        {
            string baseDir = baseDirectory ?? AppContext.BaseDirectory;
            return Path.Combine(baseDir, ThemeFileName);
        }

        private static void SetBrush(ResourceDictionary resources, string key, byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            resources[key] = brush;
        }
    }
}
