using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SpotMobile1703.Models;
using Windows.Data.Json;
using Windows.Web.Http;
using Windows.Web.Http.Headers;

namespace SpotMobile1703.Services
{
    public class SpotifyService
    {
        private readonly HttpClient _http = new HttpClient();
        private string _token = string.Empty;

        public void SetToken(string token)
        {
            _token = (token ?? string.Empty).Trim();
            _http.DefaultRequestHeaders.Authorization = string.IsNullOrEmpty(_token)
                ? null
                : new HttpCredentialsHeaderValue("Bearer", _token);
        }

        public bool HasToken => !string.IsNullOrEmpty(_token);

        public async Task<SpotifyUser> GetCurrentUserAsync()
        {
            if (!HasToken) return null;
            var json = await GetJsonAsync("https://api.spotify.com/v1/me");
            var root = JsonObject.Parse(json);
            return new SpotifyUser
            {
                Id = GetString(root, "id"),
                DisplayName = GetString(root, "display_name", "Spotify User"),
                Product = GetString(root, "product", "free")
            };
        }

        public async Task<List<SpotifyTrack>> SearchTracksAsync(string query)
        {
            var results = new List<SpotifyTrack>();
            if (!HasToken || string.IsNullOrWhiteSpace(query)) return results;

            var url = $"https://api.spotify.com/v1/search?q={Uri.EscapeDataString(query)}&type=track&limit=25";
            var json = await GetJsonAsync(url);
            var root = JsonObject.Parse(json);
            if (!root.ContainsKey("tracks") || root["tracks"].ValueType != JsonValueType.Object) return results;

            var items = root.GetNamedObject("tracks").GetNamedArray("items");
            foreach (var itemVal in items)
            {
                if (itemVal.ValueType == JsonValueType.Object)
                {
                    results.Add(ParseTrack(itemVal.GetObject()));
                }
            }
            return results;
        }

        public async Task<List<SpotifyTrack>> GetSavedTracksAsync()
        {
            var results = new List<SpotifyTrack>();
            if (!HasToken) return results;

            var json = await GetJsonAsync("https://api.spotify.com/v1/me/tracks?limit=30");
            var root = JsonObject.Parse(json);
            if (!root.ContainsKey("items") || root["items"].ValueType != JsonValueType.Array) return results;

            foreach (var itemVal in root.GetNamedArray("items"))
            {
                if (itemVal.ValueType != JsonValueType.Object) continue;
                var obj = itemVal.GetObject();
                if (obj.ContainsKey("track") && obj["track"].ValueType == JsonValueType.Object)
                {
                    results.Add(ParseTrack(obj.GetNamedObject("track")));
                }
            }
            return results;
        }

        public async Task<List<SpotifyTrack>> GetRecentlyPlayedAsync()
        {
            var results = new List<SpotifyTrack>();
            if (!HasToken) return results;

            var json = await GetJsonAsync("https://api.spotify.com/v1/me/player/recently-played?limit=16");
            var root = JsonObject.Parse(json);
            if (!root.ContainsKey("items") || root["items"].ValueType != JsonValueType.Array) return results;

            var seen = new HashSet<string>();
            foreach (var itemVal in root.GetNamedArray("items"))
            {
                if (itemVal.ValueType != JsonValueType.Object) continue;
                var obj = itemVal.GetObject();
                if (obj.ContainsKey("track") && obj["track"].ValueType == JsonValueType.Object)
                {
                    var track = ParseTrack(obj.GetNamedObject("track"));
                    if (!string.IsNullOrEmpty(track.Id) && seen.Add(track.Id))
                    {
                        results.Add(track);
                    }
                }
            }
            return results;
        }

