using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Rorno.Models;
using Rorno.Services;
using Rorno.ViewModels;
using WpfRadioButton = System.Windows.Controls.RadioButton;

namespace Rorno.Views
{
    public partial class MainWindow : Window
    {
        private static readonly Random ParticleRandom = new Random();
        private bool _isSyncingApiKey;
        private double _viewerZoom = 1.0;
        private bool _isPanningImage;
        private Point _panStartPoint;
        private Point _panStartTranslate;

        private readonly DispatcherTimer _hoverTrailerDelayTimer;
        private readonly DispatcherTimer _hoverTrailerProgressTimer;
        private readonly DispatcherTimer _cinemaHintTimer;
        private FrameworkElement _hoveredVideoContainer;
        private PostItem _hoveredVideoPost;
        private Uri _pendingHoverTrailerUri;
        private int _hoverTrailerGen;
        private bool _isAppendingInfinite;
        private MiniPipWindow _activePipWindow;
        private long _currentViewerVideoId;
        private int _lastTabIndex;
        private bool _isScrollTopShown;

        private bool _isTrueFullscreenActive;
        private WindowStyle _savedWindowStyle = WindowStyle.None;
        private ResizeMode _savedResizeMode = ResizeMode.CanResize;
        private bool _savedTopmost;
        private double _savedCaptionHeight = 40.0;
        private Thickness _savedResizeBorder = new Thickness(6);
        private int _cinemaHintAnimGen;

        private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        public MainWindow()
        {
            _hoverTrailerDelayTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
            _hoverTrailerDelayTimer.Tick += HoverTrailerDelayTimer_Tick;

            _hoverTrailerProgressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            _hoverTrailerProgressTimer.Tick += HoverTrailerProgressTimer_Tick;

            _cinemaHintTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2600) };
            _cinemaHintTimer.Tick += CinemaHintTimer_Tick;

            InitializeComponent();

