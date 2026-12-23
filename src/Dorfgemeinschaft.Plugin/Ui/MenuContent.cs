using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Dorfgemeinschaft.Settings;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>How a line of text in the multiplayer menu is meant.</summary>
internal enum MenuTextKind
{
    /// <summary>Ordinary text: what this screen is about, what is happening.</summary>
    Body,

    /// <summary>Something that happened and that the player should read (an error, how a game ended).</summary>
    Notice,

    /// <summary>What the screen is for, below its title, with the screen's icon beside it (like a game mode's description).</summary>
    Description,
}

/// <summary>One player in the list.</summary>
internal readonly struct MenuSeat
{
    /// <param name="index">The seat (0: the host, with the house); -1 for a player who sits nowhere.</param>
    /// <param name="click">Null: only shown; else the row is a button (the players page).</param>
    public MenuSeat(int index, string name, string status, bool isLocal, bool present, Action? click = null)
    {
        Index = index;
        Name = name;
        Status = status;
        IsLocal = isLocal;
        Present = present;
        Click = click;
    }

    public int Index { get; }

    public string Name { get; }

    /// <summary>Short status for the right-hand column ("On turn", "Left"); may be empty.</summary>
    public string Status { get; }

    public bool IsLocal { get; }

    public bool Present { get; }

    public Action? Click { get; }
}

/// <summary>One card in a row of cards, like the game's save games: a group, or the "+" for a new one.</summary>
internal sealed class MenuCard
{
    public MenuCard(string title, string details, Action click, Action? delete = null)
    {
        Title = title;
        Details = details;
        Click = click;
        Delete = delete;
    }

    /// <summary>A card's name; "+" alone is drawn like the game's card for a new game.</summary>
    public string Title { get; }

    /// <summary>One short line shown over the picture when the card is pointed at, like a save game's date; may be empty.</summary>
    public string Details { get; }

    /// <summary>The card's picture (the group's board); null for the game's default picture.</summary>
    public UnityEngine.Texture? Picture { get; set; }

    public Action Click { get; }

    /// <summary>The line is shown all the time, not only when the card is pointed at.</summary>
    public bool Announced { get; set; }

    /// <summary>The hexagon delete button in the card's corner; null for none.</summary>
    public Action? Delete { get; }

    public bool IsNew => Title == "+";
}

/// <summary>A page of the table reached by a tab at the right of the tab row.</summary>
internal enum MenuPage
{
    /// <summary>The save game's players (two figures).</summary>
    Members,

    /// <summary>The save game's history (the game's statistics icon).</summary>
    History,

    /// <summary>What the host switches on or off for the table (a gear).</summary>
    Settings,
}

/// <summary>A tab at the right of the tab row: the page's icon; outlined while its page is open.</summary>
internal sealed class MenuPageTab
{
    public MenuPageTab(MenuPage page, string name, bool selected, Action? click)
    {
        Page = page;
        Name = name;
        Selected = selected;
        Click = click;
    }

    public MenuPage Page { get; }

    /// <summary>For the simple panel, which shows a button instead.</summary>
    public string Name { get; }

    public bool Selected { get; }

    /// <summary>Null: shown faded, not to be chosen (nothing to show yet).</summary>
    public Action? Click { get; }
}

/// <summary>The tab row over a table: the game mode tabs on the left (if any), the table's pages on the right.</summary>
internal sealed class MenuTabs
{
    public MenuTabs(MenuModeTab[] modes, MenuPageTab[] pages)
    {
        Modes = modes;
        Pages = pages;
    }

    public MenuModeTab[] Modes { get; }

    public MenuPageTab[] Pages { get; }
}

/// <summary>One of the game mode tabs over the lobby, like the tabs over the game's own mode pages.</summary>
internal sealed class MenuModeTab
{
    public MenuModeTab(SharedMode mode, string name, bool selected, Action? click)
    {
        Mode = mode;
        Name = name;
        Selected = selected;
        Click = click;
    }

    public SharedMode Mode { get; }

    /// <summary>The mode's name, for the simple panel (the menu shows the game's icon).</summary>
    public string Name { get; }

    public bool Selected { get; }

