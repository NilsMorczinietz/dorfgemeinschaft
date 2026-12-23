using System;
using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Hearts;
using Dorfgemeinschaft.Plugin.Groups;
using Dorfgemeinschaft.Plugin.Patches;
using Dorfgemeinschaft.Plugin.Recording;
using Dorfgemeinschaft.Plugin.Sandbox;
using Dorfgemeinschaft.Recording;
using Dorfgemeinschaft.Session;
using Dorfgemeinschaft.Settings;
using DG.Tweening;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Net;

/// <summary>
/// Connects the session logic to the running game. Starts games in the given mode with a given seed, tells
/// when a tile is waiting, and places tiles through the same methods the game's own
/// <c>AutoPlacer</c> uses, after checking the position the way the game does for its own input.
/// Main thread only.
/// </summary>
internal sealed class UnityGameAdapter : IGameAdapter
{
    /// <summary>
    /// Time a freshly loaded scene gets before anything is asked of it, after the game has finished
    /// loading and dealt the first tile (checked first, see <see cref="SceneHasSettled"/>).
    /// </summary>
    private const float SceneSettleSeconds = 1f;

    /// <summary>Time a new tile is on offer before it may be placed, so every instance has finished the previous turn.</summary>
    private const float TileSettleSeconds = 0.3f;

    /// <summary>
    /// How much faster the game runs while placements are made again (<see cref="Hurry"/>): the game's own
    /// pauses (reward tiles trickling onto the stack, a tile that fits nowhere being discarded, animations)
    /// pass in a sixteenth of the time. Its logic does not depend on time, only its pacing.
    /// </summary>
    private const float HurryTimeScale = 16f;

    /// <summary>Frame cap while hurrying: in effect none, as fast as the computer renders.</summary>
    private const int HurryFrameRate = 1000;

    /// <summary>The frame cap the game always sets (<c>SettingsRouter.SetVsyncLevel</c>).</summary>
    private const int GameFrameRate = 90;

    private readonly GameRecorder recorder;
    private int? requestedSeed;
    private GameSettings requestedSettings = GameSettings.Classic;
    private GroupStart? requestedStart;
    private bool startIssued;
    private bool gameReady;
    private int previousPlacerId;
    private float sceneReadySince = -1f;
    private int offeredTileId;
    private float offeredTileSince;
    private int offeredTileFrame;
    private bool timeScaled;
    private float startRequestedAt;
    private float hurrySince;
    private int hurrySinceFrame;
    private int lastWaitFrame;
    private readonly System.Diagnostics.Stopwatch placeWatch = new System.Diagnostics.Stopwatch();
    private readonly Dictionary<string, int> hurryWaits = new Dictionary<string, int>();
    private int hurriedPlacements;
    private TilePlacer? placer;
    private TileSlotPreviewer? previewer;
    private TileStack? tileStack;

    public UnityGameAdapter(GameRecorder recorder) => this.recorder = recorder;

    /// <summary>True while a placement confirmed by the session is being carried out (as opposed to local input).</summary>
    public static bool IsApplying { get; private set; }

    /// <summary>True while known placements are made again in a row (see <see cref="Hurry"/>); sounds stay off meanwhile.</summary>
    public static bool IsHurrying { get; private set; }

    /// <summary>
    /// Placements known in advance are being made again: a continued game is restored, or this player
    /// catches up with the others. A tile is then placed as soon as the game offers it (one frame later)
    /// instead of after <see cref="TileSettleSeconds"/>, and the game runs faster; nobody waits for a
    /// turn in between. Set by the owner every frame.
    /// </summary>
    public bool Hurry { get; set; }

    /// <summary>Set when the game could not be started; the session cannot continue.</summary>
    public string? Failure { get; private set; }

    /// <summary>What a requested game start is still waiting for; empty when nothing.</summary>
    public string WaitingFor { get; private set; } = string.Empty;

    public bool IsGameOver => gameReady && placer != null && placer.rewardSystem != null && placer.rewardSystem.IsGameOver;

