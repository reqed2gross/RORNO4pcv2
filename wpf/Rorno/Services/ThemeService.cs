using System;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using Rorno.Models;

namespace Rorno.Services
{
    public static class ThemeService
    {
        private static readonly Uri BaseDictionaryUri = new Uri("pack://application:,,,/Rorno;component/Themes/DarkBase.xaml", UriKind.Absolute);

        public static bool IsPerformanceModeEnabled { get; private set; }
        public static AppTheme CurrentTheme { get; private set; }

        static ThemeService()
        {
            CurrentTheme = AppTheme.Oled;
            IsPerformanceModeEnabled = false;
        }

        public static void ApplyTheme(AppTheme theme)
        {
            Application app = Application.Current;
            if (app == null)
            {
                return;
            }

            CurrentTheme = theme;
            Uri themeUri = GetThemeUri(theme);

            Collection<ResourceDictionary> merged = app.Resources.MergedDictionaries;
            ResourceDictionary nextTheme = new ResourceDictionary { Source = themeUri };
            ResourceDictionary baseDict = new ResourceDictionary { Source = BaseDictionaryUri };

            merged.Clear();
            merged.Add(nextTheme);
            merged.Add(baseDict);
        }

        public static void ApplyFont(string fontFamilyName)
        {
            Application app = Application.Current;
            if (app == null)
            {
                return;
            }
            string safeName = string.IsNullOrWhiteSpace(fontFamilyName) ? "Segoe UI" : fontFamilyName.Trim();
            app.Resources["AppFontFamily"] = new FontFamily(safeName);
        }

        public static void ApplyCornerRadius(double radius)
        {
            Application app = Application.Current;
            if (app == null)
            {
                return;
            }
            double clamped = Math.Max(0.0, Math.Min(20.0, radius));
            double inner = Math.Max(0.0, clamped - 3.0);
            app.Resources["AppCornerRadius"] = new CornerRadius(clamped);
            app.Resources["AppInnerCornerRadius"] = new CornerRadius(inner);
        }

        public static void ApplyPerformanceMode(bool enabled)
        {
            IsPerformanceModeEnabled = enabled;
            Application app = Application.Current;
            if (app == null)
            {
                return;
            }
            app.Resources["AppShadowsOpacity"] = enabled ? 0.0 : 0.35;
        }

        public static void ApplyTabAccent(string hexOrNull)
        {
            Application app = Application.Current;
            if (app == null)
            {
                return;
            }
            if (string.IsNullOrWhiteSpace(hexOrNull))
            {
                app.Resources.Remove("AccentColor");
                app.Resources.Remove("AccentHover");
                app.Resources.Remove("AccentBrush");
                return;
            }
            try
            {
                Color accent = (Color)ColorConverter.ConvertFromString(hexOrNull);
                SolidColorBrush brush = new SolidColorBrush(accent);
                brush.Freeze();

                Color hoverColor = Color.FromArgb(
                    accent.A,
                    (byte)Math.Min(255, accent.R + 24),
                    (byte)Math.Min(255, accent.G + 24),
                    (byte)Math.Min(255, accent.B + 24));
                SolidColorBrush hoverBrush = new SolidColorBrush(hoverColor);
                hoverBrush.Freeze();

                app.Resources["AccentBrush"] = brush;
                app.Resources["AccentColor"] = brush;
                app.Resources["AccentHover"] = hoverBrush;
            }
            catch (Exception)
            {
            }
        }

        public static Uri GetThemeUri(AppTheme theme)
        {
            string fileName;
            switch (theme)
            {
                case AppTheme.Graphite:
                    fileName = "Graphite.xaml";
                    break;
                case AppTheme.Paper:
                    fileName = "Paper.xaml";
                    break;
                case AppTheme.Nordic:
                    fileName = "Nordic.xaml";
                    break;
                case AppTheme.Frosted:
                    fileName = "Frosted.xaml";
                    break;
                case AppTheme.Monochrome:
                    fileName = "Monochrome.xaml";
                    break;
                case AppTheme.Oled:
                default:
                    fileName = "Oled.xaml";
                    break;
            }
            return new Uri("pack://application:,,,/Rorno;component/Themes/" + fileName, UriKind.Absolute);
        }
    }
}
