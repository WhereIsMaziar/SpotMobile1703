namespace SpotMobile1703.Models
{
    public class SpotifyTrack
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Artist { get; set; }
        public string Album { get; set; }
        public string Uri { get; set; }
        public string PreviewUrl { get; set; }
        public string ImageUrl { get; set; }
        public int DurationMs { get; set; }
    }

    public class SpotifyPlaylist
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Owner { get; set; }
        public string ImageUrl { get; set; }
        public int TrackCount { get; set; }
        public string Subtitle => $"{TrackCount} tracks • {Owner}";
    }

    public class SpotifyDevice
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Type { get; set; }
        public bool IsActive { get; set; }
        public int VolumePercent { get; set; }
        public string DisplayName => IsActive ? $"{Name} (Active)" : Name;
    }

    public class SpotifyUser
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string Product { get; set; }
    }

    public class PlaybackStateInfo
    {
        public bool IsPlaying { get; set; }
        public SpotifyTrack Track { get; set; }
        public int ProgressMs { get; set; }
        public string DeviceName { get; set; }
    }
}
