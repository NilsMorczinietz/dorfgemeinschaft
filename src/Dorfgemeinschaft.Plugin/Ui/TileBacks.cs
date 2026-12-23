using System.Collections.Generic;
using Dorfgemeinschaft.Plugin.Net;
using UnityEngine;
using UnityEngine.Rendering;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// In a shared game with a hidden stack its tiles lie face down (<see cref="Patches.SharedGamePatches"/>);
/// the game then still shows their meadow. Each face-down tile gets a back on top instead: a flat
/// hexagon with the mod's own pattern (<see cref="ModSprites.TileBack"/>), laid exactly onto the
/// tile's ground, so the stack looks like a pile of turned-over tiles. Display only. Without a usable
/// shader or ground the tiles stay as the game draws them.
/// </summary>
internal static class TileBacks
{
    private const string BackName = Plugin.Name + "_TileBack";

    /// <summary>The back covers the top a little inside its edge, where the game's tiles are beveled.</summary>
    private const float Inset = 0.965f;

    /// <summary>Height above the ground's top, in parts of the tile's radius: enough to never flicker.</summary>
    private const float Lift = 0.004f;

    /// <summary>Shaders to draw the back with, best first; each build of the game keeps only those it uses.</summary>
    private static readonly string[] Shaders =
    {
        "Universal Render Pipeline/Simple Lit",
        "Universal Render Pipeline/Lit",
        "Universal Render Pipeline/Unlit",
        "Sprites/Default",
        "UI/Default",
    };

    private static readonly List<GameObject> Placed = new List<GameObject>();
    private static Material? material;
    private static Mesh? mesh;
    private static bool unavailable;
    private static bool reportedGround;

    /// <summary>After every change of a tile's state: a face-down tile of a shared stack gets its back, any other loses it.</summary>
    public static void Follow(Tile tile)
    {
        var existing = tile.transform.Find(BackName);
        var wanted = NetGame.HidesStack && tile.State == TileState.stacked && tile.GetComponentInParent<TileStack>() != null;
        if (!wanted)
        {
            if (existing != null)
            {
                Placed.Remove(existing.gameObject);
                Object.Destroy(existing.gameObject);
            }

            return;
        }

        if (existing != null)
        {
            existing.gameObject.layer = tile.gameObject.layer;
        }
        else if (!unavailable && Prepare())
        {
            Place(tile);
        }
    }

    /// <summary>When the shared game is over: every back goes.</summary>
    public static void RemoveAll()
    {
        foreach (var back in Placed)
        {
            if (back != null)
            {
                Object.Destroy(back);
            }
        }

        Placed.Clear();
    }

    private static void Place(Tile tile)
    {
        var ground = Ground(tile);
        if (ground == null)
        {
            if (!reportedGround)
            {
                reportedGround = true;
                Plugin.Log.LogWarning($"Tile backs: no ground found on '{tile.name}'; the stack shows the meadow.");
            }

            return;
        }

        // In the ground mesh's own space: its top, its middle and which way its corners point.
        var bounds = ground.sharedMesh.bounds;
        var cornersOnX = bounds.extents.x >= bounds.extents.z;
        var radius = Mathf.Max(bounds.extents.x, bounds.extents.z);
        var top = ground.transform.TransformPoint(new Vector3(bounds.center.x, bounds.max.y, bounds.center.z));
        var scale = ground.transform.lossyScale.x / Mathf.Max(tile.transform.lossyScale.x, 1e-6f);

        var back = new GameObject(BackName, typeof(MeshFilter), typeof(MeshRenderer));
        back.layer = tile.gameObject.layer;
        var transform = back.transform;
        transform.SetParent(tile.transform, false);
        transform.localRotation = Quaternion.Inverse(tile.transform.rotation) * ground.transform.rotation * Quaternion.Euler(0f, cornersOnX ? 0f : 90f, 0f);
        transform.localPosition = tile.transform.InverseTransformPoint(top) + (transform.localRotation * Vector3.up * (Lift * radius * scale));
        var size = radius * scale * Inset;
        transform.localScale = new Vector3(size, 1f, size);

        back.GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = back.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = true;
        Placed.Add(back);
    }