    public int Score => gameReady && placer != null && placer.rewardSystem != null ? placer.rewardSystem.Score : 0;

    /// <summary>What the game rewards, for the rules shown in a game; null while no game is ready.</summary>
    public RewardSystem? Rewards => gameReady && placer != null ? placer.rewardSystem : null;

    /// <summary>A game is to be set up (also again, to rebuild it): seed, settings and, in a group game, the group's start.</summary>
    public event Action<int, GameSettings, GroupStart?>? Starting;

    public void StartNewGame(int seed, GameSettings settings, GroupStart? start)
    {
        requestedSeed = seed;
        requestedSettings = settings ?? throw new ArgumentNullException(nameof(settings));
        requestedStart = start;
        RotationCount.BySession = true;
        Starting?.Invoke(seed, settings, start);
        startRequestedAt = Time.realtimeSinceStartup;
        startIssued = false;
        gameReady = false;
        sceneReadySince = -1f;
    }

    /// <summary>Advances a requested game start; call once per frame.</summary>
    public void Tick()
    {
        SetPace(Hurry && gameReady && Failure == null);
        if (gameReady && placer == null && Failure == null)
        {
            // Unity reports a destroyed object as null: the player started or loaded another game.
            Failure = "the shared game was closed on this computer";
        }

        if (requestedSeed == null || gameReady || Failure != null)
        {
            return;
        }

        if (!SceneHasSettled(startIssued ? previousPlacerId : 0))
        {
            return;
        }

        if (startIssued)
        {
            // The mode's set-up is over; a later game of the player's own is no business of the mod.
            GameModeSetup.Pending = null;
            Failure = GameModeSetup.Verify(requestedSettings);
            gameReady = Failure == null;
            Plugin.Log.LogInfo($"Game set up in {Time.realtimeSinceStartup - startRequestedAt:0.0} s.");
            return;
        }

        var initiator = Resources.FindObjectsOfTypeAll<SaveGameLoadingInitiator>().FirstOrDefault();
        var mode = initiator != null && initiator.saveFileManager != null
            ? initiator.saveFileManager.GameModeById(GameModeSetup.GameModeOf(requestedSettings.Mode))
            : null;
        if (initiator == null || mode == null)
        {
            Failure = $"the game offers no way to start a game in the mode {requestedSettings.Mode} (incompatible game version?)";
            return;
        }

        // Everyone's game is built from exactly the same progress: the group's at the start of this
        // game, or the new-player state. A group game then counts its challenges, and its unlocks
        // follow the game's rule; a game built again (catching up) unlocks again at the same placement.
        var problem = ProgressBridge.Apply(requestedStart?.StartProgress ?? GroupProgress.Empty);
        if (problem != null)
        {
            Failure = problem;
            return;
        }

        if (requestedStart != null)
        {
            SandboxState.BeginGroupGame(requestedStart.Unlocks);
        }
        else
        {
            SandboxState.FreezeProgress();
        }

        // Same calls as the menu's "new game", after its confirmation dialogs. Modes with rules
        // take the shared seed and (Custom) the host's rules while they are set up (GameModeSetup).
        GeneratorSeedPatch.NewGameSeed = requestedSeed;
        GameModeSetup.Pending = new GameModeSetup.Request(requestedSeed.Value, requestedSettings);
        previousPlacerId = placer!.GetInstanceID();
        placer = null;
        previewer = null;
        tileStack = null;
        sceneReadySince = -1f;
        startIssued = true;
        Plugin.Log.LogInfo($"Starting a game: {requestedSettings.Describe()} ({mode.name}).");
        SharedBoard.Load(initiator, mode);
    }

    /// <summary>Back to the game's normal pace; when the shared game ends.</summary>
    public void EndHurry()
    {
        Hurry = false;
        SetPace(false);
    }

