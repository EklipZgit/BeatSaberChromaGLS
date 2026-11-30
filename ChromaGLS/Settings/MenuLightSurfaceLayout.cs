using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Newtonsoft.Json;
using UnityEngine;

namespace ChromaGLS.Settings
{
    // A metric unfolded net for ribbon lights: the top strip spans v 0..W, the near and far
    // sides fold out to -D..0 and W..W+D, the bottom to W+D..2W+D, and end caps extend the
    // s axis by the depth. Circle centers anchor on real faces and their whole footprints
    // propagate across joined edges by rigid unfolding, so wraps over parallel body folds
    // and cap joins stay whole; only circles spanning a true trihedral corner are removed.
    internal sealed class MenuLightSurfaceLayout
    {
        internal const float TexelsPerMeter = 512f;
        private const float TileSizeMeters = 2f;
        private const int PaddingPixels = 4;
        private const float PatternStrength = 6f;
        private const string CircleResourceName = "ChromaGLS.Settings.menu-light-circles.json";

        private static CatalogCircle[]? _catalog;

        private readonly Rect[] _faces;
        private readonly SurfaceEdge[][] _edges;

        internal MenuLightSurfaceLayout(float length, float width, float depth, bool capEnds)
        {
            Length = length;
            Width = width;
            Depth = depth;
            CapEnds = capEnds;
            _faces = new[]
            {
                new Rect(0f, 0f, length, width),
                new Rect(0f, -depth, length, depth),
                new Rect(0f, width, length, depth),
                new Rect(0f, width + depth, length, width),
                new Rect(-depth, 0f, depth, width),
                new Rect(length, 0f, depth, width),
            };
            _edges = BuildEdges(length, width, depth, capEnds);
            float minX = capEnds ? -depth : 0f;
            float maxX = capEnds ? length + depth : length;
            float minY = -depth;
            float maxY = (2f * width) + depth;
            TextureWidth = (int)Mathf.CeilToInt((maxX - minX) * TexelsPerMeter) + (2 * PaddingPixels);
            TextureHeight = (int)Mathf.CeilToInt((maxY - minY) * TexelsPerMeter) + (2 * PaddingPixels);
            Origin = new Vector2(
                minX - (PaddingPixels / TexelsPerMeter),
                minY - (PaddingPixels / TexelsPerMeter));
        }

        internal float Length { get; }

        internal float Width { get; }

        internal float Depth { get; }

        internal bool CapEnds { get; }

        internal int TextureWidth { get; }

        internal int TextureHeight { get; }

        internal Vector2 Origin { get; }

        internal bool HasSameTextureLayout(MenuLightSurfaceLayout other)
            => Length == other.Length && Width == other.Width && Depth == other.Depth && CapEnds == other.CapEnds;

        internal Vector2 NormalizeUV(Vector2 meters)
            => new(
                (meters.x - Origin.x) * TexelsPerMeter / TextureWidth,
                (meters.y - Origin.y) * TexelsPerMeter / TextureHeight);

        internal int CountTouchedFaces(Vector2 center, float footprintRadius)
        {
            int mask = TraceSurface(center, footprintRadius, null, true);
            int count = 0;
            for (int face = 0; face < _faces.Length; face++)
            {
                if ((mask & (1 << face)) != 0)
                    count++;
            }

            return count;
        }

        internal bool IsCircleAllowed(Vector2 center, float footprintRadius)
        {
            int mask = TraceSurface(center, footprintRadius, null, true);
            return mask != 0 && !IsTrihedralCorner(mask);
        }

        // Every projection is a rigidly unfolded copy of the circle on a face it overlaps,
        // including periodic copies past the closed-ring seam and mirrored copies on caps.
        internal SurfaceProjection[] CalculateProjections(Vector2 center, float footprintRadius)
        {
            List<SurfaceProjection> projections = new();
            TraceSurface(center, footprintRadius, projections, true);
            return projections.ToArray();
        }

