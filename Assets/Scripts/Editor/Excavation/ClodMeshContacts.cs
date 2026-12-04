using System.Collections.Generic;
using Unity.Collections;
using UnityEditor;
using UnityEngine;

namespace FossilAR.Editor
{
    internal sealed class ClodMeshContacts
    {
        // In metres. Treat touching faces as contact despite import rounding.
        private const float ContactTolerance = .0001f;
        private static readonly Vector3 ContainmentRay = new Vector3(.873f, .392f, .291f).normalized;
        private readonly Bounds bounds;
        private readonly Triangle[] triangles;

        public MeshCollider Collider { get; }

        public ClodMeshContacts(MeshCollider collider)
        {
            Collider = collider;
            var surface = new Surface(collider.sharedMesh, collider.transform.localToWorldMatrix);
            bounds = surface.Bounds;
            var faces = new List<Triangle>();
            foreach (var indices in surface.Indices)
                for (int i = 0; i < indices.Length; i += 3)
                {
                    var triangle = new Triangle(surface.Vertices[indices[i]], surface.Vertices[indices[i + 1]],
                        surface.Vertices[indices[i + 2]]);
                    if (triangle.Normal.sqrMagnitude > 1e-22f)
                        faces.Add(triangle);
                }
            triangles = faces.ToArray();
        }

        public static MeshCollider[] Find(MeshFilter[] filters, IReadOnlyList<ClodMeshContacts> clods)
        {
            var surfaces = new List<Surface>();
            foreach (var filter in filters)
            {
                var mesh = filter.sharedMesh;
                var matrix = filter.transform.localToWorldMatrix;
                var meshBounds = TransformBounds(mesh.bounds, matrix);
                for (int i = 0; i < clods.Count; i++)
                {
                    if (!clods[i].bounds.Intersects(meshBounds))
                        continue;
                    surfaces.Add(new Surface(mesh, matrix));
                    break;
                }
            }

            var result = new List<MeshCollider>();
            foreach (var clod in clods)
                if (clod.Touches(surfaces))
                    result.Add(clod.Collider);
            return result.ToArray();
        }

        private bool Touches(List<Surface> surfaces)
        {
            if (triangles.Length == 0 || surfaces.Count == 0)
                return false;

            Bounds findBounds = surfaces[0].Bounds;
            var crossings = new List<float>();
            foreach (var surface in surfaces)
            {
                findBounds.Encapsulate(surface.Bounds);
                if (!bounds.Intersects(surface.Bounds))
                    continue;

                foreach (var indices in surface.Indices)
                    for (int i = 0; i < indices.Length; i += 3)
                    {
                        var triangle = new Triangle(surface.Vertices[indices[i]], surface.Vertices[indices[i + 1]],
                            surface.Vertices[indices[i + 2]]);
                        if (!bounds.Intersects(triangle.Bounds) || triangle.Normal.sqrMagnitude <= 1e-22f)
                            continue;
                        foreach (var face in triangles)
                            if (face.Bounds.Intersects(triangle.Bounds) && Overlap(triangle, face))
                                return true;
                    }

                // A find can be completely embedded, so none of its faces cut the soil's surface.
                foreach (var point in surface.Vertices)
                {
                    if (!bounds.Contains(point))
                        continue;
                    crossings.Clear();
                    foreach (var face in triangles)
                        AddRayCrossing(point, face.A, face.EdgeAB, face.EdgeAC, crossings);
                    if (IsInside(crossings))
                        return true;
                }
            }

            // Check the opposite containment case as well.
            var sample = triangles[0].A;
            if (!findBounds.Contains(sample))
                return false;
            crossings.Clear();
            foreach (var surface in surfaces)
                foreach (var indices in surface.Indices)
                    for (int i = 0; i < indices.Length; i += 3)
                    {
                        var a = surface.Vertices[indices[i]];
                        AddRayCrossing(sample, a, surface.Vertices[indices[i + 1]] - a,
                            surface.Vertices[indices[i + 2]] - a, crossings);
                    }
            return IsInside(crossings);
        }

        private static bool Overlap(Triangle first, Triangle second)
        {
            if (Separated(first.Normal, first, second) || Separated(second.Normal, first, second))
                return false;

            for (int i = 0; i < 3; i++)
            {
                Vector3 edge = first.Edge(i);
                // In-plane axes also handle coplanar triangles.
                if (Separated(Vector3.Cross(edge, first.Normal), first, second) ||
                    Separated(Vector3.Cross(second.Edge(i), second.Normal), first, second))
                    return false;
                for (int j = 0; j < 3; j++)
                    if (Separated(Vector3.Cross(edge, second.Edge(j)), first, second))
                        return false;
            }
            return true;
        }