    private void SetPace(bool hurry)
    {
        IsHurrying = hurry;
        if (hurry != timeScaled)
        {
            if (hurry)
            {
                hurrySince = Time.realtimeSinceStartup;
                hurrySinceFrame = Time.frameCount;
                hurriedPlacements = 0;
                hurryWaits.Clear();
                placeWatch.Reset();

                // One tile per frame, so as many frames as the computer manages: the game caps them
                // (90 a second, and vertical sync by its graphics setting); its values come back after.
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = HurryFrameRate;
            }
            else
            {
                RestoreFrameCap();
                var seconds = Time.realtimeSinceStartup - hurrySince;
                Plugin.Log.LogInfo($"Made {hurriedPlacements} known placements again in {seconds:0.0} s, "
                    + $"{Time.frameCount - hurrySinceFrame} frames, {placeWatch.ElapsedMilliseconds} ms of them in the game's placing; waited for: "
                    + (hurryWaits.Count == 0 ? "nothing" : string.Join(", ", hurryWaits.Select(w => $"{w.Key} {w.Value}"))) + ".");
            }

            // The game itself never changes the time scale, so 1 is its own value.
            Time.timeScale = hurry ? HurryTimeScale : 1f;
            timeScaled = hurry;
        }
    }

    /// <summary>
    /// The game's frame cap again, as <c>SettingsRouter.SetVsyncLevel</c> sets it (Unity in this game cannot
    /// read the values back, so they are set from the player's graphics setting rather than remembered).
    /// </summary>
    private static void RestoreFrameCap()
    {
        var settings = Resources.FindObjectsOfTypeAll<SettingsRouter>().FirstOrDefault();
        var levels = Constants.Settings.Graphics.VsyncCountByLevel;
        var level = settings != null ? settings.VsyncLevel : -1;
        QualitySettings.vSyncCount = levels != null && level >= 0 && level < levels.Length ? levels[level] : 1;
        Application.targetFrameRate = GameFrameRate;
    }

    public bool TryGetGenerator(out int seed, out int increment, out int contentHash)
    {
        seed = 0;
        increment = 0;
        contentHash = 0;
        if (!gameReady || placer == null || placer.tileGenerator == null)
        {
            return false;
        }

        // Reports what the game really uses, so a start that went wrong shows up at the host.
        seed = placer.tileGenerator.TileGenerationSeed;
        increment = placer.tileGenerator.TileGenerationStep;
        contentHash = ContentHash();
        return true;
    }

    public bool TryGetCurrentTile(out int tileSeed)
    {
        tileSeed = 0;
        if (!gameReady || placer == null || previewer == null || tileStack == null || placer.CurrentTile == null
            || placer.inputRouter.IsLoading || IsGameOver)
        {
            return false;
        }

        // Quest rewards trickle onto the stack over time and may draw from the tile generator.
        // Placing in between would make the order of those draws depend on timing.
        if (tileStack.addingRemainingTiles || tileStack.remainingTilesToAdd > 0)
        {
            return Wait("reward tiles");
        }

        var tile = placer.CurrentTile;
        var tileId = tile.GetInstanceID();
        if (tileId != offeredTileId)
        {
            offeredTileId = tileId;
            offeredTileSince = Time.realtimeSinceStartup;
            offeredTileFrame = Time.frameCount;
        }

        // Hurrying, a tile follows one frame after it was dealt. Not sooner: the game deals the next tile
        // within the placing call, but finishes setting it up in the next frame (Unity's Start), and a
        // quest tile placed before that comes out differently. The sessions ask again right after each
        // placement, so they notice the new tile in the frame it was dealt: one tile per frame.
        var settled = Hurry
            ? Time.frameCount > offeredTileFrame
            : Time.realtimeSinceStartup - offeredTileSince >= TileSettleSeconds;

        // A quest tile between two quests starts its next one first, on every computer (QuestAdvancePatch).
        // A tile that fits nowhere is not on offer: the game discards it by itself a moment later.
        if (!settled)
        {
            return Wait("next frame");
        }

        if (QuestAdvancePatch.Pending)
        {
            return Wait("next quest");
        }

        if (!AnySlotIsValid())
        {
            return Wait("discard");
        }

        tileSeed = tile.Seed;
        return true;
    }