        internal Texture2D CreateTexture()
        {
            if (TextureWidth > SystemInfo.maxTextureSize || TextureHeight > SystemInfo.maxTextureSize)
                throw new InvalidOperationException($"The {TextureWidth}x{TextureHeight} menu light surface atlas exceeds the {SystemInfo.maxTextureSize} texture size limit.");

            Color32 white = new(255, 255, 255, 255);
            Color32[] pixels = new Color32[TextureWidth * TextureHeight];
            for (int index = 0; index < pixels.Length; index++)
                pixels[index] = white;

            foreach (AcceptedCircle circle in CalculateAcceptedCircles())
                Rasterize(circle, pixels);

            Texture2D texture = new(TextureWidth, TextureHeight, TextureFormat.RGBA32, true, true)
            {
                name = "ChromaGLS Menu Light Surface Pattern",
                hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
            };
            texture.SetPixels32(pixels, 0);
            texture.Apply(true, true);
            return texture;
        }

        // Tile the frozen 2m catalog across the net: every catalog center inside a real face
        // is an anchor, kept whole unless its propagated footprint spans a trihedral corner.
        internal IReadOnlyList<AcceptedCircle> CalculateAcceptedCircles()
        {
            CatalogCircle[] catalog = GetCatalog();
            float maxFootprint = 0f;
            foreach (CatalogCircle circle in catalog)
                maxFootprint = Mathf.Max(maxFootprint, TileSizeMeters * (circle.Radius + (.002f * circle.FeatherRatio)));

            float width = TextureWidth / TexelsPerMeter;
            float height = TextureHeight / TexelsPerMeter;
            int minTileX = Mathf.FloorToInt((Origin.x - maxFootprint) / TileSizeMeters);
            int maxTileX = Mathf.FloorToInt((Origin.x + width + maxFootprint) / TileSizeMeters);
            int minTileY = Mathf.FloorToInt((Origin.y - maxFootprint) / TileSizeMeters);
            int maxTileY = Mathf.FloorToInt((Origin.y + height + maxFootprint) / TileSizeMeters);
            List<AcceptedCircle> accepted = new();
            for (int tileX = minTileX; tileX <= maxTileX; tileX++)
            {
                for (int tileY = minTileY; tileY <= maxTileY; tileY++)
                {
                    for (int index = 0; index < catalog.Length; index++)
                    {
                        CatalogCircle circle = catalog[index];
                        Vector2 center = new((tileX + circle.Cx) * TileSizeMeters, (tileY + circle.Cy) * TileSizeMeters);
                        float footprint = TileSizeMeters * (circle.Radius + (.002f * circle.FeatherRatio));
                        List<SurfaceProjection> projections = new();
                        int mask = TraceSurface(center, footprint, projections, true);
                        if (mask == 0 || IsTrihedralCorner(mask))
                            continue;

                        accepted.Add(new AcceptedCircle(
                            $"{index}:{tileX}:{tileY}",
                            index,
                            tileX,
                            tileY,
                            center,
                            circle.Radius,
                            footprint,
                            circle.FillOpacity,
                            circle.RimOpacity,
                            circle.Darkness,
                            circle.FeatherRatio,
                            projections.ToArray()));
                    }
                }
            }

            return accepted;
        }

        private void Rasterize(AcceptedCircle circle, Color32[] pixels)
        {
            float gutter = PaddingPixels / TexelsPerMeter;
            foreach (SurfaceProjection projection in circle.Projections)
            {
                Rect face = _faces[projection.FaceIndex];
                if (face.width <= 0f || face.height <= 0f)
                    continue;

                float minXMeters = Mathf.Max(face.xMin - gutter, projection.Center.x - circle.FootprintRadius);
                float maxXMeters = Mathf.Min(face.xMax + gutter, projection.Center.x + circle.FootprintRadius);
                float minYMeters = Mathf.Max(face.yMin - gutter, projection.Center.y - circle.FootprintRadius);
                float maxYMeters = Mathf.Min(face.yMax + gutter, projection.Center.y + circle.FootprintRadius);
                int minX = Mathf.Max(0, Mathf.FloorToInt((minXMeters - Origin.x) * TexelsPerMeter));
                int maxX = Mathf.Min(TextureWidth - 1, Mathf.CeilToInt((maxXMeters - Origin.x) * TexelsPerMeter));
                int minY = Mathf.Max(0, Mathf.FloorToInt((minYMeters - Origin.y) * TexelsPerMeter));
                int maxY = Mathf.Min(TextureHeight - 1, Mathf.CeilToInt((maxYMeters - Origin.y) * TexelsPerMeter));
                for (int y = minY; y <= maxY; y++)
                {
                    float metersY = Origin.y + ((y + .5f) / TexelsPerMeter);
                    for (int x = minX; x <= maxX; x++)
                    {
                        float metersX = Origin.x + ((x + .5f) / TexelsPerMeter);
                        float distance = Vector2.Distance(new Vector2(metersX, metersY), projection.Center) / TileSizeMeters;
                        float fill = 1f - SmoothStep(circle.Radius - .003f, circle.Radius + .003f, distance);
                        float rim = 1f - SmoothStep(.002f, .002f * circle.FeatherRatio, Mathf.Abs(distance - circle.Radius));
                        float alpha = Mathf.Clamp01(1f - (PatternStrength * circle.Darkness * ((circle.FillOpacity * fill) + (circle.RimOpacity * rim))));
                        byte channel = (byte)Mathf.RoundToInt(alpha * 255f);
                        int index = (y * TextureWidth) + x;
                        if (channel < pixels[index].a)
                            pixels[index].a = channel;
                    }
                }
            }
        }

