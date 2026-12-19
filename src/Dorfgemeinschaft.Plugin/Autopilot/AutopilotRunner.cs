using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dorfgemeinschaft.Plugin.Recording;
using Dorfgemeinschaft.Plugin.Sandbox;
using Dorfgemeinschaft.Recording;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Autopilot;

/// <summary>
/// Development tool: plays or replays a game without any input, so that recordings can be produced
/// and checked automatically. Places tiles through the same public methods the game's own
/// <c>AutoPlacer</c> uses. Only ever runs inside the sandbox.
/// </summary>
internal sealed class AutopilotRunner : MonoBehaviour
{
    private const float SceneTimeoutSeconds = 180f;
    private const float TileTimeoutSeconds = 30f;
    private const float SettleSeconds = 3f;
    private const float MoveIntervalSeconds = 0.4f;

    private AutopilotSettings settings = null!;
    private GameRecorder recorder = null!;
    private SessionRecording? expected;
    private string resultPath = string.Empty;
    private TilePlacer? placer;
    private TileSlotPreviewer? previewer;
    private int movesDone;

    public static string ResultFileName => "autopilot-result.txt";

    public static AutopilotRunner Launch(AutopilotSettings settings, GameRecorder recorder, SessionRecording? expected, string resultPath)
    {
        // Hidden and unsaved, so the game's scene handling leaves the object alone.
        var host = new GameObject(Plugin.Name + ".Autopilot") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(host);
        var runner = host.AddComponent<AutopilotRunner>();
        runner.settings = settings;
        runner.recorder = recorder;
        runner.expected = expected;
        runner.resultPath = resultPath;
        return runner;
    }

    private IEnumerator Start()
    {
        Plugin.Log.LogInfo($"Autopilot: {settings.Mode}, waiting for the game scene.");

        var deadline = Time.realtimeSinceStartup + SceneTimeoutSeconds;
        while (!SceneIsReady())
        {
            if (Time.realtimeSinceStartup > deadline)
            {
                Finish(false, "the game scene did not become ready");
                yield break;
            }

            yield return null;
        }

        yield return new WaitForSeconds(SettleSeconds);

        var gameMode = OverwritingSingleton<GameSession>.Instance.GameMode.id;
        if (gameMode != GameModeId.Classic)
        {
            Finish(false, $"expected a Classic game, found {gameMode}");
            yield break;
        }

        var replayMoves = expected?.Placements.Where(p => p.PlacedByPlayer).ToList();
        var total = replayMoves?.Count ?? settings.Moves;
        var random = new System.Random(settings.Seed);

        for (movesDone = 0; movesDone < total; movesDone++)
        {
            deadline = Time.realtimeSinceStartup + TileTimeoutSeconds;
            while (placer != null && placer.CurrentTile == null && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            if (placer == null || placer.CurrentTile == null)
            {
                Finish(replayMoves == null, $"no tile to place after {movesDone} of {total} moves (stack empty?)");
                yield break;
            }

            var error = Attempt(() => replayMoves == null ? PlayMove(random) : ReplayMove(replayMoves[movesDone]));
            if (error != null)
            {
                Finish(false, $"move {movesDone}: {error}");
                yield break;
            }

            yield return new WaitForSeconds(MoveIntervalSeconds);
        }

        yield return new WaitForSeconds(SettleSeconds);
        Finish(true, $"{movesDone} moves placed");
    }

    private bool SceneIsReady()
    {
        if (placer == null)
        {
            placer = FindObjectOfType<TilePlacer>();
        }

        if (previewer == null)
        {
            previewer = FindObjectOfType<TileSlotPreviewer>();
        }

        return placer != null && previewer != null && placer.CurrentTile != null
            && placer.inputRouter != null && !placer.inputRouter.IsLoading
            && OverwritingSingleton<GameSession>.Instance != null;
    }

    /// <summary>Picks a valid slot and, where the tile may be turned freely, a rotation. Deterministic for a given seed.</summary>
    private string? PlayMove(System.Random random)
    {
        var slots = previewer!.AllValidTileSlots
            .OrderBy(slot => slot.GridPos.x).ThenBy(slot => slot.GridPos.y).ToList();
        if (slots.Count == 0)
        {
            return "no valid slot";
        }

        var slot = slots[random.Next(slots.Count)];
        var rotation = random.Next(RecordingFormat.MaxRotation + 1);
        placer!.ShowPreviewTileAt(slot);
        if (!placer.CurrentTile.TileFitCanChangeOnRotate && placer.CurrentTile.RotationIndex != rotation)
        {
            placer.RotatePreviewTileTo(rotation, animate: false);
        }

        placer.PlaceCurrentTile(slot);
        return null;
    }

    private string? ReplayMove(PlacementRecord move)
    {
        var tile = placer!.CurrentTile;
        if (tile.Seed != move.TileSeed)
        {
            return $"tile differs: recording has seed {move.TileSeed}, game drew {tile.Seed}";
        }

        var slot = previewer!.GetTileSlot(new Vector2Int(move.Q, move.R));
        if (slot == null || !slot.IsValid)
        {
            return $"slot ({move.Q}|{move.R}) is not available";
        }

        placer.ShowPreviewTileAt(slot);
        if (placer.CurrentTile.RotationIndex != move.Rotation)
        {
            placer.RotatePreviewTileTo(move.Rotation, animate: false);
        }

        placer.PlaceCurrentTile(slot);
        return null;
    }

    private static string? Attempt(Func<string?> move)
    {
        try
        {
            return move();
        }
#pragma warning disable CA1031 // A failing move ends the run with a report instead of an exception inside the game loop.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            return ex.ToString();
        }
    }

    private void Finish(bool success, string message)
    {
        var recordingPath = recorder.CurrentPath;
        if (success && expected != null)
        {
            var difference = CompareWithExpected(recordingPath);
            success = difference == null;
            message = difference == null ? message + ", recording identical to the original" : "replay differs: " + difference;
        }

        var lines = new List<string>
        {
            success ? "OK" : "FAILED",
            $"mode: {settings.Mode}",
            $"message: {message}",
            $"recording: {(recordingPath == null ? "-" : Path.GetFileName(recordingPath))}",
            $"steam-writes-blocked: {SandboxState.BlockedSteamWrites}",
        };

        var error = Attempt(() =>
        {
            File.WriteAllLines(resultPath, lines);
            return null;
        });
        if (error != null)
        {
            Plugin.Log.LogError($"Autopilot: could not write the result file: {error}");
        }

        if (success)
        {
            Plugin.Log.LogInfo($"Autopilot OK: {message}");
        }
        else
        {
            Plugin.Log.LogError($"Autopilot FAILED: {message}");
        }

        if (settings.QuitWhenDone)
        {
            Application.Quit();
        }
    }

    private string? CompareWithExpected(string? recordingPath)
    {
        if (recordingPath == null)
        {
            return "this run produced no recording";
        }

        var actual = GameRecorder.Load(recordingPath, out var error);
        return actual == null ? "own recording unreadable: " + error : RecordingComparer.FirstDifference(expected!, actual);
    }
}
