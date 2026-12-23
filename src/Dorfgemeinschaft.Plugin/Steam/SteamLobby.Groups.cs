using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Localization;
using Dorfgemeinschaft.Plugin.Groups;
using Dorfgemeinschaft.Plugin.Ui;
using Dorfgemeinschaft.Plugin.Updates;
using Dorfgemeinschaft.Session;

namespace Dorfgemeinschaft.Plugin.Steam;

/// <summary>
/// The save games (groups) of this computer as cards, made from the game's save cards: the board of
/// the last game as the picture, its name where a save game has its score, who plays in it over the
/// picture when pointed at. The "+" creates a new save game (with a name) of this player's, a click on
/// a card opens a table with it (or joins a friend's open table). A save game whose host is somebody
/// else opens only at that host's table: its card names the host, and a click says so. The hexagon
/// in a card's corner deletes it here (the others keep their copies). Only while no table is open;
/// more than fit are paged through.
/// </summary>
internal sealed partial class SteamLobby
{
    /// <summary>With the "+", two rows of four: more would push the screen past its bottom, so they are paged.</summary>
    private const int MaxGroupCards = 7;

    /// <summary>Which page of save games is shown (0: the most recently played).</summary>
    private int savesPage;

    /// <summary>A save game this player was removed from, clicked: the note about it waits to be closed.</summary>
    private Group? removedGroupShown;

    /// <summary>Somebody else's save game, clicked while it is not open: the note who opens it waits to be closed.</summary>
    private Group? othersGroupShown;

    /// <summary>The groups on the cards; read again (null) when the screen opens, after a game and after a change.</summary>
    private List<Group>? groupList;
    private Dictionary<Guid, UnityEngine.Texture2D?> groupPictures = new Dictionary<Guid, UnityEngine.Texture2D?>();
    private bool menuWasOpen;

    /// <summary>The name typed for a new group; null while nobody is founding one.</summary>
    private string? groupNameDraft;

    /// <summary>The group whose deletion waits for a yes.</summary>
    private Group? groupToDelete;

    /// <summary>The group the next table is opened with (chosen on its card).</summary>
    private Guid? hostGroup;

    private static GroupStore Store => new GroupStore(Plugin.GroupDirectory);

