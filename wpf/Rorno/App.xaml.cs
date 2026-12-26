using System;
using System.IO;
using System.Net;
using System.Windows;
using Rorno.Models;
using Rorno.Services;
using Rorno.ViewModels;
using Rorno.Views;

namespace Rorno.App
{
    public partial class RornoApplication : Application
    {
        private JsonSettingsService _settingsService;
        private SqliteStorageService _storageService;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            ServicePointManager.DefaultConnectionLimit = 64;
            ServicePointManager.Expect100Continue = false;
            ServicePointManager.UseNagleAlgorithm = false;

            DispatcherUnhandledException += (sender, args) =>
            {
                MessageBox.Show(
                    "Непредвиденная ошибка Rorno:\n" + args.Exception.Message,
                    "Rorno",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                args.Handled = true;
            };

            _settingsService = new JsonSettingsService();
            AppSettings settings = _settingsService.Load();

            ThemeService.ApplyTheme(settings.Theme);
            ThemeService.ApplyFont(settings.AppFont);
            ThemeService.ApplyCornerRadius(settings.CornerRadius);
            ThemeService.ApplyPerformanceMode(settings.PerformanceMode);
            Rorno.Converters.FastImageConverter.QualityMode = settings.PreviewQuality;
            MediaCacheService.SetMaxVideoCacheMb(settings.MaxVideoCacheMb > 0 ? settings.MaxVideoCacheMb : 1536);
            MediaCacheService.ApplyTurboStream(settings.EnableTurboStream, settings.PreferredVideoQuality);
            MediaCacheService.SetPinnedVideoUrls(settings.PinnedVideoUrls);
            SoundEffectService.IsEnabled = settings.EnableUiSounds;
            MediaCacheService.EnsureDirectories();
            MediaCacheService.CleanupTempFiles(settings.DownloadFolder);

            string dbPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Rorno",
                "rorno.db");
            _storageService = new SqliteStorageService(dbPath);
            _storageService.Initialize();

            if (settings.RememberSession && !string.IsNullOrWhiteSpace(settings.LastUserLogin))
            {
                OpenMainWindow(settings);
                return;
            }

            LoginWindow loginWindow = new LoginWindow(_settingsService, settings);
            bool? accepted = loginWindow.ShowDialog();
            if (accepted == true)
            {
                OpenMainWindow(_settingsService.Load());
            }
            else
            {
                Shutdown(0);
            }
        }

        private void OpenMainWindow(AppSettings settings)
        {
            NavigationService navigationService = new NavigationService();
            Rule34Client apiClient = new Rule34Client();
            MainViewModel mainViewModel = new MainViewModel(
                _settingsService,
                _storageService,
                apiClient,
                navigationService,
                settings);

            MainWindow mainWindow = new MainWindow
            {
                DataContext = mainViewModel
            };

            MainWindow = mainWindow;
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            mainWindow.Show();
        }
    }
}
