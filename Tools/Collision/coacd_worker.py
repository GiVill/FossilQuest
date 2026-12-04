"""Offline CoACD worker. Input/output use Unity's unchanged metric coordinate frame."""
from __future__ import annotations
import argparse
import hashlib
import importlib.metadata
import json
import os
from pathlib import Path
import struct
import threading
import time

# Keep the desktop responsive while the native library is working.
os.environ.setdefault("OMP_NUM_THREADS", "2")
os.environ.setdefault("OPENBLAS_NUM_THREADS", "2")
os.environ.setdefault("MKL_NUM_THREADS", "2")
import numpy as np
import coacd

SCHEMA = "fossilar.convex.v1"
DENSE_MAGIC = b"FQCOACD1"
DENSE_HEADER = struct.Struct("<8sIIIf")
MAX_SOURCE_ELEMENTS = 3_000_000
WORKING_TRIANGLES = (15_000, 30_000, 60_000)

def stage(name):
    print("FOSSIL_COACD_STAGE " + name, flush=True)

def vectors(values):
    return np.asarray([[p["x"], p["y"], p["z"]] for p in values], dtype=np.float64)

def packed(values):
    return [{"x": float(p[0]), "y": float(p[1]), "z": float(p[2])} for p in values]

def read_request(raw):
    if not raw.startswith(DENSE_MAGIC):
        return json.loads(raw.decode("utf-8-sig"))
    if len(raw) < DENSE_HEADER.size:
        raise ValueError("Input binario incompleto.")
    _, settings_size, vertex_count, index_count, root_scale = DENSE_HEADER.unpack_from(raw)
    if (not 0 < settings_size <= 4096 or not 0 < vertex_count <= MAX_SOURCE_ELEMENTS
            or not 0 < index_count <= 3 * MAX_SOURCE_ELEMENTS or index_count % 3
            or not np.isfinite(root_scale) or root_scale <= 0):
        raise ValueError("Intestazione della mesh non valida.")
    vertices_at = DENSE_HEADER.size + settings_size
    indices_at = vertices_at + 12 * vertex_count
    if len(raw) != indices_at + 4 * index_count:
        raise ValueError("Dimensione della mesh binaria non valida.")
    return {
        "schema": SCHEMA,
        "settings": json.loads(raw[DENSE_HEADER.size:vertices_at]),
        "vertices": np.frombuffer(raw, dtype="<f4", count=3 * vertex_count, offset=vertices_at).reshape(-1, 3),
        "indices": np.frombuffer(raw, dtype="<i4", count=index_count, offset=indices_at),
    }

def clean_mesh(vertices, indices):
    if vertices.ndim != 2 or vertices.shape[1] != 3 or not np.isfinite(vertices).all():
        raise ValueError("Coordinate della mesh non valide.")
    faces = np.asarray(indices, dtype=np.int32).reshape(-1, 3)
    if not len(vertices) or not len(faces) or faces.min() < 0 or faces.max() >= len(vertices):
        raise ValueError("Indici della mesh non validi.")
    # Weld FBX UV/normal seams on the working copy, at sub-micron precision.
    vertices, remap = np.unique(np.round(vertices, 7), axis=0, return_inverse=True)
    faces = remap[faces].astype(np.int32)
    a, b, c = (vertices[faces[:, i]] for i in range(3))
    valid = np.linalg.norm(np.cross(b-a, c-a), axis=1) > 1e-12
    faces = faces[valid]
    if len(faces) < 4 or np.max(np.ptp(vertices, axis=0)) < 1e-5:
        raise ValueError("Geometria insufficiente per una collisione tridimensionale.")
    # Global winding correction only; CoACD handles remaining non-manifold input.
    a, b, c = (vertices[faces[:, i]] for i in range(3))
    if np.einsum("ij,ij->i", a, np.cross(b, c)).sum() < 0:
        faces = faces[:, [0, 2, 1]].copy()
    return vertices, faces

def simplify_mesh(vertices, faces, target):
    if len(faces) <= target:
        return vertices, faces
    try:
        import fast_simplification
    except ImportError as error:
        raise ValueError("Per semplificare il modello aggiorna il Python del tool con Tools/Collision/Setup-CoACD.ps1.") from error
    points, triangles = fast_simplification.simplify(vertices, faces, target_count=target)
    if len(triangles) > 200_000:
        raise ValueError("La copia semplificata supera ancora 200.000 triangoli. Usa una mesh di partenza più leggera.")
    return clean_mesh(points, triangles.ravel())

