using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// A panel of text lines and button rows, measured before it is drawn so the backing fits the
/// text in any language. Built anew in every OnGUI call; the same calls give the same rectangles
/// in every event, as the immediate-mode GUI needs.
/// </summary>
internal sealed class PanelRows
{
    private const float Padding = 10f;
    private const float Gap = 4f;
    private const float ButtonHeight = 26f;
    private const float ButtonGap = 6f;

    private readonly List<Row> rows = new List<Row>();

    public void Text(string text, GUIStyle style, Color color) => rows.Add(new Row(new GUIContent(text), style, color, null, 0f));

    public void Space(float height) => rows.Add(new Row(GUIContent.none, null, Color.clear, null, height));

    /// <summary>One row of buttons sharing the width; a click runs its action.</summary>
    public void Buttons(params PanelButton[] buttons) => rows.Add(new Row(GUIContent.none, null, Color.white, buttons, 0f));

    /// <summary>Draws the panel with its top left corner at <paramref name="position"/>; returns its rectangle.</summary>
    public Rect Draw(Vector2 position, float width)
    {
        var inner = width - (2f * Padding);
        var height = Padding * 2f;
        foreach (var row in rows)
        {
            height += row.Height(inner) + Gap;
        }

        var panel = new Rect(position.x, position.y, width, height - Gap);
        ModPanel.Backing(panel);

        var y = position.y + Padding;
        foreach (var row in rows)
        {
            var rowHeight = row.Height(inner);
            if (row.Buttons != null)
            {
                DrawButtons(row.Buttons, new Rect(position.x + Padding, y, inner, rowHeight));
            }
            else if (row.Style != null)
            {
                GUI.contentColor = row.Color;
                GUI.Label(new Rect(position.x + Padding, y, inner, rowHeight), row.Content, row.Style);
                GUI.contentColor = Color.white;
            }

            y += rowHeight + Gap;
        }

        return panel;
    }

    private static void DrawButtons(PanelButton[] buttons, Rect area)
    {
        var width = (area.width - (ButtonGap * (buttons.Length - 1))) / buttons.Length;
        for (var i = 0; i < buttons.Length; i++)
        {
            var button = buttons[i];
            GUI.enabled = button.Enabled;
            if (GUI.Button(new Rect(area.x + (i * (width + ButtonGap)), area.y, width, area.height), new GUIContent(button.Label), GUI.skin.button))
            {
                button.Click();
            }

            GUI.enabled = true;
        }
    }

    private sealed class Row
    {
        public Row(GUIContent content, GUIStyle? style, Color color, PanelButton[]? buttons, float spaceHeight)
        {
            SpaceHeight = spaceHeight;
            Content = content;
            Style = style;
            Color = color;
            Buttons = buttons;
        }

        public GUIContent Content { get; }

        public GUIStyle? Style { get; }

        public Color Color { get; }

        public PanelButton[]? Buttons { get; }

        public float SpaceHeight { get; }

        public float Height(float width) =>
            Buttons != null ? ButtonHeight : Style != null ? Style.CalcHeight(Content, width) : SpaceHeight;
    }
}

internal readonly struct PanelButton
{
    public PanelButton(string label, Action click, bool enabled = true)
    {
        Label = label;
        Click = click;
        Enabled = enabled;
    }

    public string Label { get; }

    public Action Click { get; }

    public bool Enabled { get; }
}