    /// <summary>Null: shown, but not to be chosen (a guest, or a game that is continued).</summary>
    public Action? Click { get; }
}

/// <summary>One rule of the custom mode with the game's slider: its icon and name, its value, its level.</summary>
internal sealed class MenuRule
{
    public MenuRule(CustomRule rule, string name, string value, int level, Action<int>? change)
    {
        Rule = rule;
        Name = name;
        Value = value;
        Level = level;
        Change = change;
    }

    public CustomRule Rule { get; }

    public string Name { get; }

    /// <summary>The level as the game shows it ("75%", "OFF", "∞").</summary>
    public string Value { get; }

    public int Level { get; }

    /// <summary>Called with the new level when the slider is let go; null: only shown.</summary>
    public Action<int>? Change { get; }
}

/// <summary>A column of rules under a strip, like the game's "Probabilities" and "Other".</summary>
internal sealed class MenuRuleColumn
{
    public MenuRuleColumn(string title, MenuRule[] rules)
    {
        Title = title;
        Rules = rules;
    }

    public string Title { get; }

    public MenuRule[] Rules { get; }
}

/// <summary>One thing to switch on or off, like the check boxes of the game's own settings.</summary>
internal sealed class MenuToggle
{
    public MenuToggle(string text, bool on, Action<bool>? change)
    {
        Text = text;
        On = on;
        Change = change;
    }

    public string Text { get; }

    public bool On { get; }

    /// <summary>Called with the new state; null: only shown (a guest, or a running game).</summary>
    public Action<bool>? Change { get; }
}

/// <summary>How far a save game is on the path to its hearts: a track with the hearts at their steps.</summary>
internal sealed class MenuHeartPath
{
    public MenuHeartPath(int steps) => Steps = steps;

    public int Steps { get; }
}

/// <summary>A row like a player's seat, for a game in the group's history: icon, a line on each side, a click for its details.</summary>
internal sealed class MenuRow
{
    public MenuRow(SharedMode mode, string text, string details, bool faded, Action? click)
    {
        Mode = mode;
        Text = text;
        Details = details;
        Faded = faded;
        Click = click;
    }

    /// <summary>The game mode whose icon the row shows.</summary>
    public SharedMode Mode { get; }

    public string Text { get; }

    /// <summary>The right-hand column.</summary>
    public string Details { get; }

    /// <summary>Drawn paler, like a player who left (a game that was not played to its end).</summary>
    public bool Faded { get; }

    public Action? Click { get; }
}

/// <summary>
/// What the multiplayer menu shows, independent of how it is drawn: the game-styled menu screen
/// (<see cref="MultiplayerMenu"/>) and the simple fallback panel draw the same content. Built anew
/// whenever it is needed; <see cref="Signature"/> tells whether anything visible changed.
/// </summary>
internal sealed class MenuContent
{
    private readonly List<object> items = new List<object>();

    public IReadOnlyList<object> Items => items;

    /// <summary>The screen's title, in the game's big capitals.</summary>
    public void Title(string text) => items.Add(new MenuHeading(text, isTitle: true));

    /// <summary>A strip over a section, like the game's "Save games".</summary>
    public void Heading(string text) => items.Add(new MenuHeading(text, isTitle: false));

    /// <summary>A line of text; with a click its words are a button (pale under the pointer).</summary>
    public void Text(string text, MenuTextKind kind = MenuTextKind.Body, Action? click = null) => items.Add(new MenuText(text, kind, click));

    public void Seat(MenuSeat seat) => items.Add(seat);

    /// <summary>A question over the screen, in the game's question panel; null for none.</summary>
    public PopupContent? Dialog { get; set; }

    /// <summary>Cards in rows, like the game's save games.</summary>
    public void Cards(params MenuCard[] cards) => items.Add(cards);

    /// <summary>One row of buttons sharing the width.</summary>
    public void Buttons(params PanelButton[] buttons) => items.Add(buttons);

    /// <summary>The game mode tabs, in a row like over the game's own mode pages.</summary>
    public void Tabs(MenuTabs tabs) => items.Add(tabs);

    /// <summary>Rules with the game's sliders, in columns side by side.</summary>
    public void Rules(params MenuRuleColumn[] columns) => items.Add(columns);

