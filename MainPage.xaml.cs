using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SpotMobile1703.Models;
using SpotMobile1703.Services;
using Windows.Media;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage;
using Windows.System;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;

namespace SpotMobile1703
{
    public sealed partial class MainPage : Page
    {
        private readonly SpotifyService _spotify = new SpotifyService();
        private readonly MediaPlayer _player = new MediaPlayer();
        private readonly DispatcherTimer _progressTimer = new DispatcherTimer();
        private List<SpotifyTrack> _queue = new List<SpotifyTrack>();
        private int _currentIndex = -1;
        private bool _isPlaying = false;

        public MainPage()
        {
            this.InitializeComponent();
            SetupPlayerAndControls();
            LoadSavedToken();
        }

        private void SetupPlayerAndControls()
        {
            _player.MediaEnded += Player_MediaEnded;
            _progressTimer.Interval = TimeSpan.FromMilliseconds(500);
            _progressTimer.Tick += ProgressTimer_Tick;

            var smtc = _player.SystemMediaTransportControls;
            smtc.IsPlayEnabled = true;
            smtc.IsPauseEnabled = true;
            smtc.IsNextEnabled = true;
            smtc.IsPreviousEnabled = true;
            smtc.ButtonPressed += Smtc_ButtonPressed;

            AttachTiltEffect(PrevBtn);
            AttachTiltEffect(PlayPauseBtn);
            AttachTiltEffect(NextBtn);
        }

        private static void AttachTiltEffect(FrameworkElement element)
        {
            element.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
            var transform = new CompositeTransform();
            element.RenderTransform = transform;

            element.PointerPressed += (s, e) =>
            {
                transform.ScaleX = 0.94;
                transform.ScaleY = 0.94;
            };
            element.PointerReleased += (s, e) =>
            {
                transform.ScaleX = 1.0;
                transform.ScaleY = 1.0;
            };
            element.PointerExited += (s, e) =>
            {
                transform.ScaleX = 1.0;
                transform.ScaleY = 1.0;
            };
        }

        private async void LoadSavedToken()
        {
            var settings = ApplicationData.Current.LocalSettings;
            if (settings.Values.TryGetValue("SpotifyToken", out object tokenObj) && tokenObj is string token && !string.IsNullOrEmpty(token))
            {
                TokenBox.Password = token;
                _spotify.SetToken(token);
                StatusText.Text = "Token loaded. Syncing...";
                await InitializeSessionAsync();
            }
            else
            {
                MainPivot.SelectedIndex = 5; // settings
                StatusText.Text = "Paste your Spotify token in settings.";
            }
        }

        private async Task InitializeSessionAsync()
        {
            try
            {
                var user = await _spotify.GetCurrentUserAsync();
                if (user != null)
                {
                    ProfileNameText.Text = user.DisplayName;
                    ProfilePlanText.Text = $"Spotify {user.Product.ToUpperInvariant()}";
                }
                await LoadHomeAsync();
                await LoadPlaylistsAsync();
                await LoadDevicesAsync();
                StatusText.Text = "Ready.";
            }
            catch (Exception ex)
            {
                StatusText.Text = ex.Message;
            }
        }

        private async void SaveToken_Click(object sender, RoutedEventArgs e)
        {
            var token = TokenBox.Password.Trim();
            ApplicationData.Current.LocalSettings.Values["SpotifyToken"] = token;
            _spotify.SetToken(token);
            if (string.IsNullOrEmpty(token))
            {
                ProfileNameText.Text = "Not signed in";
                ProfilePlanText.Text = "Paste a Spotify OAuth token below";
                StatusText.Text = "Token cleared.";
                return;
            }

            StatusText.Text = "Verifying token...";
            await InitializeSessionAsync();
            MainPivot.SelectedIndex = 1; // home
        }

        private void SetPlayingVisuals(bool playing)
        {
            _isPlaying = playing;
            PlayPauseBtn.Content = playing ? "⏸" : "▶";
            if (playing)
            {
                EqualizerStoryboard.Begin();
                AlbumPulseStoryboard.Begin();
                _progressTimer.Start();
            }
            else
            {
                EqualizerStoryboard.Stop();
                AlbumPulseStoryboard.Stop();
                _progressTimer.Stop();
            }
        }

        private void UpdateNowPlayingUI(SpotifyTrack track)
        {
            if (track == null) return;
            NowPlayingTitle.Text = track.Name;
            NowPlayingArtist.Text = track.Artist;
            NowPlayingAlbum.Text = track.Album;

            if (!string.IsNullOrEmpty(track.ImageUrl))
            {
                var img = new BitmapImage(new Uri(track.ImageUrl));
                NowPlayingArt.Source = img;
                BackdropArt.Source = img;
                BackdropFadeStoryboard.Begin();
            }

            TrackChangeStoryboard.Begin();

            var updater = _player.SystemMediaTransportControls.DisplayUpdater;
            updater.Type = MediaPlaybackType.Music;
            updater.MusicProperties.Title = track.Name;
            updater.MusicProperties.Artist = track.Artist;
            updater.MusicProperties.AlbumTitle = track.Album;
            updater.Update();
        }