    /// <summary>The tile's ground: in the face-down state the largest mesh still shown.</summary>
    private static MeshFilter? Ground(Tile tile)
    {
        MeshFilter? best = null;
        var bestArea = 0f;
        foreach (var filter in tile.GetComponentsInChildren<MeshFilter>())
        {
            if (filter.sharedMesh == null || filter.name == BackName)
            {
                continue;
            }

            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null || !renderer.enabled)
            {
                continue;
            }

            var extents = Vector3.Scale(filter.sharedMesh.bounds.extents, filter.transform.lossyScale);
            var area = Mathf.Abs(extents.x * extents.z);
            if (area > bestArea)
            {
                best = filter;
                bestArea = area;
            }
        }

        if (best != null)
        {
            return best;
        }

        // Quest tiles bring their own ground, which the game hides while they lie on the stack
        // (TileVisual.ShowReplacedGround); its shape is still the tile's.
        var visual = tile.GetComponentInChildren<TileVisual>(true);
        var replacement = visual != null ? visual.tileGroundReplacement : null;
        var replacementFilter = replacement != null ? replacement.GetComponent<MeshFilter>() : null;
        return replacementFilter != null && replacementFilter.sharedMesh != null ? replacementFilter : null;
    }

    /// <summary>Material and mesh, made once; false (for good) if no shader or image is there.</summary>
    private static bool Prepare()
    {
        if (material != null && mesh != null)
        {
            return true;
        }

        var texture = ModSprites.Texture(ModSprites.TileBack);
        Shader? shader = null;
        foreach (var name in Shaders)
        {
            shader = Shader.Find(name);
            if (shader != null)
            {
                break;
            }
        }

        if (texture == null || shader == null)
        {
            unavailable = true;
            Plugin.Log.LogWarning($"Tile backs: not drawn (image {texture != null}, shader {shader != null}).");
            return false;
        }

        texture.wrapMode = TextureWrapMode.Clamp;
        texture.anisoLevel = 4;
        material = new Material(shader) { name = BackName, hideFlags = HideFlags.HideAndDontSave, mainTexture = texture };
        if (material.HasProperty("_Smoothness"))
        {
            material.SetFloat("_Smoothness", 0.1f);
        }

        mesh = Hexagon();
        Plugin.Log.LogInfo($"Tile backs: drawn with '{shader.name}'.");
        return true;
    }

    /// <summary>A flat hexagon of radius 1 (centre to corner), corners on the x axis, facing up from both windings.</summary>
    private static Mesh Hexagon()
    {
        var vertices = new Vector3[7];
        var uv = new Vector2[7];
        var normals = new Vector3[7];
        vertices[0] = Vector3.zero;
        uv[0] = new Vector2(0.5f, 0.5f);
        for (var i = 0; i < 6; i++)
        {
            var angle = i * Mathf.PI / 3f;
            var corner = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            vertices[i + 1] = corner;

            // The image's hexagon touches its left and right edges, like the mesh's corners on x.
            uv[i + 1] = new Vector2(0.5f + (0.5f * corner.x), 0.5f + (0.5f * corner.z));
        }

        for (var i = 0; i < normals.Length; i++)
        {
            normals[i] = Vector3.up;
        }

        var triangles = new int[6 * 3 * 2];
        for (var i = 0; i < 6; i++)
        {
            var current = i + 1;
            var next = ((i + 1) % 6) + 1;
            triangles[(i * 6) + 0] = 0;
            triangles[(i * 6) + 1] = next;
            triangles[(i * 6) + 2] = current;
            triangles[(i * 6) + 3] = 0;
            triangles[(i * 6) + 4] = current;
            triangles[(i * 6) + 5] = next;
        }

        var hexagon = new Mesh { name = BackName, hideFlags = HideFlags.HideAndDontSave };
        hexagon.vertices = vertices;
        hexagon.uv = uv;
        hexagon.normals = normals;
        hexagon.triangles = triangles;
        hexagon.RecalculateBounds();
        return hexagon;
    }
}
