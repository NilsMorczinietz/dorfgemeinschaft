using System;
using System.Collections.Generic;
using System.Globalization;

namespace Dorfgemeinschaft.Localization;

/// <summary>Languages of the mod's own texts. Everything else falls back to English.</summary>
public enum UiLanguage
{
    English,
    German,
}

/// <summary>Every text the mod shows to players. Placeholders are numbered as in <see cref="string.Format(string, object[])"/>.</summary>
public enum UiText
{
    MenuEntry,
    SeatOnTurn,
    PanelHint,
    WaitingForSteam,
    SteamUnavailable,
    SteamInterfacesMissing,
    HostGame,
    OpeningGame,
    Joining,
    LobbyCreateFailed,
    InvitationIgnored,
    JoinFailed,
    NotAModGame,
    OtherModVersion,
    HostGone,
    OverlayOff,
    OpenAt,
    WaitingForHost,
    InviteFriends,
    StartGame,
    InviteToFreeSeat,
    Leave,
    EndGame,
    Connecting,
    SettingUpGame,
    You,
    SeatLeft,
    SeatCatchingUp,
    OutcomeTitle,
    OutcomeGameOver,
    OutcomeLeft,
    OutcomeEndedByHost,
    OutcomeHostLost,
    OutcomeKeptDrifting,
    OutcomeFailed,
    RejectProtocol,
    RejectModVersion,
    RejectGameVersion,
    RejectFull,
    RejectRunning,
    RejectNotInvited,
    RejectContent,
    GroupName,
    GroupNew,
    GroupInfo,
    GroupOpenGame,
    SeatNew,
    ChangeGroup,
    ContinueGame,
    NewGame,
    DiscardQuestion,
    Back,
    DiscardAndStart,
    GroupsSyncing,
    GroupRestoring,
    GroupRestoreSkipped,
    OutcomeGameSaved,
    UpdateChecking,
    UpdateRequired,
    UpdateNow,
    UpdateWhatsNew,
    UpdateStarting,
    UpdateFailed,
    BoardNotStarted,
    BoardNotStartedHost,
    BoardNotStartedGuest,
    BoardOpenMenu,
    BoardLeaveLobby,
    HomeInLobby,
    HomeInGame,
    ShowUnlocks,
    GroupsIntro,
    GroupsHeading,
    GroupsMore,
    GroupCardNotPlayed,
    GroupCardGames,
    GroupCardOneGame,
    GroupCardOpen,
    NewGroupTitle,
    NewGroupPlaceholder,
    NewGroupDefault,
    NewGroupCreate,
    DeleteGroupQuestion,
    GroupSaveFailed,
    GroupDeleteFailed,
    Yes,
    No,
}

