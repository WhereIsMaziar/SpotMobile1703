using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SpotMobile1703.Models;
using Windows.Data.Json;
using Windows.Security.Cryptography;
using Windows.Security.Cryptography.Core;
using Windows.Storage.Streams;
using Windows.Web.Http;
using Windows.Web.Http.Headers;

namespace SpotMobile1703.Services
{
    public class SpotifyService
    {
        private readonly HttpClient _http = new HttpClient();

        public string ClientId { get; private set; } = string.Empty;
        public string RedirectUri { get; private set; } = "spotmobile://callback";
        public string AccessToken { get; private set; } = string.Empty;
        public string RefreshToken { get; private set; } = string.Empty;
        public DateTimeOffset TokenExpiresAtUtc { get; private set; } = DateTimeOffset.MinValue;

        public Action<string, string, DateTimeOffset> OnTokensRefreshed;

        public bool HasToken => !string.IsNullOrEmpty(AccessToken);

        public void SetToken(string token)
        {
            AccessToken = (token ?? string.Empty).Trim();
            _http.DefaultRequestHeaders.Authorization = string.IsNullOrEmpty(AccessToken)
                ? null
                : new HttpCredentialsHeaderValue("Bearer", AccessToken);
        }

        public void ConfigureAuth(string clientId, string redirectUri, string accessToken, string refreshToken, DateTimeOffset expiresAtUtc)
        {
            ClientId = (clientId ?? string.Empty).Trim();
            RedirectUri = string.IsNullOrWhiteSpace(redirectUri) ? "spotmobile://callback" : redirectUri.Trim();
            RefreshToken = (refreshToken ?? string.Empty).Trim();
            TokenExpiresAtUtc = expiresAtUtc;
            SetToken(accessToken);
        }

        public static string CreatePkceChallenge(out string codeVerifier)
        {
            IBuffer random = CryptographicBuffer.GenerateRandom(32);
            codeVerifier = Base64UrlEncode(random);
            var hasher = HashAlgorithmProvider.OpenAlgorithm(HashAlgorithmNames.Sha256);
            IBuffer hashed = hasher.HashData(CryptographicBuffer.ConvertStringToBinary(codeVerifier, BinaryStringEncoding.Utf8));
            return Base64UrlEncode(hashed);
        }

        private static string Base64UrlEncode(IBuffer buffer)
        {
            return CryptographicBuffer.EncodeToBase64String(buffer)
                .Replace("+", "-")
                .Replace("/", "_")
                .TrimEnd('=');
        }

        public static Uri BuildAuthorizeUri(string clientId, string redirectUri, string codeChallenge)
        {
            var scopes = "user-read-private user-library-read user-read-recently-played playlist-read-private user-read-playback-state user-modify-playback-state";
            var url = "https://accounts.spotify.com/authorize" +
                      $"?client_id={Uri.EscapeDataString(clientId.Trim())}" +
                      "&response_type=code" +
                      $"&redirect_uri={Uri.EscapeDataString(redirectUri.Trim())}" +
                      "&code_challenge_method=S256" +
                      $"&code_challenge={Uri.EscapeDataString(codeChallenge)}" +
                      $"&scope={Uri.EscapeDataString(scopes)}";
            return new Uri(url);
        }

        public async Task ExchangeCodeForTokenAsync(string code, string codeVerifier)
        {
            var form = new HttpFormUrlEncodedContent(new Dictionary<string, string>
            {
                { "grant_type", "authorization_code" },
                { "code", code },
                { "redirect_uri", RedirectUri },
                { "client_id", ClientId },
                { "code_verifier", codeVerifier }
            });
            await RequestTokenAsync(form);
        }

        public async Task<bool> RefreshAccessTokenAsync()
        {
            if (string.IsNullOrEmpty(ClientId) || string.IsNullOrEmpty(RefreshToken)) return false;

            var form = new HttpFormUrlEncodedContent(new Dictionary<string, string>
            {
                { "grant_type", "refresh_token" },
                { "refresh_token", RefreshToken },
                { "client_id", ClientId }
            });
            await RequestTokenAsync(form);
            return true;
        }

        private async Task RequestTokenAsync(HttpFormUrlEncodedContent form)
        {
            using (var authHttp = new HttpClient())
            {
                var response = await authHttp.PostAsync(new Uri("https://accounts.spotify.com/api/token"), form);
                var json = await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                {
                    throw new Exception($"Spotify Auth error: {(int)response.StatusCode} {json}");
                }

                var root = JsonObject.Parse(json);
                var newAccess = GetString(root, "access_token");
                var newRefresh = GetString(root, "refresh_token", RefreshToken);
                var expiresIn = GetInt(root, "expires_in", 3600);
                var expiresAt = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, expiresIn - 60));

                RefreshToken = newRefresh;
                TokenExpiresAtUtc = expiresAt;
                SetToken(newAccess);
                OnTokensRefreshed?.Invoke(AccessToken, RefreshToken, TokenExpiresAtUtc);
            }
        }

        private async Task EnsureValidTokenAsync()
        {
            if (TokenExpiresAtUtc != DateTimeOffset.MinValue && DateTimeOffset.UtcNow >= TokenExpiresAtUtc)
            {
                await RefreshAccessTokenAsync();
            }
        }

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
            await EnsureValidTokenAsync();
            var response = await _http.GetAsync(new Uri("https://api.spotify.com/v1/me/player"));
            if ((int)response.StatusCode == 401 && await RefreshAccessTokenAsync())
            {
                response = await _http.GetAsync(new Uri("https://api.spotify.com/v1/me/player"));
            }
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
            await EnsureValidTokenAsync();

            var url = "https://api.spotify.com/v1/me/player/play";
            if (!string.IsNullOrEmpty(deviceId))
            {
                url += $"?device_id={Uri.EscapeDataString(deviceId)}";
            }

            var body = $"{{\"uris\":[\"{trackUri}\"]}}";
            var content = new HttpStringContent(body, UnicodeEncoding.Utf8, "application/json");
            var response = await _http.PutAsync(new Uri(url), content);
            if ((int)response.StatusCode == 401 && await RefreshAccessTokenAsync())
            {
                response = await _http.PutAsync(new Uri(url), content);
            }
            return response.IsSuccessStatusCode;
        }

        public async Task ControlPlaybackAsync(string action, string deviceId = null)
        {
            if (!HasToken) return;
            await EnsureValidTokenAsync();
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
            await EnsureValidTokenAsync();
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
            await EnsureValidTokenAsync();
            var response = await _http.GetAsync(new Uri(url));
            if ((int)response.StatusCode == 401 && await RefreshAccessTokenAsync())
            {
                response = await _http.GetAsync(new Uri(url));
            }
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