        public async Task<List<SpotifyPlaylist>> GetUserPlaylistsAsync()
        {
            var results = new List<SpotifyPlaylist>();
            if (!HasToken) return results;

            var json = await GetJsonAsync("https://api.spotify.com/v1/me/playlists?limit=30");
            var root = JsonObject.Parse(json);
            if (!root.ContainsKey("items") || root["items"].ValueType != JsonValueType.Array) return results;

            foreach (var itemVal in root.GetNamedArray("items"))
            {
                if (itemVal.ValueType != JsonValueType.Object) continue;
                var item = itemVal.GetObject();

                string ownerName = "Spotify";
                if (item.ContainsKey("owner") && item["owner"].ValueType == JsonValueType.Object)
                {
                    ownerName = GetString(item.GetNamedObject("owner"), "display_name", "Spotify");
                }

                int trackCount = 0;
                if (item.ContainsKey("tracks") && item["tracks"].ValueType == JsonValueType.Object)
                {
                    trackCount = GetInt(item.GetNamedObject("tracks"), "total");
                }

                results.Add(new SpotifyPlaylist
                {
                    Id = GetString(item, "id"),
                    Name = GetString(item, "name", "Untitled"),
                    Owner = ownerName,
                    ImageUrl = GetFirstImageUrl(item),
                    TrackCount = trackCount
                });
            }
            return results;
        }

        public async Task<List<SpotifyTrack>> GetPlaylistTracksAsync(string playlistId)
        {
            var results = new List<SpotifyTrack>();
            if (!HasToken || string.IsNullOrEmpty(playlistId)) return results;

            var json = await GetJsonAsync($"https://api.spotify.com/v1/playlists/{Uri.EscapeDataString(playlistId)}/tracks?limit=50");
            var root = JsonObject.Parse(json);
            if (!root.ContainsKey("items") || root["items"].ValueType != JsonValueType.Array) return results;

            foreach (var itemVal in root.GetNamedArray("items"))
            {
                if (itemVal.ValueType != JsonValueType.Object) continue;
                var obj = itemVal.GetObject();
                if (obj.ContainsKey("track") && obj["track"].ValueType == JsonValueType.Object)
                {
                    results.Add(ParseTrack(obj.GetNamedObject("track")));
                }
            }
            return results;
        }

        public async Task<List<SpotifyDevice>> GetDevicesAsync()
        {
            var results = new List<SpotifyDevice>();
            if (!HasToken) return results;

            var json = await GetJsonAsync("https://api.spotify.com/v1/me/player/devices");
            var root = JsonObject.Parse(json);
            if (!root.ContainsKey("devices") || root["devices"].ValueType != JsonValueType.Array) return results;

            foreach (var itemVal in root.GetNamedArray("devices"))
            {
                if (itemVal.ValueType != JsonValueType.Object) continue;
                var d = itemVal.GetObject();
                results.Add(new SpotifyDevice
                {
                    Id = GetString(d, "id"),
                    Name = GetString(d, "name", "Unknown Device"),
                    Type = GetString(d, "type", "Computer"),
                    IsActive = d.ContainsKey("is_active") && d["is_active"].ValueType == JsonValueType.Boolean && d.GetNamedBoolean("is_active"),
                    VolumePercent = GetInt(d, "volume_percent", 50)
                });
            }
            return results;
        }

        public async Task<PlaybackStateInfo> GetCurrentPlaybackAsync()
        {
            if (!HasToken) return null;
            var response = await _http.GetAsync(new Uri("https://api.spotify.com/v1/me/player"));
            if ((int)response.StatusCode == 204) return null;
            if (!response.IsSuccessStatusCode)
            {
                throw new Exception($"Spotify API error: {(int)response.StatusCode} {response.ReasonPhrase}");
            }

            var json = await response.Content.ReadAsStringAsync();
            if (string.IsNullOrWhiteSpace(json)) return null;
            var root = JsonObject.Parse(json);

            SpotifyTrack track = null;
            if (root.ContainsKey("item") && root["item"].ValueType == JsonValueType.Object)
            {
                track = ParseTrack(root.GetNamedObject("item"));
            }

            string deviceName = string.Empty;
            if (root.ContainsKey("device") && root["device"].ValueType == JsonValueType.Object)
            {
                deviceName = GetString(root.GetNamedObject("device"), "name");
            }

            return new PlaybackStateInfo
            {
                IsPlaying = root.ContainsKey("is_playing") && root["is_playing"].ValueType == JsonValueType.Boolean && root.GetNamedBoolean("is_playing"),
                Track = track,
                ProgressMs = GetInt(root, "progress_ms"),
                DeviceName = deviceName
            };
        }

