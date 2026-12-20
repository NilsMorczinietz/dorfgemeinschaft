using System.Collections.Generic;
using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Plugin.Net;
using Dorfgemeinschaft.Session;
using UnityEngine;
using UnityEngine.UI;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// Name tags on the board, chips like those of <see cref="TurnDisplay"/> with a small triangle
/// under them whose tip marks the spot: white over the tile the player on turn is holding (the
/// game's own preview tile moves along, see <c>NetGame.MirrorRemotePreview</c>) and, for a few
/// seconds, over the tile somebody else has just placed; pale over the free spots the other
/// players point at. A ping (<c>NetGame.PingKey</c>) sends rings out from its spot and shows the
/// player's tag there, pulsing, for a few seconds; it stands in for the player's white or pale tag on
/// that spot meanwhile, and a new ping on the same spot replaces the old one, so a player never has
/// two tags on one spot. Tags of different players on the same spot stack; a tag whose spot is
/// off screen waits at the edge of the screen with an arrow towards it, and a click on it brings
/// the spot into view.
/// </summary>
internal sealed class BoardMarks
{
    private const float TagHeight = 40f;
    private const float PointerWidth = 22f;
    private const float PointerHeight = 12f;
    private const float StackGap = 6f;
    private const float PlacedHoldSeconds = 2f;
    private const float PlacedFadeSeconds = 1.5f;
    private const float BeaconSeconds = 6f;
    private const float RingSeconds = 1.2f;
    private const int RingWaves = 3;
    private const float RingSize = 120f;

    /// <summary>Distance an edge tag keeps from the screen's sides, in canvas units.</summary>
    private const float EdgeMargin = 70f;

    /// <summary>Edge tags stay below the turn display.</summary>
    private const float TopReserve = 25f + TurnDisplay.ChipHeight + 40f;

    /// <summary>Tags float this far above the tile's centre, in world units.</summary>
    private static readonly Vector3 Lift = new Vector3(0f, 0.4f, 0f);

    private readonly TurnDisplay.ChipFactory factory;
    private readonly Tag held;
    private readonly Tag placed;
    private readonly List<Tag> pointing = new List<Tag>();
    private readonly List<Tag> pinging = new List<Tag>();
    private readonly List<Image> rings = new List<Image>();
    private readonly List<(PlayerBeacon Beacon, float Since)> beacons = new List<(PlayerBeacon Beacon, float Since)>();
    private readonly List<(int Q, int R)> taken = new List<(int Q, int R)>();
    private readonly List<(int PlayerIndex, int Q, int R)> pinged = new List<(int PlayerIndex, int Q, int R)>();
    private readonly Sprite? ringSprite;
    private int placedNumber = -1;
    private float placedSince;
    private int beaconSeen;

    public BoardMarks(TurnDisplay.ChipFactory factory)
    {
        this.factory = factory;
        held = new Tag(factory);
        placed = new Tag(factory);
        ringSprite = GameAssets.Sprite(GameAssets.HexagonOutline) ?? GameAssets.Sprite(GameAssets.Circle);
    }