        private static bool Separated(Vector3 axis, Triangle first, Triangle second)
        {
            float tolerance = ContactTolerance * axis.magnitude;
            float a = Vector3.Dot(first.EdgeAB, axis);
            float b = Vector3.Dot(first.EdgeAC, axis);
            float c = Vector3.Dot(second.A - first.A, axis);
            float d = c + Vector3.Dot(second.EdgeAB, axis);
            float e = c + Vector3.Dot(second.EdgeAC, axis);
            return Mathf.Max(0, Mathf.Max(a, b)) + tolerance < Mathf.Min(c, Mathf.Min(d, e)) ||
                   Mathf.Max(c, Mathf.Max(d, e)) + tolerance < Mathf.Min(0, Mathf.Min(a, b));
        }

        private static void AddRayCrossing(Vector3 point, Vector3 a, Vector3 edge1, Vector3 edge2, List<float> crossings)
        {
            var across = Vector3.Cross(ContainmentRay, edge2);
            float det = Vector3.Dot(edge1, across);
            if (Mathf.Abs(det) < 1e-12f)
                return;
            var offset = point - a;
            float u = Vector3.Dot(offset, across) / det;
            if (u < 0 || u > 1)
                return;
            var cross = Vector3.Cross(offset, edge1);
            float v = Vector3.Dot(ContainmentRay, cross) / det;
            if (v < 0 || u + v > 1)
                return;
            float distance = Vector3.Dot(edge2, cross) / det;
            if (distance > 0)
                crossings.Add(distance);
        }

        private static bool IsInside(List<float> crossings)
        {
            crossings.Sort();
            int count = 0;
            float last = float.NegativeInfinity;
            foreach (float hit in crossings)
            {
                if (hit - last <= 1e-6f)
                    continue;
                last = hit;
                count++;
            }
            return (count & 1) != 0;
        }

        internal static Bounds TransformBounds(Bounds local, Matrix4x4 matrix)
        {
            var axisX = matrix.MultiplyVector(new Vector3(local.extents.x, 0, 0));
            var axisY = matrix.MultiplyVector(new Vector3(0, local.extents.y, 0));
            var axisZ = matrix.MultiplyVector(new Vector3(0, 0, local.extents.z));
            var extents = new Vector3(
                Mathf.Abs(axisX.x) + Mathf.Abs(axisY.x) + Mathf.Abs(axisZ.x),
                Mathf.Abs(axisX.y) + Mathf.Abs(axisY.y) + Mathf.Abs(axisZ.y),
                Mathf.Abs(axisX.z) + Mathf.Abs(axisY.z) + Mathf.Abs(axisZ.z));
            return new Bounds(matrix.MultiplyPoint3x4(local.center), 2 * extents);
        }

        private readonly struct Triangle
        {
            public readonly Vector3 A, EdgeAB, EdgeAC, Normal;
            public readonly Bounds Bounds;

            public Triangle(Vector3 a, Vector3 b, Vector3 c)
            {
                A = a;
                EdgeAB = b - a;
                EdgeAC = c - a;
                Normal = Vector3.Cross(EdgeAB, EdgeAC);
                var bounds = new Bounds(a, Vector3.zero);
                bounds.Encapsulate(b);
                bounds.Encapsulate(c);
                bounds.Expand(2 * ContactTolerance);
                Bounds = bounds;
            }

            public Vector3 Edge(int index) => index == 0 ? EdgeAB : index == 1 ? EdgeAC : EdgeAC - EdgeAB;
        }

        private sealed class Surface
        {
            public readonly Bounds Bounds;
            public readonly Vector3[] Vertices;
            public readonly List<int[]> Indices = new();

            public Surface(Mesh mesh, Matrix4x4 matrix)
            {
                Bounds = TransformBounds(mesh.bounds, matrix);
                Bounds.Expand(2 * ContactTolerance);
                using var meshes = MeshUtility.AcquireReadOnlyMeshData(mesh);
                var data = meshes[0];
                using var points = new NativeArray<Vector3>(data.vertexCount, Allocator.Temp);
                data.GetVertices(points);
                Vertices = new Vector3[points.Length];
                for (int i = 0; i < points.Length; i++)
                    Vertices[i] = matrix.MultiplyPoint3x4(points[i]);

                for (int i = 0; i < data.subMeshCount; i++)
                {
                    var submesh = data.GetSubMesh(i);
                    if (submesh.topology != MeshTopology.Triangles)
                        continue;
                    using var indices = new NativeArray<int>(submesh.indexCount, Allocator.Temp);
                    data.GetIndices(indices, i, true);
                    Indices.Add(indices.ToArray());
                }
            }
        }
    }
}