def sample_source(vertices, faces):
    vertex_subset = vertices if len(vertices) <= 6000 else vertices[np.linspace(0, len(vertices)-1, 6000).astype(int)]
    return np.vstack((vertex_subset, sample_surface(vertices, faces, 1500)))

def sample_surface(vertices, faces, count, seed=0):
    rng = np.random.default_rng(seed)
    a, b, c = (vertices[faces[:, i]] for i in range(3))
    area = np.linalg.norm(np.cross(b-a, c-a), axis=1)
    choice = rng.choice(len(faces), size=count, p=area / area.sum())
    u = np.sqrt(rng.random(count))[:, None]
    v = rng.random(count)[:, None]
    return (1-u)*a[choice] + u*(1-v)*b[choice] + u*v*c[choice]

def estimate_coverage(points, parts):
    # A positive maximum half-space distance is a lower bound on distance to a
    # convex solid. This is a sample-based diagnostic, not a Hausdorff guarantee.
    minimum = np.full(len(points), np.inf)
    for vertices, faces in parts:
        a, b, c = (vertices[faces[:, i]] for i in range(3))
        normals = np.cross(b-a, c-a)
        lengths = np.linalg.norm(normals, axis=1)
        valid = lengths > 1e-12
        normals, a = normals[valid] / lengths[valid, None], a[valid]
        flip = np.einsum("ij,ij->i", normals, a-vertices.mean(axis=0)) < 0
        normals[flip] *= -1
        distances = np.einsum("ij,ij->i", normals, a)
        for start in range(0, len(points), 512):
            d = np.max(points[start:start+512] @ normals.T - distances, axis=1)
            minimum[start:start+512] = np.minimum(minimum[start:start+512], d)
    return float(np.mean(minimum <= .003)*100), float(max(0, minimum.max()))

def estimate_outside(points, vertices, faces):
    """Exact nearest triangle, then estimated side from its face normal."""
    a, b, c = (vertices[faces[:, i]] for i in range(3))
    ab, ac = b-a, c-a
    normals = np.cross(ab, ac)
    n2 = np.einsum("ij,ij->i", normals, normals)
    uu = np.einsum("ij,ij->i", ab, ab)
    vv = np.einsum("ij,ij->i", ac, ac)
    uv = np.einsum("ij,ij->i", ab, ac)
    determinant = np.maximum(uu*vv-uv*uv, 1e-30)
    worst = 0.0
    for start in range(0, len(points), 8):
        p = points[start:start+8, None, :]
        delta = p-a
        height = np.einsum("pfi,fi->pf", delta, normals)
        projected = delta - (height / n2)[..., None]*normals
        pu = np.einsum("pfi,fi->pf", projected, ab)
        pv = np.einsum("pfi,fi->pf", projected, ac)
        s = (pu*vv-pv*uv)/determinant
        t = (pv*uu-pu*uv)/determinant
        inside = (s >= 0) & (t >= 0) & (s+t <= 1)
        best_distance = np.where(inside, height*height/n2, np.inf)
        closest = a+projected
        for origin, edge in ((a, ab), (b, c-b), (c, a-c)):
            edge2 = np.maximum(np.einsum("ij,ij->i", edge, edge), 1e-30)
            fraction = np.clip(np.einsum("pfi,fi->pf", p-origin, edge)/edge2, 0, 1)
            candidate = origin+fraction[..., None]*edge
            d2 = np.sum((p-candidate)**2, axis=2)
            replace = d2 < best_distance
            closest = np.where(replace[..., None], candidate, closest)
            best_distance = np.minimum(best_distance, d2)
        index = np.argmin(best_distance, axis=1)
        rows = np.arange(len(index))
        difference = points[start:start+8] - closest[rows, index]
        outside = np.einsum("ij,ij->i", difference, normals[index]) >= -1e-10
        values = np.sqrt(best_distance[rows, index])
        worst = max(worst, float(np.max(np.where(outside, values, 0))))
    return worst

