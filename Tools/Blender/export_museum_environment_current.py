"""Export the saved, accepted scene; never rebuild the cave or edit its source."""
import hashlib
import importlib.util
import json
import math
import os
import struct
from pathlib import Path

import bpy
from mathutils import Matrix, Vector
from mathutils.kdtree import KDTree

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / 'ArtSource/Blender/MuseumCaveOriginal'
STAGE = ROOT / 'Temp/MuseumEnvironmentExport'
STAGE.mkdir(parents=True, exist_ok=True)
MODULES = [
    ('MODULE_Museum', 'Museum_SingleEntrance.glb', None),
    ('MODULE_OriginalCave', 'Cave_Original_Connected.glb', 'Cave_Original_Whole'),
    ('MODULE_Earth', 'Cave_Earth.glb', None),
    ('MODULE_Window', 'Museum_FixedWindow.glb', 'Museum_OriginalCave_Window'),
    ('MODULE_WindowExterior', 'Window_Exterior_Parallax.glb', 'Museum_OriginalCave_Window'),
    ('MODULE_DistantBackdrop', 'Window_Landscape_Backdrop.glb', None),
    ('COLLISION_Cave', 'Cave_Collision_Guides.glb', 'Cave_Collision_Guides'),
]

bpy.ops.wm.open_mainfile(filepath=str(SOURCE / 'Museum_OriginalCave_Window.blend'))
assert len(bpy.data.collections['MODULE_OriginalCave'].objects) == 6
assert len(bpy.data.collections['COLLISION_Cave'].objects) == 14
assert [o.name for o in bpy.data.collections['MODULE_Window'].objects] == ['Window_FixedGlass']
assert bpy.context.view_layer.layer_collection.children['MODULE_ThresholdRocks'].exclude

# Validate the ACTUAL saved guide transforms, including any hand edits.
spec = importlib.util.spec_from_file_location('skins', ROOT / 'Tools/Blender/fit_cave_collision_skins.py')
skins = importlib.util.module_from_spec(spec)
spec.loader.exec_module(skins)
plans = []
for obj in bpy.data.collections['COLLISION_Cave'].objects:
    if obj.name.endswith(('_Inner', '_Outer')):
        location, rotation, scale = obj.matrix_world.decompose()
        assert all(abs(s-1) < 1e-5 for s in scale), obj.name
        plans.append({'name': obj.name, 'center': location, 'rotation': rotation.to_matrix(), 'size': obj.dimensions.copy()})
collision_checks = skins.test_plans(plans)
assert not collision_checks['misses'] and not collision_checks['blocked'], collision_checks

graph = bpy.context.evaluated_depsgraph_get()
snapshots = {}
for collection, filename, wrapper in MODULES:
    entries = []
    for obj in sorted(bpy.data.collections[collection].objects, key=lambda o: o.name):
        assert obj.type == 'MESH'
        evaluated = obj.evaluated_get(graph)
        mesh = bpy.data.meshes.new_from_object(evaluated, preserve_all_data_layers=True, depsgraph=graph)
        mesh.calc_loop_triangles()
        entries.append((obj.name, mesh, obj.matrix_world.copy(), dict(obj.items())))
    snapshots[filename] = (entries, wrapper)

