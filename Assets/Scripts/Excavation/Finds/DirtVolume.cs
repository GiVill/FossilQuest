using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Volume di terra scavabile in 3 passaggi:
    /// 1) Voxelizzazione scanline (FillFromMesh): converte la mesh chiusa in una griglia di densità (>0 terra, <0 aria).
    /// 2) Scavo sferico SDF (Carve): sottrae una sfera attorno alla punta del pennello aggiornando la frazione rimossa.
    /// 3) Meshing Surface Nets (UpdateMesh): ricostruisce i triangoli sul confine aria-terra per una cavità liscia.
    /// </summary>
    internal sealed class DirtVolume
    {
        // Indici dei 12 spigoli di una cella cubica (usati da Surface Nets per trovare i punti di confine).
        private static readonly int[] EdgeStart = { 0, 2, 4, 6, 0, 1, 4, 5, 0, 1, 2, 3 };
        private static readonly int[] EdgeEnd = { 1, 3, 5, 7, 2, 3, 6, 7, 4, 5, 6, 7 };

        private readonly Vector3 origin;        // Vertice minimo locale della griglia voxel (con margine).
        private readonly Vector3Int size;       // Dimensioni della griglia in numero di nodi (X, Y, Z).
        private readonly float cellSize;        // Passo in metri locali tra due nodi consecutivi.
        private readonly float[] initialDensity;// Densità iniziale (per non scavare dove era già aria).
        private readonly float[] density;       // Campo scalare corrente (> 0 terra, <= 0 aria).
        private readonly int[] cellVertex;      // Indice del vertice Surface Nets generato per ciascuna cella.
        private readonly int[] cornerOffsets;   // Offset lineari degli 8 vertici di una cella nell'array 1D.
        private readonly List<Vector3> vertices = new();
        private readonly List<int> triangles = new();
        private readonly List<Color32> colors = new();
        private readonly int initialSoil;       // Numero iniziale di nodi pieni di terra.
        private int remainingSoil;              // Nodi ancora pieni (usati per calcolare RemovedFraction).

        private int Slice => size.x * size.y;
        internal bool HasSoil => initialSoil > 0;
        internal float RemovedFraction => 1f - (float)remainingSoil / initialSoil;

        internal DirtVolume(Mesh source, int resolution)
        {
            var bounds = source.bounds;
            float longestSide = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
            cellSize = Mathf.Max(longestSide / resolution, .001f);
            origin = bounds.min - Vector3.one * (cellSize * 1.5f);
            size = new Vector3Int(
                Mathf.CeilToInt(bounds.size.x / cellSize) + 4,
                Mathf.CeilToInt(bounds.size.y / cellSize) + 4,
                Mathf.CeilToInt(bounds.size.z / cellSize) + 4);

            density = new float[size.x * size.y * size.z];
            cellVertex = new int[density.Length];
            cornerOffsets = new[] { 0, 1, size.x, size.x + 1, Slice, Slice + 1, Slice + size.x, Slice + size.x + 1 };
            initialSoil = FillFromMesh(source.vertices, source.triangles);
            remainingSoil = initialSoil;
            initialDensity = (float[])density.Clone();
        }

        // Conta le intersezioni con la mesh chiusa lungo le righe della griglia.
        // Le coppie di intersezioni delimitano gli intervalli pieni di terra.
        private int FillFromMesh(Vector3[] points, int[] indices)
        {
            var rows = new List<float>[size.y * size.z];
            for (int i = 0; i < indices.Length; i += 3)
            {
                var a = points[indices[i]];
                var b = points[indices[i + 1]];
                var c = points[indices[i + 2]];
                var lower = (Vector3.Min(a, Vector3.Min(b, c)) - origin) / cellSize;
                var upper = (Vector3.Max(a, Vector3.Max(b, c)) - origin) / cellSize;
                for (int z = Mathf.CeilToInt(lower.z); z <= Mathf.FloorToInt(upper.z); z++)
                for (int y = Mathf.CeilToInt(lower.y); y <= Mathf.FloorToInt(upper.y); y++)
                {
                    if (!TryIntersectRow(a, b, c, origin.y + y * cellSize, origin.z + z * cellSize, out float px))
                        continue;

                    int row = y + z * size.y;
                    rows[row] ??= new List<float>();
                    rows[row].Add(px);
                }
            }

            int soil = 0;
            Array.Fill(density, -.5f);
            for (int z = 0; z < size.z; z++)
            for (int y = 0; y < size.y; y++)
            {
                var intersections = rows[y + z * size.y];
                if (intersections == null)
                    continue;

                intersections.Sort();

                int crossing = 0;
                for (int x = 0; x < size.x; x++)
                {
                    float px = origin.x + x * cellSize;
                    while (crossing < intersections.Count && px > intersections[crossing])
                        crossing++;

                    if (crossing % 2 != 0 && crossing < intersections.Count)
                    {
                        density[Index(x, y, z)] = .5f;
                        soil++;
                    }
                }
            }
            return soil;
        }

        // Proietta il triangolo sul piano YZ e interpola il punto in cui la riga lo attraversa.
        private static bool TryIntersectRow(Vector3 a, Vector3 b, Vector3 c, float y, float z, out float x)
        {
            x = 0f;
            Vector3 ab = b - a;
            Vector3 ac = c - a;
            float determinant = ab.y * ac.z - ab.z * ac.y;
            if (Mathf.Abs(determinant) < .00000001f)
                return false;

            float dy = y - a.y;
            float dz = z - a.z;
            float u = (dy * ac.z - dz * ac.y) / determinant;
            float v = (ab.y * dz - ab.z * dy) / determinant;
            if (u < 0f || v < 0f || u + v > 1f)
                return false;

            x = a.x + u * ab.x + v * ac.x;
            return true;
        }

        // Sottrae una sfera attorno alla punta. La scala del reperto tiene costante il raggio in scena.
        // Conserva una distanza dal bordo del taglio per disegnare una cavità più liscia dei singoli voxel.
        internal bool Carve(Vector3 localTip, Vector3 worldScale, float radius)
        {
            var scale = new Vector3(Mathf.Abs(worldScale.x), Mathf.Abs(worldScale.y), Mathf.Abs(worldScale.z));
            float smallestScale = Mathf.Min(scale.x, scale.y, scale.z);
            if (smallestScale < .001f)
                return false;

            float worldCellSize = cellSize * smallestScale;
            float reach = radius + worldCellSize;
            var center = (localTip - origin) / cellSize;
            var extent = new Vector3(reach / scale.x, reach / scale.y, reach / scale.z) / cellSize;
            var first = Vector3Int.Max(Vector3Int.zero, Vector3Int.FloorToInt(center - extent));
            var last = Vector3Int.Min(size - Vector3Int.one, Vector3Int.CeilToInt(center + extent));

            bool changed = false;
            for (int z = first.z; z <= last.z; z++)
            for (int y = first.y; y <= last.y; y++)
            for (int x = first.x; x <= last.x; x++)
            {
                int index = Index(x, y, z);
                // Salta le celle che erano già aria prima di scavare.
                if (initialDensity[index] <= 0f)
                    continue;

                var sample = origin + new Vector3(x, y, z) * cellSize;
                float distance = Vector3.Scale(sample - localTip, scale).magnitude;
                float brushDensity = Mathf.Max(-.5f, (distance - radius) / worldCellSize);
                if (brushDensity >= density[index])
                    continue;

                if (density[index] > 0f && brushDensity <= 0f)
                    remainingSoil--;
                density[index] = brushDensity;
                changed = true;
            }
            return changed;
        }

        // Surface Nets crea un vertice in ogni cella attraversata dal confine aria-terra.
        // Collega i vertici tra loro per mostrare anche le nuove pareti scavate nel blocco.
        internal void UpdateMesh(Mesh mesh)
        {
            vertices.Clear();
            triangles.Clear();
            colors.Clear();
            Array.Fill(cellVertex, -1);
            for (int z = 0; z < size.z - 1; z++)
            for (int y = 0; y < size.y - 1; y++)
            for (int x = 0; x < size.x - 1; x++)
            {
                int index = Index(x, y, z);
                int mask = GetCellMask(index);
                if (mask == 0 || mask == 255)
                    continue;

                cellVertex[index] = vertices.Count;
                var position = new Vector3(x, y, z) + FindSurfacePoint(index, mask);
                vertices.Add(origin + position * cellSize);
                colors.Add(new Color32(255, 255, 255, 255));

                bool inside = (mask & 1) != 0;
                if (y > 0 && z > 0 && inside != ((mask & 2) != 0))
                    AddFace(index, size.x, Slice, inside);
                if (z > 0 && x > 0 && inside != ((mask & 4) != 0))
                    AddFace(index, Slice, 1, inside);
                if (x > 0 && y > 0 && inside != ((mask & 16) != 0))
                    AddFace(index, 1, size.x, inside);
            }

            mesh.Clear();
            mesh.indexFormat = vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
        }

        // Maschera a 8 bit dei vertici della cella (bit = 1 se il vertice è dentro la terra).
        private int GetCellMask(int index)
        {
            int mask = 0;
            for (int corner = 0; corner < 8; corner++)
                if (density[index + cornerOffsets[corner]] > 0f)
                    mask |= 1 << corner;
            return mask;
        }

        // Stima la posizione del bordo sui lati della cella e usa la media come vertice della superficie.
        private Vector3 FindSurfacePoint(int index, int mask)
        {
            var center = Vector3.zero;
            int crossings = 0;
            for (int edge = 0; edge < EdgeStart.Length; edge++)
            {
                int a = EdgeStart[edge];
                int b = EdgeEnd[edge];
                if (((mask >> a) & 1) == ((mask >> b) & 1))
                    continue;

                float first = density[index + cornerOffsets[a]];
                float second = density[index + cornerOffsets[b]];
                center += Vector3.Lerp(CornerPosition(a), CornerPosition(b), first / (first - second));
                crossings++;
            }
            return center / crossings;
        }

        // Collega quattro celle vicine con due triangoli orientati verso l'aria.
        private void AddFace(int index, int firstAxis, int secondAxis, bool outwards)
        {
            int a = cellVertex[index];
            int b = cellVertex[index - firstAxis];
            int c = cellVertex[index - firstAxis - secondAxis];
            int d = cellVertex[index - secondAxis];
            if (b < 0 || c < 0 || d < 0)
                return;

            triangles.Add(a);
            triangles.Add(outwards ? b : d);
            triangles.Add(c);
            triangles.Add(a);
            triangles.Add(c);
            triangles.Add(outwards ? d : b);
        }

        private static Vector3 CornerPosition(int corner) =>
            new Vector3(corner & 1, (corner >> 1) & 1, (corner >> 2) & 1);

        private int Index(int x, int y, int z) => x + y * size.x + z * Slice;
    }
}