def decompose(request):
    if request.get("schema") != SCHEMA:
        raise ValueError("Formato di input non riconosciuto.")
    settings = request["settings"]
    count = int(settings["maxHulls"])
    detail = float(settings["detailMeters"])
    max_vertices = int(settings["maxVertices"])
    quality = int(settings.get("quality", 1))
    if not 1 <= count <= 64 or not .001 <= detail <= .3 or not 8 <= max_vertices <= 96 or quality not in (0, 1, 2):
        raise ValueError("Parametri di decomposizione non validi.")
    stage("Pulizia copia della mesh")
    vertices = request["vertices"]
    vertices = vertices.astype(np.float64) if isinstance(vertices, np.ndarray) else vectors(vertices)
    indices = request["indices"]
    source_vertices, source_triangles = len(vertices), len(indices) // 3
    if max(source_vertices, source_triangles) > MAX_SOURCE_ELEMENTS:
        raise ValueError("Il modello supera il limite di 3 milioni di vertici o triangoli.")
    vertices, faces = clean_mesh(vertices, indices)
    dense = source_triangles > 200_000 or source_vertices > 500_000
    if dense:
        used, remap = np.unique(faces, return_inverse=True)
        vertices = vertices[used]
        faces = remap.reshape(-1, 3).astype(np.int32)
    source_samples = sample_source(vertices, faces)
    if dense:
        stage("Semplificazione della copia della mesh")
        vertices, faces = simplify_mesh(vertices, faces, WORKING_TRIANGLES[quality])
    stage("Decomposizione convessa CoACD")
    coacd.set_log_level("info" if os.environ.get("FOSSIL_COACD_TRACE") == "1" else "warn")
    parts = coacd.run_coacd(coacd.Mesh(vertices, faces), threshold=detail, real_metric=True,
        max_convex_hull=count, preprocess_mode="auto", preprocess_resolution=(50, 80, 120)[quality],
        resolution=(800, 2000, 4000)[quality], mcts_nodes=(8, 16, 24)[quality],
        mcts_iterations=(20, 80, 150)[quality], mcts_max_depth=(2, 3, 3)[quality],
        pca=False, merge=True, decimate=True, max_ch_vertex=max_vertices, extrude=False, seed=0)
    if not parts or len(parts) > count:
        raise ValueError("CoACD non ha rispettato il budget dei volumi. Aumenta il limite o modifica il dettaglio.")
    result = []
    checked = []
    for points, triangles in parts:
        points = np.asarray(points, dtype=np.float64)
        triangles = np.asarray(triangles, dtype=np.int32)
        if not np.isfinite(points).all() or len(points) < 4 or len(points) > max_vertices or len(triangles) > 255:
            raise ValueError("Volume non compatibile con i limiti dei Mesh Collider convessi Unity.")
        points, triangles = clean_mesh(points, triangles.ravel())
        if np.linalg.matrix_rank(points-points.mean(axis=0), tol=1e-8) < 3:
            raise ValueError("Un volume risulta piatto: aumenta la risoluzione di preparazione o il dettaglio.")
        checked.append((points, triangles))
        result.append({"vertices": packed(points), "indices": triangles.ravel().tolist()})
    stage("Verifica geometria generata")
    coverage, missed = estimate_coverage(source_samples, checked)
    hull_samples = np.vstack([sample_surface(p, f, max(24, 768//len(checked)), i+1) for i, (p, f) in enumerate(checked)])
    excess = estimate_outside(hull_samples, vertices, faces)
    return {"schema": SCHEMA, "status": "ok", "backendVersion": importlib.metadata.version("coacd"),
        "parts": result, "sourceVertices": source_vertices, "sourceTriangles": source_triangles,
        "workingTriangles": len(faces),
        "totalVertices": sum(len(p) for p, _ in checked), "totalTriangles": sum(len(f) for _, f in checked),
        "coveragePercent": coverage, "estimatedMissMeters": missed, "estimatedExcessMeters": excess,
        "settings": settings}

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--input", required=True)
    parser.add_argument("--output", required=True)
    args = parser.parse_args()
    start = time.monotonic()
    # ctypes releases the GIL during the native operation, so the watchdog also
    # bounds a stuck native computation. Unity can cancel sooner by killing it.
    finished = threading.Event()
    def deadline():
        if not finished.wait(900):
            os._exit(124)
    threading.Thread(target=deadline, daemon=True).start()
    try:
        input_path = Path(args.input)
        if input_path.stat().st_size > 96*1024*1024:
            raise ValueError("Input troppo grande.")
        raw = input_path.read_bytes()
        request = read_request(raw)
        response = decompose(request)
        response["inputHash"] = hashlib.sha256(raw).hexdigest()
        response["elapsedSeconds"] = time.monotonic()-start
        status = 0
    except Exception as error:
        response = {"schema": SCHEMA, "status": "error", "error": str(error), "elapsedSeconds": time.monotonic()-start}
        status = 1
    output = Path(args.output)
    temporary = output.with_suffix(".writing")
    temporary.write_text(json.dumps(response, allow_nan=False, separators=(",", ":")), encoding="utf-8")
    temporary.replace(output)
    finished.set()
    stage("Completato" if status == 0 else "Errore")
    return status

if __name__ == "__main__":
    raise SystemExit(main())