        // Breadth-first rigid unfolding: a queued circle image contributes a projection on a
        // face its footprint intersects, then each shared edge the footprint crosses unfolds
        // the center into the neighbouring face's chart. Zero-area faces transit but never
        // join the mask; identical images are deduplicated so periodic loops terminate, and
        // the search stops at a trihedral mask because the circle is then rejected anyway
        // (sustained propagation around a cap corner would otherwise orbit it forever).
        private int TraceSurface(Vector2 center, float footprintRadius, List<SurfaceProjection>? projections, bool stopAtTrihedral)
        {
            float radiusSquared = footprintRadius * footprintRadius;
            int anchor = FindAnchorFace(center);
            if (anchor < 0)
                return 0;

            int mask = 0;
            Queue<SpreadImage> queue = new();
            List<SpreadImage> visited = new();
            SpreadImage seed = new(anchor, center);
            queue.Enqueue(seed);
            visited.Add(seed);
            while (queue.Count > 0)
            {
                SpreadImage image = queue.Dequeue();
                Rect face = _faces[image.FaceIndex];
                if (DistanceToRectSquared(image.Center, face) > radiusSquared)
                    continue;

                if (face.width > 0f && face.height > 0f)
                {
                    mask |= 1 << image.FaceIndex;
                    projections?.Add(new SurfaceProjection(image.FaceIndex, image.Center));
                    if (stopAtTrihedral && IsTrihedralCorner(mask))
                        return mask;
                }

                foreach (SurfaceEdge edge in _edges[image.FaceIndex])
                {
                    // Zero-length edges only exist where a face has collapsed (D = 0);
                    // crossing a point is a spurious corner turn, not a real join.
                    if (edge.From == edge.To)
                        continue;

                    if (DistanceToSegmentSquared(image.Center, edge.From, edge.To) > radiusSquared)
                        continue;

                    SpreadImage next = new(edge.DestinationFace, edge.Unfold(image.Center));
                    bool seen = false;
                    foreach (SpreadImage entry in visited)
                        seen |= entry.FaceIndex == next.FaceIndex && (entry.Center - next.Center).sqrMagnitude < 1e-10f;
                    if (!seen)
                    {
                        visited.Add(next);
                        queue.Enqueue(next);
                    }
                }
            }

            return mask;
        }

        private int FindAnchorFace(Vector2 center)
        {
            int faceCount = CapEnds ? _faces.Length : 4;
            for (int index = 0; index < faceCount; index++)
            {
                Rect face = _faces[index];
                if (face.width <= 0f || face.height <= 0f)
                    continue;

                if (center.x >= face.xMin && center.x < face.xMax && center.y >= face.yMin && center.y < face.yMax)
                    return index;
            }

            return -1;
        }

        private static bool IsTrihedralCorner(int mask)
        {
            bool cap = (mask & ((1 << 4) | (1 << 5))) != 0;
            bool horizontal = (mask & ((1 << 0) | (1 << 3))) != 0;
            bool vertical = (mask & ((1 << 1) | (1 << 2))) != 0;
            return cap && horizontal && vertical;
        }