/// <summary>The mod's texts in English and German.</summary>
public static class UiStrings
{
    private static readonly Dictionary<UiText, string[]> Table = new Dictionary<UiText, string[]>
    {
        [UiText.MenuEntry] = T("Multiplayer", "Mehrspieler"),
        [UiText.SeatOnTurn] = T("On turn", "Am Zug"),
        [UiText.PanelHint] = T("F8 hides this panel", "F8 blendet dieses Feld aus"),
        [UiText.WaitingForSteam] = T("Waiting for Steam …", "Warte auf Steam …"),
        [UiText.SteamUnavailable] = T("Steam is not available. Start the game through Steam.", "Steam ist nicht verfügbar. Starte das Spiel über Steam."),
        [UiText.SteamInterfacesMissing] = T(
            "This Steam client does not offer what multiplayer needs.",
            "Dieser Steam-Client bietet nicht, was der Mehrspielermodus braucht."),
        [UiText.HostGame] = T("Host a game", "Spiel eröffnen"),
        [UiText.OpeningGame] = T("Opening the game …", "Spiel wird eröffnet …"),
        [UiText.Joining] = T("Joining …", "Trete bei …"),
        [UiText.LobbyCreateFailed] = T("Steam could not open the game (code {0}).", "Steam konnte das Spiel nicht eröffnen (Code {0})."),
        [UiText.InvitationIgnored] = T("Invitation ignored: leave the current game first.", "Einladung ignoriert: Verlasse zuerst das laufende Spiel."),
        [UiText.JoinFailed] = T("Could not join (code {0}). The game may be full.", "Beitritt nicht möglich (Code {0}). Vielleicht ist das Spiel voll."),
        [UiText.NotAModGame] = T("That is not a Dorfgemeinschaft game.", "Das ist kein Dorfgemeinschaft-Spiel."),
        [UiText.OtherModVersion] = T("The host uses version {0} of the mod, you have {1}.", "Der Host nutzt Version {0} der Mod, du hast {1}."),
        [UiText.HostGone] = T("The host has left.", "Der Host ist gegangen."),
        [UiText.OverlayOff] = T("Switch on the Steam overlay to invite friends.", "Zum Einladen das Steam-Overlay einschalten."),
        [UiText.OpenAt] = T("Open at {0}", "Offen bei {0}"),
        [UiText.WaitingForHost] = T("Waiting for the host …", "Warte auf den Host …"),
        [UiText.InviteFriends] = T("Invite friends", "Freunde einladen"),
        [UiText.StartGame] = T("Start game", "Spiel starten"),
        [UiText.InviteToFreeSeat] = T("Invite to the free seat", "Zum freien Platz einladen"),
        [UiText.Leave] = T("Leave", "Verlassen"),
        [UiText.EndGame] = T("End game for everyone", "Spiel für alle beenden"),
        [UiText.Connecting] = T("Connecting to the host …", "Verbinde mit dem Host …"),
        [UiText.SettingUpGame] = T("Setting up the game …", "Spiel wird vorbereitet …"),
        [UiText.You] = T("you", "du"),
        [UiText.SeatLeft] = T("Left", "Gegangen"),
        [UiText.SeatCatchingUp] = T("Catching up", "Holt auf"),
        [UiText.OutcomeTitle] = T("Game ended", "Spiel beendet"),
        [UiText.OutcomeGameOver] = T("{0} tiles placed, {1} points together.", "{0} Plättchen gelegt, gemeinsam {1} Punkte."),
        [UiText.OutcomeLeft] = T("You left the game.", "Du hast das Spiel verlassen."),
        [UiText.OutcomeEndedByHost] = T("The host ended the game.", "Der Host hat das Spiel beendet."),
        [UiText.OutcomeHostLost] = T("The connection to the host was lost.", "Die Verbindung zum Host ist abgebrochen."),
        [UiText.OutcomeKeptDrifting] = T(
            "Your game kept drifting from the host's, so you were taken out.",
            "Dein Spiel wich immer wieder von dem des Hosts ab, deshalb wurdest du herausgenommen."),
        [UiText.OutcomeFailed] = T("The game could not go on: {0}", "Das Spiel konnte nicht weiterlaufen: {0}"),
        [UiText.RejectProtocol] = T(
            "The host uses another version of the mod (network protocol {0}).",
            "Der Host nutzt eine andere Version der Mod (Netzwerkprotokoll {0})."),
        [UiText.RejectModVersion] = T("The host uses version {0} of the mod.", "Der Host nutzt Version {0} der Mod."),
        [UiText.RejectGameVersion] = T("The host has version {0} of Dorfromantik.", "Der Host hat Dorfromantik in Version {0}."),
        [UiText.RejectFull] = T("The game is full.", "Das Spiel ist voll."),
        [UiText.RejectNotInvited] = T(
            "Only the group's members and the host's Steam friends can sit down here.",
            "Hier spielen nur Mitglieder der Gruppe und Steam-Freunde des Hosts."),
        [UiText.RejectRunning] = T("The game is already running and has no free seat.", "Das Spiel läuft schon und hat keinen freien Platz."),
        [UiText.RejectContent] = T(
            "Your game content differs from the host's (another game version?).",
            "Dein Spielinhalt weicht von dem des Hosts ab (andere Spielversion?)."),
        [UiText.GroupName] = T("Group: {0}", "Gruppe: {0}"),
        [UiText.GroupNew] = T("New group", "Neue Gruppe"),
        [UiText.GroupInfo] = T("{0} of {1} unlocked · {2} games", "{0} von {1} freigeschaltet · {2} Partien"),
        [UiText.GroupOpenGame] = T("Open game: {0} tiles, {1} points", "Offene Partie: {0} Plättchen, {1} Punkte"),
        [UiText.SeatNew] = T("New", "Neu"),
        [UiText.ChangeGroup] = T("Change group", "Gruppe wechseln"),
        [UiText.ContinueGame] = T("Continue", "Weiterspielen"),
        [UiText.NewGame] = T("New game", "Neue Partie"),
        [UiText.DiscardQuestion] = T(
            "Start a new game? The open game is dropped; what it unlocked stays.",
            "Neue Partie beginnen? Die offene Partie wird verworfen, ihre Freischaltungen bleiben."),
        [UiText.Back] = T("Back", "Zurück"),
        [UiText.DiscardAndStart] = T("Drop and start", "Verwerfen und starten"),
        [UiText.GroupsSyncing] = T("Comparing the group's progress …", "Gruppenstand wird abgeglichen …"),
        [UiText.GroupRestoring] = T("Continuing the game: {0} of {1} tiles …", "Partie wird fortgesetzt: {0} von {1} Plättchen …"),
        [UiText.GroupRestoreSkipped] = T(
            "{0} saved tiles could not be placed the same way again; the game goes on from there.",
            "{0} gespeicherte Plättchen ließen sich nicht gleich legen; die Partie geht ab dort weiter."),
        [UiText.OutcomeGameSaved] = T(
            "The game is saved and can be continued with this group.",
            "Die Partie ist gespeichert und kann mit dieser Gruppe fortgesetzt werden."),
        [UiText.UpdateChecking] = T("Looking for updates …", "Suche nach Updates …"),
        [UiText.UpdateRequired] = T(
            "Version {0} is out. Everyone needs it to play together.",
            "Version {0} ist da. Zum gemeinsamen Spielen brauchen alle sie."),
        [UiText.UpdateNow] = T("Update now", "Jetzt aktualisieren"),
        [UiText.UpdateWhatsNew] = T("What's new?", "Was ist neu?"),
        [UiText.UpdateStarting] = T(
            "Updating … the game closes and starts again by itself.",
            "Wird aktualisiert … das Spiel schließt sich und startet von selbst neu."),
        [UiText.UpdateFailed] = T(
            "The update could not be started. The release page has the download.",
            "Das Update ließ sich nicht starten. Der Download liegt auf der Release-Seite."),
        [UiText.BoardNotStarted] = T("The game has not started yet.", "Die Partie hat noch nicht begonnen."),
        [UiText.BoardNotStartedHost] = T("Start it in the multiplayer menu.", "Starte sie im Mehrspieler-Menü."),
        [UiText.BoardNotStartedGuest] = T("It begins when {0} starts it.", "Es geht los, sobald {0} sie startet."),
        [UiText.BoardOpenMenu] = T("Multiplayer", "Mehrspieler"),
        [UiText.BoardLeaveLobby] = T("Play alone", "Allein spielen"),
        [UiText.GroupsIntro] = T("Play one landscape together, taking turns. Every group keeps its own unlocks and its open game.", "Spielt zusammen an einer Landschaft, reihum. Jede Gruppe behält ihre eigenen Freischaltungen und ihre offene Partie."),
        [UiText.GroupsHeading] = T("Groups", "Gruppen"),
        [UiText.GroupsMore] = T("{0} more under “Change group” in the lobby.", "{0} weitere unter „Gruppe wechseln“ in der Lobby."),
        [UiText.GroupCardNotPlayed] = T("New", "Neu"),
        [UiText.GroupCardGames] = T("{0} games", "{0} Partien"),
        [UiText.GroupCardOneGame] = T("1 game", "1 Partie"),
        [UiText.GroupCardOpen] = T("Game open", "Partie offen"),
        [UiText.NewGroupTitle] = T("What should your group be called?", "Wie soll eure Gruppe heißen?"),
        [UiText.NewGroupPlaceholder] = T("Name of the group", "Name der Gruppe"),
        [UiText.NewGroupDefault] = T("Group {0}", "Gruppe {0}"),
        [UiText.NewGroupCreate] = T("Found", "Gründen"),
        [UiText.DeleteGroupQuestion] = T("Are you sure you want to delete this group?", "Bist du dir sicher, dass du diese Gruppe löschen willst?"),
        [UiText.GroupSaveFailed] = T("The group could not be saved.", "Die Gruppe ließ sich nicht speichern."),
        [UiText.GroupDeleteFailed] = T("The group could not be deleted.", "Die Gruppe ließ sich nicht löschen."),
        [UiText.Yes] = T("Yes", "Ja"),
        [UiText.No] = T("No", "Nein"),
        [UiText.HomeInLobby] = T("In the lobby · {0}/{1}", "In der Lobby · {0}/{1}"),
        [UiText.HomeInGame] = T("Game running · {0}/{1}", "Partie läuft · {0}/{1}"),
        [UiText.ShowUnlocks] = T("Unlocks", "Freischaltungen"),
    };

    /// <summary>Every text key, for checks.</summary>
    public static IEnumerable<UiText> All => Table.Keys;

    public static string Get(UiLanguage language, UiText text) =>
        Table.TryGetValue(text, out var translations) ? translations[(int)language] : text.ToString();

    /// <summary>Fills the placeholders; numbers are written the same in every language.</summary>
    public static string Format(UiLanguage language, UiText text, params object[] args) =>
        string.Format(CultureInfo.InvariantCulture, Get(language, text), args);

    private static string[] T(string english, string german) => new[] { english, german };
}