source_hash = hashlib.sha256((SOURCE / 'Museum_OriginalCave_Window.blend').read_bytes()).hexdigest()
report = {'source_sha256': source_hash, 'collision_checks': collision_checks, 'modules': {}}
for filename, (entries, wrapper_name) in snapshots.items():
    # Dedicated temporary scene, so no hidden module or preview object can leak into export.
    scene = bpy.data.scenes.new('Museum_OriginalCave_Window_EXPORT')
    bpy.context.window.scene = scene
    objects = []
    wrapper = None
    if wrapper_name:
        wrapper = bpy.data.objects.new(wrapper_name + '_EXPORT_ROOT', None)
        scene.collection.objects.link(wrapper)
    expected_points = []
    expected_triangles = 0
    for name, template, world, properties in entries:
        mesh = template.copy()
        obj = bpy.data.objects.new(name + '_EXPORT_COPY', mesh)
        scene.collection.objects.link(obj)
        location, rotation, scale = world.decompose()
        # Single-mesh roots retain identity for existing scene overrides. Glass
        # and the separate stones retain their centered child pivots.
        if wrapper is None:
            mesh.transform(world)
            obj.matrix_world = Matrix.Identity(4)
        else:
            mesh.transform(Matrix.Diagonal(Vector((*scale, 1))))
            obj.location = location
            obj.rotation_mode = 'QUATERNION'
            obj.rotation_quaternion = rotation
            obj.parent = wrapper
        for key, value in properties.items():
            obj[key] = value
        obj['export_original_name'] = name
        obj.hide_render = False
        objects.append(obj)
        mesh.calc_loop_triangles()
        expected_triangles += len(mesh.loop_triangles)
        expected_points.extend(world @ v.co for v in template.vertices)
    bpy.context.view_layer.update()
    bpy.ops.export_scene.gltf(
        filepath=str(STAGE / filename), export_format='GLB',
        use_active_scene=True, export_cameras=False, export_lights=False,
        export_animations=False, export_morph=False, export_extras=True,
    )
    # Objects share Blender's global namespace with the source. Restore exact
    # exported names in GLB JSON without renaming any source datablock.
    path = STAGE / filename
    data = path.read_bytes()
    length = struct.unpack_from('<I', data, 12)[0]
    gltf = json.loads(data[20:20+length])
    gltf['scenes'][0]['name'] = 'Museum_OriginalCave_Window'
    for node in gltf['nodes']:
        original = node.get('extras', {}).pop('export_original_name', None)
        if original:
            node['name'] = original
        elif wrapper_name and node.get('name', '').startswith(wrapper_name + '_EXPORT_ROOT'):
            node['name'] = wrapper_name
    for mesh in gltf.get('meshes', []):
        mesh['name'] = mesh['name'].removesuffix('.001')
    encoded = json.dumps(gltf, separators=(',', ':')).encode('utf-8')
    encoded += b' ' * (-len(encoded) % 4)
    rest = data[20+length:]
    path.write_bytes(struct.pack('<III', 0x46546C67, 2, 20+len(encoded)+len(rest)) + struct.pack('<II', len(encoded), 0x4E4F534A) + encoded + rest)
    bounds = [[min(p[k] for p in expected_points) for k in range(3)], [max(p[k] for p in expected_points) for k in range(3)]]

    imported_scene = bpy.data.scenes.new('Roundtrip')
    bpy.context.window.scene = imported_scene
    bpy.ops.import_scene.gltf(filepath=str(path))
    bpy.context.view_layer.update()
    meshes = [o for o in imported_scene.objects if o.type == 'MESH']
    points = []
    triangles = 0
    for obj in meshes:
        obj.data.calc_loop_triangles()
        triangles += len(obj.data.loop_triangles)
        points.extend(obj.matrix_world @ v.co for v in obj.data.vertices)
    tree = KDTree(len(expected_points))
    for index, p in enumerate(expected_points): tree.insert(p, index)
    tree.balance()
    reverse = KDTree(len(points))
    for index, p in enumerate(points): reverse.insert(p, index)
    reverse.balance()
    error = max(max(tree.find(p)[2] for p in points), max(reverse.find(p)[2] for p in expected_points))
    assert error < .0001 and triangles == expected_triangles, (filename, error, triangles, expected_triangles)
    assert len(meshes) == len(entries)
    assert not gltf.get('animations') and not any('targets' in p for m in gltf['meshes'] for p in m['primitives'])
    if filename == 'Museum_FixedWindow.glb':
        assert triangles == 2 and any(m.get('alphaMode') == 'BLEND' for m in gltf['materials'])
    if filename == 'Window_Landscape_Backdrop.glb':
        assert all('KHR_materials_unlit' in m.get('extensions', {}) for m in gltf['materials'])
    assert all('bufferView' in im for im in gltf.get('images', []))
    report['modules'][filename] = {'objects': [name for name, *_ in entries], 'triangles': triangles,
        'bounds_blender': bounds, 'roundtrip_error_m': error, 'size_bytes': path.stat().st_size,
        'sha256': hashlib.sha256(path.read_bytes()).hexdigest()}
    print('VALIDATED', filename, triangles, 'triangles', error, 'm', flush=True)
    # Each module completes before proceeding; do not save temporary scenes.
    for obj in list(imported_scene.objects) + list(scene.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    bpy.context.window.scene = bpy.data.scenes['Scene'] if 'Scene' in bpy.data.scenes else next(s for s in bpy.data.scenes if s not in (scene, imported_scene))
    bpy.data.scenes.remove(imported_scene)
    bpy.data.scenes.remove(scene)

assert hashlib.sha256((SOURCE / 'Museum_OriginalCave_Window.blend').read_bytes()).hexdigest() == source_hash
# Publish only after every module has passed the geometry checks. Preserve .meta.
destination = ROOT / 'Assets/Models/MuseumEnvironment'
destination.mkdir(parents=True, exist_ok=True)
for _, filename, _ in MODULES:
    os.replace(STAGE / filename, destination / filename)
(STAGE / 'export_report.json').write_text(json.dumps(report, indent=2), encoding='utf-8')
print('EXPORT_COMPLETE', len(report['modules']), flush=True)