        // Four directed edges per face: the two v-fold seams of the long faces plus both
        // s ends, which join the end caps or wrap periodically on closed rings; caps get
        // the four body joins that border their rect. Transforms are quarter turns plus an
        // offset, the exact isometries of unfolding one face across the shared edge.
        private static SurfaceEdge[][] BuildEdges(float length, float width, float depth, bool capEnds)
        {
            float perimeter = 2f * (width + depth);
            float bottom = (2f * width) + depth;
            SurfaceEdge[][] edges = new SurfaceEdge[6][];
            edges[0] = new[]
            {
                EdgeRow(0f, length, 0f, 1, 0, Vector2.zero),
                EdgeRow(0f, length, width, 2, 0, Vector2.zero),
                capEnds ? EdgeColumn(0f, 0f, width, 4, 0, Vector2.zero) : EdgeColumn(0f, 0f, width, 0, 0, new Vector2(length, 0f)),
                capEnds ? EdgeColumn(length, 0f, width, 5, 0, Vector2.zero) : EdgeColumn(length, 0f, width, 0, 0, new Vector2(-length, 0f)),
            };
            edges[1] = new[]
            {
                EdgeRow(0f, length, 0f, 0, 0, Vector2.zero),
                EdgeRow(0f, length, -depth, 3, 0, new Vector2(0f, perimeter)),
                capEnds ? EdgeColumn(0f, -depth, 0f, 4, 3, Vector2.zero) : EdgeColumn(0f, -depth, 0f, 1, 0, new Vector2(length, 0f)),
                capEnds ? EdgeColumn(length, -depth, 0f, 5, 1, new Vector2(length, -length)) : EdgeColumn(length, -depth, 0f, 1, 0, new Vector2(-length, 0f)),
            };
            edges[2] = new[]
            {
                EdgeRow(0f, length, width, 0, 0, Vector2.zero),
                EdgeRow(0f, length, width + depth, 3, 0, Vector2.zero),
                capEnds ? EdgeColumn(0f, width, width + depth, 4, 1, new Vector2(width, width)) : EdgeColumn(0f, width, width + depth, 2, 0, new Vector2(length, 0f)),
                capEnds ? EdgeColumn(length, width, width + depth, 5, 3, new Vector2(length - width, length + width)) : EdgeColumn(length, width, width + depth, 2, 0, new Vector2(-length, 0f)),
            };
            edges[3] = new[]
            {
                EdgeRow(0f, length, width + depth, 2, 0, Vector2.zero),
                EdgeRow(0f, length, bottom, 1, 0, new Vector2(0f, -perimeter)),
                capEnds ? EdgeColumn(0f, width + depth, bottom, 4, 2, new Vector2(-depth, bottom)) : EdgeColumn(0f, width + depth, bottom, 3, 0, new Vector2(length, 0f)),
                capEnds ? EdgeColumn(length, width + depth, bottom, 5, 2, new Vector2((2f * length) + depth, bottom)) : EdgeColumn(length, width + depth, bottom, 3, 0, new Vector2(-length, 0f)),
            };
            edges[4] = capEnds
                ? new[]
                {
                    EdgeColumn(0f, 0f, width, 0, 0, Vector2.zero),
                    EdgeColumn(-depth, 0f, width, 3, 2, new Vector2(-depth, bottom)),
                    EdgeRow(-depth, 0f, 0f, 1, 1, Vector2.zero),
                    EdgeRow(-depth, 0f, width, 2, 3, new Vector2(-width, width)),
                }
                : Array.Empty<SurfaceEdge>();
            edges[5] = capEnds
                ? new[]
                {
                    EdgeColumn(length, 0f, width, 0, 0, Vector2.zero),
                    EdgeColumn(length + depth, 0f, width, 3, 2, new Vector2((2f * length) + depth, bottom)),
                    EdgeRow(length, length + depth, 0f, 1, 3, new Vector2(length, length)),
                    EdgeRow(length, length + depth, width, 2, 1, new Vector2(length + width, width - length)),
                }
                : Array.Empty<SurfaceEdge>();
            return edges;
        }

        private static SurfaceEdge EdgeRow(float x0, float x1, float y, int destination, int quarterTurns, Vector2 offset)
            => new(new Vector2(x0, y), new Vector2(x1, y), destination, quarterTurns, offset);

        private static SurfaceEdge EdgeColumn(float x, float y0, float y1, int destination, int quarterTurns, Vector2 offset)
            => new(new Vector2(x, y0), new Vector2(x, y1), destination, quarterTurns, offset);

        private static float DistanceToRectSquared(Vector2 point, Rect rect)
        {
            float dx = Mathf.Max(rect.xMin - point.x, Mathf.Max(0f, point.x - rect.xMax));
            float dy = Mathf.Max(rect.yMin - point.y, Mathf.Max(0f, point.y - rect.yMax));
            return (dx * dx) + (dy * dy);
        }

