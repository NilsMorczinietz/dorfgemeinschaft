using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Localization;
using Dorfgemeinschaft.Plugin.Groups;
using Dorfgemeinschaft.Plugin.Ui;
using Dorfgemeinschaft.Session;

namespace Dorfgemeinschaft.Plugin.Steam;

/// <summary>
/// The groups of this computer as cards, made from the game's save cards: the board of the group's
/// last game as the picture, its name where a save game has its score, who plays in it over the
/// picture when pointed at. The "+" founds a new group (with a name), a click on a group's card opens
/// a table with it, the hexagon in its corner deletes it here (the others keep their copies). Only
/// while no table is open; groups beyond the cards are reached with "Change group" in the lobby.
/// </summary>
internal sealed partial class SteamLobby
{
    /// <summary>With the "+", two rows of four: more would push the screen past its bottom.</summary>
    private const int MaxGroupCards = 7;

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
        // After a finished game its result stands where the introduction would: how it went, then each player.
        if (message != null && message == outcomeMessage && outcomeTally.Count > 0)
        {
            content.Text(message(), MenuTextKind.Notice);
            AddTally(content);
            resultAbove = true;
        }
        else
        {
            content.Text(Localizer.T(UiText.GroupsIntro), MenuTextKind.Description);
        }

        content.Heading(Localizer.T(UiText.GroupsHeading));
        var groups = gallery?.Groups ?? Groups();
        var cards = new List<MenuCard> { new MenuCard("+", string.Empty, BeginNaming) };
        foreach (var group in groups.Take(MaxGroupCards))
        {
            var chosen = group;
            var picture = groupPictures.TryGetValue(chosen.Id, out var shot) ? shot : null;

            // A friend's table for the group is joined, not opened a second time.
            cards.Add(OpenTableCard(chosen, picture) ?? new MenuCard(GroupTitle(chosen), Details(chosen), () => HostWith(chosen), () => groupToDelete = chosen)
            {
                Picture = picture,
            });
        }

        content.Cards(cards.ToArray());
        if (groups.Count > MaxGroupCards)
        {
            content.Text(Localizer.F(UiText.GroupsMore, groups.Count - MaxGroupCards));
        }

        if (groupNameDraft != null)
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
                string.Empty,
                new PanelButton(Localizer.T(UiText.Yes), () => DeleteGroup(doomed)),
                new PanelButton(Localizer.T(UiText.No), () => groupToDelete = null))
            {
                Cancel = () => groupToDelete = null,
                Card = new MenuCard(GroupTitle(doomed), string.Empty, () => { })
                {
                    Picture = groupPictures.TryGetValue(doomed.Id, out var picture) ? picture : null,
                },
            };
        }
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
        if (group.Members.Count == 0)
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
        }

        return groupList;
    }

    private void BeginNaming()
    {
        groupToDelete = null;
        groupNameDraft = Localizer.F(UiText.NewGroupDefault, (gallery?.Groups ?? Groups()).Count + 1);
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
        if (gallery != null)
        {
            return;
        }

        var group = Group.New(Guid.NewGuid(), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), GroupProgress.Empty, title);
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
        if (gallery != null)
        {
            return;
        }

        if (!Store.Remove(group.Id))
        {
            message = () => Localizer.T(UiText.GroupDeleteFailed);
        }

        groupList = null;
    }

    /// <summary>A click on a group's card: a table is opened, with this group from the start.</summary>
    private void HostWith(Group group)
    {
        if (gallery != null)
        {
            return;
        }

        hostGroup = group.Id;
        Host();
    }
}