    public bool TryPlace(int q, int r, int rotation, out PlacementRecord placement)
    {
        placement = default;
        if (!TryGetCurrentTile(out _) || rotation < 0 || rotation > RecordingFormat.MaxRotation)
        {
            return false;
        }

        var tile = placer!.CurrentTile;
        var position = new Vector2Int(q, r);
        var slot = previewer!.GetTileSlot(position);
        var occupant = placer.world.GetTile(position);
        if (slot == null || !slot.IsValid || (occupant != null && occupant != tile))
        {
            return false;
        }

        // As the game does for the mouse: move the preview there, then turn it.
        placer.ShowPreviewTileAt(slot);
        if (placer.CurrentTile != tile || !TileFitter.TileFitsInSlotAtRotation(tile, slot, rotation))
        {
            return false;
        }

        if (tile.RotationIndex != rotation)
        {
            StopTurning(tile);
            placer.RotatePreviewTileTo(rotation, animate: false);
        }

        if (rotation != NaturalRotation(tile, slot))
        {
            // Before the placement, as when the player turns the tile (see RotationCount).
            RotationCount.Count(placer.rewardSystem);
        }

        var before = recorder.LastPlayerPlacement;
        IsApplying = true;
        placeWatch.Start();
        try
        {
            placer.PlaceCurrentTile(slot);
        }
        finally
        {
            placeWatch.Stop();
            IsApplying = false;
        }

        var after = recorder.LastPlayerPlacement;
        if (!after.HasValue || after == before)
        {
            // Cannot happen while the recording hooks work; without the record nobody could verify the move.
            Failure = "a tile was placed but not recorded";
            return false;
        }

        placement = after.Value;
        if (IsHurrying)
        {
            hurriedPlacements++;
        }

        return true;
    }

    /// <summary>Plain landscape only: a quest tile has its marker, and the special tiles are pieces of their own.</summary>
    public bool CurrentTileTakesHeart =>
        gameReady && placer != null && placer.CurrentTile != null && placer.CurrentTile is not QuestTile && placer.CurrentTile is not SpecialTile;

    public int MatchingEdges(int q, int r)
    {
        // As the game counts it for its score and shows it in the tile's tooltip.
        var tile = PlacedTile(q, r);
        return tile != null ? tile.FittingPlacedNeighbors.Count : 0;
    }

    /// <summary>The placed tile on a cell; the held tile, which the game keeps in the same grid, is none.</summary>
    public Tile? PlacedTile(int q, int r)
    {
        if (!gameReady || placer == null || placer.world == null)
        {
            return null;
        }

        var tile = placer.world.GetTile(new Vector2Int(q, r));
        return tile != null && tile != placer.CurrentTile ? tile : null;
    }

    /// <summary>The tile in hand while it is shown over a free spot.</summary>
    public Tile? HeldTile => TryGetLocalPreview(out _, out _, out _) ? placer!.CurrentTile : null;

    /// <summary>The tile in hand as it lies over the stack: the game shows a copy of it there.</summary>
    public Tile? TopOfStack
    {
        get
        {
            var top = gameReady && tileStack != null ? tileStack.GetStackedTile(0) : null;
            return top != null && top.State == TileState.topStackPreview ? top : null;
        }
    }

    /// <summary>
    /// Bot, first half of a move: holds the current tile over a random valid slot, turned at
    /// random, the way a player hovering with the mouse would (the others see it). Deterministic
    /// for a given random source. <see cref="TryPlacePreviewedMove"/> then puts it down.
    /// </summary>
    public bool TryPreviewRandomMove(System.Random random, out int q, out int r, out int rotation)
    {
        q = r = rotation = 0;
        if (!TryGetCurrentTile(out _))
        {
            return false;
        }

        var slots = previewer!.AllValidTileSlots
            .OrderBy(slot => slot.GridPos.x).ThenBy(slot => slot.GridPos.y).ToList();
        var chosen = slots[random.Next(slots.Count)];
        rotation = random.Next(RecordingFormat.MaxRotation + 1);
        q = chosen.GridPos.x;
        r = chosen.GridPos.y;
        HoldTileAt(chosen, rotation);
        return true;
    }