    /// <summary>Like a game mode's page: what it is for, the "Groups" strip and the cards; the questions over them when one is asked.</summary>
    private void AddGroupCards(MenuContent content)
    {
        // A note (how the last game ended, why a table could not be opened or joined) stands where the
        // introduction would, above the cards; after a finished game each player follows it.
        var notice = message?.Invoke();
        if (!string.IsNullOrEmpty(notice))
        {
            content.Text(notice!, MenuTextKind.Notice);
            if (message == outcomeMessage)
            {
                AddTally(content);
            }

            resultAbove = true;
        }
        else
        {
            content.Text(Localizer.T(UiText.GroupsIntro), MenuTextKind.Description);
        }

        content.Heading(Localizer.T(UiText.GroupsHeading));
        var groups = Groups();
        var pages = Math.Max(1, (groups.Count + MaxGroupCards - 1) / MaxGroupCards);
        savesPage = Math.Max(0, Math.Min(savesPage, pages - 1));
        var cards = new List<MenuCard> { new MenuCard("+", string.Empty, BeginNaming) };
        foreach (var group in groups.Skip(savesPage * MaxGroupCards).Take(MaxGroupCards))
        {
            var chosen = group;
            var picture = Picture(chosen);
            if (chosen.IsRemoved(OwnKey))
            {
                // Taken out by another player: the card stays (it can be deleted), but no table opens with it.
                cards.Add(new MenuCard(GroupTitle(chosen), Localizer.T(UiText.MemberRemoved), () => removedGroupShown = chosen, () => groupToDelete = chosen)
                {
                    Picture = picture,
                    Announced = true,
                });
                continue;
            }

            // A friend's table for the save game is joined, not opened a second time; only its host opens one.
            var ours = chosen.MayHost(OwnKey) || chosen.Host.Length == 0;
            cards.Add(OpenTableCard(chosen, picture) ?? new MenuCard(
                GroupTitle(chosen),
                ours ? Details(chosen) : (Details(chosen) + "\n" + HostLine(chosen)).TrimEnd(),
                ours ? () => HostWith(chosen) : () => othersGroupShown = chosen,
                () => groupToDelete = chosen)
            {
                Picture = picture,
            });
        }

        content.Cards(cards.ToArray());
        if (pages > 1)
        {
            content.Buttons(
                new PanelButton(Localizer.T(UiText.SavesNewer), () => savesPage--, savesPage > 0),
                new PanelButton(Localizer.T(UiText.SavesOlder), () => savesPage++, savesPage < pages - 1));
        }

        if (joinProblem != null)
        {
            content.Dialog = JoinProblemDialog(joinProblem);
        }
        else if (groupNameDraft != null)
        {
            content.Dialog = new PopupContent(
                Localizer.T(UiText.NewGroupTitle),
                string.Empty,
                new PanelButton(Localizer.T(UiText.NewGroupCreate), CreateGroup),
                new PanelButton(Localizer.T(UiText.Back), () => groupNameDraft = null))
            {
                Input = new PopupInput(groupNameDraft, Localizer.T(UiText.NewGroupPlaceholder), PlayerName.MaxCharacters, typed => groupNameDraft = typed),
                Cancel = () => groupNameDraft = null,
            };
        }
        else if (groupToDelete != null)
        {
            // Asked like the game asks about a save game: the question, the card, yes or no.
            var doomed = groupToDelete;
            content.Dialog = new PopupContent(
                Localizer.T(UiText.DeleteGroupQuestion),
                Localizer.T(UiText.DeleteGroupNote),
                new PanelButton(Localizer.T(UiText.Yes), () => DeleteGroup(doomed)),
                new PanelButton(Localizer.T(UiText.No), () => groupToDelete = null))
            {
                Cancel = () => groupToDelete = null,
                Card = new MenuCard(GroupTitle(doomed), string.Empty, () => { })
                {
                    Picture = Picture(doomed),
                },
            };
        }
        else if (othersGroupShown != null)
        {
            content.Dialog = HostAwayDialog(othersGroupShown, Whereabouts(othersGroupShown));
        }
        else if (removedGroupShown != null)
        {
            var shown = removedGroupShown;
            void Close() => removedGroupShown = null;
            content.Dialog = new PopupContent(
                GroupTitle(shown),
                Localizer.T(UiText.SelfRemoved),
                new PanelButton(Localizer.T(UiText.Back), Close),
                new PanelButton(Localizer.T(UiText.DeleteGroup), () =>
                {
                    Close();
                    groupToDelete = shown;
                }))
            {
                Cancel = Close,
            };
        }
    }

    /// <summary>
    /// A click on another host's save game that is not open: where its host is. It follows what Steam says, so once the
    /// host opens the save game, the player sits down from here.
    /// </summary>
    private PopupContent HostAwayDialog(Group group, HostWhereabouts where)
    {
        void Close() => othersGroupShown = null;
        var buttons = new List<PanelButton> { new PanelButton(Localizer.T(UiText.Back), Close) };
        if (TableOf(group) is { } table)
        {
            buttons.Insert(0, new PanelButton(Localizer.T(UiText.Join), () => JoinTable(table)));
        }

        return new PopupContent(HostAway.Title(Localizer.Language, where), HostAway.Describe(Localizer.Language, where, HostName(group)), buttons.ToArray())
        {
            Cancel = Close,
        };
    }

    /// <summary>Why the player could not sit down, with the button that helps, if one does.</summary>
    private PopupContent JoinProblemDialog(JoinProblem problem)
    {
        void Close() => joinProblem = null;
        var buttons = new List<PanelButton> { new PanelButton(Localizer.T(UiText.Back), Close) };
        if (problem.UpdateHelps && UpdateService.Current is { } updates)
        {
            // The host has a newer version than this game knew of when it started.
            buttons.Insert(0, new PanelButton(Localizer.T(UiText.LookForUpdate), () =>
            {
                Close();
                updates.CheckAgain();
            }));
        }
        else if (problem.CanRetry && triedLobby != 0)
        {
            buttons.Insert(0, new PanelButton(Localizer.T(UiText.TryAgain), () => Join(triedLobby, triedHost)));
        }

        return new PopupContent(Localizer.T(UiText.JoinProblemTitle), problem.Describe(Localizer.Language), buttons.ToArray())
        {
            Cancel = Close,
        };
    }

