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
    public MenuSeat(int index, string name, string status, bool isLocal, bool present)
    {
        Index = index;
        Name = name;
        Status = status;
        IsLocal = isLocal;
        Present = present;
    }

    public int Index { get; }

    public string Name { get; }

    /// <summary>Short status for the right-hand column ("On turn", "Left"); may be empty.</summary>
    public string Status { get; }

    public bool IsLocal { get; }

    public bool Present { get; }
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

    public void Text(string text, MenuTextKind kind = MenuTextKind.Body) => items.Add(new MenuText(text, kind));

    public void Seat(MenuSeat seat) => items.Add(seat);

    /// <summary>A question over the screen, in the game's question panel; null for none.</summary>
    public PopupContent? Dialog { get; set; }

    /// <summary>Cards in rows, like the game's save games.</summary>
    public void Cards(params MenuCard[] cards) => items.Add(cards);

    /// <summary>One row of buttons sharing the width.</summary>
    public void Buttons(params PanelButton[] buttons) => items.Add(buttons);

    /// <summary>The game mode tabs, in a row like over the game's own mode pages.</summary>
    public void ModeTabs(params MenuModeTab[] tabs) => items.Add(tabs);

    /// <summary>Rules with the game's sliders, in columns side by side.</summary>
    public void Rules(params MenuRuleColumn[] columns) => items.Add(columns);

    public void Row(MenuRow row) => items.Add(row);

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
                    text.Append("T|").Append((int)line.Kind).Append('|').Append(line.Text);
                    break;
                case MenuSeat seat:
                    text.Append("S|").Append(seat.Index.ToString(CultureInfo.InvariantCulture)).Append('|').Append(seat.Name).Append('|')
                        .Append(seat.Status).Append('|').Append(seat.IsLocal).Append('|').Append(seat.Present);
                    break;
                case MenuCard[] cards:
                    text.Append('C');
                    foreach (var card in cards)
                    {
                        text.Append('|').Append(card.Title).Append('/').Append(card.Details).Append(card.Delete != null ? "+" : "-").Append(card.Announced ? "!" : ".")
                            .Append(card.Picture != null ? card.Picture.GetInstanceID().ToString(CultureInfo.InvariantCulture) : "0");
                    }

                    break;
                case MenuModeTab[] tabs:
                    text.Append('M');
                    foreach (var tab in tabs)
                    {
                        text.Append('|').Append((int)tab.Mode).Append(tab.Selected ? "*" : ".").Append(tab.Click != null ? "+" : "-");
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
    public MenuText(string text, MenuTextKind kind)
    {
        Text = text;
        Kind = kind;
    }

    public string Text { get; }

    public MenuTextKind Kind { get; }
}