        private async Task PlayTrackAtIndexAsync(int index)
        {
            if (_queue == null || index < 0 || index >= _queue.Count) return;
            _currentIndex = index;
            var track = _queue[index];
            UpdateNowPlayingUI(track);

            if (ConnectToggle.IsOn)
            {
                try
                {
                    var deviceId = (DevicesCombo.SelectedItem as SpotifyDevice)?.Id;
                    var ok = await _spotify.PlayOnConnectDeviceAsync(track.Uri, deviceId);
                    SetPlayingVisuals(ok);
                    StatusText.Text = ok ? $"Connect: {track.Name}" : "No active Spotify Connect device.";
                    if (ok) MainPivot.SelectedIndex = 0;
                }
                catch (Exception ex)
                {
                    StatusText.Text = ex.Message;
                }
            }
            else
            {
                if (string.IsNullOrEmpty(track.PreviewUrl))
                {
                    StatusText.Text = $"No 30s preview for '{track.Name}'.";
                    return;
                }

                _player.Source = MediaSource.CreateFromUri(new Uri(track.PreviewUrl));
                _player.Play();
                SetPlayingVisuals(true);
                StatusText.Text = $"Playing preview: {track.Name}";
                MainPivot.SelectedIndex = 0;
            }
        }

        private async void Player_MediaEnded(MediaPlayer sender, object args)
        {
            await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, async () =>
            {
                for (int i = _currentIndex + 1; i < _queue.Count; i++)
                {
                    if (!string.IsNullOrEmpty(_queue[i].PreviewUrl))
                    {
                        await PlayTrackAtIndexAsync(i);
                        return;
                    }
                }
                SetPlayingVisuals(false);
                PlaybackProgress.Value = 0;
            });
        }

        private void ProgressTimer_Tick(object sender, object e)
        {
            if (ConnectToggle.IsOn || _player.PlaybackSession == null) return;
            var duration = _player.PlaybackSession.NaturalDuration;
            var position = _player.PlaybackSession.Position;
            if (duration.TotalSeconds > 0)
            {
                PlaybackProgress.Value = (position.TotalSeconds / duration.TotalSeconds) * 100.0;
                ElapsedTimeText.Text = $"{(int)position.TotalMinutes}:{position.Seconds:D2}";
                TotalTimeText.Text = $"{(int)duration.TotalMinutes}:{duration.Seconds:D2}";
            }
        }

