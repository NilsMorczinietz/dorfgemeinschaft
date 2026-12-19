namespace Dorfgemeinschaft.Recording;

/// <summary>Header of a recorded session: everything needed to start the same game again.</summary>
public sealed class SessionInfo
{
    public SessionInfo(string gameMode, int generatorSeed, int generatorStep, string gameVersion, string modVersion)
    {
        GameMode = gameMode;
        GeneratorSeed = generatorSeed;
        GeneratorStep = generatorStep;
        GameVersion = gameVersion;
        ModVersion = modVersion;
    }

    public string GameMode { get; }

    /// <summary>Seed of the game's tile generator; with the same seed the same tiles are drawn.</summary>
    public int GeneratorSeed { get; }

    /// <summary>Per-tile seed increment the generator derived from <see cref="GeneratorSeed"/>.</summary>
    public int GeneratorStep { get; }

    public string GameVersion { get; }

    public string ModVersion { get; }
}