    /// <summary>Every frame: moves the tags along with the camera.</summary>
    public void Update(NetGame? net)
    {
        var camera = Camera.main;
        taken.Clear();
        pinged.Clear();
        if (net == null || camera == null || !net.IsPlaying || net.IsCatchingUp)
        {
            held.Hide();
            placed.Hide();
            Hide(pointing, 0);
            Hide(pinging, 0);
            HideRings(0);
            beacons.Clear();
            return;
        }

        var seats = net.Seats;
        var now = Time.realtimeSinceStartup;

        // Pings first: their tags sit lowest when tags share a spot.
        foreach (var beacon in net.RecentBeacons)
        {
            if (beacon.Number > beaconSeen)
            {
                beaconSeen = beacon.Number;
                // Pinging the same spot again starts it over instead of adding a second tag.
                beacons.RemoveAll(entry => entry.Beacon.PlayerIndex == beacon.PlayerIndex && entry.Beacon.Q == beacon.Q && entry.Beacon.R == beacon.R);
                beacons.Add((beacon, now));
            }
        }

        beacons.RemoveAll(entry => now - entry.Since > BeaconSeconds);
        var tagCount = 0;
        var ringCount = 0;
        foreach (var (beacon, since) in beacons)
        {
            if (beacon.PlayerIndex >= seats.Count || !net.TryGetWorldPosition(beacon.Q, beacon.R, out var spot))
            {
                continue;
            }

            var age = now - since;
            ringCount = DrawRings(camera, spot, age, ringCount);

            // The own ping needs no name: the rings tell the player it went out.
            if (beacon.PlayerIndex == net.LocalPlayer)
            {
                continue;
            }

            if (pinging.Count <= tagCount)
            {
                pinging.Add(new Tag(factory));
            }

            pinged.Add((beacon.PlayerIndex, beacon.Q, beacon.R));
            var fade = Mathf.Clamp01((BeaconSeconds - age) / 0.4f);
            var pulse = 1f + (0.08f * Mathf.Abs(Mathf.Sin(age * Mathf.PI * 2f)));
            Show(pinging[tagCount++], net, camera, beacon.Q, beacon.R, beacon.PlayerIndex, seats[beacon.PlayerIndex].Name, fade, TurnDisplay.Ping, pulse);
        }

        Hide(pinging, tagCount);
        HideRings(ringCount);

        // The tile the player on turn holds.
        if (!(net.RemotePreview is { Visible: true } preview && preview.PlayerIndex < seats.Count
            && !pinged.Contains((preview.PlayerIndex, preview.Q, preview.R))
            && Show(held, net, camera, preview.Q, preview.R, preview.PlayerIndex, seats[preview.PlayerIndex].Name, 1f, TurnDisplay.Active, 1f)))
        {
            held.Hide();
        }

        var showPlaced = false;
        if (net.LastPlacement is { } last && last.PlayerIndex != net.LocalPlayer && last.PlayerIndex < seats.Count)
        {
            if (last.Number != placedNumber)
            {
                placedNumber = last.Number;
                placedSince = now;
            }

            var age = now - placedSince;
            var alpha = age < PlacedHoldSeconds ? 1f : 1f - ((age - PlacedHoldSeconds) / PlacedFadeSeconds);
            showPlaced = alpha > 0f && !pinged.Contains((last.PlayerIndex, last.Q, last.R))
                && Show(placed, net, camera, last.Q, last.R, last.PlayerIndex, seats[last.PlayerIndex].Name, alpha, TurnDisplay.Active, 1f);
        }

        if (!showPlaced)
        {
            placed.Hide();
        }

        var count = 0;
        foreach (var pointer in net.RemotePointers)
        {
            if (pointer.PlayerIndex >= seats.Count || seats[pointer.PlayerIndex].Status != SeatStatus.Playing
                || pinged.Contains((pointer.PlayerIndex, pointer.Q, pointer.R)))
            {
                continue;
            }

            if (pointing.Count <= count)
            {
                pointing.Add(new Tag(factory));
            }

            if (Show(pointing[count], net, camera, pointer.Q, pointer.R, pointer.PlayerIndex, seats[pointer.PlayerIndex].Name, 1f, TurnDisplay.Pointing, 1f))
            {
                count++;
            }
        }

        Hide(pointing, count);
    }

    private static void Hide(List<Tag> tags, int from)
    {
        for (var i = from; i < tags.Count; i++)
        {
            tags[i].Hide();
        }
    }

