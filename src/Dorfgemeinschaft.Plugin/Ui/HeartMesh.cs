using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// The wooden block of a heart, as in the board game: a heart cut from a thick board, its edges rounded. Lies flat
/// (its thickness along y, standing on y = 0), about 1 wide, the point towards -z. The icons of the stock are pictures
/// of the same block (tools/make-heart-images.py builds it by the same rules).
/// </summary>
internal static class HeartMesh
{
    /// <summary>How thick the board is, in parts of the heart's width.</summary>
    public const float Thickness = 0.30f;

    private const int Points = 96;
    private const int FineSteps = 4000;
    private const int SmoothingPasses = 6;

    /// <summary>Radius of the rounded edges and into how many steps they are divided.</summary>
    private const float Bevel = 0.055f;
    private const int Rounding = 4;

    /// <summary>From this point the whole flat side can be seen, so it is drawn as a fan around it.</summary>
    private const float Middle = -0.12f;

    public static Mesh Build()
    {
        var edge = FlatEdge();
        var outwards = Outwards(edge);
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var uv = new List<Vector2>();
        void Add(Vector2 at, float height, Vector3 normal)
        {
            vertices.Add(new Vector3(at.x, height + (Thickness / 2f), at.y));
            normals.Add(normal);

            // The grain runs along the heart; on the edges it goes on into the depth.
            uv.Add(new Vector2(0.5f + at.x + (height * 0.5f), 0.5f + at.y + (height * 0.9f)));
        }

        // Rings from the lower flat side, around the edge, to the upper one.
        var rings = 0;
        for (var side = -1; side <= 1; side += 2)
        {
            for (var step = 0; step <= Rounding; step++)
            {
                var angle = (side < 0 ? Rounding - step : step) * Mathf.PI / 2f / Rounding;
                var height = side * ((Thickness / 2f) - Bevel + (Bevel * Mathf.Sin(angle)));
                for (var i = 0; i < Points; i++)
                {
                    var at = edge[i] + (outwards[i] * (Bevel * Mathf.Cos(angle)));
                    if (at.x * edge[i].x <= 0f)
                    {
                        // In the notch the two halves meet in the middle instead of running through each other.
                        at.x = 0f;
                    }

                    Add(at, height, new Vector3(outwards[i].x * Mathf.Cos(angle), side * Mathf.Sin(angle), outwards[i].y * Mathf.Cos(angle)));
                }

                rings++;
            }
        }

        var triangles = new List<int>();
        for (var ring = 0; ring < rings - 1; ring++)
        {
            for (var i = 0; i < Points; i++)
            {
                var next = (i + 1) % Points;
                int a = (ring * Points) + i, b = (ring * Points) + next, c = a + Points, d = b + Points;
                triangles.AddRange(new[] { a, c, b, b, c, d });
            }
        }

        var below = vertices.Count;
        Add(new Vector2(0f, Middle), -Thickness / 2f, Vector3.down);
        var above = vertices.Count;
        Add(new Vector2(0f, Middle), Thickness / 2f, Vector3.up);
        var top = (rings - 1) * Points;
        for (var i = 0; i < Points; i++)
        {
            var next = (i + 1) % Points;
            triangles.AddRange(new[] { above, top + i, top + next, below, next, i });
        }

        FaceOutwards(vertices, normals, triangles);
        var mesh = new Mesh { name = Plugin.Name + "_Heart", hideFlags = HideFlags.HideAndDontSave };
        mesh.vertices = vertices.ToArray();
        mesh.normals = normals.ToArray();
        mesh.uv = uv.ToArray();
        mesh.triangles = triangles.ToArray();
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>The edge of the flat sides: the well-known heart curve, evenly divided and smoothed (its point and notch become round), clockwise from the notch.</summary>
    private static Vector2[] FlatEdge()
    {
        var fine = new Vector2[FineSteps + 1];
        var length = new float[FineSteps + 1];
        for (var i = 0; i <= FineSteps; i++)
        {
            var t = (i % FineSteps) * 2.0 * Math.PI / FineSteps;
            var x = 16.0 * Math.Pow(Math.Sin(t), 3.0);
            var y = (13.0 * Math.Cos(t)) - (5.0 * Math.Cos(2.0 * t)) - (2.0 * Math.Cos(3.0 * t)) - Math.Cos(4.0 * t);
            var size = (1.0 - (2.0 * Bevel)) / 32.0;
            fine[i] = new Vector2((float)(x * size), (float)(y * size));
            length[i] = i == 0 ? 0f : length[i - 1] + (fine[i] - fine[i - 1]).magnitude;
        }

        var points = new Vector2[Points];
        var at = 0;
        for (var i = 0; i < Points; i++)
        {
            var wanted = length[FineSteps] * i / Points;
            while (at < FineSteps - 1 && length[at + 1] < wanted)
            {
                at++;
            }

            var part = (wanted - length[at]) / Mathf.Max(length[at + 1] - length[at], 1e-9f);
            points[i] = fine[at] + ((fine[at + 1] - fine[at]) * part);
        }

        for (var pass = 0; pass < SmoothingPasses; pass++)
        {
            var before = (Vector2[])points.Clone();
            for (var i = 0; i < Points; i++)
            {
                points[i] = (before[i] * 0.5f) + ((before[(i + 1) % Points] + before[(i + Points - 1) % Points]) * 0.25f);
            }
        }

        float low = float.MaxValue, high = float.MinValue;
        foreach (var point in points)
        {
            low = Mathf.Min(low, point.y);
            high = Mathf.Max(high, point.y);
        }

        for (var i = 0; i < Points; i++)
        {
            points[i].y -= (low + high) / 2f;
        }

        return points;
    }

    private static Vector2[] Outwards(Vector2[] edge)
    {
        var normals = new Vector2[Points];
        for (var i = 0; i < Points; i++)
        {
            var along = edge[(i + 1) % Points] - edge[(i + Points - 1) % Points];
            normals[i] = new Vector2(-along.y, along.x).normalized;
        }

        return normals;
    }

    /// <summary>Turns every triangle so that its front is on the side its normals point to.</summary>
    private static void FaceOutwards(List<Vector3> vertices, List<Vector3> normals, List<int> triangles)
    {
        for (var i = 0; i < triangles.Count; i += 3)
        {
            int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
            var front = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
            if (Vector3.Dot(front, normals[a] + normals[b] + normals[c]) < 0f)
            {
                triangles[i + 1] = c;
                triangles[i + 2] = b;
            }
        }
    }
}
