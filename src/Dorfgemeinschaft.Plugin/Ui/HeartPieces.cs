using System.Collections.Generic;
using Dorfgemeinschaft.Hearts;
using Dorfgemeinschaft.Plugin.Net;
using Dorfromantik;
using UnityEngine;
using UnityEngine.Rendering;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// The hearts of a shared game on the board, as the small wooden blocks they are in the board game
/// (<see cref="HeartMesh"/>): one hovers over the tile in hand once its player took it, comes down with the tile and
/// stays there, resting on whatever stands in the middle of the tile. The blocks belong to their tiles, so they go with the
/// board. What they are worth is told at the end, not on the board.
/// </summary>
internal sealed class HeartPieces
{
    /// <summary>Width of a block; a tile is 1 from corner to corner.</summary>
    private const float Size = 0.36f;

    /// <summary>How far above its place the heart in hand hovers, and how much it goes up and down.</summary>
    private const float HoverHeight = 0.16f;
    private const float HoverSwing = 0.025f;

    private const float LandingSeconds = 0.35f;

    /// <summary>A block rests on roofs and trees up to this height; what is taller (a tower) stands beside or through it.</summary>
    private const float MaxRest = 0.24f;

    /// <summary>How far a block sinks into treetops: they give way a little.</summary>
    private const float Sink = 0.045f;

    /// <summary>Each block lies a little differently, as if put down by hand.</summary>
    private const float MaxTurn = 14f;

    /// <summary>How often the heart in hand looks what is below it.</summary>
    private const float MeasureSeconds = 0.12f;

    private static readonly string[] Shaders =
    {
        "Universal Render Pipeline/Simple Lit",
        "Universal Render Pipeline/Lit",
        "Universal Render Pipeline/Unlit",
    };

    private readonly Dictionary<(int Q, int R), Piece> placed = new Dictionary<(int Q, int R), Piece>();
    private readonly List<(int Q, int R)> gone = new List<(int Q, int R)>();
    private Piece? held;
    private Piece? onStack;
    private NetGame? shownGame;
    private Mesh? mesh;
    private Material? red;
    private Material? gold;
    private bool unavailable;

    /// <summary>Blocks lying on the board, for unattended runs.</summary>
    public static int Shown { get; private set; }

    /// <param name="net">The running game; null leaves the blocks of the last one on its board.</param>
    public void Update(NetGame? net)
    {
        if (net != null && net != shownGame)
        {
            Clear();
            shownGame = net;
        }

        if (net?.Hearts is { } hearts && Prepare())
        {
            ShowPlaced(net, hearts);
            var kind = net.HeldHeart;
            ShowInHand(ref held, kind, net.HeldTile);

            // The game shows the tile in hand over the stack too: there a heart is seen at once, wherever the mouse is.
            ShowInHand(ref onStack, kind, net.TopOfStack);
        }
        else if (net == null)
        {
            Drop(ref held);
            Drop(ref onStack);
        }

        Shown = placed.Count;
    }

    private void ShowPlaced(NetGame net, HeartTable hearts)
    {
        // The board was built again (catching up), or a tile went: its block went with it.
        gone.Clear();
        foreach (var entry in placed)
        {
            if (entry.Value.Block == null || !Has(hearts, entry.Key))
            {
                gone.Add(entry.Key);
            }
        }

        foreach (var cell in gone)
        {
            var piece = placed[cell];
            placed.Remove(cell);
            Destroy(piece);
        }

        foreach (var heart in hearts.Placed)
        {
            var cell = (heart.Q, heart.R);
            if (!placed.TryGetValue(cell, out var piece))
            {
                var tile = net.PlacedTile(heart.Q, heart.R);
                if (tile == null)
                {
                    continue;
                }

                if (held?.Block != null && held.Tile == tile && held.Kind == heart.Kind)
                {
                    // The very block that hovered over the tile comes down with it.
                    piece = held;
                    held = null;
                }
                else
                {
                    piece = NewPiece(tile, heart.Kind);
                    piece.Height = HoverHeight;
                }

                piece.LandingFrom = net.IsCatchingUp || UnityGameAdapter.IsHurrying ? 0f : piece.Height;
                piece.LandedSince = Time.time;
                piece.Rest = RestHeight(tile);
                piece.Turn = TurnOf(heart.Q, heart.R);
                placed[cell] = piece;
            }

            var part = Mathf.Clamp01((Time.time - piece.LandedSince) / LandingSeconds);
            if (part >= 1f && !piece.Settled)
            {
                // Trees and houses can change with the biome while the tile lands: looked at once more.
                piece.Settled = true;
                piece.Rest = RestHeight(piece.Tile);
            }

            piece.Height = piece.LandingFrom * Fall(part);
            piece.Place();
        }
    }