    /// <summary>
    /// Bot, second half: places the tile where <see cref="TryPreviewRandomMove"/> held it, through
    /// the game's normal placement call, which the session intercepts exactly like a mouse click.
    /// </summary>
    public bool TryPlacePreviewedMove(int q, int r, int rotation)
    {
        if (!TryGetCurrentTile(out _))
        {
            return false;
        }

        var slot = previewer!.GetTileSlot(new Vector2Int(q, r));
        if (slot == null || !slot.IsValid)
        {
            return false;
        }

        // Normally a no-op; puts the tile back should anything have moved it in between.
        HoldTileAt(slot, rotation);
        placer!.PlaceCurrentTile(slot);
        return true;
    }

    /// <summary>Where the local player holds the tile now; false while the game shows no tile on the board.</summary>
    public bool TryGetLocalPreview(out int q, out int r, out int rotation)
    {
        q = r = rotation = 0;
        var slot = placer != null ? placer.CurrentTileSlot : null;
        if (!gameReady || placer == null || placer.CurrentTile == null || slot == null || !placer.CurrentTile.gameObject.activeSelf)
        {
            return false;
        }

        q = slot.GridPos.x;
        r = slot.GridPos.y;
        rotation = placer.CurrentTile.RotationIndex;
        return true;
    }

    /// <summary>
    /// Shows here where the player on turn holds the tile: moves and turns this game's preview
    /// tile the way the mouse would. The preview is not part of the board, so nothing that is
    /// compared between the players changes. False while this game cannot show it yet (try again).
    /// </summary>
    public bool TryMirrorPreview(int q, int r, int rotation)
    {
        if (!TryGetCurrentTile(out _) || rotation < 0 || rotation > RecordingFormat.MaxRotation)
        {
            return false;
        }

        var slot = previewer!.GetTileSlot(new Vector2Int(q, r));
        if (slot == null || !slot.IsValid)
        {
            // Not a place this tile could go here: an old message, or the games differ (the host finds out).
            return true;
        }

        HoldTileAt(slot, rotation, animate: true);
        return true;
    }

    /// <summary>
    /// Takes the preview tile off the board, the way the game does when the mouse leaves the free
    /// spots (<c>TileSlotPreviewer</c> calls the same): for a mirrored tile the player on turn no
    /// longer holds, and for bots letting go of theirs. Only display: the board is not changed.
    /// False if no tile was shown.
    /// </summary>
    public bool TakeTileOffBoard()
    {
        if (!gameReady || placer == null || placer.CurrentTile == null || IsHurrying || !placer.CurrentTile.gameObject.activeSelf)
        {
            return false;
        }

        placer.ShowPreviewTileAt(null);
        return true;
    }

    /// <summary>
    /// What lies under a point of the screen: a free slot (with its grid position), a placed tile,
    /// or nothing of the board. The game's own grid conversion, on the board's ground plane.
    /// </summary>
    public PointedAt PointAt(Vector2 screen, out int q, out int r)
    {
        q = 0;
        r = 0;
        var camera = Camera.main;
        if (!gameReady || camera == null || placer == null || previewer == null)
        {
            return PointedAt.Nothing;
        }

        var ground = new Plane(Vector3.up, GridCalculator.GridToWorldPos(Vector2Int.zero));
        var ray = camera.ScreenPointToRay(new Vector3(screen.x, screen.y, 0f));
        if (!ground.Raycast(ray, out var distance))
        {
            return PointedAt.Nothing;
        }

        var grid = GridCalculator.WorldToGridPos(ray.GetPoint(distance));
        if (previewer.GetTileSlot(grid) != null)
        {
            q = grid.x;
            r = grid.y;
            return PointedAt.Slot;
        }

        return placer.world.GetTile(grid) != null ? PointedAt.Tile : PointedAt.Nothing;
    }