    private bool Show(Tag tag, NetGame net, Camera camera, int q, int r, int playerIndex, string name, float alpha, TurnDisplay.Look look, float scale)
    {
        if (!net.TryGetWorldPosition(q, r, out var world))
        {
            return false;
        }

        // Each tag already on this spot lifts the next one by a tag's height.
        var below = 0;
        foreach (var spot in taken)
        {
            if (spot.Q == q && spot.R == r)
            {
                below++;
            }
        }

        taken.Add((q, r));
        tag.Show(camera, world, world + Lift, below, playerIndex, name, alpha, look, scale);
        return true;
    }

    /// <summary>Rings spreading out from the spot, one after the other, lying flat like the board.</summary>
    private int DrawRings(Camera camera, Vector3 spot, float age, int used)
    {
        var screen = camera.WorldToScreenPoint(spot);
        if (screen.z < 0f || ringSprite == null)
        {
            return used;
        }

        for (var wave = 0; wave < RingWaves; wave++)
        {
            var offset = (float)wave / RingWaves;
            var t = ((age / RingSeconds) + offset) % 1f;
            if (age + (offset * RingSeconds) > BeaconSeconds)
            {
                continue;
            }

            if (rings.Count <= used)
            {
                rings.Add(NewRing());
            }

            var ring = rings[used++];
            ring.gameObject.SetActive(true);
            ring.rectTransform.position = new Vector3(screen.x, screen.y, 0f);
            var size = (0.35f + (1.25f * t)) * RingSize;
            ring.rectTransform.sizeDelta = new Vector2(size, size * 0.62f);
            var red = TurnDisplay.PingRed;
            ring.color = new Color(red.r, red.g, red.b, (1f - t) * 0.95f);
        }

        return used;
    }

    private Image NewRing()
    {
        var ringObject = new GameObject("PingRing", typeof(RectTransform), typeof(Image));
        ringObject.layer = GameAssets.InterfaceLayer;
        var rect = (RectTransform)ringObject.transform;
        rect.SetParent(factory.Canvas, false);
        rect.SetAsFirstSibling();
        rect.anchorMin = rect.anchorMax = Vector2.zero;
        var image = ringObject.GetComponent<Image>();
        image.sprite = ringSprite;
        image.raycastTarget = false;
        return image;
    }

    private void HideRings(int from)
    {
        for (var i = from; i < rings.Count; i++)
        {
            if (rings[i].gameObject.activeSelf)
            {
                rings[i].gameObject.SetActive(false);
            }
        }
    }

    /// <summary>A chip with the player's name and a triangle whose tip points at the spot.</summary>
    private sealed class Tag
    {
        private readonly TurnDisplay.ChipFactory factory;
        private readonly RectTransform root;
        private readonly CanvasGroup group;
        private readonly TurnDisplay.Chip hostChip;
        private readonly TurnDisplay.Chip playerChip;
        private readonly RectTransform pointer;
        private readonly Image pointerImage;
        private readonly RectTransform arrow;
        private readonly Image arrowImage;
        private Vector3 target;