        private static float DistanceToSegmentSquared(Vector2 point, Vector2 start, Vector2 end)
        {
            Vector2 direction = end - start;
            float t = direction.sqrMagnitude <= 0f ? 0f : Mathf.Clamp01(Vector2.Dot(point - start, direction) / direction.sqrMagnitude);
            return (start + (direction * t) - point).sqrMagnitude;
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - (2f * t));
        }

        private static Vector2 Turn(Vector2 point, int quarterTurns) => quarterTurns switch
        {
            1 => new Vector2(-point.y, point.x),
            2 => new Vector2(-point.x, -point.y),
            3 => new Vector2(point.y, -point.x),
            _ => point,
        };

        private static CatalogCircle[] GetCatalog()
        {
            if (_catalog != null)
                return _catalog;

            Assembly assembly = typeof(MenuLightSurfaceLayout).Assembly;
            using Stream? stream = assembly.GetManifestResourceStream(CircleResourceName);
            if (stream == null)
                throw new InvalidDataException($"Embedded resource {CircleResourceName} was not found.");

            using StreamReader reader = new(stream);
            CatalogCircle[]? catalog = JsonConvert.DeserializeObject<CatalogCircle[]>(reader.ReadToEnd());
            if (catalog == null || catalog.Length == 0)
                throw new InvalidDataException($"Embedded resource {CircleResourceName} does not contain the circle catalog.");

            _catalog = catalog;
            return _catalog;
        }

        internal readonly struct SurfaceProjection
        {
            internal readonly int FaceIndex;
            internal readonly Vector2 Center;

            internal SurfaceProjection(int faceIndex, Vector2 center)
            {
                FaceIndex = faceIndex;
                Center = center;
            }
        }

        internal readonly struct AcceptedCircle
        {
            internal readonly string Id;
            internal readonly int CatalogIndex;
            internal readonly int TileX;
            internal readonly int TileY;
            internal readonly Vector2 Center;
            internal readonly float Radius;
            internal readonly float FootprintRadius;
            internal readonly float FillOpacity;
            internal readonly float RimOpacity;
            internal readonly float Darkness;
            internal readonly float FeatherRatio;
            internal readonly SurfaceProjection[] Projections;

            internal AcceptedCircle(
                string id,
                int catalogIndex,
                int tileX,
                int tileY,
                Vector2 center,
                float radius,
                float footprintRadius,
                float fillOpacity,
                float rimOpacity,
                float darkness,
                float featherRatio,
                SurfaceProjection[] projections)
            {
                Id = id;
                CatalogIndex = catalogIndex;
                TileX = tileX;
                TileY = tileY;
                Center = center;
                Radius = radius;
                FootprintRadius = footprintRadius;
                FillOpacity = fillOpacity;
                RimOpacity = rimOpacity;
                Darkness = darkness;
                FeatherRatio = featherRatio;
                Projections = projections;
            }
        }

        private readonly struct SpreadImage
        {
            internal readonly int FaceIndex;
            internal readonly Vector2 Center;

            internal SpreadImage(int faceIndex, Vector2 center)
            {
                FaceIndex = faceIndex;
                Center = center;
            }
        }

        private readonly struct SurfaceEdge
        {
            internal readonly Vector2 From;
            internal readonly Vector2 To;
            internal readonly int DestinationFace;
            internal readonly int QuarterTurns;
            internal readonly Vector2 Offset;

            internal SurfaceEdge(Vector2 from, Vector2 to, int destinationFace, int quarterTurns, Vector2 offset)
            {
                From = from;
                To = to;
                DestinationFace = destinationFace;
                QuarterTurns = quarterTurns;
                Offset = offset;
            }

            internal Vector2 Unfold(Vector2 point) => Turn(point, QuarterTurns) + Offset;
        }

        private sealed class CatalogCircle
        {
            [JsonProperty("cx")]
            internal float Cx { get; set; }

            [JsonProperty("cy")]
            internal float Cy { get; set; }

            [JsonProperty("radius")]
            internal float Radius { get; set; }

            [JsonProperty("fill_opacity")]
            internal float FillOpacity { get; set; }

            [JsonProperty("rim_opacity")]
            internal float RimOpacity { get; set; }

            [JsonProperty("darkness")]
            internal float Darkness { get; set; }

            [JsonProperty("feather_ratio")]
            internal float FeatherRatio { get; set; }
        }
    }
}
