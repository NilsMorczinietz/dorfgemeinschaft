namespace Dorfgemeinschaft.Plugin.Autopilot;

internal enum AutopilotMode
{
    /// <summary>Normal game, no automation.</summary>
    Off,

    /// <summary>Start a new Classic game with a fixed seed and place tiles on pseudo-random valid slots.</summary>
    Play,

    /// <summary>Start a new Classic game with the seed of a recording and place its tiles again.</summary>
    Replay,
}

internal sealed class AutopilotSettings
{
    public AutopilotSettings(AutopilotMode mode, int seed, int moves, string replayFile, bool quitWhenDone)
    {
        Mode = mode;
        Seed = seed;
        Moves = moves;
        ReplayFile = replayFile;
        QuitWhenDone = quitWhenDone;
    }

    public AutopilotMode Mode { get; }

    public int Seed { get; }

    public int Moves { get; }

    /// <summary>File name inside the recordings directory.</summary>
    public string ReplayFile { get; }

    public bool QuitWhenDone { get; }
}
