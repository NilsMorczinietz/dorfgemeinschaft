using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;
using Dorfgemeinschaft.Plugin.Sandbox;
using Dorfgemeinschaft.Recording;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Recording;

/// <summary>
/// Writes every board change of the running game to a <c>.dfrec</c> file, one file per game session.
/// Read-only with respect to the game: it only observes, and a failure here must never reach the game.
/// </summary>
internal sealed class GameRecorder : IDisposable
{
    private readonly string directory;
    private readonly string fileSuffix;
    private StreamWriter? writer;
    private int sessionPlacerId;
    private int placementIndex;
    private TileStack? tileStack;
    private bool failed;

    /// <param name="directory">Where the recordings go.</param>
    /// <param name="instanceName">Tells the files of several game instances on one machine apart; empty for a normal game.</param>
    public GameRecorder(string directory, string instanceName = "")
    {
        this.directory = directory;
        fileSuffix = instanceName.Length == 0 ? string.Empty : "-" + instanceName;
    }

    /// <summary>File of the running session, or null before the first event.</summary>
    public string? CurrentPath { get; private set; }

    /// <summary>The most recent tile placed by a player in the running session, with the game's state right after it.</summary>
    public PlacementRecord? LastPlayerPlacement { get; private set; }

    public static string DefaultDirectory => Path.Combine(Paths.BepInExRootPath, Plugin.Name, "recordings");

    public void TilePlaced(TilePlacer placer, Tile tile, bool placedByPlayer) => Guarded(() =>
    {
        EnsureSession(placer);
        var generator = placer.tileGenerator;
        var record = new PlacementRecord(
            index: placementIndex++,
            q: tile.GridPos.x,
            r: tile.GridPos.y,
            rotation: tile.RotationIndex,
            tileSeed: tile.Seed,
            isQuestTile: tile is QuestTile,
            placedByPlayer: placedByPlayer,
            score: placer.rewardSystem != null ? placer.rewardSystem.Score : 0,
            // Reward tiles reach the stack one by one over time; counting the ones still on their way
            // makes the value independent of how fast somebody plays.
            stackHeight: tileStack != null ? tileStack.Height + tileStack.remainingTilesToAdd : 0,
            generatedTiles: generator != null ? generator.GeneratedTileCount : 0,
            questState: QuestState(placer));
        Write(RecordingFormat.FormatPlacement(record));
        if (placedByPlayer)
        {
            LastPlayerPlacement = record;
        }
    });

    public void TileDiscarded(TilePlacer placer, Tile tile) => Guarded(() =>
    {
        EnsureSession(placer);
        Write(RecordingFormat.FormatDiscard(tile.Seed));
    });

    public void TileDestroyed(TilePlacer placer, Tile tile) => Guarded(() =>
    {
        EnsureSession(placer);
        Write(RecordingFormat.FormatDestroy(tile.GridPos.x, tile.GridPos.y));
    });

    public void TurnUndone(Vector3 worldPosition) => Guarded(() =>
    {
        if (writer == null)
        {
            return;
        }

        var gridPos = GridCalculator.WorldToGridPos(worldPosition);
        Write(RecordingFormat.FormatUndo(gridPos.x, gridPos.y));
    });