        public async Task<bool> PlayOnConnectDeviceAsync(string trackUri, string deviceId = null)
        {
            if (!HasToken || string.IsNullOrEmpty(trackUri)) return false;

            var url = "https://api.spotify.com/v1/me/player/play";
            if (!string.IsNullOrEmpty(deviceId))
            {
                url += $"?device_id={Uri.EscapeDataString(deviceId)}";
            }

            var body = $"{{\"uris\":[\"{trackUri}\"]}}";
            var content = new HttpStringContent(body, Windows.Storage.Streams.UnicodeEncoding.Utf8, "application/json");
            var response = await _http.PutAsync(new Uri(url), content);
            return response.IsSuccessStatusCode;
        }

        public async Task ControlPlaybackAsync(string action, string deviceId = null)
        {
            if (!HasToken) return;
            var suffix = string.IsNullOrEmpty(deviceId) ? string.Empty : $"?device_id={Uri.EscapeDataString(deviceId)}";
            var empty = new HttpStringContent(string.Empty);

            if (action == "pause")
                await _http.PutAsync(new Uri($"https://api.spotify.com/v1/me/player/pause{suffix}"), empty);
            else if (action == "play")
                await _http.PutAsync(new Uri($"https://api.spotify.com/v1/me/player/play{suffix}"), empty);
            else if (action == "next")
                await _http.PostAsync(new Uri($"https://api.spotify.com/v1/me/player/next{suffix}"), empty);
            else if (action == "previous")
                await _http.PostAsync(new Uri($"https://api.spotify.com/v1/me/player/previous{suffix}"), empty);
        }

        public async Task SetVolumeAsync(int volumePercent, string deviceId = null)
        {
            if (!HasToken) return;
            var vol = Math.Max(0, Math.Min(100, volumePercent));
            var url = $"https://api.spotify.com/v1/me/player/volume?volume_percent={vol}";
            if (!string.IsNullOrEmpty(deviceId))
            {
                url += $"&device_id={Uri.EscapeDataString(deviceId)}";
            }
            var empty = new HttpStringContent(string.Empty);
            await _http.PutAsync(new Uri(url), empty);
        }

        private async Task<string> GetJsonAsync(string url)
        {
            var response = await _http.GetAsync(new Uri(url));
            if (!response.IsSuccessStatusCode)
            {
                throw new Exception($"Spotify API error: {(int)response.StatusCode} {response.ReasonPhrase}");
            }
            return await response.Content.ReadAsStringAsync();
        }

        private static SpotifyTrack ParseTrack(JsonObject item)
        {
            string artistName = "Unknown";
            if (item.ContainsKey("artists") && item["artists"].ValueType == JsonValueType.Array)
            {
                var artists = item.GetNamedArray("artists");
                if (artists.Count > 0 && artists[0].ValueType == JsonValueType.Object)
                {
                    artistName = GetString(artists[0].GetObject(), "name", "Unknown");
                }
            }

            string albumName = string.Empty;
            string imageUrl = null;
            if (item.ContainsKey("album") && item["album"].ValueType == JsonValueType.Object)
            {
                var albumObj = item.GetNamedObject("album");
                albumName = GetString(albumObj, "name");
                imageUrl = GetFirstImageUrl(albumObj);
            }

            return new SpotifyTrack
            {
                Id = GetString(item, "id"),
                Name = GetString(item, "name", "Unknown"),
                Artist = artistName,
                Album = albumName,
                Uri = GetString(item, "uri"),
                PreviewUrl = GetString(item, "preview_url", null),
                ImageUrl = imageUrl,
                DurationMs = GetInt(item, "duration_ms")
            };
        }

        private static string GetFirstImageUrl(JsonObject obj)
        {
            if (!obj.ContainsKey("images") || obj["images"].ValueType != JsonValueType.Array) return null;
            var images = obj.GetNamedArray("images");
            if (images.Count == 0 || images[0].ValueType != JsonValueType.Object) return null;
            return GetString(images[0].GetObject(), "url", null);
        }

        private static string GetString(JsonObject obj, string key, string fallback = "")
        {
            if (obj.ContainsKey(key) && obj[key].ValueType == JsonValueType.String)
            {
                return obj.GetNamedString(key);
            }
            return fallback;
        }

        private static int GetInt(JsonObject obj, string key, int fallback = 0)
        {
            if (obj.ContainsKey(key) && obj[key].ValueType == JsonValueType.Number)
            {
                return (int)obj.GetNamedNumber(key);
            }
            return fallback;
        }
    }
}