    /// <summary>The name the save game knows its host by (its host has always played in it, so is among its members); empty if not known.</summary>
    private static string HostName(Group group) =>
        group.Members.FirstOrDefault(m => m.Key == group.Host)?.Name ?? string.Empty;

    private static string HostLine(Group group) =>
        HostName(group) is { Length: > 0 } name ? Localizer.F(UiText.GroupCardHost, name) : string.Empty;

    /// <summary>This player's key, as the save games name their players.</summary>
    private string OwnKey => selfId != 0 ? SteamTransport.KeyFor(selfId) : string.Empty;

    /// <summary>The save game's picture, read once per screen (and for the cards of other pages when they are turned to).</summary>
    private UnityEngine.Texture2D? Picture(Group group)
    {
        if (!groupPictures.TryGetValue(group.Id, out var picture))
        {
            picture = GroupPictures.Texture(Store, group.Id);
            groupPictures[group.Id] = picture;
        }

        return picture;
    }

    /// <summary>The group's name, or "New group" for one that has neither a name nor players yet.</summary>
    private static string GroupTitle(Group group)
    {
        var name = group.Name(3);
        return name.Length > 0 ? name : Localizer.T(UiText.GroupNew);
    }

    /// <summary>
    /// Over the picture when the card is pointed at: who plays in the group (its games, when the
    /// name already lists the players), and whether a game waits.
    /// </summary>
    private static string Details(Group group)
    {
        if (group.ActiveMembers.Count == 0)
        {
            return Localizer.T(UiText.GroupCardNotPlayed);
        }

        var line = group.Title.Length > 0
            ? group.MemberNames(3)
            : group.GamesFinished == 1 ? Localizer.T(UiText.GroupCardOneGame) : Localizer.F(UiText.GroupCardGames, group.GamesFinished);
        return group.Open is { Length: > 0 } ? line + "\n" + Localizer.T(UiText.GroupCardOpen) : line;
    }

    /// <summary>This computer's groups, the most recently played first.</summary>
    private List<Group> Groups()
    {
        // Another game (or a copy of the folder) may have written the files since the screen was last open.
        var open = menu.IsOpen;
        if (open && !menuWasOpen)
        {
            groupList = null;
        }

        menuWasOpen = open;
        if (groupList == null)
        {
            var store = Store;
            groupList = new GroupDesk(store.LoadAll(), string.Empty).Groups.ToList();
            groupPictures = groupList.Take(MaxGroupCards).ToDictionary(g => g.Id, g => GroupPictures.Texture(store, g.Id));
            savesPage = 0;
        }

        return groupList;
    }

    private void BeginNaming()
    {
        groupToDelete = null;
        removedGroupShown = null;
        groupNameDraft = Localizer.F(UiText.NewGroupDefault, Groups().Count + 1);
    }

    /// <summary>The "+" card's question answered: the group is saved, and a table opens with it.</summary>
    private void CreateGroup()
    {
        var title = Group.CleanTitle(groupNameDraft);
        if (title.Length == 0)
        {
            title = Localizer.F(UiText.NewGroupDefault, Groups().Count + 1);
        }

        groupNameDraft = null;
        // This player's save game: only they open it (without Steam's identity yet, the first table names the host).
        var group = Group.New(Guid.NewGuid(), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), GroupProgress.Empty, title, OwnKey.Length > 0 ? OwnKey : null);
        if (!Store.Save(group))
        {
            message = () => Localizer.T(UiText.GroupSaveFailed);
            return;
        }

        Plugin.Log.LogInfo($"Groups: founded group {group.Id.ToString("N", CultureInfo.InvariantCulture).Substring(0, 8)}.");
        groupList = null;
        HostWith(group);
    }

    private void DeleteGroup(Group group)
    {
        groupToDelete = null;
        if (!Store.Remove(group.Id))
        {
            message = () => Localizer.T(UiText.GroupDeleteFailed);
        }

        groupList = null;
    }

    /// <summary>A click on a group's card: a table is opened, with this group from the start.</summary>
    private void HostWith(Group group)
    {
        hostGroup = group.Id;
        Host();
    }
}
