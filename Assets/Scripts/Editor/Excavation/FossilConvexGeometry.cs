using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FossilAR.Editor
{
    [Serializable] public sealed class FossilConvexSettings
    {
        public int maxHulls=16, maxVertices=64, quality=1;
        public float detailMeters=.03f;
    }
    [Serializable] public sealed class FossilConvexRequest
    {
        public string schema="fossilar.convex.v1";
        public float rootScale;
        public Vector3[] vertices;
        public int[] indices;
        public FossilConvexSettings settings;

        public bool UsesDenseInput => vertices.Length > 500_000 || indices.Length / 3 > 200_000;
    }
    [Serializable] public sealed class FossilConvexPart { public Vector3[] vertices; public int[] indices; }
    [Serializable] public sealed class FossilConvexResult
    {
        public string schema, status, error, inputHash, backendVersion;
        public FossilConvexPart[] parts;
        public FossilConvexSettings settings;
        public int sourceVertices, sourceTriangles, workingTriangles, totalVertices, totalTriangles;
        public float coveragePercent, estimatedMissMeters, estimatedExcessMeters, elapsedSeconds;
    }

    public static class FossilConvexGeometry
    {
        // Keep the capture bounded even when the worker will simplify it.
        const int MaxSourceElements = 3_000_000;

        public static void ValidateTarget(GameObject root)
        {
            if(root==null || EditorUtility.IsPersistent(root) || !root.scene.IsValid() || Application.isPlaying)
                throw new InvalidOperationException("Seleziona il contenitore nella Hierarchy, fuori da Play Mode, oppure apri il prefab in Prefab Mode.");
            if(root.GetComponentsInChildren<Rigidbody>(true).Any(b=>b.gameObject!=root) ||
                root.GetComponentsInChildren<XRGrabInteractable>(true).Any(g=>g.gameObject!=root))
                throw new InvalidOperationException("Seleziona un solo reperto: non deve contenere Rigidbody o Grab separati nei figli.");
            var matrix=root.transform.localToWorldMatrix;
            Vector3 x=matrix.GetColumn(0), y=matrix.GetColumn(1), z=matrix.GetColumn(2);
            float scale=x.magnitude;
            if(scale<1e-6f || (x/scale-root.transform.right).sqrMagnitude>1e-6f ||
                (y/scale-root.transform.up).sqrMagnitude>1e-6f || (z/scale-root.transform.forward).sqrMagnitude>1e-6f)
                throw new InvalidOperationException("Il contenitore e i parent devono avere scala positiva uniforme. Ridimensiona il modello figlio.");
        }

        public static FossilConvexRequest Read(GameObject root,FossilConvexSettings settings)
        {
            ValidateTarget(root);
            var vertices=new List<Vector3>(); var indices=new List<int>();
            var metric=Matrix4x4.Rotate(Quaternion.Inverse(root.transform.rotation))*Matrix4x4.Translate(-root.transform.position);
            foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var renderer=filter.GetComponent<Renderer>();
                if(filter.sharedMesh!=null && renderer!=null && renderer.enabled && Visible(filter.transform,root.transform))
                    Append(filter.sharedMesh,metric*filter.transform.localToWorldMatrix,vertices,indices);
            }
            foreach(var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if(skin.sharedMesh==null || !skin.enabled || !Visible(skin.transform,root.transform)) continue;
                var mesh=new Mesh();
                try { skin.BakeMesh(mesh); Append(mesh,metric*skin.transform.localToWorldMatrix,vertices,indices); }
                finally { UnityEngine.Object.DestroyImmediate(mesh); }
            }
            if(indices.Count<12) throw new InvalidOperationException("Non trovo una mesh valida nel reperto.");
            return new FossilConvexRequest {rootScale=root.transform.localToWorldMatrix.GetColumn(0).magnitude,
                vertices=vertices.ToArray(),indices=indices.ToArray(),settings=settings};
        }

        static void Append(Mesh mesh,Matrix4x4 matrix,List<Vector3> vertices,List<int> indices)
        {
            using(var array=MeshUtility.AcquireReadOnlyMeshData(mesh))
            {
                var data=array[0]; int offset=vertices.Count;
                if(data.vertexCount > MaxSourceElements - offset)
                    throw new InvalidOperationException("Il modello supera il limite di 3 milioni di vertici per la generazione dei collider.");
                using(var points=new NativeArray<Vector3>(data.vertexCount,Allocator.Temp))
                {
                    data.GetVertices(points);
                    foreach(var point in points)
                    {
                        var p=matrix.MultiplyPoint3x4(point);
                        if(!Finite(p)) throw new InvalidOperationException("Coordinate mesh non valide.");
                        vertices.Add(p);
                    }
                }
                bool mirrored=matrix.determinant<0;
                for(int sub=0;sub<data.subMeshCount;sub++)
                {
                    var descriptor=data.GetSubMesh(sub);
                    if(descriptor.topology!=MeshTopology.Triangles) continue;
                    if(descriptor.indexCount > MaxSourceElements * 3 - indices.Count)
                        throw new InvalidOperationException("Il modello supera il limite di 3 milioni di triangoli per la generazione dei collider.");
                    using(var faces=new NativeArray<int>(descriptor.indexCount,Allocator.Temp))
                    {
                        data.GetIndices(faces,sub,true);
                        for(int i=0;i+2<faces.Length;i+=3)
                        {
                            indices.Add(offset+faces[i]); indices.Add(offset+faces[i+(mirrored?2:1)]);
                            indices.Add(offset+faces[i+(mirrored?1:2)]);
                        }
                    }
                }
            }
        }
        static bool Visible(Transform node,Transform root)
        {
            for(var p=node;p!=root && p!=null;p=p.parent) if(!p.gameObject.activeSelf) return false;
            return true;
        }
        public static int Stamp(GameObject root)
        {
            if(root==null) return 0;
            unchecked
            {
                int stamp=root.transform.localToWorldMatrix.GetHashCode();
                foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    var renderer=filter.GetComponent<Renderer>();
                    stamp=stamp*31+filter.transform.localToWorldMatrix.GetHashCode();
                    stamp=stamp*31+(filter.sharedMesh==null?0:filter.sharedMesh.GetInstanceID());
                    stamp=stamp*31+(filter.sharedMesh==null?0:EditorUtility.GetDirtyCount(filter.sharedMesh));
                    stamp=stamp*31+(Visible(filter.transform,root.transform) && renderer!=null && renderer.enabled?1:0);
                }
                foreach(var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    stamp=stamp*31+skin.transform.localToWorldMatrix.GetHashCode();
                    stamp=stamp*31+(skin.sharedMesh==null?0:skin.sharedMesh.GetInstanceID());
                    stamp=stamp*31+(Visible(skin.transform,root.transform) && skin.enabled?1:0);
                    stamp=stamp*31+(skin.sharedMesh==null?0:EditorUtility.GetDirtyCount(skin.sharedMesh));
                    foreach(var bone in skin.bones) if(bone!=null) stamp=stamp*31+bone.localToWorldMatrix.GetHashCode();
                    for(int i=0;i<(skin.sharedMesh==null?0:skin.sharedMesh.blendShapeCount);i++) stamp=stamp*31+skin.GetBlendShapeWeight(i).GetHashCode();
                }
                return stamp;
            }
        }
        public static bool Finite(Vector3 p)=>!(float.IsNaN(p.x)||float.IsNaN(p.y)||float.IsNaN(p.z)||
            float.IsInfinity(p.x)||float.IsInfinity(p.y)||float.IsInfinity(p.z));
    }
}