        private async void Smtc_ButtonPressed(SystemMediaTransportControls sender, SystemMediaTransportControlsButtonPressedEventArgs args)
        {
            await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, async () =>
            {
                if (args.Button == SystemMediaTransportControlsButton.Play || args.Button == SystemMediaTransportControlsButton.Pause)
                    PlayPause_Click(null, null);
                else if (args.Button == SystemMediaTransportControlsButton.Next)
                    await PlayNextAsync();
                else if (args.Button == SystemMediaTransportControlsButton.Previous)
                    await PlayPreviousAsync();
            });
        }

        private void ConnectToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (ModeBadge != null)
            {
                ModeBadge.Text = ConnectToggle.IsOn ? " • CONNECT" : " • PREVIEW";
            }
            if (ConnectPanel != null)
            {
                ConnectPanel.Visibility = ConnectToggle.IsOn ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private async void RefreshHome_Click(object sender, RoutedEventArgs e) => await LoadHomeAsync();

        private async Task LoadHomeAsync()
        {
            if (!_spotify.HasToken) return;
            var tracks = await _spotify.GetRecentlyPlayedAsync();
            HomeGrid.ItemsSource = tracks;
        }

        private async void RefreshPlaylists_Click(object sender, RoutedEventArgs e) => await LoadPlaylistsAsync();

        private async Task LoadPlaylistsAsync()
        {
            if (!_spotify.HasToken) return;
            var playlists = await _spotify.GetUserPlaylistsAsync();
            PlaylistsList.ItemsSource = playlists;
        }

        private async void PlaylistsList_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (!(e.ClickedItem is SpotifyPlaylist playlist)) return;
            try
            {
                StatusText.Text = $"Loading {playlist.Name}...";
                var tracks = await _spotify.GetPlaylistTracksAsync(playlist.Id);
                PlaylistTracksList.ItemsSource = tracks;
                PlaylistsList.Visibility = Visibility.Collapsed;
                RefreshPlaylistsBtn.Visibility = Visibility.Collapsed;
                PlaylistTracksList.Visibility = Visibility.Visible;
                BackToPlaylistsBtn.Visibility = Visibility.Visible;
                StatusText.Text = $"{playlist.Name} ({tracks.Count} tracks)";
            }
            catch (Exception ex)
            {
                StatusText.Text = ex.Message;
            }
        }

        private void BackToPlaylists_Click(object sender, RoutedEventArgs e)
        {
            PlaylistTracksList.Visibility = Visibility.Collapsed;
            BackToPlaylistsBtn.Visibility = Visibility.Collapsed;
            PlaylistsList.Visibility = Visibility.Visible;
            RefreshPlaylistsBtn.Visibility = Visibility.Visible;
        }

        private async void RefreshDevices_Click(object sender, RoutedEventArgs e) => await LoadDevicesAsync();

        private async Task LoadDevicesAsync()
        {
            if (!_spotify.HasToken) return;
            var devices = await _spotify.GetDevicesAsync();
            DevicesCombo.ItemsSource = devices;
            var active = devices.FirstOrDefault(d => d.IsActive) ?? devices.FirstOrDefault();
            if (active != null) DevicesCombo.SelectedItem = active;
        }

        private async void SyncConnect_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var state = await _spotify.GetCurrentPlaybackAsync();
                if (state?.Track != null)
                {
                    UpdateNowPlayingUI(state.Track);
                    SetPlayingVisuals(state.IsPlaying);
                    StatusText.Text = $"Synced: {state.DeviceName}";
                }
                else
                {
                    StatusText.Text = "No active Connect playback.";
                }
            }
            catch (Exception ex)
            {
                StatusText.Text = ex.Message;
            }
        }

        private async void Search_Click(object sender, RoutedEventArgs e) => await RunSearchAsync();

        private async void SearchBox_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Enter) await RunSearchAsync();
        }

        private async Task RunSearchAsync()
        {
            if (!_spotify.HasToken)
            {
                StatusText.Text = "Paste a Spotify token in settings first.";
                MainPivot.SelectedIndex = 5;
                return;
            }

            try
            {
                StatusText.Text = "Searching...";
                var tracks = await _spotify.SearchTracksAsync(SearchBox.Text);
                SearchList.ItemsSource = tracks;
                StatusText.Text = $"Found {tracks.Count} tracks.";
            }
            catch (Exception ex)
            {
                StatusText.Text = ex.Message;
            }
        }

        private async void Liked_Click(object sender, RoutedEventArgs e)
        {
            if (!_spotify.HasToken)
            {
                StatusText.Text = "Paste a Spotify token in settings first.";
                MainPivot.SelectedIndex = 5;
                return;
            }

            try
            {
                StatusText.Text = "Loading liked songs...";
                var tracks = await _spotify.GetSavedTracksAsync();
                LikedList.ItemsSource = tracks;
                StatusText.Text = $"Loaded {tracks.Count} liked songs.";
            }
            catch (Exception ex)
            {
                StatusText.Text = ex.Message;
            }
        }

        private async void HomeGrid_ItemClick(object sender, ItemClickEventArgs e) => await PlayFromSourceAsync(HomeGrid.ItemsSource as List<SpotifyTrack>, e.ClickedItem as SpotifyTrack);
        private async void PlaylistTracksList_ItemClick(object sender, ItemClickEventArgs e) => await PlayFromSourceAsync(PlaylistTracksList.ItemsSource as List<SpotifyTrack>, e.ClickedItem as SpotifyTrack);
        private async void SearchList_ItemClick(object sender, ItemClickEventArgs e) => await PlayFromSourceAsync(SearchList.ItemsSource as List<SpotifyTrack>, e.ClickedItem as SpotifyTrack);
        private async void LikedList_ItemClick(object sender, ItemClickEventArgs e) => await PlayFromSourceAsync(LikedList.ItemsSource as List<SpotifyTrack>, e.ClickedItem as SpotifyTrack);

        private async Task PlayFromSourceAsync(List<SpotifyTrack> source, SpotifyTrack clicked)
        {
            if (source == null || clicked == null) return;
            _queue = source;
            var idx = _queue.IndexOf(clicked);
            await PlayTrackAtIndexAsync(idx >= 0 ? idx : 0);
        }

        private async void PlayPause_Click(object sender, RoutedEventArgs e)
        {
            if (ConnectToggle.IsOn)
            {
                var deviceId = (DevicesCombo.SelectedItem as SpotifyDevice)?.Id;
                await _spotify.ControlPlaybackAsync(_isPlaying ? "pause" : "play", deviceId);
                SetPlayingVisuals(!_isPlaying);
            }
            else
            {
                if (_isPlaying)
                {
                    _player.Pause();
                    SetPlayingVisuals(false);
                }
                else
                {
                    _player.Play();
                    SetPlayingVisuals(true);
                }
            }
        }

        private async void Next_Click(object sender, RoutedEventArgs e) => await PlayNextAsync();
        private async void Prev_Click(object sender, RoutedEventArgs e) => await PlayPreviousAsync();

        private async Task PlayNextAsync()
        {
            if (ConnectToggle.IsOn)
            {
                var deviceId = (DevicesCombo.SelectedItem as SpotifyDevice)?.Id;
                await _spotify.ControlPlaybackAsync("next", deviceId);
            }
            else if (_currentIndex + 1 < _queue.Count)
            {
                await PlayTrackAtIndexAsync(_currentIndex + 1);
            }
        }

        private async Task PlayPreviousAsync()
        {
            if (ConnectToggle.IsOn)
            {
                var deviceId = (DevicesCombo.SelectedItem as SpotifyDevice)?.Id;
                await _spotify.ControlPlaybackAsync("previous", deviceId);
            }
            else if (_currentIndex - 1 >= 0)
            {
                await PlayTrackAtIndexAsync(_currentIndex - 1);
            }
        }
    }
}