    /// <summary>Moves the camera smoothly until the point is in the middle of the view, as the game does for a gamepad selection.</summary>
    public void MoveCameraTo(Vector3 world)
    {
        var ui = OverwritingSingleton<IngameUi>.Instance;
        var mover = ui != null && ui.cameraContainer != null ? ui.cameraContainer.GetComponent<CameraMovement>() : null;
        if (gameReady && mover != null)
        {
            mover.MoveCameraTowardsPrecisePosition(world, 1f);
        }
    }

    /// <summary>
    /// For the group's picture: the camera rig over the middle of the board for one shot (taken in
    /// <paramref name="shot"/>, within the same frame), then back where the player had it.
    /// </summary>
    public void WithCameraOverBoard(Action shot)
    {
        var ui = gameReady ? OverwritingSingleton<IngameUi>.Instance : null;
        var rig = ui != null && ui.cameraContainer != null ? ui.cameraContainer.transform : null;
        var tiles = rig != null && placer != null && placer.world != null ? placer.world.GetAllPlacedTiles() : null;
        if (rig == null || tiles == null || tiles.Count == 0)
        {
            shot();
            return;
        }

        var bounds = new Bounds(tiles[0].transform.position, Vector3.zero);
        foreach (var tile in tiles)
        {
            bounds.Encapsulate(tile.transform.position);
        }

        var before = rig.position;
        rig.position = new Vector3(bounds.center.x, before.y, bounds.center.z);
        try
        {
            shot();
        }
        finally
        {
            rig.position = before;
        }
    }

    /// <summary>Where the camera rig stands, for the bots' check that a click on a name moves the view.</summary>
    public bool TryGetCameraPosition(out Vector3 position)
    {
        var ui = gameReady ? OverwritingSingleton<IngameUi>.Instance : null;
        position = ui != null && ui.cameraContainer != null ? ui.cameraContainer.transform.position : Vector3.zero;
        return ui != null && ui.cameraContainer != null;
    }

    /// <summary>Any free slot, for bots that point somewhere while it is not their turn.</summary>
    public bool TryPickFreeSlot(System.Random random, out int q, out int r)
    {
        q = 0;
        r = 0;
        var slots = gameReady && previewer != null ? previewer.AllTileSlots : null;
        if (slots == null || slots.Count == 0)
        {
            return false;
        }

        var slot = slots[random.Next(slots.Count)];
        q = slot.GridPos.x;
        r = slot.GridPos.y;
        return true;
    }

    /// <summary>Position on the board of a placed tile or of a free slot; false for anything else.</summary>
    public bool TryGetWorldPosition(int q, int r, out Vector3 position)
    {
        position = default;
        if (!gameReady || placer == null || previewer == null)
        {
            return false;
        }

        var grid = new Vector2Int(q, r);
        var tile = placer.world.GetTile(grid);
        if (tile != null)
        {
            position = tile.transform.position;
            return true;
        }

        var slot = previewer.GetTileSlot(grid);
        if (slot != null)
        {
            position = slot.transform.position;
            return true;
        }

        return false;
    }

    /// <summary>
    /// The position a tile has at a slot when nobody turns it: as dealt, or for a tile whose fit
    /// changes with the turn, the first position from there on that fits (as the game turns it).
    /// The same in every player's game.
    /// </summary>
    private static int NaturalRotation(Tile tile, TileSlot slot)
    {
        var dealt = RotationCount.DealtRotation(tile);
        if (dealt < 0)
        {
            Plugin.Log.LogWarning("Net: the current tile was not dealt as expected; its position counts from 0.");
            dealt = 0;
        }

        if (!tile.TileFitCanChangeOnRotate)
        {
            return dealt;
        }

        for (var step = 0; step <= RecordingFormat.MaxRotation; step++)
        {
            var candidate = (dealt + step) % (RecordingFormat.MaxRotation + 1);
            if (TileFitter.TileFitsInSlotAtRotation(tile, slot, candidate))
            {
                return candidate;
            }
        }

        return dealt;
    }

