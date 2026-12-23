# Game internals

Findings from reading the decompiled `Assembly-CSharp.dll` (game 1.2.3.3, Steam build 24123441, Unity 2021.3.45f2, Mono).
Regenerate locally with:

```bash
~/.local/opt/dotnet-tools/ilspycmd -p -o .decompiled/Assembly-CSharp -r "$GAME/Dorfromantik_Data/Managed" "$GAME/Dorfromantik_Data/Managed/Assembly-CSharp.dll"
```

Never commit decompiled code. Document names and behaviour here instead.

| Class | Purpose | Members of interest | Hooked |
|---|---|---|---|
| `TilePlacer` | Places, previews, rotates and discards tiles | `PlaceCurrentTile(TileSlot)`, `ShowPreviewTileAt(TileSlot)` (`null` or an occupied slot takes the preview tile off the board – what the game does when the mouse leaves the free spots; `World.RemoveTile` removes only that very tile), `RotatePreviewTileTo(int, bool)`, `SetCurrentTile(Tile)`, `CurrentTileSlot` (slot under the preview tile), private `PlaceTile(Tile, Vector2Int, bool)` (single choke point for every tile on the board); events `OnNewPreviewTileSet`, `OnCurrentTileRotated`, `OnCurrentTileMoved` | observe: `PlaceTile` (postfix), `DiscardCurrentTile`, `DestroyTile` (prefix); groups: `SetCurrentTile` (postfix, notes the position the tile was dealt in) |
| `InputRouter` | Turns player input into events consumed by `TilePlacer` (`OnPlaceTile`, `OnRotatePreviewTile`, `OnDiscardCurrentTile`, …) | natural place to block input when it is not the local player's turn and to turn a click into a `PlaceRequest` | no |
| `AutoPlacer` | Built-in debug auto-player; reference for programmatic placement: `ShowPreviewTileAt` → `CurrentTile.RotateTo` → `PlaceCurrentTile` | `PlaceTiles()` | no |
| `TilePlacementEventBroadcaster` (ScriptableObject, namespace `Dorfromantik`) | Fires after every placement (`BroadcastTilePlacedOnBoard`, `…QuestProcessed`, `…Finalized`) and on undo (`BroadcastTurnUndone(Vector3)`) | | observe: `BroadcastTurnUndone` (postfix) |
| `Tile` / `QuestTile` | A tile; `GridPos` (`Vector2Int`), `RotationIndex` (0–5), `Seed`; `InitializeSeed(-1)` falls back to a time-based seed | | no |
| `TileGenerator` (ScriptableObject) | Generates stack tiles from `TileGenerationSeed + n * tileSeedIncrementStep`; quest tiles use their own counter, so seeds repeat between quest and normal tiles | `SetSeed(int)`, `Setup(SaveGameData_003)`, `GenerateTile`, `GeneratedTileCount`, `GeneratedQuestCount`, `debug_OverwriteSeed` (built-in seed override for new games) | autopilot: `Setup` (prefix, sets the seed override) |
| `TileStack` | The stack: `Setup`, `Advance`, `AddRandomTiles`, `SetHeight`, `GetStackedTile`; `DisplayStack` lays it out: `stack[0]` (tile in hand, state `topStackPreview`) and the next two (`stack[1]`, `stack[2]`, fully generated, state `stackPreview`) parented to the stack and raised by `stack0/1/2TileOffset`, the rest blank base tiles (state `stacked`) in `stackedTilesContainer`, `stackedTileOffset` apart; collapsed (tile limit) all lie on the pile | quest rewards add tiles via `AddQuestRewardTiles` | shared games: `DisplayStack` (prefix, while the stack is hidden: the next two lie on the pile, `stack2TileOffset` = 0, `stack1TileOffset` = `stackedTileOffset`) |
| `Tile.ChangeTileState(TileState)` (virtual; `QuestTile` starts its quest on `topStackPreview`) | `stacked` hides elements, quest giver, quest label and replaced ground (a face-down tile); `stackPreview` shows them; logic only looks at `topStackPreview` and `placed` | display only | shared games with a hidden stack: prefix turns `stackPreview` into `stacked` for tiles of the stack (reward effects use `stackPreview` too and are left alone) |
| `SpecialTileSpawner`, `TileStack.ReplaceStackedTile(int, Tile, bool randomizeSeed, bool)`, `Tile.InitializeSeed(int)` | On `TileStack.OnAdvanced`, once the score passes `scoreTreshold` (2500, then rising by `increaseAmount`) and the stack holds 3 or more, the special tile (water train station, `SpecialTileId.WaterTrainStation`) replaces `stack[3]`; it is the one tile that is not drawn from the generator. `ReplaceStackedTile` with `randomizeSeed` calls `InitializeSeed()`, whose -1 means `GetHashCode() + DateTime.Now.Ticks`: a different seed in every game | shared games: prefix on `ReplaceStackedTile` (network games only) and on `InitializeSeed` replace the clock with `StackTileSeed.Of(TileGenerationSeed, GeneratedTileCount, Score, stackIndex)` (`StackTileSeedPatch`) |
| `Dorfromantik.UndoTracker` | Undo of one turn (`maxUndoTurns` 1), button `undoButton` (`UI_Icon_IngameToggle_Undo`, bottom right; `UiGameOverScreen` moves it at game over, where undo is offered once more) | | shared games: `InputRouter.Undo` blocked, the button deactivated while a network game exists |
| `Tile.FittingPlacedNeighbors` | Neighbors a placed tile matches (what the score counts) | worth of a heart at the end (`UnityGameAdapter.MatchingEdges`) | no |
| `ElementGroupSegment.AllElementData`, `Tile.InstanceableDecoration`, `Dorfromantik.InstanceableVisual` | Trees, houses and decoration of a tile. On placed tiles they are drawn in bulk without objects (`InstancingDisplayState.Instanced`), so their size and place come from `parent`, `LocalPosition`, `LocalRotation`, `localScale`, `Mesh.bounds`; `SubInstanceables` are parts on top of them | height a heart rests on (`HeartPieces.RestHeight`) | no |
| `SessionQuestBar`, `ScoreUI` | Challenge circles (`sessionQuestContainer`) and their explanation (`tooltip`) at the top right, under the score (`scoreLabel`) | the stock of hearts hangs below them and makes room for the explanation (`HeartStockDisplay`) | no |
| `Randomizer` | `GetRandomSeed`, `RandomizeSeed` (re-seeds from `DateTime.Now.Ticks`) | source of non-determinism between seeded sections | no |
| `QuestManager`, `QuestTileGenerator`, `QuestTile` | Quest generation, seeded per quest tile | | no |
| `RewardSystem` | Score and unlock progress (`AddTilePlacementScore`, `RotateTile`); `ConsecutivePlacementsWithoutRotate` (reset by `RotateTile(amount != 0)`, which only `TilePlacer.RotatePreviewTile` – player input – calls; `RotatePreviewTileTo` does not), `ConsecutivePerfectFits`, event `OnGameOver(animate, setHighscore)` | persistence must be off in multiplayer | groups: `RotateTile` (prefix, skipped in network games; the session counts instead) |
| `RewardSystemConfiguration` | What is rewarded (`RewardSystemConfig_Standard`, the only one in the game's shared assets): 10 per matching edge, 60 and 1 tile for a perfect tile, 100 per quest and 50 per flag quest with 5 tiles each (`questRewardByScore`); no bonus for special tiles. The water train station from `SpecialTileSpawner` has no quest (its quest tile variant is for old save games and the creative mode) and matches water, rails and meadow on all six edges | the rules card (`ScoringCard`) reads the numbers | no |
| `RewardLibrary` (ScriptableObject) | All 85 rewards (`allRewards`, `SessionQuestReward.id`/`state`), saved states in private `rewardData` (`RewardsData.rewards`, `RewardData.SetState`); `Setup` loads `Rewards01.sav`, `UpdateRewardState(id, state, save)` sets, saves and fires `OnRewardUnlocked` (→ Steam/GOG achievements), `SetupFromLoadedChallenges` promotes rewards of completed levels | the group's reward states are written to `state` and `rewardData` directly | `UpdateRewardState` (prefix: skipped when frozen; in group games set directly in memory, at once, or noted for the next game in games begun before 0.3.0); `SetupFromLoadedChallenges` (postfix: new-player baseline) |
| `SessionQuestManager` (ScriptableObject) | The 19 challenges (`sessionQuests`, sorted by translated title in `UpdateOrder`); `Setup` loads `SessionQuests01.sav` (`ChallengeCollectionData_002` of `ChallengeData_002 {id, currentLevel, currentProgress, state, pinned}`) through `SessionQuest.LoadFromData`; `UpdateSessionQuestData(quest, save)`; `SelectablePassiveChallenges`, `LockedChallenges` | group progress is read from and written to the challenges | no |
| `SessionQuest` (ScriptableObject, abstract) | One challenge: `id` (`ChallengeId`), `CurrentLevelIndex` (-1 hidden … `LevelCount` completed), `currentProgress`, `storeProgress` (counter kept across games, e.g. tiles placed in total), `isPinned`; `SetCurrentProgress`, `SetCurrentLevelIndex` (protected internal; with `storeProgress` it raises the counter to the previous level's target), `LoadFromData` (fires `OnFulfillmentChanged` when the state changes), `Unlock` (quest-driven, also while frozen) | written like `LoadFromData` but without its event | `ExecuteFulfillment` (prefix, every override, skipped when frozen) |
| `CompositeSessionQuest` | A challenge made of parts (`childSessionQuests`): its `CurrentLevelIndex`/`CurrentState` are derived from the parts, `SetCurrentLevelIndex` hands the level down to them | parents are written before their parts | no |
| `SessionQuestWatcher` | Watches the selected challenges of a game; on a completed level: `RewardLibrary.UpdateRewardState(Completed)` and `VfxManager.AddSessionQuestEffectToQueue` | | no |
| `VfxManager`, `SessionQuestFulfilledFX` | Full-screen "challenge fulfilled" effect with a claim button; blocks camera and tile input until claimed, only display (`OnChallengeRewardClaimed` updates the challenge bar) | each player claims on their own | no |
| `QuestTileOption` | `Probability` = 0 while `unlockReward.state != Completed`, read live: a reward unlocked during a game changes the tiles of that same game | why group games defer unlocks | no |
| `TileFitter` | `TileFitsInSlotAtRotation(tile, slot, r)` = `TileFitsInSlot(tile, slot, RotationIndex - r)`; `TileAdaptor.RotateTileToFitInSlot` tries `RotationIndex + i` for i = 0…5 | the session's "natural" position of a tile | no |
| `World`, `GridCalculator`, `TileSlot` | Board state; grid ↔ world conversion (`GridCalculator.GridToWorldPos`, static); `TileSlot.GridPos`, `TileSlot.IsValid`; `World.GetTile(Vector2Int)` also returns the preview tile where it is held | host-side validation; positions of the name tags | no |
| `TileAdaptor` | `RotateTileToFitInSlot`: turns a tile whose fit depends on the turn (`Tile.TileFitCanChangeOnRotate`) until it fits; no randomness | called by `ShowPreviewTileAt` | no |
| `LocalizationManager` | `Instance.Language` (enum `Language`: `English` = 0, `German` = 3, …), event `OnLanguageChanged` | language of the mod's texts in `Auto` | no |
| `SaveLoadSystem`, `SaveGameData_003`, `AutoSaver` | `SetupNewGame`, `SetupLoadedGame(SaveGameData_003)`, `SaveActiveGame` (the only way a board is written; `AutoSaver` calls it on opening the menu, at game over, every 10 minutes, on pause and on quit) | a board loaded for a shared game is never saved, also after that game ended (`SharedBoard`) | prefix on `SaveActiveGame` (skipped while `SharedBoard.IsShared`) |
| `SaveGameLoadingInitiator`, `SaveFileManager` | `NewGameInSelectedGameMode` sets `LastPlayedGameMode` (read by `SetupNewGame` to choose Quick/Hard/Custom), deletes the mode's `playerPrefsActiveGame` and empties the mode's slot (`SetActiveGame(null, mode)` → `autoSaveGames[mode]`, listed under the player's games); `SetActiveGame(game, mode)` + `SceneLoader.UnloadCurrentSceneAndLoad(mode)` is "load game" | shared games: `SharedBoard.Load` puts slot and key back right after "new game"; when the shared game is over and the menu is open, the player's noted game is loaded back the same way | no (calls only) |
| `SceneLoader.UnloadCurrentSceneAndLoad(GameMode)` | Every change of the board scene from the menu (new game, load, try again) goes through it | tells shared boards from the player's own | prefix (`SharedBoard.Patches`) |
| `QuestWatcher` | Open quest of a quest tile; `ExecuteFulfillmentStatus` (private, after each placement) starts `advanceAfterDelayCoroutine` when a quest of a tile with more quests is fulfilled; `StartWatching` when the next one begins | no tile is placed in a network game while a quest tile is between quests | prefix/postfix on `ExecuteFulfillmentStatus`, prefix on `StartWatching` (`QuestAdvancePatch`) |
| `AudioManager` | `PlaySoundAtPosition`, `PlayGlobalSound`: all of the game's effect sounds (placing, preview, stack, wobble) | silent while placements are made again in a row | prefixes (`SharedGamePatches`, only while `UnityGameAdapter.IsHurrying`) |
| `ScoreAddedFX.Appear`, `PerfectPlacementFx.Play`, `Tile.StartWobble`, `VfxManager.SpawnEffectAtPosition` | Placement effects: floating score label (`RewardSystem.AddScoreAtPosition` adds the score before), perfect-fit highlight with particles, wobbling neighbours, quest fulfilled effect; display only, each effect object destroys itself after playing | left out while placements are made again in a row (the effect objects are destroyed at once) | prefixes (`SharedGamePatches`, only while `UnityGameAdapter.IsHurrying`) |
| `GameSession`, `GameSceneInitializer` | Current `GameMode`/preset, scene start | | no |
| `SteamManager` | Calls `SteamAPI.Init` and, every frame, `SteamAPI.RunCallbacks` (Steamworks.NET 20.1.0); `SteamManager.Initialized`; its `OnDestroy` calls `SteamAPI.Shutdown` (and `Initialized` turns false), in no defined order with other objects when the game closes | the mod must not initialise Steam a second time; on closing, the connection ends at `Application.quitting` and nothing calls Steam once `Initialized` is false (a call then crashed the game) | no |
| `Steamworks.CallbackDispatcher`, `Callback<T>`, `CallResult<T>` (game's Steamworks.NET) | Manual-dispatch pump: reads every callback from the Steam pipe, hands it to handlers registered by callback number, frees it. `CallResult<T>.Create` is stripped, the constructor is not | the mod registers its own handlers here, with its own structs | steam: `CallbackIdentities.GetCallbackIdentity` (prefix, numbers for the mod's structs) |
| `SteamLeaderboardManager`, `SteamAchievementsManager` | `SetHighscore`, `UnlockSteamAchievement`, `SetSteamStat` are the game's only write paths to Steam | must be off in multiplayer | sandbox: skipped; plus all write methods of `Steamworks.SteamUserStats` as backstop |
| `Constants.persistentDataPath` | Root of every save file (`Saves/`, `Rewards01.sav`, `SessionQuests01.sav`) | one getter redirects the whole profile | sandbox: getter (postfix) |
| `PlayerPrefsAccessor` | Thin wrapper around Unity `PlayerPrefs` (registry); a few UI flags bypass it | `TutorialPlayed`, `LastPlayedGameMode` decide which scene loads at boot | sandbox: all methods (prefix, in-memory overlay) |
| `SaveFileManager.HardResetEverything` | Wipes saves and preferences | | sandbox: skipped |
| `MainMenuInitializer`, `AutoSaver` | At boot the game loads the tutorial or the last played mode's scene behind the menu; `AutoSaver.AutoLoad` then loads the autosave or calls `SetupNewGame` | with an empty profile a new game starts without any input | no |
| `MainMenuUi` | Main menu; `menuScreenByType` (private) maps `MainMenuScreenType` to screens, `SwitchToScreen` hides every screen of the same or a higher `layer`, slides the new one in, sets the game state and darkens the scene; `CancelMenu` (Escape) returns to the navigation bar | the mod registers its own screen under number 1455 | no |
| `SessionQuestScreen`, `SessionQuestMenuCard` | The rewards screen (`MainMenuScreenType.Rewards`, `MainMenuUi.challengeScreen`): one card per challenge in `displayBySessionQuest`, built once in `Start`; cards follow `OnProgressChanged` (level shown, counter, reward tile) but switch between hidden and visible only in `UpdateFulfillment`, which the game calls on `OnFulfillmentChanged` | in the lobby the group's progress is set up (`ProgressBridge.Apply`) and every card's `UpdateFulfillment(null)` is called, so the screen shows the group; opened by the lobby's "Rewards" button | no |
| `ConfirmationScreen` (`Dorfromantik.UI.MainMenu`) | The game's questions (`ConfirmationScreen_Quit`, `…_DeleteSavegame`, …): a full-screen root with the component and a `Popup` child (beveled `TranslucentImage` panel in the biome's color, `Content` with `Text` and `Buttons` → `UI_Button_Yes`/`UI_Button_No`); `Awake` adds `CancelMenu` to every button | the mod copies only `Popup` (the component stays behind) for the board's note, the group name and the delete question (`GamePopup`) | no |
| `SaveGameUi`, `SaveGameContainer_NewGame` | Save game cards (205/210 × 260 in a `GridLayoutGroup`): the "+" card is a `ButtonManager` with a translucent cornered card. A save card (`AutoSaveGameContainer`) has `Card/Image_Mask` (210 × 210 mask) with `Image_Screenshot_Raw` (504 × 283.5, the save's picture), `Image_Screenshot` (default `TEX_savegameThumb`, inactive), `Gradientshadow` and `Image_Border_Selected`; `Card/LastPlayedLabel` (date, fades in), `Card/Score` (big), `Card/ButtonContainer/Container_Delete` (hexagon, `UiIconButtonSimple`, `ActionInput` for the gamepad key). `SetVisualState` tweens card +15 y, border/buttons/date alpha 0→1, shade height 75→250; its tweens on destroyed cards are the DOTween "target missing" lines in Player.log | copied for the group cards: `SaveGameUi`, the card's `UiSelectable` and `Container_Save` removed, own `Button` and `SaveCardMotion`; `ActionInput`/`UiGamepadVisibility` removed | no |
| `GameModeLabel` | The game mode's label on the start screen (`ScoreScreen`); `UpdateUi` shows `highscoreContainer` and `leaderboardContainer` when the mode has a leaderboard | Runs only on scene loads and language changes. Postfix in multiplayer mode hides both and writes "Multiplayer" while a `NetGame` exists; `RefreshModeLabel` calls it again when a table opens or closes (`MultiplayerMenuPatches`) | no |
| `SaveGameScreen` (`UI_TabContent_Gamemode_Classic`) | A game mode's page: `Title_Text` (OpenSans-ExtraBold 54, upper case), `Gamemode_Description` (`Container_Text/Text_Description` OpenSans-Bold 26 and `Container_Image/Image_Gamemode`, the crown, with `AspectRatioFitter`), `UI_Row_Title_H2` (`Label_Title_H2`, ExtraBold 42), the save card grid | copied for the multiplayer screen's title, description (crown hidden, the players' figure instead), section strip and body text | no |
| `ConfirmationScreenSaveGameDisplay` | In `ConfirmationScreen_DeleteSavegame`: `SaveGameDisplay` (LayoutElement, preferred height 320) holds a non-interactive `SaveGameContainer`; the popup's `Content` has padding 75, spacing 30, the question in OpenSans-Semibold 36 | `SaveGameDisplay` copied (component and inner `SaveGameUi` removed) for the card in the delete question | no |
| `ScreenRecorder` | Renders the main camera without the interface into a texture and encodes it (`CaptureScreenshotInstantly`, `screenshotData`; 960 × 540 JPEG in this build); `SaveLoadSystem` takes the save games' pictures with it | group cards: at the end of a group game, with the camera rig briefly over the board's middle (`IngameUi.cameraContainer`, `World.GetAllPlacedTiles`) | no |
| `TMP_InputField` `UI_InputBar_ConfigurationSeed` | The seed field of the custom mode (inverted hexagon, `UiInputFieldBiomeAffected`, `ConfigurationStringValidator` checks seed characters) | copied without the validator for a group's name | no |
| `Tile.ChangeTileState`, `TileVisual` | In state `stacked` only the ground (`tileGroundVisual`, an `InstanceableVisual` drawn as a regular mesh) is shown; the tile's layer becomes 9 | shared games: postfix lays a back (own mesh, `Universal Render Pipeline/Simple Lit`) onto face-down tiles of the stack, sized from the ground mesh's bounds; quest tiles hide their own ground (`tileGroundReplacement`) on the stack, so its inactive mesh gives the size | postfix (`SharedGamePatches`) |
| `TileVisual.Rotate(int, bool animate)` | Turns the tile's picture: animated with a 0.1 s DOTween `DOLocalRotate` on the visual's transform, else at once. Turning at once does not stop a running tween, which then carries the picture back to its own target: `ShowPreviewTileAt` turns river and rail tiles (`TileFitCanChangeOnRotate`) to fit animated, so a `RotatePreviewTileTo(r, animate: false)` right after showed the tile in the fitted position while it counted in `r` | the adapter kills the tween (`DOKill`) before every turn it makes (`UnityGameAdapter.StopTurning`); net tests count placed tiles whose picture is turned otherwise (`tiles-shown-turned-wrong`) |
| `MainMenuScreen` | One menu screen: `screenType`, `layer` (navigation bar 0, content screens 1), `defaultSelectable`; remembers its visible position in `Awake` (`SetVisibleAnchorPos` sets it beforehand), hidden position = its width to the right | copied from the news screen for the multiplayer screen | no |
| `Michsky.UI.ModernUIPack.ButtonManager` (firstpass) | Every menu button: `buttonText`, `normalText`/`highlightedText` (two states, Animator), `clickEvent` (hooked to `Button.onClick` in `Start`) | the mod sets `clickEvent` on its copies before `Start` | no |
| `InputManager` (: `Singleton<InputManager>`, global namespace) | Tracks the input device: `CurrentInputDevice` (`Dorfromantik.InputDevice`: `MouseKeyboard`, `Gamepad`, `NintendoSwitch`), event `OnInputDeviceChanged`; shows the cursor only for mouse and keyboard. A selected `ButtonManager` looks lit like a pointed-at one | read by the multiplayer screen: with mouse and keyboard no button is selected for the player | no |
| `LocalizedText`, `TooltipTarget`, `MainMenuReference` | Localized label (overwrites the text from a key), tooltip, menu shortcuts called from button events | removed from the mod's copies | no |
| `Ui_BiomeAffected`, `LeTai…TranslucentImage` | Blurred, biome-tinted backgrounds; `ApplyNewColorModifier(UiColorModifier)` (Darker, Lighter, LightDarker) | highlight of the local player's row | no |
| `Dorfromantik.UI.Components.UiIconButton` (: `UiInteractable`) | Round icon buttons of the start screen (85 × 85, bottom left under `Navigation_Bar`, e.g. `UI_Icon_Button_News`): `Pressed_Container/Enabled/Enabled_Image` (sprite at rest, white outline) and `Hover/Hover_Image` (sprite on hover, filled); the click is the protected `UnityEvent<bool> onClick` of `UiInteractable`. Other components: `UiSelectable`, `UiDarkModeAffected`, `TooltipTarget`, `IconButtonMenuScreenListener` (opens a menu screen), `DynamicUiNavigationSwitcher`, `MainMenuReference` | copied from the news button for the GitHub button of the multiplayer screen: sprites replaced, `onClick` replaced, the screen listener, navigation switcher, tooltip and menu reference removed | no |
| `UiLeaderboardScreen.leaderboardEntryPrefab`, `UiLeaderboardEntry` | Leaderboard row: `rankLabel`, `nameLabel`, `scoreLabel`, color modifiers for the current user | template of the player rows | no |
| `GameMode` (ScriptableObject), `GameModeId` | A mode: `id` (Classic, Quick, Hard, Custom, Monthly, Creative, Tutorial), `localizationKey`, `gameModeIconRichTextSuffix`, `setupChallenges` (false: the game sets up no challenges, so nothing unlocks; the log line "Game modes: …" shows the values) | the shared mode of a game (M11), "nothing unlocks" line in the lobby | no |
| `CustomModeConfiguration` | Rules of the modes with rules: `SetupFromConfigString(config, seed)` (called by `SaveLoadSystem.SetupNewGame`; Quick/Hard with their fixed string and a random seed, Custom from the player's last rules), `currentLevels`, `GetCurrentLevel`/`GetDefaultLevel(CustomRuleType)`, `GetDisplayValue(ruleType, level)` ("50%", localized "off" in upper case, "∞"), `numberConverter` (`NumberSystemConverter`, the seed alphabet) | network games: the shared seed and the host's rules; the lobby shows values as the game does; defaults compared at menu start | prefix on `SetupFromConfigString` (`GameModeSetup`, only while a network game is set up) |
| `UiTabIcon` (: `UiSelectable`) | The mode tabs over the game's mode pages: `assignedGameMode`, `defaultBackgroundSprite`/`alternateBackgroundSprite` and `defaultBorderSprite`/`alternateBorderSprite` (alternating trapezoids), children `Background` (`Ui_BiomeAffected`), `Container_Border/Image_Border` (`CanvasGroup`, selection outline), `Enabled/Enabled_Image` (white mode icon), `Hover`, `Activated` | copied for the lobby's mode tabs (`UiSelectable`, `UiIconButton`, `UiTabIcon` removed; own `Button` and `ModeTabLook`); the icon also marks the rows of the history; the classic tab is also the template for the page tabs (players, history), with the mod's own icons in `Enabled_Image`/`Hover_Image` (outline at rest, filled under the pointer, `tools/make-tab-icons.py`) and the template's `Activated/Underline` for the chosen page; the in-game statistics sprites `UI_ingame_stats_default/active_512x512` remain the fallback | no |
| `CustomRuleSlider`, `Dorfromantik.UI.Components.UiSlider` (: `Slider`) | One rule of the custom mode's screen: `customRuleType`, `typeLabel` (`UI_Row_Label`, icon + name + value at 70 %; font sizes differ per row, 18 to 42, auto-sized), `probabilitySlider` (hexagon slider 1–9, `Animator` transitions; on a non-interactable slider the animation leaves the `Background/Highlighted` arrows visible) | copied for the lobby's rules page: label over slider, one fixed label size, the game's component removed, own `RuleSliderInput` (applies on release) | no |

## Behaviour worth knowing

- The game destroys the BepInEx manager object on scene changes. Hooks and helper objects must not depend on the plugin component (`HideManagerGameObject = true` is set by the installer as well).
- Its Mono has no `netstandard.dll`: everything loaded into the game must target .NET Framework (`net472`).
- Same generator seed + same placements = same game (tiles, quests, score, stack). Verified by replaying recordings.
- A Classic game ends when the stack is empty; `TilePlacer.CurrentTile` stays null and `RewardSystem.IsGameOver` becomes true.
- A tile that fits no slot is discarded by the game itself 0.5 s later (`TileSlotPreviewer.DiscardCurrentTileAfterDelay`); slot validity (`TileSlot.IsValid`) is recomputed for every new current tile.
- Quest reward tiles reach the stack one at a time, 0.15 s apart (`TileStack.AddRandomTilesWithDelay`, `remainingTilesToAdd`, `addingRemainingTiles`), and may draw from the tile generator. `TileStack.Height` is therefore timing-dependent until that has finished; the mod waits for it and records `Height + remainingTilesToAdd`.
- The `TileStack` object is inactive while the menu is open: `FindObjectOfType` does not find it then (`GameRecorder.FindTileStack` does).
- Undo exists: `UndoTracker` takes back exactly one turn (`maxUndoTurns = 1`), triggered by `InputRouter.Undo`.
- Every placement by input goes `InputRouter.PlaceTileOnCurrentSlot` → event → `TilePlacer.PlaceCurrentTile(TileSlot)`; rotation rules are in `TileFitter.TileFitsInSlotAtRotation`.
- A new game from code: `SaveGameLoadingInitiator.SetSelectedGameMode` + `NewGameInSelectedGameMode` (what the menu does after its dialogs); the seed comes from `TileGenerator.debug_OverwriteSeed` (-1 = off).
- Two instances run side by side when started directly (no Steam then). Started at the same moment they collide on `BepInEx/config/BepInEx.cfg` and one runs without plugins.
- Which tiles a game can contain depends on profile progress, not only on the seed: `QuestTileOption.Probability` is 0 unless its `unlockReward.state == Completed` (rewards: `RewardLibrary`, file `Rewards01.sav`; `SetupFromLoadedChallenges` also promotes rewards of completed challenge levels). Pre-placed tiles come from `PreplacedTileSectionManager.SetupPendingLockedChallenges` (challenges in `SessionQuestManager.sessionQuests` with `CurrentState == Hidden` and a tile reward), seeded with `TileGenerationSeed`.
- Biomes (`BiomeSectionManager`, DLC-gated, own random seed) and the Medieval DLC only change visuals and music. `SpecialTileSpawner` depends on the score only.
- Challenge progress: `SessionQuest.ExecuteFulfillment` (virtual; overridden by `CompositeSessionQuest`, `SessionQuest_CloseBigGroupExcludingSegmentTypes`, `SessionQuest_CloseBigGroup`, `Challenge_ScorePerPlacement` – the latter loops over the base until completed) → `OnFulfillmentChanged` → `SessionQuestWatcher.SessionQuestFulfillmentChanged` → `RewardLibrary.UpdateRewardState(id, Completed, save)` → `OnRewardUnlocked` → `SteamAchievementsManager.UnlockSteamAchievement`. Loading sets reward states directly, not through `UpdateRewardState`.
- Timed steps in the game's logic (all `WaitForSeconds`, so they follow `Time.timeScale`; the game never changes the
  time scale itself): reward tiles trickle onto the stack (`TileStack.AddRandomTilesWithDelay`, `tileGainedDelay`), a
  tile that fits nowhere is discarded after 0.5 s (`TileSlotPreviewer.DiscardCurrentTileAfterDelay`), a quest tile's
  next quest starts 1.5 s after the previous one is fulfilled (`QuestWatcher.AdvanceQuestQueueAfterDelay`, then
  `StartWatching` + a check against the board as it is then). Placing itself is synchronous:
  `TilePlacer.PlaceCurrentTile` → events → `TileStack.Advance` sets the next tile in the same frame, but the new tile is
  only finished in the next frame (Unity's `Start`): a quest tile placed in the frame it was dealt gives another quest
  state (seen 20.12.2026). No game class does logic in `Update` (only `TileStack` turns the stack towards the camera).
- Pace of network games (`UnityGameAdapter`): a scene counts as ready 1 s after loading has finished and the first tile
  is dealt (was 3 s); a tile is on offer 0.3 s after it was dealt, never while reward tiles trickle in, a quest tile is
  between two quests (`QuestAdvancePatch`, on every computer, so the next quest is always checked before the next tile)
  or no slot fits. While known placements are made again (`Hurry`: the host restoring a continued game, a client with
  several confirmed placements waiting or catching up), a tile follows one frame after it was dealt, the game runs 16×
  faster (`Time.timeScale`), its frame cap is lifted, and sounds and placement effects are off; host and client place as
  many in a row as the game offers. Why not several per frame: the game destroys the previous turn's objects with
  `Object.Destroy`, which takes effect at the end of the frame, and a quest tile placed before that comes out with
  another quest state. Measured 20.12.2026 with three test instances on one computer (about 20 frames a second each):
  40 tiles in 60 frames (40 placing, 20 waiting for reward tiles); a single game runs at many more frames. Placing one
  tile costs the game itself about 16–19 ms there (scoring, quests, groups, slot validity); the mod's recording of it
  under 0.2 ms. The log line "Made … known placements again" gives frames, placing time and what tiles waited for.
- Loading a save game (`SaveLoadSystem.SetupLoadedGame`) is much faster: it puts the saved tiles down directly
  (`TilePlacer.PlaceTileDirectly`, not placed by the player: no score, no quests) several per frame within
  `LoadingFrameBudget`. A shared game cannot be built that way without giving up the check of every placement.
- Frame cap: `SettingsRouter.SetVsyncLevel` sets `Application.targetFrameRate = 90` and `QualitySettings.vSyncCount`
  from `Constants.Settings.Graphics.VsyncCountByLevel[VsyncLevel]`. The getters of both are stripped (only the setters
  exist), so the mod sets the game's values again from `SettingsRouter.VsyncLevel` instead of remembering them.
- Quest state: `QuestManager.activeQuests` (`QuestWatcher`: `QuestTile`, `CurrentQuest.id`, `CurrentQuestIndex`, `CurrentFulfillmentStatus`, `Watching`, `conditionWatchers` with `TargetValue`/`CurrentValue`/`RemainingValue`); counters in `RewardSystem` (`Level`, `QuestFulfilledCount`, `QuestFailedCount`, `PerfectPlacementCount`). Reached through `TilePlacer.questManager`/`rewardSystem`.
- `RewardSystem.GameOver(animate, setHighscore)` → `UpdateHighscore` returns early while the leaderboard is not initialized (game started without Steam).
- `Assembly-CSharp` contains the GOG integration (`GalaxyManager`, `GogAchievementManager`), whose `GalaxyCSharp` library is not shipped with the Steam version: `Assembly.GetTypes()` throws `ReflectionTypeLoadException`; scans must use the loadable types only.
- `BacktraceManager` (crash reporter) attaches `Player.log` and a save file to crash reports.

- Some of the game's code writes Unity's `PlayerPrefs` directly instead of through `PlayerPrefsAccessor`:
  `NewsNotificationDot` (`NewsScreenOpened`, when the news screen opens), `NewsItem`, `UiLeaderboardScreen`
  (`LeaderboardFriendsOnly`), `SettingsRouter.SetChallengeInfoSectionExpanded` (also at every start, same value),
  `DeletePlayerPrefEntryOnce`, `SteamDeckInitializer`, `SaveFileManager.HardResetEverything`, developer tools. In Unity
  2021.3 `PlayerPrefs.Set*` are managed (hookable), `Get*(key, default)`, `HasKey` and the deletes are native calls.
- Board input ignores the UI layer: `PointerOverTileSlotInput` and `ActionOverTileInput` return early when an
  `EventSystem` raycast hits an object on layer 5 (UI). An overlay canvas of the mod on that layer with a
  `GraphicRaycaster` therefore takes clicks without placing tiles; with `raycastTarget = false` it lets them through.
- Camera: the rig is `OverwritingSingleton<IngameUi>.Instance.cameraContainer` (position on the ground plane);
  `CameraMovement.MoveCameraTowardsPrecisePosition(Vector3 world, float maxDuration)` on it glides there (used by the game
  for gamepad selection; the mod uses it for a click on a player's name).
- Keys the game reads itself: WASD (camera), Q/E (rotate), P, X, C, Shift, Escape, mouse buttons and wheel. The mod's
  ping key (G by default) is outside that set.
- uGUI layout: an `Image` is an `ILayoutElement` reporting its sprite's size as preferred size; a layout group takes the
  largest preferred width of a child's elements, so a background `Image` next to a `LayoutElement` makes every item
  sprite-wide. Backgrounds go on a child with `LayoutElement.ignoreLayout`.
- Closing the game from the main menu (as the Steam probe and the lobby self-test do) logs a `NullReferenceException` in
  the game's own `SetVisibleWhileOnNavigationBar.OnDestroy`; it happens during shutdown and is not caused by the mod.

## Open questions

- `Randomizer.RandomizeSeed()` (time-based) did not affect tiles, quests, score or stack in two replayed games. Biome layout is seeded separately (`biomeSeed`) and not compared yet.
- Can `SetupLoadedGame` run on an already running scene, or only during scene load?
- ~~How are biomes and the installed DLC (depot 4511560) gated?~~ Answered in M7: visual/music only (see above).

## Recordings (`.dfrec`)

With `RecordSessions = true` in `BepInEx/config/dorfgemeinschaft.cfg` the plugin writes one file per game to
`BepInEx/Dorfgemeinschaft/recordings/`. Format: see `RecordingFormat` in `Dorfgemeinschaft.Core`. All hooks live in
`RecordingPatches` and only observe; if one target is missing after a game update, none is applied.

## Sandbox and autopilot

`[Sandbox] Enabled = true` runs the game on an isolated profile under `BepInEx/Dorfgemeinschaft/sandbox/`.
`tools/autopilot.sh play [seed] [moves]` and `tools/autopilot.sh replay <file>` drive unattended games (always sandboxed,
one fresh profile per run) and write `BepInEx/Dorfgemeinschaft/autopilot-result.txt`.

## Stripped Unity

The game is built with managed code stripping: `UnityEngine.*Module.dll` lack members that exist in the reference
assemblies (only some overloads of `GUI`/`GUILayout` survive, mostly those taking `GUIContent`; `ScreenCapture.CaptureScreenshot`
only with `superSize`). `tools/StrippingCheck` runs after every plugin build and fails it on any type, method or field the
game's assemblies lack (assemblies in `BepInEx/unstripped_corlib` are skipped, they replace the game's at run time).

Missing in IMGUI (M9): `GUI.DrawTexture`, `GUI.depth`, public `Texture2D.Apply`, `GUIStyleState.background` – no textures of
our own, color only through `GUI.contentColor`/`GUI.color`. Present: `GUI.Label/Box(Rect, GUIContent, GUIStyle)`,
`GUI.Button(Rect, GUIContent, GUIStyle)`, `GUIStyle.CalcHeight/CalcSize`, `Camera.main`, `Camera.WorldToScreenPoint`.
uGUI (`UnityEngine.UI.dll`) and TextMeshPro are complete enough for the turn display: `Canvas`, `CanvasScaler`,
`Image` (sliced, filled, `pixelsPerUnitMultiplier`), layout groups, `ContentSizeFitter`, `CanvasGroup`, `TextMeshProUGUI`;
`Shader.Find("GUI/Text Shader")` works (used to draw sprites as one-colored silhouettes).

The start screen's navigation (`Navigation_Bar`, 740 wide, `MainMenuScreen` of type `NavigationBar`, layer 0): `Logo_Container`
(anchors y 0.6–1), `L1_Navigation_List` (y 0.15–0.6) with a `Spacer` (its top tenth) and `Content` (`VerticalLayoutGroup`,
spacing 10, `ContentSizeFitter`, anchored at the top below the spacer) holding `Button_MenuNav_Continue`, `_NewGame`,
`_PlayTutorial` (inactive), `_Rewards`, `Special_Steam_Awards` (inactive outside the awards) and `_Leaderboards`: each a
`ButtonManager` (OpenSans-Bold 54, upper case, `LayoutElement` preferred height 80), `ButtonSound`, and
`DynamicUiNavigationSwitcher` (points gamepad navigation to the right at the open screen); the entry of the open screen
stays lit because it keeps the selection. `L1_Navicon_Bar` (y 0–0.15) holds the icon buttons. The mod's "Multiplayer"
entry is a copy of the last entry below it; with five entries the column is centred in the list area (room above and
below at least 40) and the entries lower where the screen is too low.

Sprites and fonts the mod's interface uses, looked up by name among the loaded assets (`GameAssets`):
`UI_512x512_steep_hexagon_filled` (256 px, border 64 left/right; chips, and its left cap – a horizontally filled
`Image` turned by 90° – as the pointer under name tags), `UI_element_house_512x512` (reddish brown, so drawn as a
silhouette; host icon), `circle` (white disc; the player figures), `UI_128x128_hexagon_handle_rounded_45_outline_3pt`
(hexagon outline; ping rings), fonts `OpenSans-Bold SDF` / `OpenSans-ExtraBold SDF`. The in-game
canvas `UI_Canvas` (scene ClassicMode, sorting order 0) scales with 1920 × 1080 reference; the main menu canvas has order 1.
There is no person or player icon among the game's sprites.

The start screen's mode tab ("Classic Mode", top right) is `UI_HalfRow_Title_H2_Left` under `MainMenuUi.scoreScreen`
(`ScoreScreen`, a `HideableUi` with `GameModeLabel`): a masked holder, the background `UI_Row_Title_Background`
(`TranslucentImage` with `UI_512x512_steep_half_hexagon_left_filled`, sliced; `Ui_BiomeAffected` with modifier `Lighter`)
and `Label_CurrentGame` (OpenSans-ExtraBold 42). The bug report button below it
(`BugReportingScreen`) is shown only on the start screen by `SetVisibleWhileOnNavigationBar`. `ButtonSound` (on the
navigation entries and every `ButtonManager` button of the menus: `Menu_Click`/`Menu_Hover`) subscribes in `Awake` to the
button's `clickEvent`/`hoverEvent`; `AudioManager.Instance.PlayGlobalSound` plays them. A copy whose `clickEvent` is
replaced loses its click sound, so the mod keeps the event and switches its stored actions off (`GameButtonClick`).
The tabs (`UiTab.OnPointerEnter`/`Submit`) sound on every pointer entry and on every click: `clickSound` on the chosen
tab too, `clickInvalidSound` (`Tile_PlacementInvalid`) on a disabled one. `UiIconButton` plays its own sounds after
`onClick`, so a replaced `onClick` keeps them. Save cards (`SaveGameUi`) and the rule sliders make no sound.

Networking (`UnityEngine.UnityWebRequestModule`) is stripped to `UnityWebRequest.Get`, `SendWebRequest`, `timeout`,
`redirectLimit`, `result`, `responseCode`, `error`, `downloadedBytes`, `Abort` and `DownloadHandlerBuffer` with
`DownloadHandler.text` only – there is no `data`, no progress and no response headers, so binary files cannot be fetched
this way. The update check therefore reads two text files (manifest, signature in Base64) and leaves the package download
to the installer. `ImageConversion.LoadImage` and `Sprite.Create` exist (the mod's own icons, `ModSprites`).

Which slot lies under a screen point: ray from the camera onto the ground plane (`GridCalculator.GridToWorldPos(0,0)`),
`GridCalculator.WorldToGridPos`, then `TileSlotPreviewer.GetTileSlot` (free slot) or `World.GetTile` (placed tile).
The game's own mouse path ends in `InputRouter.MovePreviewTile(TileSlot)`, which the turn lock blocks for players not on
turn; the pointer of a waiting player is therefore computed independently in the same way.

## Turn lock

`InputRouter` checks `interactionRestriction.tileControlsAllowed` before every tile input (`PlaceTileOnCurrentSlot`,
`MovePreviewTile`, `ChangeSelectedTileSlot`, `StopTileSlotSelectionInput`, `RotatePreviewTile(float)`, and
`RotatePreviewTileOrZoom`, which zooms instead when the switch is off). `TurnLockPatches` turns the switch off for the
duration of each of these calls while it is someone else's turn and restores it in a finalizer; `VfxManager` uses the same
switch during effects. Tools (`UseTool`, `SwitchToTool`) are blocked in network games.

## Network games (development transport)

Command-line options (`LaunchOptions` in Core): `-dorf-net host|client`, `-dorf-port`, `-dorf-name`, `-dorf-bot`, and for the
host `-dorf-players`, `-dorf-seed`, `-dorf-moves`. A network game always runs in the sandbox on a fresh profile.

- `TcpTransport`: loopback only (binds and connects to 127.0.0.1), frames of 2-byte length + at most 512 bytes.
- `UnityGameAdapter`: starts the Classic game with the host's seed, offers a tile only once it has settled and fits somewhere,
  validates a placement like the game does and places it through `ShowPreviewTileAt` / `RotatePreviewTileTo` / `PlaceCurrentTile`.
- `NetPatches`: prefix on `TilePlacer.PlaceCurrentTile` turns local input into a request to the host; `InputRouter.Undo` and
  `InputRouter.DiscardCurrentPreviewTileFromInput` are blocked while a network game runs.
- `NetGame`: drives session and adapter every frame, optional bot, result in `BepInEx/Dorfgemeinschaft/net-result-<name>.txt`.
- The host keeps an ordered record of everything after the start (`PlaceConfirmed`, `SeatChanged`). A client whose game
  drifted (`Desync`) or who takes a free seat in the running game gets `StartGame(catchUp)`, sets the game up anew,
  reports `Ready`, and is sent `Begin(recordedEvents)` followed by the record; it is skipped in the turn order until then.
  A new game started from inside a running game (`SaveGameLoadingInitiator.NewGameInSelectedGameMode`) works and gives a
  new `TilePlacer`, so a new recording file. `-dorf-fault desync@n|leave@n` injects faults in test runs.
- Preview (M9): the player on turn sends where the preview tile is (`Preview`: cell and turn, on change, at most every
  0.1 s; read from `TilePlacer.CurrentTileSlot` and `CurrentTile.RotationIndex`). The others move their own preview tile
  there with `ShowPreviewTileAt` and `RotatePreviewTileTo` (`UnityGameAdapter.TryMirrorPreview`) – the same calls the mouse
  causes, outside the board state, so nothing compared between the games changes. Name tags are drawn over
  `World.GetTile`/the slot's position, projected with `Camera.main.WorldToScreenPoint`.
- Heartbeat: `Ping` every 2 s both ways; 30 s of silence ends the connection, 60 s without `Hello` too. `MessageBudget`
  limits each player to a burst of 64 packets, refilled at 32 per second.
- `SettingsRouter.SetRunInBackground` sets `Application.runInBackground` from the player's setting (default on);
  `NetGame` forces it on during network games and restores `SettingsRouter.RunInBackground` afterwards.
- Every confirmed placement carries the host's control values (tile seed, score, stack height, generated tiles, quest
  checksum – `GameRecorder.QuestState`); a client whose game differs stops and reports a desync.
- Handshake: `Ready` carries the content fingerprint (`UnityGameAdapter.ContentHash`: reward states, challenge states and
  levels, game mode, hashed as a sorted set with `StateHash.OfSet`). A different fingerprint is rejected with `GameContentMismatch`.
- `ProgressFreezePatches`: every declared `SessionQuest.ExecuteFulfillment` (found by scanning the game assembly, GOG types
  skipped) is skipped while progress is frozen (multiplayer outside group games), `RewardFreezePatch` does the same for
  `RewardLibrary.UpdateRewardState`. The result line `progress-frozen-outside-games` reports it, `steam-writes-blocked`
  counts what the sandbox stopped.

## Groups (M12)

- Every network game is a group game. Before the game is built, `ProgressBridge.Apply` sets the game to the group's start
  progress completed from the new-player baseline (captured once in `RewardLibrary.SetupFromLoadedChallenges`, i.e. the
  empty multiplayer profile at boot): challenges in the order parents → parts with `SetCurrentProgress` and
  `SetCurrentLevelIndex` (not `LoadFromData`: its `OnFulfillmentChanged` would make a game still on screen celebrate),
  `isPinned = false`, `UpdateSessionQuestData(save: false)`, `UpdateOrder`; rewards directly (`state` and `rewardData`).
  Then it reads everything back and refuses to start on any difference.
- During a group game challenges advance as in a game of one's own (`SandboxState.BeginGroupGame`), and the rewards they
  unlock take effect at once (`RewardFreezePatch` → `ProgressBridge.Unlock`: `state` and `rewardData`, neither
  `Rewards01.sav` nor `OnRewardUnlocked`, whose only listeners are the Steam/GOG achievements). The unlock happens inside
  `SessionQuestWatcher.SessionQuestFulfillmentChanged` (fired from `OnTilePlaced_QuestsProcessed`), so at the same
  placement on every computer. What reads reward states during a game: `QuestTileOption.Probability` (quest tiles; the
  tile itself is chosen with the tile's own seed, `QuestSystemConfiguration.GetRandomQuestTile`), `Biome.IsUnlocked`
  (after a biome reward the watcher calls `CreativeModeConfigurationInitializer.ApplyExcludedBiomes`, which rebuilds the
  biome sections) and the colour sets of `Biome`/`ColorSet`. Games begun before 0.3.0 (`UnlockTiming.NextGame`, group
  files before version 4) only note them (`SandboxState.DeferredRewards`) for the group's next game, as when their first
  placements were made. The full-screen effect shows either way.
- The one challenge input that differs between the players' games is turning the tile: only the player on turn turns it
  (`RewardSystem.RotateTile`), the others see the end position. In network games `RotationCountPatch` switches the game's
  own counting off and `UnityGameAdapter.TryPlace` counts one turn, before the placement, when the tile is placed in
  another position than its natural one: the position it was dealt in (`DealtRotationPatch`), or for a tile whose fit
  changes with the turn the first fitting position from there (as `TileAdaptor` turns it). The same in every game.
- `GameRecorder.QuestState` (recording format 3) also hashes `ConsecutivePlacementsWithoutRotate`, `ConsecutivePerfectFits`
  and every challenge's level and state, sorted by id (the game's own order follows the translated titles): a challenge that
  advances differently in one game shows up as a desync.
- What a player keeps: one file per group in `BepInEx/Dorfgemeinschaft/groups/` (`<id>.dgroup`, `GroupCodec`, previous
  version as `.bak`; local tests: `test-groups/<name>/`). Progress is the game's own save values (reward states, challenge
  levels and counters); the open game is the list of placements with the progress it started from. Continuing places them
  again from that progress (`HostSession` restore), so the game is rebuilt exactly; the first placement whose control
  values differ stops it.

## Steam integration

- The game's `com.rlabrecque.steamworks.net.dll` is stripped to what the game uses (49 types: user, friends names, stats, leaderboards, utils). `steam_api64.dll` is complete (SDK 1.53a; flat API accessors `SteamAPI_SteamMatchmaking_v009`, `SteamAPI_SteamNetworkingMessages_SteamAPI_v002`, `SteamAPI_SteamNetworkingSockets_SteamAPI_v012`, `SteamAPI_SteamFriends_v017`, `SteamAPI_SteamUtils_v010`).
- `SteamNative` holds the mod's own P/Invoke bindings; `SteamCallbacks.cs` the callback structs (Windows packing 8) and their numbers.
- `tools/steam-probe.sh` checks the whole path against the real Steam client: bindings (lobby, callbacks, a networking message to oneself) and the multiplayer lobby flow (host, member list, leave).
- `SteamTransport`: ISteamNetworkingMessages on channel 4711, reliable. The lobby is the guest list (host accepts lobby members only, a guest the lobby owner only). Callbacks used: `LobbyChatUpdate` (506), `GameLobbyJoinRequested` (333), `SteamNetworkingMessagesSessionRequest` (1251), `…SessionFailed` (1252).
- Layouts relied on (SDK 1.53, 64-bit): `SteamNetworkingIdentity` is 136 bytes (type at 0, Steam id at 8, type 16 = Steam id); `SteamNetworkingMessage_t` has the data pointer at 0, the size at 8 and the sender identity at 16. Verified by the probe's message to self.
- Steam delivers networking messages addressed to one's own Steam id.
- `ISteamFriends::ActivateGameOverlayToWebPage` (flat `SteamAPI_ISteamFriends_ActivateGameOverlayToWebPage`, mode 0 = default) opens a page in the overlay; `ExternalLink` uses it when the overlay is on, else `Application.OpenURL`.
- `SteamLobby`: multiplayer mode (`[Multiplayer] Enabled` or `-dorf-multiplayer`; an invitation accepted while the game is closed arrives as `+connect_lobby <id>`). Lobbies of the mod carry the data key `dorfgemeinschaft` = mod version.
- Open tables: the lobby is friends-only (`k_ELobbyTypeFriendsOnly` = 1) and carries `group` (32 hex digits), `players` and `host` (the owner's Steam id). Friends' lobbies come from `ISteamFriends::GetFriendCount/GetFriendByIndex` (flag `k_EFriendFlagImmediate` = 4) and `GetFriendGamePlayed` (`FriendGameInfo_t`: game id with the app id in the low 24 bits, ip, ports, lobby id; the lobby id is set only for lobbies friends may join). `ISteamMatchmaking::RequestLobbyData` answers with `LobbyDataUpdate_t` (505: lobby, member, success byte; lobby == member for the lobby's own data). Admission: `ISteamFriends::HasFriend(id, k_EFriendFlagImmediate)`.