    /// <summary>Reads a recording, also the one currently being written. Returns null and an error text on failure.</summary>
    public static SessionRecording? Load(string path, out string? error)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var lines = new List<string>();
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                lines.Add(line);
            }

            return SessionRecording.Parse(lines, out error);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
        {
            error = ex.Message;
            return null;
        }
    }

    private static SessionQuestManager? challenges;

    /// <summary>
    /// Checksum of what quests decided by now: every open quest (where, which, how far), the
    /// counters the reward system keeps, the level of every challenge and the rewards a group game
    /// unlocked so far. Taken right after a placement, when the game has processed the quests for it.
    /// </summary>
    public static int QuestState(TilePlacer placer)
    {
        var hash = QuestStateWithoutUnlocks(placer);

        // Only once a group game has unlocked something: every earlier recording and every saved
        // placement of an open game keeps its value, and a game unlocking at another placement shows up there.
        var unlocked = SandboxState.UnlockedInGame;
        if (SandboxState.InGroupGame && unlocked.Count > 0)
        {
            hash.Add(unlocked.Count);
            foreach (var id in unlocked)
            {
                hash.Add(id);
            }
        }

        return hash.Value;
    }

    private static StateHash QuestStateWithoutUnlocks(TilePlacer placer)
    {
        var hash = new StateHash();
        var rewards = placer.rewardSystem;
        if (rewards != null)
        {
            hash.Add(rewards.Level).Add(rewards.QuestFulfilledCount).Add(rewards.QuestFailedCount).Add(rewards.PerfectPlacementCount)
                .Add(rewards.ConsecutivePlacementsWithoutRotate).Add(rewards.ConsecutivePerfectFits);
        }

        // Challenges advance in group games; by id, as the game sorts them by their translated titles.
        challenges = challenges != null ? challenges : Resources.FindObjectsOfTypeAll<SessionQuestManager>().FirstOrDefault();
        var levels = challenges != null && challenges.sessionQuests != null
            ? challenges.sessionQuests.Where(q => q != null).OrderBy(q => (int)q.id).ToList()
            : new List<SessionQuest>();
        hash.Add(levels.Count);
        foreach (var quest in levels)
        {
            hash.Add((int)quest.id).Add(quest.CurrentLevelIndex).Add((int)quest.CurrentState);
        }

        var quests = placer.questManager != null ? placer.questManager.activeQuests : null;
        hash.Add(quests?.Count ?? -1);
        if (quests == null)
        {
            return hash;
        }

        foreach (var watcher in quests)
        {
            if (watcher == null)
            {
                hash.Add(-1);
                continue;
            }

            var tile = watcher.QuestTile;
            hash.Add(tile != null ? tile.GridPos.x : int.MinValue).Add(tile != null ? tile.GridPos.y : int.MinValue);
            hash.Add(watcher.CurrentQuest != null ? (int)watcher.CurrentQuest.id : -1);
            hash.Add(watcher.CurrentQuestIndex).Add((int)watcher.CurrentFulfillmentStatus).Add(watcher.Watching);
            var conditions = watcher.conditionWatchers;
            hash.Add(conditions?.Count ?? -1);
            if (conditions != null)
            {
                foreach (var condition in conditions)
                {
                    hash.Add(condition.TargetValue).Add(condition.CurrentValue).Add(condition.RemainingValue);
                }
            }
        }

        return hash;
    }

    /// <summary>The stack of the loaded game scene, also while the game has it switched off (menu open).</summary>
    public static TileStack? FindTileStack()
    {
        foreach (var candidate in Resources.FindObjectsOfTypeAll<TileStack>())
        {
            // Skips prefabs and other assets, which belong to no scene.
            if (candidate != null && candidate.gameObject.scene.IsValid())
            {
                return candidate;
            }
        }

        return null;
    }

    public void Dispose()
    {
        writer?.Dispose();
        writer = null;
    }

    /// <summary>A new <see cref="TilePlacer"/> instance means a new game scene, so a new file.</summary>
    private void EnsureSession(TilePlacer placer)
    {
        var placerId = placer.GetInstanceID();
        if (writer != null && placerId == sessionPlacerId)
        {
            return;
        }

        Dispose();
        sessionPlacerId = placerId;
        placementIndex = 0;
        LastPlayerPlacement = null;
        tileStack = FindTileStack();

        Directory.CreateDirectory(directory);
        var fileName = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + fileSuffix + RecordingFormat.FileExtension;
        var path = Path.Combine(directory, fileName);
        CurrentPath = path;
        writer = new StreamWriter(path, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
        {
            AutoFlush = true,
            NewLine = "\n",
        };

        var session = OverwritingSingleton<GameSession>.Instance;
        var gameMode = session != null && session.GameMode != null ? session.GameMode.id.ToString() : null;
        var generator = placer.tileGenerator;
        Write(RecordingFormat.Header);
        Write(RecordingFormat.FormatSession(
            gameMode ?? string.Empty,
            generator != null ? generator.TileGenerationSeed : 0,
            generator != null ? generator.TileGenerationStep : 0,
            Application.version,
            Plugin.ModVersion));
        Plugin.Log.LogInfo($"Recording session to {path}");
    }

    private void Write(string line) => writer?.WriteLine(line);

    private void Guarded(Action action)
    {
        if (failed)
        {
            return;
        }

        try
        {
            action();
        }
#pragma warning disable CA1031 // Observing the game must never break it: log once and stop recording.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            failed = true;
            Dispose();
            Plugin.Log.LogError($"Recording stopped after an error: {ex}");
        }
    }
}