    /// <summary>Moves the preview tile to <paramref name="slot"/> and turns it, each only if needed (moving makes a sound).</summary>
    private void HoldTileAt(TileSlot slot, int rotation, bool animate = false)
    {
        var tile = placer!.CurrentTile;
        if (placer.CurrentTileSlot != slot || !tile.gameObject.activeSelf)
        {
            placer.ShowPreviewTileAt(slot);
        }

        // A tile whose fit changes with the turn has been turned to fit by the game; it takes the
        // wanted turn only where it fits that way too.
        if (placer.CurrentTile == tile && tile.RotationIndex != rotation
            && (!tile.TileFitCanChangeOnRotate || TileFitter.TileFitsInSlotAtRotation(tile, slot, rotation)))
        {
            StopTurning(tile);
            placer.RotatePreviewTileTo(rotation, animate);
        }
    }

    /// <summary>
    /// Ends the turning animation the game may have started on the tile's picture: moving a tile whose
    /// fit changes with the turn (rivers, rails) turns it to fit with a short tween
    /// (<c>TileVisual.Rotate</c>). Turned on at once afterwards, the tween would carry on and leave the
    /// picture in the old position while the tile counts in the new one.
    /// </summary>
    private static void StopTurning(Tile tile)
    {
        if (tile.TileVisual != null)
        {
            tile.TileVisual.transform.DOKill();
        }
    }

    /// <summary>
    /// Checksum of what, besides the seed, decides which tiles come up: unlocked rewards make quest
    /// tiles possible (<c>QuestTileOption</c>), open challenges decide the pre-placed tiles
    /// (<c>PreplacedTileSectionManager</c>). Both come from the player's progress.
    /// </summary>
    public static int ContentHash()
    {
        var entries = new List<string>();
        foreach (var library in Resources.FindObjectsOfTypeAll<RewardLibrary>())
        {
            foreach (var reward in library.allRewards ?? new List<SessionQuestReward>())
            {
                if (reward != null)
                {
                    entries.Add("reward:" + reward.id + "=" + (int)reward.state);
                }
            }
        }

        foreach (var manager in Resources.FindObjectsOfTypeAll<SessionQuestManager>())
        {
            foreach (var challenge in manager.sessionQuests ?? new List<SessionQuest>())
            {
                if (challenge != null)
                {
                    entries.Add("challenge:" + (int)challenge.id + "=" + (int)challenge.CurrentState + "/" + challenge.CurrentLevelIndex);
                }
            }
        }

        var session = OverwritingSingleton<GameSession>.Instance;
        entries.Add("mode:" + (session != null && session.GameMode != null ? (int)session.GameMode.id : -1));

        // Modes with rules: the levels the game set itself up with (they decide tiles, quests, stack and borders).
        if (session != null && session.GameMode != null && session.GameMode.usesCustomConfiguration)
        {
            entries.AddRange(GameModeSetup.RuleEntries());
        }

        return StateHash.OfSet(entries);
    }