    private void ShowInHand(ref Piece? held, HeartKind kind, Tile? tile)
    {
        if (held != null && (held.Block == null || tile != held.Tile || kind != held.Kind))
        {
            Drop(ref held);
        }

        if (tile == null || kind == HeartKind.None)
        {
            return;
        }

        held ??= NewPiece(tile, kind);

        // Turning the tile brings something else under the heart (the game turns it over a few frames), and so does another biome.
        if (Time.time - held.MeasuredAt > MeasureSeconds)
        {
            held.MeasuredAt = Time.time;
            held.RestGoal = RestHeight(tile);
        }

        held.Rest = Mathf.MoveTowards(held.Rest, held.RestGoal, Time.deltaTime * 1.5f);

        held.Height = HoverHeight + (HoverSwing * Mathf.Sin((Time.time - held.LandedSince) * 3f));
        held.Place();
    }

    /// <summary>From 1 to 0: falls and bounces once, a little.</summary>
    private static float Fall(float part)
    {
        const float Hit = 0.6f;
        if (part < Hit)
        {
            var fallen = part / Hit;
            return 1f - (fallen * fallen);
        }

        var bounce = (part - Hit) / (1f - Hit);
        return 0.14f * 4f * bounce * (1f - bounce);
    }

    private static bool Has(HeartTable hearts, (int Q, int R) cell)
    {
        foreach (var heart in hearts.Placed)
        {
            if (heart.Q == cell.Q && heart.R == cell.R)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The same for everyone, but another one on every spot.</summary>
    private static float TurnOf(int q, int r)
    {
        var mixed = unchecked(((uint)q * 73_856_093u) ^ ((uint)r * 19_349_663u));
        return ((mixed % 1000u / 999f * 2f) - 1f) * MaxTurn;
    }

    private Piece NewPiece(Tile tile, HeartKind kind)
    {
        var block = new GameObject(Plugin.Name + "_Heart", typeof(MeshFilter), typeof(MeshRenderer));
        block.transform.SetParent(tile.transform, false);
        block.transform.localScale = new Vector3(Size, Size, Size);
        block.GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = block.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = kind == HeartKind.Gold ? gold : red;
        renderer.shadowCastingMode = ShadowCastingMode.On;
        renderer.receiveShadows = true;
        var rest = RestHeight(tile);
        return new Piece(block, tile, kind) { LandedSince = Time.time, MeasuredAt = Time.time, Rest = rest, RestGoal = rest };
    }

    private static void Drop(ref Piece? piece)
    {
        if (piece != null)
        {
            Destroy(piece);
            piece = null;
        }
    }

    private static void Destroy(Piece piece)
    {
        if (piece.Block != null)
        {
            Object.Destroy(piece.Block);
        }
    }

    private void Clear()
    {
        foreach (var piece in placed.Values)
        {
            Destroy(piece);
        }

        placed.Clear();
        Drop(ref held);
        Drop(ref onStack);
    }

    /// <summary>
    /// How high the middle of a tile is built up: the tops of the trees, houses and so on under the heart. The game draws
    /// them in bulk on placed tiles, without objects, so they are read from its own list of them.
    /// </summary>
    private static float RestHeight(Tile tile)
    {
        var top = 0f;
        if (tile.AllElementGroupSegments != null)
        {
            foreach (var segment in tile.AllElementGroupSegments)
            {
                if (segment != null && segment.AllElementData != null)
                {
                    foreach (var element in segment.AllElementData)
                    {
                        Measure(tile, element, ref top);
                    }
                }
            }
        }

        if (tile.InstanceableDecoration != null)
        {
            foreach (var element in tile.InstanceableDecoration)
            {
                Measure(tile, element, ref top);
            }
        }

        return Mathf.Max(0f, Mathf.Min(top, MaxRest) - Sink);
    }

    private static void Measure(Tile tile, InstanceableVisual element, ref float top)
    {
        if (element == null)
        {
            return;
        }

        if (element.IsVisible && element.parent != null && element.referenceInstanceable != null && element.Mesh != null)
        {
            var box = element.Mesh.bounds;
            var turned = element.parent.rotation * element.LocalRotation;
            var origin = element.parent.TransformPoint(element.LocalPosition) - tile.transform.position;
            var middle = origin + (turned * Vector3.Scale(box.center, element.localScale));
            var half = Vector3.Scale(box.extents, element.localScale);
            var radius = Mathf.Min(half.x, half.z);
            if (new Vector2(middle.x, middle.z).magnitude < (Size * 0.42f) + radius)
            {
                top = Mathf.Max(top, middle.y + half.y);
            }
        }

        if (element.SubInstanceables != null)
        {
            foreach (var part in element.SubInstanceables)
            {
                Measure(tile, part, ref top);
            }
        }
    }

    /// <summary>Mesh and paint, made once; false (for good) if the game has no shader for them. The stock at the edge of the screen works without.</summary>
    private bool Prepare()
    {
        if (mesh != null && red != null && gold != null)
        {
            return true;
        }

        if (unavailable)
        {
            return false;
        }

        Shader? shader = null;
        foreach (var name in Shaders)
        {
            shader = Shader.Find(name);
            if (shader != null)
            {
                break;
            }
        }

        if (shader == null)
        {
            unavailable = true;
            Plugin.Log.LogWarning("Hearts: no shader to draw the wooden blocks with; only the stock is shown.");
            return false;
        }

        var wood = ModSprites.Texture(ModSprites.HeartWood);
        if (wood != null)
        {
            wood.wrapMode = TextureWrapMode.Repeat;
            wood.anisoLevel = 4;
        }

        mesh = HeartMesh.Build();
        red = Paint(shader, wood, new Color32(0xE0, 0x3A, 0x30, 0xFF));
        gold = Paint(shader, wood, new Color32(0xFF, 0xD0, 0x48, 0xFF));
        Plugin.Log.LogInfo($"Hearts: wooden blocks drawn with '{shader.name}'.");
        return true;
    }

    private static Material Paint(Shader shader, Texture2D? wood, Color color)
    {
        var paint = new Material(shader) { name = Plugin.Name + "_HeartPaint", hideFlags = HideFlags.HideAndDontSave, mainTexture = wood, color = color };
        if (paint.HasProperty("_Smoothness"))
        {
            paint.SetFloat("_Smoothness", 0.25f);
        }

        return paint;
    }

    /// <summary>One block and where it is on its way down.</summary>
    private sealed class Piece
    {
        public Piece(GameObject block, Tile tile, HeartKind kind)
        {
            Block = block;
            Tile = tile;
            Kind = kind;
        }

        public GameObject Block { get; }

        public Tile Tile { get; }

        public HeartKind Kind { get; }

        /// <summary>In hand: when what lies below was last looked at, and how high that was.</summary>
        public float MeasuredAt { get; set; }

        public float RestGoal { get; set; }

        /// <summary>What it lies on, above the tile's ground.</summary>
        public float Rest { get; set; }

        /// <summary>How far above that it is now.</summary>
        public float Height { get; set; }

        public float LandingFrom { get; set; }

        public float LandedSince { get; set; }

        public bool Settled { get; set; }

        public float Turn { get; set; }

        public void Place()
        {
            // The game shows and hides a tile's parts by layer; the block goes along.
            Block.layer = Tile.gameObject.layer;
            Block.transform.localPosition = new Vector3(0f, Rest + Height, 0f);
            Block.transform.localRotation = Quaternion.Euler(0f, Turn, 0f);
        }
    }
}
