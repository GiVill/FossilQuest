using System;
using System.Collections.Generic;
using UnityEngine;

namespace FossilAR.Locomotion
{
    // Estrae dalla mesh Touch Plus i triangoli che seguono l'osso del pulsante.
    internal static class ControllerButtonMesh
    {
        private const float NormalOffsetMeters = .0022f;
        private const float ControllerSizeMeters = .14f;
        private const float MinBoneWeight = .45f;

        internal static Mesh Create(Mesh source, Transform[] bones, string boneName, string meshName)
        {
            if (!source || !source.isReadable || bones == null || bones.Length == 0)
                return null;

            int boneIndex = Array.FindIndex(bones, bone => bone && bone.name == boneName);
            if (boneIndex < 0)
                return null;

            var sourceVertices = source.vertices;
            var sourceNormals = source.normals;
            var sourceWeights = source.boneWeights;
            if (sourceVertices == null || sourceWeights == null || sourceWeights.Length != sourceVertices.Length)
                return null;

            var belongsToButton = new bool[sourceVertices.Length];
            for (int i = 0; i < sourceWeights.Length; i++)
                belongsToButton[i] = GetBoneWeight(sourceWeights[i], boneIndex) >= MinBoneWeight;

            // Adatta il piccolo distacco della mesh luminosa alle unità di importazione del controller.
            float size = source.bounds.size.magnitude;
            float scale = size > .01f ? Mathf.Clamp(size / ControllerSizeMeters, .5f, 200f) : 1f;
            float offset = NormalOffsetMeters * scale;
            bool hasNormals = sourceNormals != null && sourceNormals.Length == sourceVertices.Length;

            var indices = new Dictionary<int, int>(256);
            var vertices = new List<Vector3>(256);
            var normals = new List<Vector3>(256);
            var weights = new List<BoneWeight>(256);
            var triangles = new List<int>(512);

            int CopyVertex(int index)
            {
                if (indices.TryGetValue(index, out int existing))
                    return existing;

                int result = vertices.Count;
                var normal = hasNormals && sourceNormals[index].sqrMagnitude > .0001f
                    ? sourceNormals[index].normalized
                    : Vector3.up;
                vertices.Add(sourceVertices[index] + normal * offset);
                normals.Add(normal);
                weights.Add(sourceWeights[index]);
                indices.Add(index, result);
                return result;
            }

            // Conserva una faccia se almeno due dei suoi vertici appartengono al pulsante.
            for (int part = 0; part < source.subMeshCount; part++)
            {
                var sourceTriangles = source.GetTriangles(part);
                for (int i = 0; i + 2 < sourceTriangles.Length; i += 3)
                {
                    int a = sourceTriangles[i];
                    int b = sourceTriangles[i + 1];
                    int c = sourceTriangles[i + 2];
                    int matches = (belongsToButton[a] ? 1 : 0) +
                                  (belongsToButton[b] ? 1 : 0) +
                                  (belongsToButton[c] ? 1 : 0);
                    if (matches < 2)
                        continue;

                    triangles.Add(CopyVertex(a));
                    triangles.Add(CopyVertex(b));
                    triangles.Add(CopyVertex(c));
                }
            }

            if (triangles.Count == 0)
                return null;

            var mesh = new Mesh { name = meshName, hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.boneWeights = weights.ToArray();
            mesh.bindposes = source.bindposes;
            mesh.RecalculateBounds();
            return mesh;
        }

        // Somma le influenze dell'osso su un vertice della mesh originale.
        private static float GetBoneWeight(BoneWeight weight, int boneIndex)
        {
            float total = 0f;
            if (weight.boneIndex0 == boneIndex) total += weight.weight0;
            if (weight.boneIndex1 == boneIndex) total += weight.weight1;
            if (weight.boneIndex2 == boneIndex) total += weight.weight2;
            if (weight.boneIndex3 == boneIndex) total += weight.weight3;
            return total;
        }
    }
}
