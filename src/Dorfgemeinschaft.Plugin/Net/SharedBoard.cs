using Dorfromantik;
using Dorfromantik.UI.MainMenu;
using HarmonyLib;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Net;

/// <summary>
/// Keeps a shared game apart from the player's own games in the multiplayer profile. The game treats
/// every board as the player's own: a new game takes over its mode's autosave slot, and the board is
/// saved when the menu opens, at game over, every ten minutes and on quitting, and then listed under
/// the player's games (and continued from there as a game alone). A shared game belongs to its group,
/// whose file holds every placement, so:
/// <list type="bullet">
/// <item>it is set up with the game's own "new game" call, but the player's slot of that mode stays
/// as it was (<see cref="Load"/>);</item>
/// <item>a board loaded for a shared game is never saved (<see cref="Patches"/>);</item>
/// <item>once no shared game runs any more and the player is in the menu, the game the player had
/// before comes back behind the menu (<see cref="Tick"/>), so "continue" means the player's own game.</item>
/// </list>
/// </summary>
internal static class SharedBoard
{
    private const string LastPlayedGameMode = "LastPlayedGameMode";

    private static bool nextLoadIsShared;
    private static SaveGameLoadingInitiator? initiator;
    private static GameMode? ownMode;
    private static SaveGameData_003? ownGame;
    private static int ownLastPlayed;

    /// <summary>The board in the game scene was loaded for a shared game (also after that game ended).</summary>
    public static bool IsShared { get; private set; }

    /// <summary>
    /// The board is still the shared game's, but that game is over (ended for everyone, host lost,
    /// removed, game over) or not started again. It belongs to the group, which goes on only at a
    /// table, so nobody may play on here alone: input is locked (<c>NetPatches</c>) until the
    /// player's own game is back (<see cref="Tick"/>).
    /// </summary>
    public static bool IsLeftOver => IsShared && !nextLoadIsShared && (NetGame.Active == null || NetGame.Active.InLobby);

    /// <summary>Saves of a shared board the game asked for and the mod skipped; for the log.</summary>
    public static int SkippedSaves { get; private set; }

    /// <summary>
    /// Loads a new game in <paramref name="mode"/> for a shared game, through the same calls as the
    /// menu's "new game" (they also choose the mode's rules). The player's own game is noted the first
    /// time, and the slots and preferences "new game" changes are put back at once.
    /// </summary>
    public static void Load(SaveGameLoadingInitiator gameLoader, GameMode mode)
    {
        var files = gameLoader.saveFileManager;
        if (!IsShared)
        {
            var session = OverwritingSingleton<GameSession>.Instance;
            ownMode = session != null ? session.GameMode : null;
            ownGame = files.ActiveSaveGame;
            ownLastPlayed = PlayerPrefsAccessor.GetInt(LastPlayedGameMode, (int)GameModeId.Classic);
        }

        initiator = gameLoader;
        var slot = mode.DoesAutoSave && files.autoSaveGames.TryGetValue(mode, out var held) ? held : null;
        var activeKey = mode.playerPrefsActiveGame ?? string.Empty;
        var activeFile = activeKey.Length > 0 && PlayerPrefsAccessor.HasKey(activeKey) ? PlayerPrefsAccessor.GetString(activeKey, string.Empty) : null;

        nextLoadIsShared = true;
        gameLoader.SetSelectedGameMode(mode);
        gameLoader.NewGameInSelectedGameMode();

        // "New game" emptied the mode's slot for the shared board; the player's game of this mode stays listed.
        if (mode.DoesAutoSave)
        {
            files.autoSaveGames[mode] = slot;
        }

        if (activeFile != null)
        {
            PlayerPrefsAccessor.SetString(activeKey, activeFile);
        }
    }

    /// <summary>Every frame while the multiplayer menu exists: brings the player's own game back once the shared one is over.</summary>
    public static void Tick()
    {
        if (!IsShared || nextLoadIsShared || initiator == null)
        {
            return;
        }

        // A shared game is on, starting or being built again: the board is still needed.
        var net = NetGame.Active;
        if (net != null && !net.InLobby)
        {
            return;
        }

        // Only behind the menu (at game over the player may still look at the board), and not while loading.
        var menu = MainMenuUi.Instance;
        if (menu == null || menu.ActiveScreen == MainMenuScreenType.None
            || (menu.loadingProgressRouter != null && menu.loadingProgressRouter.IsLoading))
        {
            return;
        }

        var files = initiator.saveFileManager;
        var mode = ownMode != null ? ownMode : files.GameModeById(GameModeId.Classic);
        if (mode == null)
        {
            return;
        }

        Plugin.Log.LogInfo($"The shared game is over: your own game ({mode.name}) is back behind the menu"
            + (SkippedSaves > 0 ? $"; {SkippedSaves} saves of the shared board were skipped." : "."));
        IsShared = false;
        SkippedSaves = 0;

        // As the menu's "load game": the noted game (or a new one) in its mode, with the mode as before.
        PlayerPrefsAccessor.SetInt(LastPlayedGameMode, ownLastPlayed);
        files.SetActiveGame(ownGame, mode);
        initiator.sceneLoader.UnloadCurrentSceneAndLoad(mode);
        ownGame = null;
        ownMode = null;
    }

    /// <summary>Hooks: every scene load says whether its board is shared; a shared board is never saved.</summary>
    [HarmonyPatch]
    internal static class Patches
    {
        [HarmonyPrefix]
        [HarmonyPatch(typeof(SceneLoader), nameof(SceneLoader.UnloadCurrentSceneAndLoad), typeof(GameMode))]
        private static void BeforeSceneLoad()
        {
            IsShared = nextLoadIsShared;
            nextLoadIsShared = false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(SaveLoadSystem), nameof(SaveLoadSystem.SaveActiveGame))]
        private static bool BeforeSave()
        {
            if (!IsShared)
            {
                return true;
            }

            SkippedSaves++;
            return false;
        }
    }
}