    /// <summary>
    /// Development check, for a moment when it is another player's turn: sends the game the same
    /// calls mouse and keyboard would (turn, move, place) and confirms none of them changed
    /// anything. Returns null while the game is in no state to tell (then try again later).
    /// </summary>
    public string? ProbeTurnLock()
    {
        if (!gameReady || placer == null || previewer == null || placer.CurrentTile == null)
        {
            return null;
        }

        var router = placer.inputRouter;
        var restriction = router.interactionRestriction;
        var target = previewer.AllValidTileSlots.FirstOrDefault(slot => slot != placer.CurrentTileSlot);

        // Without the lock, each of these calls would act now; otherwise the check proves nothing.
        if (router.GameState != GameState.Playing || router.IsLoading || restriction == null
            || !restriction.tileControlsAllowed || router.ActiveTool != Dorfromantik.ToolId.None || target == null)
        {
            return null;
        }

        var tile = placer.CurrentTile;
        var rotation = tile.RotationIndex;
        var slot = placer.CurrentTileSlot;
        var placed = recorder.LastPlayerPlacement;

        router.RotatePreviewTile(1f);
        router.MovePreviewTile(target);
        router.PlaceTileOnCurrentSlot();

        return placer.CurrentTile != tile ? "FAILED: the tile changed"
            : tile.RotationIndex != rotation ? "FAILED: the tile could be turned"
            : placer.CurrentTileSlot != slot ? "FAILED: the tile could be moved"
            : recorder.LastPlayerPlacement != placed ? "FAILED: the tile could be placed"
            : !restriction.tileControlsAllowed ? "FAILED: the game's input switch stayed off"
            : "ok";
    }

    /// <summary>True once a game scene other than <paramref name="excludedPlacerId"/> is loaded and has been idle for a moment.</summary>
    private bool SceneHasSettled(int excludedPlacerId)
    {
        if (placer == null)
        {
            placer = UnityEngine.Object.FindObjectOfType<TilePlacer>();
            previewer = UnityEngine.Object.FindObjectOfType<TileSlotPreviewer>();
            tileStack = GameRecorder.FindTileStack();
        }

        // Named, so that a start that never completes can say what it was waiting for.
        WaitingFor =
            placer == null ? "the tile placer"
            : previewer == null ? "the slot previewer"
            : tileStack == null ? "the tile stack"
            : placer.GetInstanceID() == excludedPlacerId ? "the new scene"
            : placer.CurrentTile == null ? "the first tile"
            : placer.inputRouter == null || placer.inputRouter.IsLoading ? "the end of loading"
            : OverwritingSingleton<GameSession>.Instance == null ? "the game session"
            : string.Empty;
        if (WaitingFor.Length > 0)
        {
            placer = null;
            previewer = null;
            tileStack = null;
            sceneReadySince = -1f;
            return false;
        }

        if (sceneReadySince < 0f)
        {
            sceneReadySince = Time.realtimeSinceStartup;
        }

        return Time.realtimeSinceStartup - sceneReadySince >= SceneSettleSeconds;
    }

    /// <summary>Counts, while hurrying, what a tile waited for (once per frame and reason); for the log.</summary>
    private bool Wait(string reason)
    {
        if (IsHurrying && lastWaitFrame != Time.frameCount)
        {
            lastWaitFrame = Time.frameCount;
            hurryWaits[reason] = hurryWaits.TryGetValue(reason, out var count) ? count + 1 : 1;
        }

        return false;
    }

    /// <summary>
    /// Placed tiles whose picture is turned otherwise than the tile counts (see <see cref="StopTurning"/>);
    /// for the test report. Null while there is no board.
    /// </summary>
    public int? TilesShownTurnedWrong()
    {
        if (!gameReady || placer == null || placer.world == null)
        {
            return null;
        }

        var wrong = 0;
        foreach (var tile in placer.world.GetAllPlacedTiles())
        {
            if (tile == null || tile.TileVisual == null)
            {
                continue;
            }

            // Difference of the two angles folded into 0..180 degrees (the game's Unity lacks Mathf.DeltaAngle).
            var difference = ((tile.TileVisual.transform.localEulerAngles.y - tile.RotationIndex * 60f) % 360f + 360f) % 360f;
            if (Math.Min(difference, 360f - difference) > 1f)
            {
                wrong++;
            }
        }

        return wrong;
    }

    private bool AnySlotIsValid()
    {
        foreach (var slot in previewer!.tileSlots.Values)
        {
            if (slot.IsValid)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>What lies under the pointer on the board.</summary>
internal enum PointedAt
{
    Nothing,
    Tile,
    Slot,
}