            Loaded += MainWindow_Loaded;
            StateChanged += MainWindow_StateChanged;
            PreviewKeyDown += MainWindow_PreviewKeyDown;
            Deactivated += MainWindow_Deactivated;
            Closed += MainWindow_Closed;
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm != null && ApiKeyBox != null)
            {
                _isSyncingApiKey = true;
                ApiKeyBox.Password = vm.Home.ApiKey ?? string.Empty;
                _isSyncingApiKey = false;
            }
            if (ViewerPlayerControl != null)
            {
                ViewerPlayerControl.PipRequested += ViewerPlayerControl_PipRequested;
                ViewerPlayerControl.PlaybackProgressChanged += ViewerPlayerControl_PlaybackProgressChanged;
                ViewerPlayerControl.VideoQualityChanged += ViewerPlayerControl_VideoQualityChanged;
                ViewerPlayerControl.MediaEndedAutoAdvance += ViewerPlayerControl_MediaEndedAutoAdvance;
            }
            if (HoverTrailerPlayer != null)
            {
                HoverTrailerPlayer.Loaded += HoverTrailerPlayer_Loaded;
                HoverTrailerPlayer.MediaEnded += HoverTrailerPlayer_MediaEnded;
                HoverTrailerPlayer.MediaFailed += HoverTrailerPlayer_MediaFailed;
            }
            if (vm != null)
            {
                vm.PropertyChanged += MainViewModel_PropertyChanged;
            }
            if (MaximizeBtn != null)
            {
                MaximizeBtn.Content = WindowState == WindowState.Maximized ? "❐" : "□";
            }
            AnimateActiveScreen();
        }

        private void MainViewModel_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            MainViewModel vm = sender as MainViewModel;
            if (vm == null)
            {
                return;
            }
            if (e.PropertyName == "IsViewerOpen")
            {
                if (!vm.IsViewerOpen)
                {
                    ApplyCinemaFullscreen(false);
                    SaveCurrentViewerVideoPosition();
                    ResetViewerZoom();
                    if (ViewerPlayerControl != null)
                    {
                        ViewerPlayerControl.LoadMedia(string.Empty);
                    }
                    SoundEffectService.Play(UiSoundKind.CloseViewer);
                }
                else
                {
                    AnimateViewerOpen();
                    SoundEffectService.Play(UiSoundKind.OpenViewer);
                }
            }
            else if (e.PropertyName == "IsCinemaMode")
            {
                ApplyCinemaFullscreen(vm.IsViewerOpen && vm.IsCinemaMode);
            }
            else if (e.PropertyName == "ActiveTab" && vm.ActiveTab == AppTab.TabHome && TabHome != null && TabHome.IsChecked != true)
            {
                TabHome.IsChecked = true;
            }
            else if (e.PropertyName == "AchievementToastVisible" && vm.AchievementToastVisible)
            {
                AnimateAchievementToastIn();
            }
            else if (e.PropertyName == "HasGlobalToast" && vm.HasGlobalToast)
            {
                AnimateGlobalToastIn();
            }
        }

        private void MainWindow_Closed(object sender, EventArgs e)
        {
            StopHoverTrailer();
            HideCinemaExitHint();
            SaveCurrentViewerVideoPosition();
            if (_activePipWindow != null)
            {
                try
                {
                    _activePipWindow.Close();
                }
                catch
                {
                }
                _activePipWindow = null;
            }
        }

        private void MainWindow_Deactivated(object sender, EventArgs e)
        {
            StopHoverTrailer();
            MainViewModel vm = DataContext as MainViewModel;
            if (vm != null && vm.Settings.EnableAutoPauseOnDeactivate && ViewerPlayerControl != null && vm.IsViewerVideo)
            {
                ViewerPlayerControl.PauseAndMuteForDeactivate();
            }
        }

        private void ViewerPlayerControl_PlaybackProgressChanged(double percent)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm != null && vm.IsViewerVideo && !vm.IsTransferActive)
            {
                vm.BottomProgressPercent = percent;
            }
        }

        private void ViewerPlayerControl_PipRequested()
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm == null || ViewerPlayerControl == null || string.IsNullOrWhiteSpace(ViewerPlayerControl.CurrentMediaPath))
            {
                return;
            }

            double pos = ViewerPlayerControl.GetCurrentPositionSeconds();
            string title = vm.ViewerPost != null ? vm.ViewerPost.DisplayId : "Rorno PiP";
            bool muted = ViewerPlayerControl.IsMuted;
            double vol = vm.Settings.DefaultVideoVolume;

            ViewerPlayerControl.Pause();

            if (_activePipWindow != null)
            {
                try
                {
                    _activePipWindow.Close();
                }
                catch
                {
                }
            }

            _activePipWindow = new MiniPipWindow(ViewerPlayerControl.CurrentMediaPath, title, pos, vol, muted);
            _activePipWindow.Closed += (s, args) => { _activePipWindow = null; };
            _activePipWindow.Show();
        }

        private void MainWindow_StateChanged(object sender, EventArgs e)
        {
            if (MaximizeBtn != null)
            {
                MaximizeBtn.Content = WindowState == WindowState.Maximized ? "❐" : "□";
            }
            if (WindowState == WindowState.Minimized)
            {
                StopHoverTrailer();
            }
        }

        private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm == null)
            {
                return;
            }

            if (e.Key == Key.Escape && HotkeysOverlay != null && HotkeysOverlay.Visibility == Visibility.Visible)
            {
                HotkeysOverlay.Visibility = Visibility.Collapsed;
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Escape && vm.IsViewerOpen)
            {
                if (vm.IsCinemaMode)
                {
                    vm.IsCinemaMode = false;
                }
                else
                {
                    CloseViewerAndStopMedia(vm);
                }
                e.Handled = true;
                return;
            }

            if (vm.IsViewerOpen)
            {
                bool shiftHeld = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;

                // Always allow switching posts even while video is playing
                if ((shiftHeld && e.Key == Key.Right) || e.Key == Key.PageDown || e.Key == Key.OemCloseBrackets)
                {
                    vm.StepViewer(1);
                    SyncViewerMedia(vm);
                    e.Handled = true;
                    return;
                }
                if ((shiftHeld && e.Key == Key.Left) || e.Key == Key.PageUp || e.Key == Key.OemOpenBrackets)
                {
                    vm.StepViewer(-1);
                    SyncViewerMedia(vm);
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Right)
                {
                    if (vm.IsViewerVideo && ViewerPlayerControl != null)
                    {
                        ViewerPlayerControl.SeekRelative(5);
                    }
                    else
                    {
                        vm.StepViewer(1);
                        SyncViewerMedia(vm);
                    }
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Left)
                {
                    if (vm.IsViewerVideo && ViewerPlayerControl != null)
                    {
                        ViewerPlayerControl.SeekRelative(-5);
                    }
                    else
                    {
                        vm.StepViewer(-1);
                        SyncViewerMedia(vm);
                    }
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Space && vm.IsViewerVideo && ViewerPlayerControl != null)
                {
                    ViewerPlayerControl.TogglePlayPause();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.M && vm.IsViewerVideo && ViewerPlayerControl != null)
                {
                    ViewerPlayerControl.ToggleMute();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Up && vm.IsViewerVideo && ViewerPlayerControl != null)
                {
                    ViewerPlayerControl.AdjustVolume(0.1);
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Down && vm.IsViewerVideo && ViewerPlayerControl != null)
                {
                    ViewerPlayerControl.AdjustVolume(-0.1);
                    e.Handled = true;
                    return;
                }
                if (MatchesHotKey(e.Key, vm.Settings.HotKeyLike, Key.L) && vm.ViewerPost != null && vm.Home.ToggleLikeCommand.CanExecute(vm.ViewerPost))
                {
                    vm.Home.ToggleLikeCommand.Execute(vm.ViewerPost);
                    SpawnHeartParticles(new Point(ActualWidth / 2.0, ActualHeight / 2.0));
                    e.Handled = true;
                    return;
                }
                if (MatchesHotKey(e.Key, vm.Settings.HotKeyDownload, Key.D) && vm.ViewerPost != null && vm.Home.DownloadPostCommand.CanExecute(vm.ViewerPost))
                {
                    vm.Home.DownloadPostCommand.Execute(vm.ViewerPost);
                    e.Handled = true;
                    return;
                }
                if (MatchesHotKey(e.Key, vm.Settings.HotKeyCinema, Key.F))
                {
                    vm.IsCinemaMode = !vm.IsCinemaMode;
                    e.Handled = true;
                    return;
                }
                if (MatchesHotKey(e.Key, vm.Settings.HotKeyTechInfo, Key.I) && vm.IsViewerVideo && ViewerPlayerControl != null)
                {
                    ViewerPlayerControl.ToggleTechInfo();
                    e.Handled = true;
                    return;
                }
                if (MatchesHotKey(e.Key, vm.Settings.HotKeyRandom, Key.R))
                {
                    SaveCurrentViewerVideoPosition();
                    vm.PickRandomPost();
                    SyncViewerMedia(vm);
                    e.Handled = true;
                    return;
                }
                if (MatchesHotKey(e.Key, vm.Settings.HotKeyPanic, Key.H))
                {
                    TriggerPanicMode(vm);
                    e.Handled = true;
                    return;
                }
                if ((e.Key == Key.Add || e.Key == Key.OemPlus) && vm.IsViewerPhoto)
                {
                    SetViewerZoom(_viewerZoom + 0.5);
                    e.Handled = true;
                    return;
                }
                if ((e.Key == Key.Subtract || e.Key == Key.OemMinus) && vm.IsViewerPhoto)
                {
                    SetViewerZoom(_viewerZoom - 0.5);
                    e.Handled = true;
                    return;
                }
                if ((e.Key == Key.D0 || e.Key == Key.NumPad0) && vm.IsViewerPhoto)
                {
                    ResetViewerZoom();
                    e.Handled = true;
                    return;
                }
            }

            if (e.Key == Key.F1)
            {
                e.Handled = true;
                ShowShortcutsDialog();
                return;
            }

            bool isTextInput = Keyboard.FocusedElement is TextBoxBase ||
                               Keyboard.FocusedElement is PasswordBox;

            if (isTextInput)
            {
                if (e.Key == Key.Escape)
                {
                    Keyboard.ClearFocus();
                    e.Handled = true;
                }
                return;
            }

            if (MatchesHotKey(e.Key, vm.Settings.HotKeyPanic, Key.H))
            {
                TriggerPanicMode(vm);
                e.Handled = true;
                return;
            }
            if (MatchesHotKey(e.Key, vm.Settings.HotKeyBlur, Key.B))
            {
                vm.Settings.BlurEnabled = !vm.Settings.BlurEnabled;
                RefreshAllCardBlurs(ContentHost, true);
                e.Handled = true;
                return;
            }
            if (MatchesHotKey(e.Key, vm.Settings.HotKeyRandom, Key.R))
            {
                vm.PickRandomPost();
                SyncViewerMedia(vm);
                e.Handled = true;
                return;
            }
            if (MatchesHotKey(e.Key, vm.Settings.HotKeyLike, Key.L))
            {
                if (vm.Home.SelectedPost != null && vm.Home.ToggleLikeCommand.CanExecute(vm.Home.SelectedPost))
                {
                    vm.Home.ToggleLikeCommand.Execute(vm.Home.SelectedPost);
                    SpawnHeartParticles(new Point(ActualWidth / 2.0, ActualHeight / 2.0));
                    e.Handled = true;
                    return;
                }
            }
            if (MatchesHotKey(e.Key, vm.Settings.HotKeyDownload, Key.D))
            {
                if (vm.Home.SelectedPost != null && vm.Home.DownloadPostCommand.CanExecute(vm.Home.SelectedPost))
                {
                    vm.Home.DownloadPostCommand.Execute(vm.Home.SelectedPost);
                    e.Handled = true;
                    return;
                }
            }

            switch (e.Key)
            {
                case Key.D1:
                case Key.NumPad1:
                    SelectNavTab(TabHome, AppTab.TabHome, vm);
                    e.Handled = true;
                    break;
                case Key.D2:
                case Key.NumPad2:
                    SelectNavTab(TabLiked, AppTab.TabLiked, vm);
                    e.Handled = true;
                    break;
                case Key.D3:
                case Key.NumPad3:
                    SelectNavTab(TabSaved, AppTab.TabSaved, vm);
                    e.Handled = true;
                    break;
                case Key.D4:
                case Key.NumPad4:
                    SelectNavTab(TabSettings, AppTab.TabSettings, vm);
                    e.Handled = true;
                    break;
                case Key.D5:
                case Key.NumPad5:
                    SelectNavTab(TabPersonalize, AppTab.TabPersonalize, vm);
                    e.Handled = true;
                    break;
                case Key.S:
                    if (vm.ActiveTab == AppTab.TabHome)
                    {
                        if (vm.Home.IsLoading && vm.Home.StopCommand.CanExecute(null))
                        {
                            vm.Home.StopCommand.Execute(null);
                        }
                        else if (vm.Home.StartCommand.CanExecute(null))
                        {
                            vm.Home.StartCommand.Execute(null);
                        }
                        e.Handled = true;
                    }
                    break;
                case Key.OemQuestion:
                    if (Keyboard.Modifiers == ModifierKeys.Shift)
                    {
                        ShowShortcutsDialog();
                    }
                    else
                    {
                        FocusCurrentSearchBox(vm.ActiveTab);
                    }
                    e.Handled = true;
                    break;
            }
        }

        private static bool MatchesHotKey(Key pressed, string configured, Key fallback)
        {
            if (Keyboard.Modifiers != ModifierKeys.None)
            {
                return false;
            }
            string raw = (configured ?? string.Empty).Trim().ToUpperInvariant();
            if (raw.Length == 1)
            {
                Key parsed;
                if (Enum.TryParse(raw, true, out parsed))
                {
                    return pressed == parsed;
                }
            }
            return pressed == fallback;
        }

        private void TriggerPanicMode(MainViewModel vm)
        {
            StopHoverTrailer();
            vm.IsCinemaMode = false;
            ApplyCinemaFullscreen(false);
            SaveCurrentViewerVideoPosition();
            if (ViewerPlayerControl != null)
            {
                ViewerPlayerControl.PauseAndMuteForDeactivate();
            }
            vm.Settings.BlurEnabled = true;
            vm.Settings.BlurPhotos = true;
            vm.Settings.BlurVideos = true;
            vm.Settings.BlurRadius = 100.0;
            RefreshAllCardBlurs(ContentHost, true);
            WindowState = WindowState.Minimized;
        }

        private void SelectNavTab(WpfRadioButton radio, AppTab tab, MainViewModel vm)
        {
            if (radio != null)
            {
                radio.IsChecked = true;
            }
            vm.NavigateTo(tab);
            AnimateActiveScreen();
        }

        private void FocusCurrentSearchBox(AppTab tab)
        {
            if (tab == AppTab.TabHome && TagsBox != null)
            {
                TagsBox.Focus();
                TagsBox.SelectAll();
            }
            else if (tab == AppTab.TabLiked && LikedSearchBox != null)
            {
                LikedSearchBox.Focus();
                LikedSearchBox.SelectAll();
            }
            else if (tab == AppTab.TabSaved && SavedSearchBox != null)
            {
                SavedSearchBox.Focus();
                SavedSearchBox.SelectAll();
            }
        }

        private void ShowShortcuts_Click(object sender, RoutedEventArgs e)
        {
            ShowShortcutsDialog();
        }

        private void ShowShortcutsDialog()
        {
            if (HotkeysOverlay == null)
            {
                return;
            }
            bool show = HotkeysOverlay.Visibility != Visibility.Visible;
            if (show)
            {
                HotkeysOverlay.Visibility = Visibility.Visible;
                MainViewModel vm = DataContext as MainViewModel;
                if (vm != null && !vm.Settings.PerformanceMode)
                {
                    SoundEffectService.Play(UiSoundKind.OpenViewer);
                    TimeSpan dur = TimeSpan.FromMilliseconds(220);
                    HotkeysOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, dur)
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    });
                    if (HotkeysModalScale != null)
                    {
                        BackEase back = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 };
                        HotkeysModalScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.90, 1.0, dur) { EasingFunction = back });
                        HotkeysModalScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.90, 1.0, dur) { EasingFunction = back });
                    }
                }
            }
            else
            {
                HotkeysOverlay.Visibility = Visibility.Collapsed;
                SoundEffectService.Play(UiSoundKind.CloseViewer);
            }
        }

        private void HotkeysClose_Click(object sender, RoutedEventArgs e)
        {
            if (HotkeysOverlay != null)
            {
                HotkeysOverlay.Visibility = Visibility.Collapsed;
            }
        }

        private void HotkeysBackdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource == sender && HotkeysOverlay != null)
            {
                HotkeysOverlay.Visibility = Visibility.Collapsed;
            }
        }

        private void ToggleBlur_Click(object sender, RoutedEventArgs e)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm == null)
            {
                return;
            }
            vm.Settings.BlurEnabled = !vm.Settings.BlurEnabled;
            RefreshAllCardBlurs(ContentHost, true);
        }

        private int _suggestionHighlightIndex = -1;

        private void TagsBox_KeyDown(object sender, KeyEventArgs e)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm == null)
            {
                return;
            }
            if (e.Key == Key.Down || e.Key == Key.Up)
            {
                int total = vm.Home.RecentSuggestions.Count + vm.Home.SearchSuggestions.Count;
                if (total > 0)
                {
                    if (!vm.Home.IsSuggestionsOpen)
                    {
                        vm.Home.RefreshSuggestions();
                        vm.Home.IsSuggestionsOpen = vm.Home.HasAnySuggestions;
                        _suggestionHighlightIndex = -1;
                    }
                    total = vm.Home.RecentSuggestions.Count + vm.Home.SearchSuggestions.Count;
                    if (total > 0)
                    {
                        int delta = e.Key == Key.Down ? 1 : -1;
                        if (_suggestionHighlightIndex < 0)
                        {
                            _suggestionHighlightIndex = delta > 0 ? 0 : total - 1;
                        }
                        else
                        {
                            _suggestionHighlightIndex = (_suggestionHighlightIndex + delta + total) % total;
                        }
                        UpdateSuggestionHighlightVisuals(vm);
                        e.Handled = true;
                        return;
                    }
                }
            }
            if (e.Key == Key.Enter)
            {
                string picked = GetHighlightedSuggestionText(vm);
                _suggestionHighlightIndex = -1;
                UpdateSuggestionHighlightVisuals(vm);
                vm.Home.IsSuggestionsOpen = false;
                if (!string.IsNullOrWhiteSpace(picked) && vm.Home.ApplySuggestionCommand.CanExecute(picked))
                {
                    vm.Home.ApplySuggestionCommand.Execute(picked);
                }
                else if (vm.Home.StartCommand.CanExecute(null))
                {
                    vm.Home.StartCommand.Execute(null);
                }
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                _suggestionHighlightIndex = -1;
                UpdateSuggestionHighlightVisuals(vm);
                vm.Home.IsSuggestionsOpen = false;
                e.Handled = true;
            }
            else
            {
                _suggestionHighlightIndex = -1;
                UpdateSuggestionHighlightVisuals(vm);
            }
        }

        private string GetHighlightedSuggestionText(MainViewModel vm)
        {
            if (vm == null || _suggestionHighlightIndex < 0)
            {
                return null;
            }
            int recentCount = vm.Home.RecentSuggestions.Count;
            if (_suggestionHighlightIndex < recentCount)
            {
                return vm.Home.RecentSuggestions[_suggestionHighlightIndex];
            }
            int tagIdx = _suggestionHighlightIndex - recentCount;
            if (tagIdx >= 0 && tagIdx < vm.Home.SearchSuggestions.Count)
            {
                return vm.Home.SearchSuggestions[tagIdx];
            }
            return null;
        }

        private void UpdateSuggestionHighlightVisuals(MainViewModel vm)
        {
            Brush active = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));
            active.Freeze();

            int recentCount = vm != null ? vm.Home.RecentSuggestions.Count : 0;
            if (RecentSuggestionsList != null)
            {
                for (int i = 0; i < RecentSuggestionsList.Items.Count; i++)
                {
                    DependencyObject container = RecentSuggestionsList.ItemContainerGenerator.ContainerFromIndex(i);
                    Border border = FindVisualChild<Border>(container);
                    if (border != null)
                    {
                        if (i == _suggestionHighlightIndex)
                        {
                            border.Background = active;
                        }
                        else
                        {
                            border.ClearValue(Border.BackgroundProperty);
                        }
                    }
                }
            }
            if (TagSuggestionsList != null)
            {
                for (int i = 0; i < TagSuggestionsList.Items.Count; i++)
                {
                    DependencyObject container = TagSuggestionsList.ItemContainerGenerator.ContainerFromIndex(i);
                    Border border = FindVisualChild<Border>(container);
                    if (border != null)
                    {
                        if ((recentCount + i) == _suggestionHighlightIndex)
                        {
                            border.Background = active;
                        }
                        else
                        {
                            border.ClearValue(Border.BackgroundProperty);
                        }
                    }
                }
            }
        }

        private void SearchParamBox_KeyDown(object sender, KeyEventArgs e)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm != null && e.Key == Key.Enter)
            {
                vm.Home.IsSuggestionsOpen = false;
                if (vm.Home.StartCommand.CanExecute(null))
                {
                    vm.Home.StartCommand.Execute(null);
                }
                e.Handled = true;
            }
        }

        private void TagsBox_GotFocus(object sender, RoutedEventArgs e)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm != null)
            {
                _suggestionHighlightIndex = -1;
                vm.Home.RefreshSuggestions();
                vm.Home.IsSuggestionsOpen = vm.Home.HasAnySuggestions;
            }
        }

        private void TagsBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm != null && TagsBox != null && TagsBox.IsKeyboardFocusWithin && !vm.Home.IsSuggestionsOpen)
            {
                _suggestionHighlightIndex = -1;
                vm.Home.RefreshSuggestions();
                vm.Home.IsSuggestionsOpen = vm.Home.HasAnySuggestions;
            }
        }

        private void TagsBox_LostFocus(object sender, RoutedEventArgs e)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm != null)
            {
                _suggestionHighlightIndex = -1;
                UpdateSuggestionHighlightVisuals(vm);
                vm.Home.IsSuggestionsOpen = false;
            }
        }

        private static bool IsInsideButton(DependencyObject source)
        {
            DependencyObject current = source;
            while (current != null)
            {
                if (current is Button)
                {
                    return true;
                }
                current = VisualTreeHelper.GetParent(current);
            }
            return false;
        }

        private void SuggestionItem_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (IsInsideButton(e.OriginalSource as DependencyObject))
            {
                return;
            }
            FrameworkElement fe = sender as FrameworkElement;
            MainViewModel vm = DataContext as MainViewModel;
            string value = fe != null ? fe.Tag as string : null;
            if (vm != null && !string.IsNullOrWhiteSpace(value))
            {
                _suggestionHighlightIndex = -1;
                if (vm.Home.ApplySuggestionCommand.CanExecute(value))
                {
                    vm.Home.ApplySuggestionCommand.Execute(value);
                }
                e.Handled = true;
            }
        }

        private void RemoveHistoryItem_MouseDown(object sender, MouseButtonEventArgs e)
        {
            FrameworkElement fe = sender as FrameworkElement;
            MainViewModel vm = DataContext as MainViewModel;
            string value = fe != null ? fe.Tag as string : null;
            if (vm != null && !string.IsNullOrWhiteSpace(value))
            {
                if (vm.Home.RemoveSearchHistoryItemCommand.CanExecute(value))
                {
                    vm.Home.RemoveSearchHistoryItemCommand.Execute(value);
                }
                _suggestionHighlightIndex = -1;
                vm.Home.IsSuggestionsOpen = vm.Home.HasAnySuggestions;
                e.Handled = true;
            }
        }

        private void ClearHistoryPopup_MouseDown(object sender, MouseButtonEventArgs e)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm != null && vm.Home.ClearSearchHistoryCommand.CanExecute(null))
            {
                vm.Home.ClearSearchHistoryCommand.Execute(null);
                _suggestionHighlightIndex = -1;
                vm.Home.IsSuggestionsOpen = vm.Home.HasAnySuggestions;
                e.Handled = true;
            }
        }

        private void FeedPageButton_Click(object sender, RoutedEventArgs e)
        {
            StopHoverTrailer();
            if (HomeFeedListBox == null)
            {
                return;
            }
            ScrollViewer sv = FindVisualChild<ScrollViewer>(HomeFeedListBox);
            if (sv != null)
            {
                sv.ScrollToTop();
            }
        }

        private void ScrollTopBtn_Click(object sender, RoutedEventArgs e)
        {
            FeedPageButton_Click(sender, e);
        }

        private async void HomeFeed_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (Math.Abs(e.VerticalChange) > 2.0)
            {
                StopHoverTrailer();
            }
            if (ScrollTopBtn != null)
            {
                bool shouldShow = e.VerticalOffset > 360.0;
                if (shouldShow != _isScrollTopShown)
                {
                    _isScrollTopShown = shouldShow;
                    AnimateScrollTopButton(shouldShow);
                }
            }

            MainViewModel vm = DataContext as MainViewModel;
            if (vm == null || !vm.Settings.EnableInfiniteScroll || _isAppendingInfinite)
            {
                return;
            }

            if (e.ExtentHeight > 0 && e.ViewportHeight > 0 &&
                (e.VerticalOffset + e.ViewportHeight) >= (e.ExtentHeight - 240.0) &&
                e.VerticalChange > 0 && !vm.Home.IsLoading)
            {
                _isAppendingInfinite = true;
                try
                {
                    await vm.Home.AppendNextApiPageAsync();
                }
                catch
                {
                }
                finally
                {
                    _isAppendingInfinite = false;
                }
            }
        }

        private static T FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
        {
            if (parent == null)
            {
                return null;
            }
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                T match = child as T;
                if (match != null)
                {
                    return match;
                }
                T nested = FindVisualChild<T>(child);
                if (nested != null)
                {
                    return nested;
                }
            }
            return null;
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                ToggleMaximize();
                return;
            }
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }

        private void Minimize_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void Maximize_Click(object sender, RoutedEventArgs e)
        {
            ToggleMaximize();
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void ToggleMaximize()
        {
            WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
        }

        private Rect GetCurrentMonitorBoundsInDips()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    IntPtr hMonitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                    MONITORINFO mi = new MONITORINFO();
                    mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                    if (hMonitor != IntPtr.Zero && GetMonitorInfo(hMonitor, ref mi))
                    {
                        PresentationSource source = PresentationSource.FromVisual(this);
                        if (source != null && source.CompositionTarget != null)
                        {
                            Matrix transform = source.CompositionTarget.TransformFromDevice;
                            Point topLeft = transform.Transform(new Point(mi.rcMonitor.Left, mi.rcMonitor.Top));
                            Point bottomRight = transform.Transform(new Point(mi.rcMonitor.Right, mi.rcMonitor.Bottom));
                            return new Rect(topLeft, bottomRight);
                        }
                        return new Rect(
                            mi.rcMonitor.Left,
                            mi.rcMonitor.Top,
                            Math.Max(1.0, mi.rcMonitor.Right - mi.rcMonitor.Left),
                            Math.Max(1.0, mi.rcMonitor.Bottom - mi.rcMonitor.Top));
                    }
                }
            }
            catch
            {
            }

            return new Rect(0.0, 0.0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        }

        private void ApplyCinemaFullscreen(bool enabled)
        {
            if (enabled == _isTrueFullscreenActive)
            {
                return;
            }

            _isTrueFullscreenActive = enabled;

            if (enabled)
            {
                _savedWindowStyle = WindowStyle;
                _savedResizeMode = ResizeMode;
                _savedTopmost = Topmost;
                if (MainWindowChrome != null)
                {
                    _savedCaptionHeight = MainWindowChrome.CaptionHeight;
                    _savedResizeBorder = MainWindowChrome.ResizeBorderThickness;
                    MainWindowChrome.CaptionHeight = 0.0;
                    MainWindowChrome.ResizeBorderThickness = new Thickness(0);
                }

                if (RootWindowBorder != null)
                {
                    RootWindowBorder.BorderThickness = new Thickness(0);
                }
                if (ViewerCenterGrid != null)
                {
                    ViewerCenterGrid.Margin = new Thickness(0);
                }
                if (ViewerPlayerControl != null)
                {
                    ViewerPlayerControl.Margin = new Thickness(0);
                    ViewerPlayerControl.SetCinemaChrome(true);
                }

                Rect monitor = GetCurrentMonitorBoundsInDips();

                if (WindowState == WindowState.Maximized)
                {
                    WindowState = WindowState.Normal;
                }

                ResizeMode = ResizeMode.NoResize;
                WindowStyle = WindowStyle.None;
                Topmost = true;

                Left = monitor.Left;
                Top = monitor.Top;
                Width = monitor.Width;
                Height = monitor.Height;

                ShowCinemaExitHint();
                Activate();
            }
            else
            {
                HideCinemaExitHint();

                if (ViewerPlayerControl != null)
                {
                    ViewerPlayerControl.SetCinemaChrome(false);
                    ViewerPlayerControl.Margin = new Thickness(58, 0, 58, 0);
                }
                if (ViewerCenterGrid != null)
                {
                    ViewerCenterGrid.Margin = new Thickness(20, 16, 20, 16);
                }
                if (RootWindowBorder != null)
                {
                    RootWindowBorder.BorderThickness = new Thickness(1);
                }
                if (MainWindowChrome != null)
                {
                    MainWindowChrome.CaptionHeight = _savedCaptionHeight;
                    MainWindowChrome.ResizeBorderThickness = _savedResizeBorder;
                }

                Topmost = _savedTopmost;
                WindowStyle = _savedWindowStyle;
                ResizeMode = _savedResizeMode;
                WindowState = WindowState.Maximized;

                if (MaximizeBtn != null)
                {
                    MaximizeBtn.Content = "❐";
                }
            }
        }

        private void ShowCinemaExitHint()
        {
            if (CinemaExitHint == null)
            {
                return;
            }
            _cinemaHintAnimGen++;
            _cinemaHintTimer.Stop();

            CinemaExitHint.Visibility = Visibility.Visible;
            CinemaExitHint.BeginAnimation(OpacityProperty, null);
            CinemaExitHint.Opacity = 0.0;

            DoubleAnimation fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            CinemaExitHint.BeginAnimation(OpacityProperty, fadeIn);

            if (CinemaExitHintSlide != null)
            {
                CinemaExitHintSlide.BeginAnimation(TranslateTransform.YProperty, null);
                CinemaExitHintSlide.Y = -16.0;
                DoubleAnimation slideIn = new DoubleAnimation(-16.0, 0.0, TimeSpan.FromMilliseconds(260))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                CinemaExitHintSlide.BeginAnimation(TranslateTransform.YProperty, slideIn);
            }

            _cinemaHintTimer.Start();
        }

        private void CinemaHintTimer_Tick(object sender, EventArgs e)
        {
            _cinemaHintTimer.Stop();
            if (CinemaExitHint == null || CinemaExitHint.Visibility != Visibility.Visible)
            {
                return;
            }

            int gen = ++_cinemaHintAnimGen;
            DoubleAnimation fadeOut = new DoubleAnimation(CinemaExitHint.Opacity, 0.0, TimeSpan.FromMilliseconds(360))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };
            fadeOut.Completed += (s, args) =>
            {
                if (_cinemaHintAnimGen == gen && CinemaExitHint != null)
                {
                    CinemaExitHint.Visibility = Visibility.Collapsed;
                }
            };
            CinemaExitHint.BeginAnimation(OpacityProperty, fadeOut);
        }

        private void HideCinemaExitHint()
        {
            _cinemaHintAnimGen++;
            if (_cinemaHintTimer != null)
            {
                _cinemaHintTimer.Stop();
            }
            if (CinemaExitHint != null)
            {
                CinemaExitHint.BeginAnimation(OpacityProperty, null);
                CinemaExitHint.Opacity = 0.0;
                CinemaExitHint.Visibility = Visibility.Collapsed;
            }
        }

        private void Nav_Checked(object sender, RoutedEventArgs e)
        {
            StopHoverTrailer();
            MainViewModel vm = DataContext as MainViewModel;
            WpfRadioButton radio = sender as WpfRadioButton;
            if (vm == null || radio == null)
            {
                return;
            }

            int newIndex = 0;
            switch (radio.Name)
            {
                case "TabHome":
                    newIndex = 0;
                    vm.NavigateTo(AppTab.TabHome);
                    break;
                case "TabLiked":
                    newIndex = 1;
                    vm.NavigateTo(AppTab.TabLiked);
                    break;
                case "TabSaved":
                    newIndex = 2;
                    vm.NavigateTo(AppTab.TabSaved);
                    break;
                case "TabSettings":
                    newIndex = 3;
                    vm.NavigateTo(AppTab.TabSettings);
                    break;
                case "TabPersonalize":
                    newIndex = 4;
                    vm.NavigateTo(AppTab.TabPersonalize);
                    break;
            }
            int dir = newIndex >= _lastTabIndex ? 1 : -1;
            _lastTabIndex = newIndex;
            AnimateActiveScreen(dir);
        }

        private void AnimateActiveScreen()
        {
            AnimateActiveScreen(1);
        }

        private void AnimateActiveScreen(int direction)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (ContentHost == null || vm == null || vm.Settings.PerformanceMode)
            {
                if (ContentHost != null)
                {
                    ContentHost.Opacity = 1.0;
                }
                if (ContentHostSlide != null)
                {
                    ContentHostSlide.X = 0;
                    ContentHostSlide.Y = 0;
                }
                return;
            }
            int ms = Math.Max(160, vm.Settings.AnimationDurationMs);
            TimeSpan dur = TimeSpan.FromMilliseconds(ms);
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };

            DoubleAnimation fade = new DoubleAnimation
            {
                From = 0.0,
                To = 1.0,
                Duration = dur,
                EasingFunction = ease
            };
            ContentHost.BeginAnimation(OpacityProperty, fade);

            if (ContentHostSlide != null)
            {
                DoubleAnimation slideY = new DoubleAnimation
                {
                    From = direction >= 0 ? 18.0 : -18.0,
                    To = 0.0,
                    Duration = TimeSpan.FromMilliseconds(ms + 40),
                    EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut }
                };
                DoubleAnimation slideX = new DoubleAnimation
                {
                    From = direction >= 0 ? 14.0 : -14.0,
                    To = 0.0,
                    Duration = TimeSpan.FromMilliseconds(ms + 40),
                    EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut }
                };
                ContentHostSlide.BeginAnimation(TranslateTransform.YProperty, slideY);
                ContentHostSlide.BeginAnimation(TranslateTransform.XProperty, slideX);
            }
        }

        private void AnimateViewerOpen()
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (MediaViewerOverlay == null || vm == null || vm.Settings.PerformanceMode)
            {
                return;
            }
            TimeSpan dur = TimeSpan.FromMilliseconds(220);
            MediaViewerOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, dur)
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
            if (ViewerOpenScale != null)
            {
                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                ViewerOpenScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1.0, dur) { EasingFunction = ease });
                ViewerOpenScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1.0, dur) { EasingFunction = ease });
            }
            if (ViewerStepSlide != null)
            {
                ViewerStepSlide.X = 0;
            }
        }

        private void AnimateViewerStep(int direction)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (MediaViewerOverlay == null || ViewerStepSlide == null || vm == null || vm.Settings.PerformanceMode)
            {
                return;
            }
            TimeSpan dur = TimeSpan.FromMilliseconds(210);
            ViewerStepSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(direction >= 0 ? 48.0 : -48.0, 0.0, dur)
            {
                EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut }
            });
            if (ViewerImageHost != null && vm.IsViewerPhoto)
            {
                ViewerImageHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0.25, 1.0, dur)
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
            }
        }

        private void AnimateAchievementToastIn()
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (AchievementToastBorder == null || vm == null || vm.Settings.PerformanceMode)
            {
                return;
            }
            TimeSpan dur = TimeSpan.FromMilliseconds(420);
            BackEase back = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.55 };

            if (AchievementToastSlide != null)
            {
                AchievementToastSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(360.0, 0.0, dur) { EasingFunction = back });
            }
            if (AchievementToastScale != null)
            {
                AchievementToastScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.84, 1.0, dur) { EasingFunction = back });
                AchievementToastScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.84, 1.0, dur) { EasingFunction = back });
            }
            AchievementToastBorder.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(240)));

            if (AchievementToastGlow != null)
            {
                DoubleAnimation pulse = new DoubleAnimation(0.30, 0.90, TimeSpan.FromMilliseconds(650))
                {
                    AutoReverse = true,
                    RepeatBehavior = new RepeatBehavior(3)
                };
                AchievementToastGlow.BeginAnimation(DropShadowEffect.OpacityProperty, pulse);
            }
        }

        private void AnimateGlobalToastIn()
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (GlobalToastBorder == null || vm == null || vm.Settings.PerformanceMode)
            {
                return;
            }
            TimeSpan dur = TimeSpan.FromMilliseconds(240);
            BackEase back = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.3 };
            GlobalToastBorder.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(180)));
            if (GlobalToastSlide != null)
            {
                GlobalToastSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(26.0, 0.0, dur) { EasingFunction = back });
            }
        }

        private void AnimateScrollTopButton(bool show)
        {
            if (ScrollTopBtn == null)
            {
                return;
            }
            MainViewModel vm = DataContext as MainViewModel;
            if (vm == null || vm.Settings.PerformanceMode)
            {
                ScrollTopBtn.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                ScrollTopBtn.Opacity = show ? 1.0 : 0.0;
                return;
            }
            TimeSpan dur = TimeSpan.FromMilliseconds(200);
            if (show)
            {
                ScrollTopBtn.Visibility = Visibility.Visible;
                ScrollTopBtn.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, dur));
                if (ScrollTopScale != null)
                {
                    BackEase back = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 };
                    ScrollTopScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.6, 1.0, dur) { EasingFunction = back });
                    ScrollTopScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.6, 1.0, dur) { EasingFunction = back });
                }
            }
            else
            {
                DoubleAnimation fadeOut = new DoubleAnimation(1.0, 0.0, dur);
                fadeOut.Completed += (s, args) =>
                {
                    if (!_isScrollTopShown && ScrollTopBtn != null)
                    {
                        ScrollTopBtn.Visibility = Visibility.Collapsed;
                    }
                };
                ScrollTopBtn.BeginAnimation(OpacityProperty, fadeOut);
                if (ScrollTopScale != null)
                {
                    ScrollTopScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, 0.65, dur));
                    ScrollTopScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, 0.65, dur));
                }
            }
        }

        private static void AnimatePopBounce(UIElement element, double peakScale)
        {
            if (element == null)
            {
                return;
            }
            element.RenderTransformOrigin = new Point(0.5, 0.5);
            ScaleTransform st = element.RenderTransform as ScaleTransform;
            if (st == null)
            {
                st = new ScaleTransform(1.0, 1.0);
                element.RenderTransform = st;
            }
            TimeSpan up = TimeSpan.FromMilliseconds(95);
            DoubleAnimation ax = new DoubleAnimation(1.0, peakScale, up) { AutoReverse = true, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            DoubleAnimation ay = new DoubleAnimation(1.0, peakScale, up) { AutoReverse = true, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, ax);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, ay);
        }

        private Border FindParentCardBorder(DependencyObject element)
        {
            DependencyObject current = element;
            while (current != null)
            {
                Border b = current as Border;
                if (b != null && b.Style != null && b.DataContext is PostItem)
                {
                    return b;
                }
                current = VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        private void AnimateCardLift(FrameworkElement mediaContainer, bool hovered)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm == null || vm.Settings.PerformanceMode || mediaContainer == null)
            {
                return;
            }
            Border card = FindParentCardBorder(mediaContainer);
            if (card == null)
            {
                return;
            }
            card.RenderTransformOrigin = new Point(0.5, 0.5);
            TransformGroup tg = card.RenderTransform as TransformGroup;
            if (tg == null || tg.Children.Count < 2)
            {
                tg = new TransformGroup();
                tg.Children.Add(new ScaleTransform(1.0, 1.0));
                tg.Children.Add(new TranslateTransform(0.0, 0.0));
                card.RenderTransform = tg;
            }
            ScaleTransform sc = tg.Children[0] as ScaleTransform;
            TranslateTransform tr = tg.Children[1] as TranslateTransform;
            TimeSpan dur = TimeSpan.FromMilliseconds(180);
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            if (sc != null)
            {
                sc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(hovered ? 1.018 : 1.0, dur) { EasingFunction = ease });
                sc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(hovered ? 1.018 : 1.0, dur) { EasingFunction = ease });
            }
            if (tr != null)
            {
                tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(hovered ? -3.0 : 0.0, dur) { EasingFunction = ease });
            }
        }

        private void ApiKeyBox_PasswordChanged(object sender, RoutedEventArgs e)
        {
            if (_isSyncingApiKey)
            {
                return;
            }
            MainViewModel vm = DataContext as MainViewModel;
            if (vm != null)
            {
                vm.Home.ApiKey = ApiKeyBox.Password;
            }
        }

        private void BlurSettings_Changed(object sender, RoutedEventArgs e)
        {
            RefreshAllCardBlurs(ContentHost, true);
        }

        private void BlurSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (IsLoaded)
            {
                RefreshAllCardBlurs(ContentHost, true);
            }
        }

        private void CardMedia_Loaded(object sender, RoutedEventArgs e)
        {
            FrameworkElement container = sender as FrameworkElement;
            if (container == null)
            {
                return;
            }
            ApplyBlurToContainer(container, false, true);

            MainViewModel vm = DataContext as MainViewModel;
            if (vm != null && !vm.Settings.PerformanceMode)
            {
                Border card = FindParentCardBorder(container);
                if (card != null && card.Opacity > 0.99)
                {
                    card.RenderTransformOrigin = new Point(0.5, 0.5);
                    TransformGroup tg = new TransformGroup();
                    tg.Children.Add(new ScaleTransform(1.0, 1.0));
                    TranslateTransform tt = new TranslateTransform(0.0, 16.0);
                    tg.Children.Add(tt);
                    card.RenderTransform = tg;

                    TimeSpan dur = TimeSpan.FromMilliseconds(260);
                    CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                    card.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, dur) { EasingFunction = ease });
                    tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(16.0, 0.0, dur) { EasingFunction = ease });
                }
            }
        }

        private void CardMedia_MouseEnter(object sender, MouseEventArgs e)
        {
            FrameworkElement container = sender as FrameworkElement;
            if (container == null)
            {
                return;
            }
            ApplyBlurToContainer(container, true, false);
            AnimateCardLift(container, true);

            MainViewModel vm = DataContext as MainViewModel;
            PostItem post = container.DataContext as PostItem;
            if (vm != null && post != null && post.IsVideo &&
                vm.Settings.EnableHoverTrailer && !vm.Settings.PerformanceMode && !vm.IsViewerOpen)
            {
                _hoveredVideoContainer = container;
                _hoveredVideoPost = post;
                _hoverTrailerDelayTimer.Stop();
                _hoverTrailerDelayTimer.Start();
            }
        }

        private void CardMedia_MouseMove(object sender, MouseEventArgs e)
        {
            FrameworkElement container = sender as FrameworkElement;
            MainViewModel vm = DataContext as MainViewModel;
            if (container == null || vm == null || !vm.Settings.EnableRadialBlur || !vm.Settings.BlurEnabled || vm.Settings.PerformanceMode)
            {
                return;
            }

            Image image = container.FindName("CardImage") as Image;
            if (image == null || container.ActualWidth <= 1 || container.ActualHeight <= 1)
            {
                return;
            }

            // Reveal clear spot beneath mouse cursor while keeping corners softly blurred
            Point p = e.GetPosition(container);
            Point rel = new Point(
                Math.Max(0.0, Math.Min(1.0, p.X / container.ActualWidth)),
                Math.Max(0.0, Math.Min(1.0, p.Y / container.ActualHeight)));

            RadialGradientBrush mask = image.OpacityMask as RadialGradientBrush;
            if (mask == null)
            {
                mask = new RadialGradientBrush
                {
                    RadiusX = 0.65,
                    RadiusY = 0.65,
                    GradientStops = new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(255, 0, 0, 0), 0.0),
                        new GradientStop(Color.FromArgb(255, 0, 0, 0), 0.65),
                        new GradientStop(Color.FromArgb(145, 0, 0, 0), 1.0)
                    }
                };
                image.OpacityMask = mask;
            }
            mask.Center = rel;
            mask.GradientOrigin = rel;
        }

        private void CardMedia_MouseLeave(object sender, MouseEventArgs e)
        {
            FrameworkElement container = sender as FrameworkElement;
            if (container == null)
            {
                return;
            }
            Image image = container.FindName("CardImage") as Image;
            if (image != null && image.OpacityMask != null)
            {
                image.OpacityMask = null;
            }
            ApplyBlurToContainer(container, false, false);
            AnimateCardLift(container, false);
            if (_hoveredVideoContainer == container)
            {
                StopHoverTrailer();
            }
        }

        private void CardMedia_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            StopHoverTrailer();
            FrameworkElement fe = sender as FrameworkElement;
            MainViewModel vm = DataContext as MainViewModel;
            PostItem post = fe != null ? fe.DataContext as PostItem : null;
            if (vm == null || post == null)
            {
                return;
            }
            vm.OpenViewer(post);
            SyncViewerMedia(vm);
            e.Handled = true;
        }

        private async void HoverTrailerDelayTimer_Tick(object sender, EventArgs e)
        {
            _hoverTrailerDelayTimer.Stop();
            MainViewModel vm = DataContext as MainViewModel;
            FrameworkElement container = _hoveredVideoContainer;
            PostItem post = _hoveredVideoPost;
            if (vm == null || container == null || post == null ||
                vm.IsViewerOpen || !vm.Settings.EnableHoverTrailer || !container.IsMouseOver ||
                HoverTrailerPopup == null || HoverTrailerPlayer == null || HoverTrailerBorder == null)
            {
                return;
            }

            string localPath = !string.IsNullOrWhiteSpace(post.LocalPath) && System.IO.File.Exists(post.LocalPath)
                ? post.LocalPath
                : MediaCacheService.GetLocalVideoPathIfCached(post.FileUrl);

            if (string.IsNullOrWhiteSpace(localPath))
            {
                if (string.IsNullOrWhiteSpace(post.FileUrl))
                {
                    return;
                }
                int prefetchGen = _hoverTrailerGen;
                try
                {
                    await MediaCacheService.PrefetchPostMediaAsync(post.PreviewUrl, post.FileUrl, true, System.Threading.CancellationToken.None);
                }
                catch
                {
                    return;
                }
                if (prefetchGen != _hoverTrailerGen || vm.IsViewerOpen ||
                    _hoveredVideoPost != post || _hoveredVideoContainer != container || !container.IsMouseOver)
                {
                    return;
                }
                localPath = MediaCacheService.GetLocalVideoPathIfCached(post.FileUrl);
                if (string.IsNullOrWhiteSpace(localPath) || !System.IO.File.Exists(localPath))
                {
                    return;
                }
            }

            Uri trailerUri;
            if (!Uri.TryCreate(localPath, UriKind.Absolute, out trailerUri) || !trailerUri.IsFile || !System.IO.File.Exists(trailerUri.LocalPath))
            {
                return;
            }

            try
            {
                int gen = ++_hoverTrailerGen;
                _pendingHoverTrailerUri = trailerUri;
                HoverTrailerBorder.Width = Math.Max(80.0, container.ActualWidth);
                HoverTrailerBorder.Height = Math.Max(60.0, container.ActualHeight);
                HoverTrailerPopup.PlacementTarget = container;
                HoverTrailerPopup.HorizontalOffset = 0;
                HoverTrailerPopup.VerticalOffset = 0;
                HoverTrailerProgress.Value = 0;
                HoverTrailerPlayer.IsMuted = true;
                HoverTrailerPopup.IsOpen = true;

                Dispatcher.BeginInvoke(
                    new Action(() => StartHoverTrailerCore(trailerUri, gen)),
                    DispatcherPriority.Loaded);
            }
            catch
            {
                StopHoverTrailer();
            }
        }

        private void HoverTrailerPlayer_Loaded(object sender, RoutedEventArgs e)
        {
            if (_pendingHoverTrailerUri != null && HoverTrailerPopup != null && HoverTrailerPopup.IsOpen)
            {
                StartHoverTrailerCore(_pendingHoverTrailerUri, _hoverTrailerGen);
            }
        }

        private void StartHoverTrailerCore(Uri trailerUri, int gen)
        {
            if (gen != _hoverTrailerGen || trailerUri == null ||
                HoverTrailerPopup == null || !HoverTrailerPopup.IsOpen ||
                HoverTrailerPlayer == null || !HoverTrailerPlayer.IsLoaded ||
                PresentationSource.FromVisual(HoverTrailerPlayer) == null)
            {
                return;
            }
            _pendingHoverTrailerUri = null;
            try
            {
                try
                {
                    HoverTrailerPlayer.Stop();
                }
                catch
                {
                }
                HoverTrailerPlayer.Source = trailerUri;
                HoverTrailerPlayer.IsMuted = true;
                Dispatcher.BeginInvoke(
                    new Action(() =>
                    {
                        if (gen == _hoverTrailerGen && HoverTrailerPopup != null && HoverTrailerPopup.IsOpen &&
                            HoverTrailerPlayer != null && HoverTrailerPlayer.IsLoaded)
                        {
                            try
                            {
                                HoverTrailerPlayer.Play();
                                _hoverTrailerProgressTimer.Start();
                            }
                            catch
                            {
                                StopHoverTrailer();
                            }
                        }
                    }),
                    DispatcherPriority.Render);
            }
            catch
            {
                StopHoverTrailer();
            }
        }

        private void HoverTrailerProgressTimer_Tick(object sender, EventArgs e)
        {
            if (HoverTrailerPlayer == null || HoverTrailerProgress == null ||
                !HoverTrailerPlayer.NaturalDuration.HasTimeSpan)
            {
                return;
            }
            double total = HoverTrailerPlayer.NaturalDuration.TimeSpan.TotalSeconds;
            if (total > 0.1)
            {
                HoverTrailerProgress.Value = (HoverTrailerPlayer.Position.TotalSeconds / total) * 100.0;
            }
        }

        private void HoverTrailerPlayer_MediaEnded(object sender, RoutedEventArgs e)
        {
            if (HoverTrailerPlayer != null && HoverTrailerPopup != null && HoverTrailerPopup.IsOpen && HoverTrailerPlayer.IsLoaded)
            {
                try
                {
                    HoverTrailerPlayer.Position = TimeSpan.Zero;
                    HoverTrailerPlayer.Play();
                }
                catch
                {
                    StopHoverTrailer();
                }
            }
        }

        private void HoverTrailerPlayer_MediaFailed(object sender, ExceptionRoutedEventArgs e)
        {
            StopHoverTrailer();
        }

        private void StopHoverTrailer()
        {
            _hoverTrailerGen++;
            _pendingHoverTrailerUri = null;
            if (_hoverTrailerDelayTimer != null)
            {
                _hoverTrailerDelayTimer.Stop();
            }
            if (_hoverTrailerProgressTimer != null)
            {
                _hoverTrailerProgressTimer.Stop();
            }
            _hoveredVideoContainer = null;
            _hoveredVideoPost = null;
            if (HoverTrailerPopup != null && HoverTrailerPopup.IsOpen)
            {
                HoverTrailerPopup.IsOpen = false;
            }
            if (HoverTrailerPlayer != null)
            {
                try
                {
                    HoverTrailerPlayer.Stop();
                    HoverTrailerPlayer.Source = null;
                }
                catch
                {
                }
            }
            if (HoverTrailerProgress != null)
            {
                HoverTrailerProgress.Value = 0;
            }
        }

        private void LikeButton_Click(object sender, RoutedEventArgs e)
        {
            FrameworkElement fe = sender as FrameworkElement;
            if (fe == null || ParticlesCanvas == null)
            {
                return;
            }
            MainViewModel vm = DataContext as MainViewModel;
            if (vm != null && !vm.Settings.PerformanceMode)
            {
                AnimatePopBounce(fe, 1.38);
            }
            try
            {
                Point origin = fe.TranslatePoint(new Point(fe.ActualWidth / 2.0, fe.ActualHeight / 2.0), ParticlesCanvas);
                SpawnHeartParticles(origin);
            }
            catch
            {
            }
        }

        private void StarButton_Click(object sender, RoutedEventArgs e)
        {
            FrameworkElement fe = sender as FrameworkElement;
            MainViewModel vm = DataContext as MainViewModel;
            if (fe != null && vm != null && !vm.Settings.PerformanceMode)
            {
                AnimatePopBounce(fe, 1.42);
            }
        }

        private void SpawnHeartParticles(Point origin)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm == null || !vm.Settings.EnableLikeParticles || vm.Settings.PerformanceMode || ParticlesCanvas == null)
            {
                return;
            }

            string[] colors = { "#E11D48", "#FB7185", "#FF6B00", "#FBBF24", "#F43F5E" };
            for (int i = 0; i < 10; i++)
            {
                double angle = (Math.PI * 2.0 * i) / 10.0 + (ParticleRandom.NextDouble() - 0.5) * 0.4;
                double dist = 36.0 + ParticleRandom.NextDouble() * 44.0;
                double dx = Math.Cos(angle) * dist;
                double dy = Math.Sin(angle) * dist - 18.0;

                TextBlock p = new TextBlock
                {
                    Text = (i % 3 == 0) ? "✦" : "♥",
                    FontSize = 11 + ParticleRandom.Next(7),
                    Foreground = (Brush)new BrushConverter().ConvertFromString(colors[i % colors.Length]),
                    IsHitTestVisible = false,
                    Opacity = 1.0
                };
                Canvas.SetLeft(p, origin.X - 6);
                Canvas.SetTop(p, origin.Y - 8);
                ParticlesCanvas.Children.Add(p);

                TranslateTransform tt = new TranslateTransform();
                p.RenderTransform = tt;

                TimeSpan dur = TimeSpan.FromMilliseconds(520 + ParticleRandom.Next(180));
                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };

                tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, dx, dur) { EasingFunction = ease });
                tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, dy, dur) { EasingFunction = ease });

                DoubleAnimation fade = new DoubleAnimation(1.0, 0.0, dur) { EasingFunction = ease };
                fade.Completed += (s, args) => { ParticlesCanvas.Children.Remove(p); };
                p.BeginAnimation(OpacityProperty, fade);
            }
        }

        private void RandomPostBtn_Click(object sender, RoutedEventArgs e)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm == null)
            {
                return;
            }
            SaveCurrentViewerVideoPosition();
            vm.PickRandomPost();
            SyncViewerMedia(vm);
        }

        private void ViewerBackdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource != sender)
            {
                return;
            }
            MainViewModel vm = DataContext as MainViewModel;
            if (vm != null)
            {
                CloseViewerAndStopMedia(vm);
            }
        }

        private void ViewerClose_Click(object sender, RoutedEventArgs e)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm != null)
            {
                CloseViewerAndStopMedia(vm);
            }
        }

        private void ViewerPrev_Click(object sender, RoutedEventArgs e)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm != null)
            {
                vm.StepViewer(-1);
                SyncViewerMedia(vm);
                AnimateViewerStep(-1);
            }
        }

        private void ViewerNext_Click(object sender, RoutedEventArgs e)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm != null)
            {
                vm.StepViewer(1);
                SyncViewerMedia(vm);
                AnimateViewerStep(1);
            }
        }

        private void SaveCurrentViewerVideoPosition()
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm != null && ViewerPlayerControl != null && _currentViewerVideoId > 0)
            {
                double secs = ViewerPlayerControl.GetCurrentPositionSeconds();
                vm.SaveVideoPosition(_currentViewerVideoId, secs);
                _currentViewerVideoId = 0;
            }
        }

        private void CloseViewerAndStopMedia(MainViewModel vm)
        {
            SaveCurrentViewerVideoPosition();
            ResetViewerZoom();
            if (ViewerPlayerControl != null)
            {
                ViewerPlayerControl.LoadMedia(string.Empty);
            }
            vm.BottomProgressPercent = 0;
            vm.CloseViewer();
        }

        private void SyncViewerMedia(MainViewModel vm)
        {
            SaveCurrentViewerVideoPosition();
            StopHoverTrailer();
            ResetViewerZoom();
            if (ViewerPlayerControl == null)
            {
                return;
            }
            ViewerPlayerControl.EnableDirectMp4Streaming = vm.Settings.EnableDirectMp4Streaming;
            ViewerPlayerControl.AutoPlayNext = vm.Settings.AutoPlayNextVideo;
            ViewerPlayerControl.SetDefaultVolume(vm.Settings.DefaultVideoVolume);
            ViewerPlayerControl.SetSelectedVideoQuality(vm.Settings.PreferredVideoQuality);

            if (vm.IsViewerVideo && vm.ViewerPost != null && !string.IsNullOrWhiteSpace(vm.ViewerMediaSource))
            {
                _currentViewerVideoId = vm.ViewerPost.Id;
                ViewerPlayerControl.InitialPositionSeconds = vm.GetSavedVideoPosition(vm.ViewerPost.Id);
                ViewerPlayerControl.LoadMedia(vm.ViewerMediaSource);
            }
            else
            {
                _currentViewerVideoId = 0;
                ViewerPlayerControl.InitialPositionSeconds = 0;
                ViewerPlayerControl.LoadMedia(string.Empty);
                vm.BottomProgressPercent = 0;
            }
        }

        private void ViewerPlayerControl_VideoQualityChanged(VideoStreamQuality quality)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm == null)
            {
                return;
            }
            string prevSource = vm.ViewerMediaSource;
            double currentPos = ViewerPlayerControl != null ? ViewerPlayerControl.GetCurrentPositionSeconds() : 0.0;
            vm.Settings.SetVideoQuality(quality);

            string qualityLabel = MediaCacheService.IsTurboStreamEnabled
                ? "TURBO (мин. битрейт · 6 потоков)"
                : (quality == VideoStreamQuality.P480
                    ? "480p (эконом · 1 поток)"
                    : (quality == VideoStreamQuality.P720 ? "720p (2 потока)" : "1080p (4 потока)"));

            bool hasVariants = vm.ViewerPost != null && vm.ViewerPost.HasMultipleVideoQualities;
            string nextSource = vm.ViewerMediaSource;

            if (ViewerPlayerControl != null && vm.IsViewerVideo && !string.IsNullOrWhiteSpace(nextSource) &&
                !string.Equals(prevSource, nextSource, StringComparison.OrdinalIgnoreCase))
            {
                ViewerPlayerControl.InitialPositionSeconds = currentPos;
                ViewerPlayerControl.LoadMedia(nextSource);
                vm.ShowViewerToast("Видеопоток: " + qualityLabel);
            }
            else
            {
                vm.ShowViewerToast(hasVariants
                    ? ("Видеопоток: " + qualityLabel)
                    : ("Профиль загрузки: " + qualityLabel + " (у источника один MP4)"));
            }
        }

        private void ViewerPlayerControl_MediaEndedAutoAdvance()
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm == null || !vm.IsViewerOpen || !vm.Settings.AutoPlayNextVideo)
            {
                return;
            }
            vm.StepViewer(1);
            SyncViewerMedia(vm);
            vm.ShowViewerToast("Автопереход: следующее видео");
        }

        private void ViewerCollectionBtn_Click(object sender, RoutedEventArgs e)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm != null)
            {
                vm.RefreshViewerCollectionItems();
            }
            if (ViewerCollectionPopup != null)
            {
                ViewerCollectionPopup.IsOpen = !ViewerCollectionPopup.IsOpen;
            }
        }

        private void ViewerZoomIn_Click(object sender, RoutedEventArgs e)
        {
            SetViewerZoom(_viewerZoom + 0.5);
        }

        private void ViewerZoomOut_Click(object sender, RoutedEventArgs e)
        {
            SetViewerZoom(_viewerZoom - 0.5);
        }

        private void ViewerZoomReset_Click(object sender, RoutedEventArgs e)
        {
            ResetViewerZoom();
        }

        private void ResetViewerZoom()
        {
            _viewerZoom = 1.0;
            _isPanningImage = false;
            if (ViewerImageHost != null && ViewerImageHost.IsMouseCaptured)
            {
                ViewerImageHost.ReleaseMouseCapture();
            }
            if (ViewerZoomScale != null)
            {
                ViewerZoomScale.ScaleX = 1.0;
                ViewerZoomScale.ScaleY = 1.0;
            }
            if (ViewerZoomTranslate != null)
            {
                ViewerZoomTranslate.X = 0.0;
                ViewerZoomTranslate.Y = 0.0;
            }
            UpdateViewerZoomUi();
        }

        private void SetViewerZoom(double targetZoom)
        {
            double clamped = Math.Max(1.0, Math.Min(5.0, targetZoom));
            _viewerZoom = clamped;
            if (ViewerZoomScale != null)
            {
                ViewerZoomScale.ScaleX = clamped;
                ViewerZoomScale.ScaleY = clamped;
            }
            if (clamped <= 1.01 && ViewerZoomTranslate != null)
            {
                ViewerZoomTranslate.X = 0.0;
                ViewerZoomTranslate.Y = 0.0;
            }
            else
            {
                ClampViewerPan();
            }
            UpdateViewerZoomUi();
        }

        private void ClampViewerPan()
        {
            if (ViewerImageHost == null || ViewerZoomTranslate == null)
            {
                return;
            }
            double maxX = Math.Max(0.0, (ViewerImageHost.ActualWidth * (_viewerZoom - 1.0)) / 2.0);
            double maxY = Math.Max(0.0, (ViewerImageHost.ActualHeight * (_viewerZoom - 1.0)) / 2.0);
            ViewerZoomTranslate.X = Math.Max(-maxX, Math.Min(maxX, ViewerZoomTranslate.X));
            ViewerZoomTranslate.Y = Math.Max(-maxY, Math.Min(maxY, ViewerZoomTranslate.Y));
        }

        private void UpdateViewerZoomUi()
        {
            string pct = (int)Math.Round(_viewerZoom * 100.0) + "%";
            if (ViewerZoomResetBtn != null)
            {
                ViewerZoomResetBtn.Content = pct;
            }
            if (ViewerZoomBadgeText != null)
            {
                ViewerZoomBadgeText.Text = pct;
            }
            if (ViewerZoomBadge != null && _viewerZoom <= 1.01)
            {
                ViewerZoomBadge.Visibility = Visibility.Collapsed;
            }
            if (ViewerImageHost != null)
            {
                ViewerImageHost.Cursor = _viewerZoom > 1.01 ? Cursors.SizeAll : Cursors.Arrow;
            }
        }

        private void ViewerImageHost_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            double step = e.Delta > 0 ? 0.25 : -0.25;
            double oldZoom = _viewerZoom;
            double nextZoom = Math.Max(1.0, Math.Min(5.0, oldZoom + step));
            if (Math.Abs(nextZoom - oldZoom) < 0.001)
            {
                return;
            }

            if (ViewerImageHost != null && ViewerZoomTranslate != null && nextZoom > 1.01)
            {
                Point p = e.GetPosition(ViewerImageHost);
                double cx = ViewerImageHost.ActualWidth / 2.0;
                double cy = ViewerImageHost.ActualHeight / 2.0;
                double ratio = nextZoom / oldZoom;
                ViewerZoomTranslate.X = (ViewerZoomTranslate.X - (p.X - cx)) * ratio + (p.X - cx);
                ViewerZoomTranslate.Y = (ViewerZoomTranslate.Y - (p.Y - cy)) * ratio + (p.Y - cy);
            }

            SetViewerZoom(nextZoom);
            e.Handled = true;
        }

        private void ViewerImageHost_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                if (_viewerZoom > 1.05)
                {
                    ResetViewerZoom();
                }
                else
                {
                    SetViewerZoom(2.5);
                }
                e.Handled = true;
                return;
            }

            if (_viewerZoom > 1.01 && ViewerImageHost != null && ViewerZoomTranslate != null)
            {
                _isPanningImage = true;
                _panStartPoint = e.GetPosition(this);
                _panStartTranslate = new Point(ViewerZoomTranslate.X, ViewerZoomTranslate.Y);
                ViewerImageHost.CaptureMouse();
                e.Handled = true;
            }
        }

        private void ViewerImageHost_MouseMove(object sender, MouseEventArgs e)
        {
            if (ViewerImageHost != null && ViewerZoomBadge != null)
            {
                if (_viewerZoom > 1.01)
                {
                    Point hp = e.GetPosition(ViewerImageHost);
                    ViewerZoomBadge.Margin = new Thickness(hp.X + 16, hp.Y + 16, 0, 0);
                    ViewerZoomBadge.Visibility = Visibility.Visible;
                }
                else
                {
                    ViewerZoomBadge.Visibility = Visibility.Collapsed;
                }
            }

            if (!_isPanningImage || ViewerZoomTranslate == null)
            {
                return;
            }
            Point current = e.GetPosition(this);
            ViewerZoomTranslate.X = _panStartTranslate.X + (current.X - _panStartPoint.X);
            ViewerZoomTranslate.Y = _panStartTranslate.Y + (current.Y - _panStartPoint.Y);
            ClampViewerPan();
        }

        private void ViewerImageHost_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_isPanningImage)
            {
                _isPanningImage = false;
                if (ViewerImageHost != null && ViewerImageHost.IsMouseCaptured)
                {
                    ViewerImageHost.ReleaseMouseCapture();
                }
                e.Handled = true;
            }
        }

        private void ViewerImageHost_LostMouseCapture(object sender, MouseEventArgs e)
        {
            _isPanningImage = false;
        }

        private void RefreshAllCardBlurs(DependencyObject root, bool instant)
        {
            if (root == null)
            {
                return;
            }
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                FrameworkElement fe = child as FrameworkElement;
                if (fe != null && string.Equals(fe.Name, "CardMediaHost", StringComparison.Ordinal))
                {
                    ApplyBlurToContainer(fe, fe.IsMouseOver, instant);
                }
                else
                {
                    RefreshAllCardBlurs(child, instant);
                }
            }
        }

        private void ApplyBlurToContainer(FrameworkElement container, bool isHovered, bool instant)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm == null)
            {
                return;
            }

            bool isVideo = container.Tag is bool && (bool)container.Tag;
            bool shouldBlur = !vm.Settings.PerformanceMode &&
                              vm.Settings.BlurEnabled &&
                              (isVideo ? vm.Settings.BlurVideos : vm.Settings.BlurPhotos);

            // Map 0-100 strength scale to 0-26px radius (crisp privacy blur, dramatically lighter GPU cost)
            double clampedStrength = Math.Max(0.0, Math.Min(100.0, vm.Settings.BlurRadius));
            double targetRadius = (shouldBlur && !isHovered) ? (clampedStrength / 100.0) * 26.0 : 0.0;
            int durationMs = instant ? 0 : vm.Settings.AnimationDurationMs;

            Image image = container.FindName("CardImage") as Image;
            if (image == null)
            {
                return;
            }

            // Detach shader completely when blur is disabled -> zero GPU cost when off!
            if (targetRadius <= 0.0 && (instant || durationMs <= 0 || vm.Settings.PerformanceMode))
            {
                image.Effect = null;
                return;
            }

            BlurEffect effect = image.Effect as BlurEffect;
            if (effect == null)
            {
                if (targetRadius <= 0.0)
                {
                    return;
                }
                effect = new BlurEffect
                {
                    Radius = targetRadius,
                    RenderingBias = RenderingBias.Performance
                };
                image.Effect = effect;
                return;
            }

            if (durationMs <= 0 || vm.Settings.PerformanceMode)
            {
                effect.BeginAnimation(BlurEffect.RadiusProperty, null);
                effect.Radius = targetRadius;
                if (targetRadius <= 0.0)
                {
                    image.Effect = null;
                }
                return;
            }

            DoubleAnimation animation = new DoubleAnimation
            {
                To = targetRadius,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            animation.Completed += (s, args) =>
            {
                if (targetRadius <= 0.0 && image.Effect == effect && effect.Radius <= 0.5)
                {
                    image.Effect = null;
                }
            };
            effect.BeginAnimation(BlurEffect.RadiusProperty, animation);
        }
    }
}