        public Tag(TurnDisplay.ChipFactory factory)
        {
            this.factory = factory;
            var rootObject = new GameObject("BoardTag", typeof(RectTransform), typeof(CanvasGroup), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            rootObject.layer = GameAssets.InterfaceLayer;
            root = (RectTransform)rootObject.transform;
            root.SetParent(factory.Canvas, false);
            root.SetAsFirstSibling();
            root.anchorMin = root.anchorMax = Vector2.zero;
            root.pivot = new Vector2(0.5f, 0f);
            group = rootObject.GetComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            var layout = rootObject.GetComponent<VerticalLayoutGroup>();
            layout.childAlignment = TextAnchor.LowerCenter;
            layout.spacing = -1f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            var fitter = rootObject.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // At the edge of the screen a click brings the spot into view.
            hostChip = factory.Chip(root, TagHeight, 22f, icon: true);
            playerChip = factory.Chip(root, TagHeight, 22f, icon: false);
            hostChip.Clickable(() => NetGame.Active?.FocusOn(target));
            playerChip.Clickable(() => NetGame.Active?.FocusOn(target));

            pointer = factory.Triangle(root, PointerWidth, PointerHeight, out pointerImage);

            // At the edge of the screen the same triangle turns into an arrow towards the spot.
            arrow = factory.Triangle(root, PointerWidth, PointerHeight, out arrowImage);
            arrow.GetComponent<LayoutElement>().ignoreLayout = true;
            arrow.anchorMin = arrow.anchorMax = new Vector2(0.5f, 0.5f);
            arrow.gameObject.SetActive(false);

            rootObject.SetActive(false);
        }

        /// <param name="spot">The board spot, where a camera move goes.</param>
        /// <param name="world">Where the tip points, a little above the spot.</param>
        /// <param name="below">Tags already on this spot; this one goes above them.</param>
        public void Show(Camera camera, Vector3 spot, Vector3 world, int below, int playerIndex, string name, float alpha, TurnDisplay.Look look, float scale)
        {
            target = spot;
            root.gameObject.SetActive(true);
            group.alpha = alpha;
            root.localScale = new Vector3(scale, scale, 1f);

            // The host's tag shows the house, everyone else's the figure.
            hostChip.Root.SetActive(playerIndex == 0);
            playerChip.Root.SetActive(playerIndex != 0);
            (playerIndex == 0 ? hostChip : playerChip).Set(TurnDisplay.ShortName(name), look);
            pointerImage.color = look.Fill;
            arrowImage.color = look.Fill;

            var pixels = factory.Scale;
            var screen = camera.WorldToScreenPoint(world);
            var point = new Vector2(screen.x, screen.y);
            if (screen.z < 0f)
            {
                // Behind the camera: the spot lies the other way round.
                point = new Vector2(Screen.width, Screen.height) - point;
            }

            var min = new Vector2(EdgeMargin, EdgeMargin) * pixels / 2f;
            var max = new Vector2(Screen.width - (EdgeMargin * pixels / 2f), Screen.height - (TopReserve * pixels));
            var lift = below * (TagHeight + StackGap) * pixels;
            if (screen.z >= 0f && point.x >= min.x && point.x <= max.x && point.y >= min.y && point.y <= max.y)
            {
                // On the board the tag lets clicks through to the tiles; an overlay canvas works in screen pixels.
                group.blocksRaycasts = false;
                pointer.gameObject.SetActive(true);
                arrow.gameObject.SetActive(false);
                root.pivot = new Vector2(0.5f, 0f);
                root.position = new Vector3(point.x, point.y + lift, 0f);
                return;
            }

            // Off screen: the tag waits at the edge, the arrow on its side towards the spot.
            // The whole tag stays on screen, whatever its width.
            var centre = new Vector2(Screen.width / 2f, Screen.height / 2f);
            var direction = (point - centre).normalized;
            var size = root.rect.size * pixels * scale / 2f;
            var edge = new Vector2(
                Mathf.Clamp(point.x, min.x + size.x, Mathf.Max(min.x + size.x, max.x - size.x)),
                Mathf.Clamp(point.y, min.y + size.y, Mathf.Max(min.y + size.y, max.y - size.y)));
            group.blocksRaycasts = true;
            pointer.gameObject.SetActive(false);
            root.pivot = new Vector2(0.5f, 0.5f);

            // Stacked edge tags grow away from the edge they wait at.
            root.position = new Vector3(edge.x, edge.y + (direction.y > 0f ? -lift : lift), 0f);
            arrow.gameObject.SetActive(true);
            var half = new Vector2(root.rect.width / 2f, root.rect.height / 2f);
            arrow.anchoredPosition = new Vector2(direction.x * (half.x + PointerHeight), direction.y * (half.y + PointerHeight));
            arrow.localRotation = Quaternion.Euler(0f, 0f, (Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg) + 90f);
        }

        public void Hide()
        {
            if (root.gameObject.activeSelf)
            {
                root.gameObject.SetActive(false);
            }
        }
    }
}