    public void Row(MenuRow row) => items.Add(row);

    /// <summary>A setting to switch on or off.</summary>
    public void Toggle(MenuToggle toggle) => items.Add(toggle);

    /// <summary>The path to the hearts.</summary>
    public void HeartPath(MenuHeartPath path) => items.Add(path);

    /// <summary>Everything visible, as text: equal signatures need no redraw.</summary>
    public string Signature()
    {
        var text = new StringBuilder();
        foreach (var item in items)
        {
            switch (item)
            {
                case MenuHeading heading:
                    text.Append(heading.IsTitle ? "TT|" : "H|").Append(heading.Text);
                    break;
                case MenuText line:
                    text.Append("T|").Append((int)line.Kind).Append(line.Click != null ? "+" : "-").Append('|').Append(line.Text);
                    break;
                case MenuSeat seat:
                    text.Append("S|").Append(seat.Index.ToString(CultureInfo.InvariantCulture)).Append('|').Append(seat.Name).Append('|')
                        .Append(seat.Status).Append('|').Append(seat.IsLocal).Append('|').Append(seat.Present).Append('|').Append(seat.Click != null);
                    break;
                case MenuCard[] cards:
                    text.Append('C');
                    foreach (var card in cards)
                    {
                        text.Append('|').Append(card.Title).Append('/').Append(card.Details).Append(card.Delete != null ? "+" : "-").Append(card.Announced ? "!" : ".")
                            .Append(card.Picture != null ? card.Picture.GetInstanceID().ToString(CultureInfo.InvariantCulture) : "0");
                    }

                    break;
                case MenuTabs tabs:
                    text.Append('M');
                    foreach (var tab in tabs.Modes)
                    {
                        text.Append('|').Append((int)tab.Mode).Append(tab.Selected ? "*" : ".").Append(tab.Click != null ? "+" : "-");
                    }

                    foreach (var page in tabs.Pages)
                    {
                        text.Append("|p").Append((int)page.Page)
                            .Append(page.Selected ? "*" : ".").Append(page.Click != null ? "+" : "-");
                    }

                    break;
                case MenuRuleColumn[] columns:
                    text.Append('R');
                    foreach (var column in columns)
                    {
                        text.Append("|#").Append(column.Title);
                        foreach (var rule in column.Rules)
                        {
                            text.Append('|').Append((int)rule.Rule).Append('=').Append(rule.Level.ToString(CultureInfo.InvariantCulture))
                                .Append('/').Append(rule.Name).Append('/').Append(rule.Value).Append(rule.Change != null ? "+" : "-");
                        }
                    }

                    break;
                case MenuRow row:
                    text.Append("W|").Append((int)row.Mode).Append('|').Append(row.Text).Append('|').Append(row.Details).Append('|')
                        .Append(row.Faded).Append('|').Append(row.Click != null);
                    break;
                case MenuToggle toggle:
                    text.Append("O|").Append(toggle.Text).Append(toggle.On ? "*" : ".").Append(toggle.Change != null ? "+" : "-");
                    break;
                case MenuHeartPath path:
                    text.Append("P|").Append(path.Steps.ToString(CultureInfo.InvariantCulture));
                    break;
                case PanelButton[] buttons:
                    text.Append('B');
                    foreach (var button in buttons)
                    {
                        text.Append('|').Append(button.Label).Append(button.Enabled ? "+" : "-");
                    }

                    break;
            }

            text.Append('\n');
        }

        return text.ToString();
    }
}

internal readonly struct MenuHeading
{
    public MenuHeading(string text, bool isTitle)
    {
        Text = text;
        IsTitle = isTitle;
    }

    public string Text { get; }

    /// <summary>The screen's big title in capitals (like "CLASSIC MODE"); else a strip over a section (like "Save games").</summary>
    public bool IsTitle { get; }
}

internal readonly struct MenuText
{
    public MenuText(string text, MenuTextKind kind, Action? click = null)
    {
        Text = text;
        Kind = kind;
        Click = click;
    }

    public string Text { get; }

    public MenuTextKind Kind { get; }

    /// <summary>A line that can be clicked (the save game's name, to rename it); null for a plain one.</summary>
    public Action? Click { get; }
}
