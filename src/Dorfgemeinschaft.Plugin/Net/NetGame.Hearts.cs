using System.Globalization;
using System.Linq;
using Dorfgemeinschaft.Hearts;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Net;

/// <summary>
/// The wooden hearts of a shared game (rules in <c>Core/Hearts</c>): the player on turn puts one of the shared stock on
/// the tile in hand, it goes to the host with the placement, and everyone sees it on the held tile and on the board
/// (<see cref="Ui.HeartPieces"/>). The game itself knows nothing of them: its score stays as it is.
/// </summary>
internal sealed partial class NetGame
{
    /// <summary>How often a bot that may puts a heart on its tile, in percent.</summary>
    private const int BotHeartPercent = 35;

    private HeartKind heartInHand;
    private (int Player, int Placements) heartTurn;
    private System.Random? heartRandom;
    private int heartClicks;
    private int heartClicksMissed;
    private bool heartPictured;

    /// <summary>The key that puts a heart on the tile in hand (setting <c>[Interface] HeartKey</c>).</summary>
    public static KeyCode HeartKey { get; set; } = KeyCode.H;

    /// <summary>The hearts of the running game: the stock it began with, what is left, where the others lie.</summary>
    public HeartTable? Hearts => host?.Hearts ?? client?.Hearts;

    /// <summary>True when the local player may put a heart on the tile in hand now.</summary>
    public bool CanTakeHeart => IsPlaying && !IsCatchingUp && IsLocalTurn && adapter.CurrentTileTakesHeart && Hearts is { Left: { Total: > 0 } };

    /// <summary>The heart the local player has put on the tile in hand.</summary>
    public HeartKind HeartInHand => heartInHand;

    /// <summary>The heart on the tile in hand, the local player's or that of the other player on turn.</summary>
    public HeartKind HeldHeart =>
        !IsPlaying || IsCatchingUp ? HeartKind.None
        : CurrentPlayer == LocalPlayer ? heartInHand
        : RemotePreview is { } preview && preview.PlayerIndex == CurrentPlayer ? preview.Heart
        : HeartKind.None;

    /// <summary>The tile in hand where it is held over the board; null while it is not.</summary>
    public Tile? HeldTile => CurrentPlayer == LocalPlayer || mirrored != null ? adapter.HeldTile : null;

    /// <summary>The same tile as the game shows it over the stack.</summary>
    public Tile? TopOfStack => adapter.TopOfStack;

    /// <summary>The tile on a cell of the board; null if there is none (yet), or only the held one.</summary>
    public Tile? PlacedTile(int q, int r) => adapter.PlacedTile(q, r);

    /// <summary>Puts a heart of this kind on the tile in hand, or takes it off again.</summary>
    public void ToggleHeart(HeartKind kind)
    {
        if (CanTakeHeart && Hearts!.Left.Has(kind))
        {
            heartInHand = heartInHand == kind ? HeartKind.None : kind;
            Ui.ScoringCard.PlaySound(hover: false);
        }
    }

    /// <summary>Every frame: the heart in hand belongs to one turn; the heart key goes round what the stock has.</summary>
    private void UpdateHeartInHand()
    {
        var turn = (CurrentPlayer, host?.PlacementsConfirmed ?? client?.PlacementsApplied ?? 0);
        if (turn != heartTurn)
        {
            heartTurn = turn;
            heartInHand = HeartKind.None;
        }

        if (heartInHand != HeartKind.None
            && (!IsPlaying || IsCatchingUp || CurrentPlayer != LocalPlayer || !Hearts!.Left.Has(heartInHand) || (IsLocalTurn && !adapter.CurrentTileTakesHeart)))
        {
            heartInHand = HeartKind.None;
        }

        if (!setup.Bot && Application.isFocused && Input.GetKeyDown(HeartKey) && CanTakeHeart)
        {
            heartInHand = Hearts!.Left.Next(heartInHand);
            Ui.ScoringCard.PlaySound(hover: false);
        }
    }

    /// <summary>Bots use hearts too, so the test runs cover them; from dice of their own, so their moves stay the same.</summary>
    private void PickBotHeart(int playerIndex)
    {
        heartRandom ??= new System.Random(playerIndex + 101);
        var wanted = heartRandom.Next(100) < BotHeartPercent;
        if (!wanted || !CanTakeHeart)
        {
            return;
        }

        var left = Hearts!.Left;
        var kind = left.Gold > 0 && (left.Red == 0 || heartRandom.Next(2) == 0) ? HeartKind.Gold : HeartKind.Red;

        // As a player would: with a click on the heart at the edge of the screen. While the interface is not up yet, without.
        if (Ui.HeartStockDisplay.Click(kind) && heartInHand == kind)
        {
            heartClicks++;
        }
        else
        {
            heartInHand = kind;
            heartClicksMissed++;
        }
    }

    /// <summary>Unattended runs keep one picture of a heart on the tile in hand (<c>net-result-NAME-heart.png</c>).</summary>
    private void PictureHeldHeart(float heldFor)
    {
        if (!heartPictured && setup.ResultPath != null && heartInHand != HeartKind.None && heldFor > BotHoverSeconds * 0.6f && !Ui.ScoringCard.IsOpen)
        {
            heartPictured = true;
            ScreenCapture.CaptureScreenshot(System.IO.Path.ChangeExtension(setup.ResultPath, null) + "-heart.png", 1);
        }
    }

    /// <summary>For the test scripts: the stock, which hearts lie where, what they are worth, and how many blocks the board shows.</summary>
    private string HeartsLine()
    {
        var hearts = Hearts;
        if (hearts == null || hearts.Stock.Total == 0)
        {
            return "none";
        }

        var placed = hearts.Placed.Count == 0 ? "none placed" : string.Join(
            ", ", hearts.Placed.Select(h => string.Format(CultureInfo.InvariantCulture, "{0} at {1}/{2}", h.Kind == HeartKind.Gold ? "gold" : "red", h.Q, h.R)));
        return string.Format(
            CultureInfo.InvariantCulture, "{0} in the stock; {1}; {2} points", hearts.Stock, placed, host?.HeartPoints ?? client?.HeartPoints ?? 0);
    }
}
