using System.Text.RegularExpressions;

namespace DualSync.Music;

record Output(string Id, string Name, bool Active);
record Song(string Id, string Title, string Artist, string? Cover, int Duration, string Album = "", DateTimeOffset? AddedAt = null)
{
    public static bool Valid(string? id) => id is { Length: 22 } && Regex.IsMatch(id, "^[A-Za-z0-9]{22}$");
    public static string? Parse(string value)
    {
        var match = Regex.Match(value.Trim(),
            @"^(?:spotify:track:|https://open\.spotify\.com/(?:intl-[a-z]{2}/)?track/)([A-Za-z0-9]{22})(?:[?#].*)?$");
        return match.Success ? match.Groups[1].Value : null;
    }
}
record Playlist(string Id, string Title, string Owner, string? Cover, int? Count, bool Editable);
record Page<T>(T[] Items, int? Next, int? Total, int Skipped = 0);
record Playing(Song Track, int Position, bool Running, long At)
{
    public int AtTime(long instant) => (int)Math.Clamp(Position + (Running ? (instant - At) / 1000 : 0), 0, Track.Duration);
}
// Only the track ID, playhead, playing flag and command travel to peers.
record Cue(string Action, string Id, int Position, bool Running)
{
    public bool Valid => Song.Valid(Id) && Position is >= 0 and <= 86_400_000
        && Action is "play" or "pause" or "resume" or "seek" or "observe" or "sync";
}

interface IPlayer
{
    bool Available { get; }
    Task Apply(Cue cue, CancellationToken token);
    Task<Playing?> Current(CancellationToken token);
}
