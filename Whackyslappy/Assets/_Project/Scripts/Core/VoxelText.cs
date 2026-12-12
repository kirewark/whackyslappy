using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Builds blocky "comic word" visuals out of thick 5x7 glyph cells, like a voxel
    /// sign. Every filled cell becomes one upright quad facing -Z; the spawned object
    /// billboards toward the main camera.
    ///
    /// Winding note: quads are wound clockwise as seen from -Z (the billboarded camera
    /// side) to match Unity's clockwise front-face convention, and their normals are
    /// pinned to Vector3.back. RecalculateNormals is deliberately NOT used: it would
    /// recompute normals from the winding and could flip the facing.
    /// </summary>
    public static class VoxelText
    {
        private const int GlyphWidthCells = 5;
        private const int GlyphHeightCells = 7;
        private const int GlyphGapCells = 1; // empty cells between glyphs
        private const char FilledCell = '#';
        private const int CacheLimit = 32; // max cached meshes before ClearCache() runs
        private const float SpawnCellSize = 1f; // Spawn builds at this cell size; height is applied via scale
        private const float LifetimeSeconds = 3f; // safety-net self-destruct delay
        private const float PopSeconds = 0.06f; // pop-in phase: 0.85x -> 1.25x of requested height
        private const float ShrinkSeconds = 0.30f; // shrink phase: 1.25x -> 0x (total life 0.36 s)
        private const float PopStartScale = 0.85f; // scale factor at spawn, relative to requested height
        private const float PopEndScale = 1.25f; // peak scale factor after the pop-in
        private const int MaxLiveWords = 6; // cap on simultaneously alive words

        private static int s_liveWords; // number of alive spawned words (decremented in OnDestroy)

        private static readonly Dictionary<(string, float, Color), Mesh> s_meshCache =
            new Dictionary<(string, float, Color), Mesh>();

        // 5x7 glyph table: A-Z, 0-9 and space. '#' = filled cell, '.' = empty.
        private static readonly Dictionary<char, string[]> s_font = BuildFont();

        /// <summary>
        /// Returns a Mesh made of one quad per filled glyph cell, centred on the origin
        /// in X and Y. The mesh is cached by (text, cellSize, color); the cache is cleared
        /// once it reaches 32 entries. Do not destroy the returned mesh - it is shared.
        /// </summary>
        public static Mesh Build(string text, float cellSize, Color color)
        {
            string safeText = text ?? string.Empty;
            (string, float, Color) key = (safeText, cellSize, color);

            if (s_meshCache.TryGetValue(key, out Mesh cached) && cached != null)
                return cached;

            if (s_meshCache.Count >= CacheLimit)
                ClearCache();

            Mesh mesh = BuildMesh(safeText, cellSize);
            s_meshCache[key] = mesh;
            return mesh;
        }

        /// <summary>
        /// Spawns a GameObject (MeshFilter + MeshRenderer) showing <paramref name="word"/>
        /// at <paramref name="position"/>, scaled so the block is <paramref name="height"/>
        /// units tall, tinted <paramref name="color"/>, and parented to
        /// <paramref name="parent"/>. A small component billboards it toward Camera.main
        /// each LateUpdate: it pops from 0.85x to 1.25x of <paramref name="height"/> over
        /// 0.06 s, shrinks to zero over the next 0.30 s, then destroys itself (total life
        /// 0.36 s; a 3 s safety-net destroy remains). At most 6 words may be alive at
        /// once. Returns null for empty text, a non-positive height, or when the cap of
        /// 6 live words is already reached.
        /// </summary>
        public static GameObject Spawn(string word, Vector3 position, Color color, float height, Transform parent)
        {
            if (string.IsNullOrEmpty(word) || height <= 0f)
                return null;

            // Cap: refuse (return null) instead of destroying the oldest word.
            if (s_liveWords >= MaxLiveWords)
                return null;

            Mesh mesh = Build(word, SpawnCellSize, color);

            GameObject go = new GameObject("VoxelText");
            go.transform.SetParent(parent, true);
            go.transform.position = position;
            // The cached mesh is GlyphHeightCells cells tall at SpawnCellSize, so this
            // uniform scale makes the block exactly `height` units tall (before any
            // parent scale is applied).
            go.transform.localScale = Vector3.one * (height / (GlyphHeightCells * SpawnCellSize));

            MeshFilter filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;

            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            Material material = DefaultLitMaterial.Create();
            if (material != null)
            {
                material.color = color;
                renderer.sharedMaterial = material;
            }
            renderer.shadowCastingMode = ShadowCastingMode.Off;

            // Increment right before the component that decrements in OnDestroy
            // is attached, so the counter cannot leak on early destruction.
            s_liveWords++;
            go.AddComponent<VoxelBillboard>();
            return go;
        }

        /// <summary>
        /// Drops all cached mesh references. The cached Mesh objects are NOT destroyed:
        /// they may still be referenced by live renderers, and Unity reclaims them on
        /// scene load. Call this to reset the cache without breaking in-use meshes.
        /// </summary>
        public static void ClearCache()
        {
            s_meshCache.Clear();
        }

        private static Mesh BuildMesh(string text, float cellSize)
        {
            int glyphCount = text.Length;
            float step = (GlyphWidthCells + GlyphGapCells) * cellSize;
            float blockWidth = glyphCount > 0
                ? step * (glyphCount - 1) + GlyphWidthCells * cellSize
                : 0f;
            float blockHeight = GlyphHeightCells * cellSize;
            float halfWidth = blockWidth * 0.5f;
            float halfHeight = blockHeight * 0.5f;

            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var normals = new List<Vector3>();

            for (int g = 0; g < glyphCount; g++)
            {
                if (!s_font.TryGetValue(text[g], out string[] rows))
                    continue; // unknown character: blank slot, but keep the layout spacing

                float glyphLeft = -halfWidth + g * step;
                for (int row = 0; row < GlyphHeightCells; row++)
                {
                    string line = rows[row];
                    float cellTop = halfHeight - row * cellSize;
                    float cellBottom = cellTop - cellSize;
                    for (int col = 0; col < GlyphWidthCells; col++)
                    {
                        if (line[col] != FilledCell)
                            continue;

                        float left = glyphLeft + col * cellSize;
                        float right = left + cellSize;
                        int v = vertices.Count;

                        Vector3 bl = new Vector3(left, cellBottom, 0f);
                        Vector3 br = new Vector3(right, cellBottom, 0f);
                        Vector3 tr = new Vector3(right, cellTop, 0f);
                        Vector3 tl = new Vector3(left, cellTop, 0f);
                        vertices.Add(bl);
                        vertices.Add(br);
                        vertices.Add(tr);
                        vertices.Add(tl);

                        for (int i = 0; i < 4; i++)
                            normals.Add(Vector3.back);

                        // Clockwise as seen from -Z: tr->br->bl, then tr->bl->tl.
                        triangles.Add(v + 2);
                        triangles.Add(v + 1);
                        triangles.Add(v + 0);
                        triangles.Add(v + 2);
                        triangles.Add(v + 0);
                        triangles.Add(v + 3);
                    }
                }
            }

            Mesh mesh = new Mesh();
            mesh.name = "VoxelText";
            mesh.vertices = vertices.ToArray();
            mesh.triangles = triangles.ToArray();
            mesh.normals = normals.ToArray();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Dictionary<char, string[]> BuildFont()
        {
            var font = new Dictionary<char, string[]>();
            // Each glyph: 5 columns x 7 rows, top row first. '#' = filled, '.' = empty.
            font['A'] = new[] { ".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" };
            font['B'] = new[] { "####.", "#...#", "#...#", "####.", "#...#", "#...#", "####." };
            font['C'] = new[] { ".###.", "#...#", "#....", "#....", "#....", "#...#", ".###." };
            font['D'] = new[] { "####.", "#...#", "#...#", "#...#", "#...#", "#...#", "####." };
            font['E'] = new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#####" };
            font['F'] = new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#...." };
            font['G'] = new[] { ".###.", "#...#", "#....", "#.###", "#...#", "#...#", ".###." };
            font['H'] = new[] { "#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" };
            font['I'] = new[] { "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "#####" };
            font['J'] = new[] { "..###", "...#.", "...#.", "...#.", "#..#.", "#..#.", ".##.." };
            font['K'] = new[] { "#...#", "#..#.", "#.#..", "##...", "#.#..", "#..#.", "#...#" };
            font['L'] = new[] { "#....", "#....", "#....", "#....", "#....", "#....", "#####" };
            font['M'] = new[] { "#...#", "##.##", "##.##", "#.#.#", "#...#", "#...#", "#...#" };
            font['N'] = new[] { "#...#", "##..#", "#.#.#", "#..##", "#...#", "#...#", "#...#" };
            font['O'] = new[] { ".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." };
            font['P'] = new[] { "####.", "#...#", "#...#", "####.", "#....", "#....", "#...." };
            font['Q'] = new[] { ".###.", "#...#", "#...#", "#...#", "#.#.#", "#..#.", ".##.#" };
            font['R'] = new[] { "####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#" };
            font['S'] = new[] { ".####", "#....", "#....", ".###.", "....#", "....#", "####." };
            font['T'] = new[] { "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.." };
            font['U'] = new[] { "#...#", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." };
            font['V'] = new[] { "#...#", "#...#", "#...#", "#...#", "#...#", ".#.#.", "..#.." };
            font['W'] = new[] { "#...#", "#...#", "#...#", "#.#.#", "##.##", "##.##", "#...#" };
            font['X'] = new[] { "#...#", ".#.#.", ".#.#.", "..#..", ".#.#.", ".#.#.", "#...#" };
            font['Y'] = new[] { "#...#", ".#.#.", "..#..", "..#..", "..#..", "..#..", "..#.." };
            font['Z'] = new[] { "#####", "....#", "...#.", "..#..", ".#...", "#....", "#####" };
            font['0'] = new[] { ".###.", "#..##", "#.#.#", "#.#.#", "##..#", "#...#", ".###." };
            font['1'] = new[] { "..#..", ".##..", "..#..", "..#..", "..#..", "..#..", "#####" };
            font['2'] = new[] { ".###.", "#...#", "....#", "..#..", ".#...", "#....", "#####" };
            font['3'] = new[] { ".###.", "#...#", "....#", "..##.", "....#", "#...#", ".###." };
            font['4'] = new[] { "...#.", "..##.", ".#.#.", "#..#.", "#####", "...#.", "...#." };
            font['5'] = new[] { "#####", "#....", "#....", "####.", "....#", "#...#", ".###." };
            font['6'] = new[] { "..##.", ".#...", "#....", "####.", "#...#", "#...#", ".###." };
            font['7'] = new[] { "#####", "....#", "...#.", "..#..", ".#...", ".#...", ".#..." };
            font['8'] = new[] { ".###.", "#...#", "#...#", ".###.", "#...#", "#...#", ".###." };
            font['9'] = new[] { ".###.", "#...#", "#...#", ".####", "....#", "...#.", ".##.." };
            font['!'] = new[] { "..#..", "..#..", "..#..", "..#..", "..#..", ".....", "..#.." };
            font['?'] = new[] { ".###.", "#...#", "....#", "...#.", "..#..", ".....", "..#.." };
            font[' '] = new[] { ".....", ".....", ".....", ".....", ".....", ".....", "....." };
            return font;
        }

        /// <summary>
        /// Billboards the spawned word toward Camera.main each LateUpdate and runs its
        /// life: pop from 0.85x to 1.25x of the base scale over 0.06 s, shrink from
        /// 1.25x to zero over the next 0.30 s, then destroy (total 0.36 s). A hard
        /// safety-net destroy at 3 s remains in case the animation path is ever skipped.
        /// Decrements the live-word counter in OnDestroy so it cannot leak.
        /// </summary>
        private sealed class VoxelBillboard : MonoBehaviour
        {
            private Camera m_camera;
            private float m_age;
            private Vector3 m_baseScale; // scale requested at spawn (height / 7 cells)

            private void Awake()
            {
                // Spawn sets localScale before adding this component, so the
                // requested size is captured here; the animation multiplies it.
                m_baseScale = transform.localScale;
            }

            private void OnDestroy()
            {
                // Runs on every destruction path (timer, scene unload, early
                // destroy), so the cap counter can never leak.
                s_liveWords--;
            }

            private void LateUpdate()
            {
                m_age += Time.deltaTime;

                // Hard safety net: never survive 3 s no matter what.
                if (m_age >= LifetimeSeconds)
                {
                    Destroy(gameObject);
                    return;
                }

                float factor;
                if (m_age < PopSeconds)
                {
                    // Pop in: 0.85x -> 1.25x of the requested height.
                    factor = Mathf.Lerp(PopStartScale, PopEndScale, m_age / PopSeconds);
                }
                else if (m_age < PopSeconds + ShrinkSeconds)
                {
                    // Shrink out: 1.25x -> 0x over 0.30 s.
                    factor = Mathf.Lerp(PopEndScale, 0f, (m_age - PopSeconds) / ShrinkSeconds);
                }
                else
                {
                    // Life over (0.36 s): destroy now.
                    Destroy(gameObject);
                    return;
                }

                transform.localScale = m_baseScale * factor;

                if (m_camera == null)
                    m_camera = Camera.main;
                if (m_camera != null)
                    transform.rotation = m_camera.transform.rotation;
            }
        }
    }
}