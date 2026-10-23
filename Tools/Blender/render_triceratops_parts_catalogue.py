"""Render the eight final puzzle meshes as a separate, editable presentation.

Run with Blender --background --python this_file -- [--draft].
Does not edit the final modelling source or any Unity export.
"""
import bpy
import sys
import json
import hashlib
import os
from pathlib import Path
import numpy as np
from mathutils import Matrix, Vector

PROJECT = Path(__file__).resolve().parents[2]
SOURCE = PROJECT / "ArtSource/Blender/Triceratops"
ORIGINAL = SOURCE / "Triceratops_Final.blend"
PREVIEWS = SOURCE / "Previews"
PRESENTATION = SOURCE / "Presentation"
PREVIEWS.mkdir(exist_ok=True)
PRESENTATION.mkdir(exist_ok=True)
DRAFT = "--draft" in sys.argv
source_hash = hashlib.sha256(ORIGINAL.read_bytes()).hexdigest()
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.name = "Triceratops_Final_PartsCatalogue"
parts = [
    ("Head", "Cranio", ""), ("Torso", "Torace", ""),
    ("Pelvis", "Bacino", ""), ("Tail", "Coda", ""),
    ("Foreleg_L", "Zampa anteriore", "sinistra"),
    ("Foreleg_R", "Zampa anteriore", "destra"),
    ("Hindleg_L", "Zampa posteriore", "sinistra"),
    ("Hindleg_R", "Zampa posteriore", "destra"),
]
names = ["Piece_" + p[0] for p in parts]
with bpy.data.libraries.load(str(ORIGINAL), link=False) as (available, loaded):
    assert all(n in available.objects for n in names)
    loaded.objects = names
collection = bpy.data.collections.new("FinalPieces_PresentationCopies")
scene.collection.children.link(collection)

def material(name, color, roughness=.8, emission=False):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*color, 1)
    bsdf.inputs["Roughness"].default_value = roughness
    if emission:
        bsdf.inputs["Emission Color"].default_value = (*color, 1)
        bsdf.inputs["Emission Strength"].default_value = 1
    return mat

floor_mat = material("Catalogue_BlueGrey", (.075, .105, .125))
white = material("Catalogue_IvoryText", (.86, .90, .92), emission=True)
muted = material("Catalogue_SecondaryText", (.49, .58, .62), emission=True)
gold = material("Catalogue_BrassText", (.71, .43, .19), emission=True)
line_mat = material("Catalogue_Divider", (.28, .36, .39), emission=True)
font_dir = Path(os.environ.get('WINDIR', 'C:/Windows')) / 'Fonts'
font = bpy.data.fonts.load(str(font_dir / 'segoeui.ttf')) if (font_dir / 'segoeui.ttf').is_file() else bpy.data.fonts.get('Bfont')
font_bold = bpy.data.fonts.load(str(font_dir / 'segoeuib.ttf')) if (font_dir / 'segoeuib.ttf').is_file() else font

def text(name, value, x, y, size, mat, align="CENTER", bold=False):
    data = bpy.data.curves.new(name, "FONT")
    data.body = value
    data.font = font_bold if bold else font
    data.size = size
    data.align_x = align
    data.align_y = "CENTER"
    obj = bpy.data.objects.new(name, data)
    scene.collection.objects.link(obj)
    obj.location = (x, y, .015)
    data.materials.append(mat)
    return obj

def line(name, x, y, width):
    bpy.ops.mesh.primitive_cube_add(size=1, location=(x, y, .007))
    obj = bpy.context.object
    obj.name = name
    obj.scale = (width, .012, .009)
    obj.data.materials.append(line_mat)

text("Title", "TRICERATOPS", -6.85, 4.55, .47, white, "LEFT", True)
text("Subtitle", "Gli otto moduli dello scheletro", -6.85, 4.02, .25, muted, "LEFT")
text("Edition", "PUZZLE  /  VERSIONE DEFINITIVA", 6.85, 4.46, .16, gold, "RIGHT")
line("HeaderRule", 0, 3.56, 13.7)
line("FooterRule", 0, -4.59, 13.7)
text("Footer", "Pezzi finali, presentati in viste di dettaglio", -6.85, -4.86, .15, muted, "LEFT")
text("ScaleNote", "Scala di presentazione variabile", 6.85, -4.86, .15, muted, "RIGHT")

report = {"source":str(ORIGINAL), "source_sha256":source_hash,
          "geometry_changed":False, "presentation_revision":2,
          "presentation_scale":"individual; not a shared anatomical scale", "parts":[]}
for i, (part_id, label, side) in enumerate(parts):
    obj = next(o for o in loaded.objects if o.name == "Piece_"+part_id)
    collection.objects.link(obj)
    obj.parent = None
    obj.animation_data_clear()
    obj.hide_viewport = obj.hide_render = False
    obj.hide_set(False)
    coords = np.array([tuple(v.co) for v in obj.data.vertices])
    geometry_hash = hashlib.sha256(coords.astype(np.float32).tobytes()).hexdigest()
    center = coords.mean(axis=0)
    eigenvalues, vectors = np.linalg.eigh(np.cov((coords-center).T))
    major = vectors[:, -1]
    minor = vectors[:, -2]
    # Put the long bones vertically and the pelvic span horizontally.
    for axis in (major, minor):
        component = np.argmax(np.abs(axis))
        if axis[component] < 0:
            axis *= -1
    if part_id == "Pelvis":
        # View along the spine to show both sides of the pelvic ring.
        screen_x, screen_y = minor, -np.cross(major, minor)
    else:
        screen_x, screen_y = minor, major
    screen_z = np.cross(screen_x, screen_y)
    # Prefer the surface facing the original model's upper side.
    if screen_z[2] < 0:
        screen_x *= -1
        screen_z *= -1
    rotation = np.stack([screen_x, screen_y, screen_z])
    # Place the skull's wider frill above its tapering face.
    projected = (coords-center) @ rotation.T
    if part_id in ("Head", "Foreleg_L", "Foreleg_R", "Hindleg_L", "Hindleg_R"):
        ylow, yhigh = np.quantile(projected[:,1], [.22, .78])
        low_width = np.ptp(projected[projected[:,1] < ylow, 0])
        high_width = np.ptp(projected[projected[:,1] > yhigh, 0])
        want_wide_top = part_id == "Head"
        if (high_width > low_width) != want_wide_top:
            rotation[:2] *= -1
            projected = (coords-center) @ rotation.T
    if part_id == "Tail":
        angle = np.radians(0)
        spin = np.array([[np.cos(angle),-np.sin(angle),0],[np.sin(angle),np.cos(angle),0],[0,0,1]])
        rotation = spin @ rotation
        projected = (coords-center) @ rotation.T
    if part_id == "Head":
        # Anatomical profile: frill to the left, muzzle towards the right.
        profile_turn = np.array([[0,-1,0],[0,0,1],[-1,0,0]])
        rotation = profile_turn @ rotation
        projected = (coords-center) @ rotation.T
    if part_id == "Torso":
        angle = np.radians(65)
        tilt = np.array([[np.cos(angle),0,np.sin(angle)],[0,1,0],[-np.sin(angle),0,np.cos(angle)]])
        rotation = tilt @ rotation
        projected = (coords-center) @ rotation.T
    if part_id == "Pelvis":
        # Iliac wings above; the ventral processes point downwards.
        rotation[:2] *= -1
        projected = (coords-center) @ rotation.T
    if part_id.startswith(("Foreleg_", "Hindleg_")):
        # Anatomical feet are at the upper end in the initial PCA view.
        rotation[:2] *= -1
        # See across the bending plane so the limb reads more vertically.
        angle = np.radians(55)
        turn = np.array([[np.cos(angle),0,np.sin(angle)],[0,1,0],[-np.sin(angle),0,np.cos(angle)]])
        rotation = turn @ rotation
        projected = (coords-center) @ rotation.T
    span = np.ptp(projected, axis=0)
    scale = min(2.5/span[0], 2.60/span[1])
    x = [-5.16, -1.72, 1.72, 5.16][i%4]
    y = 1.72 if i < 4 else -2.20
    bbox_center = (projected.min(axis=0)+projected.max(axis=0))/2
    translation = np.array([x, y, .10]) - (rotation @ center + bbox_center) * scale
    translation[2] = .10 - float((coords @ rotation.T)[:,2].min()) * scale
    obj.matrix_world = Matrix.Translation(Vector(translation)) @ Matrix(rotation.tolist()).to_4x4() @ Matrix.Diagonal((scale,scale,scale,1))
    obj.name = "Catalogue_"+part_id
    obj["source_mesh"] = "Piece_"+part_id
    obj["presentation_only"] = True
    label_y = -.14 if i < 4 else -4.00
    text("Number_"+part_id, f"{i+1:02d}", x-1.32, 3.13 if i<4 else -.79, .22, gold, "LEFT", True)
    text("Label_"+part_id, label, x, label_y, .28 if side else .30, white, bold=True)
    if side:
        text("Side_"+part_id, side, x, label_y-.32, .24, muted)
    obj.data.calc_loop_triangles()
    report["parts"].append({"id":part_id, "source_mesh":"Piece_"+part_id, "vertices":len(coords),
        "triangles":len(obj.data.loop_triangles),"geometry_sha256":geometry_hash,"display_scale":float(scale),
        "display_rotation":[list(row) for row in rotation]})

assert sum(p["triangles"] for p in report["parts"]) == 60021
bpy.ops.mesh.primitive_plane_add(size=200, location=(0,0,0))
floor = bpy.context.object
floor.name = "Catalogue_Background"
floor.data.materials.append(floor_mat)

def area(name, position, target, power, size, color=(1,1,1)):
    data = bpy.data.lights.new(name, "AREA")
    data.energy, data.shape, data.size, data.color = power, "DISK", size, color
    obj = bpy.data.objects.new(name, data)
    scene.collection.objects.link(obj)
    obj.location = position
    obj.rotation_euler = (Vector(target)-obj.location).to_track_quat("-Z", "Y").to_euler()

area("Catalogue_Key", (-6,4,10), (0,0,0), 2400, 7, (1,.91,.80))
area("Catalogue_Fill", (6,-1,8), (0,0,0), 1650, 8, (.81,.90,1))
area("Catalogue_Rim", (1,7,5), (0,0,.5), 1700, 6, (1,.96,.87))
world = bpy.data.worlds.new("Catalogue_World")
world.use_nodes = True
world.node_tree.nodes["Background"].inputs["Color"].default_value = (.30,.36,.40,1)
world.node_tree.nodes["Background"].inputs["Strength"].default_value = .35
scene.world = world
data = bpy.data.cameras.new("Catalogue_Camera")
camera = bpy.data.objects.new("Catalogue_Camera", data)
scene.collection.objects.link(camera)
camera.location = (0,0,25)
camera.rotation_euler = (0,0,0)
data.type = "ORTHO"
data.ortho_scale = 15.3
scene.camera = camera
scene.render.engine = "CYCLES"
scene.cycles.samples = 24 if DRAFT else 96
scene.cycles.use_denoising = True
scene.cycles.adaptive_threshold = .045 if DRAFT else .012
try:
    preferences = bpy.context.preferences.addons["cycles"].preferences
    preferences.compute_device_type = "OPTIX"
    preferences.get_devices()
    gpu = [d for d in preferences.devices if d.type == "OPTIX"]
    if gpu:
        for d in preferences.devices:
            d.use = d.type == "OPTIX"
        scene.cycles.device = "GPU"
except Exception:
    pass
scene.view_settings.view_transform = "AgX"
scene.view_settings.look = "AgX - Medium High Contrast"
scene.render.resolution_x = 1400 if DRAFT else 2800
scene.render.resolution_y = 960 if DRAFT else 1920
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = "PNG"
scene.render.image_settings.color_mode = "RGB"
scene.render.image_settings.color_depth = "8"
scene.render.film_transparent = False
image_path = PREVIEWS / ("Triceratops_Final_PartsCatalogue_Draft.png" if DRAFT else "Triceratops_Final_PartsCatalogue_v2.png")
scene.render.filepath = str(image_path)
scene["source_model"] = str(ORIGINAL)
scene["description"] = "Eight final puzzle parts; display transforms only; presentation scale varies."
if not DRAFT:
    for screen in bpy.data.screens:
        for view in screen.areas:
            if view.type == "VIEW_3D":
                view.spaces.active.region_3d.view_perspective = "CAMERA"
                view.spaces.active.overlay.show_overlays = False
    bpy.ops.object.select_all(action="DESELECT")
    bpy.ops.file.pack_all()
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(PRESENTATION/"Triceratops_Final_PartsCatalogue.blend"), compress=True)
bpy.ops.render.render(write_still=True)
assert source_hash == hashlib.sha256(ORIGINAL.read_bytes()).hexdigest()
report["image"] = str(image_path)
report["renderer"] = "Blender Cycles"
report["render_device"] = scene.cycles.device
report["resolution"] = [scene.render.resolution_x,scene.render.resolution_y]
(PRESENTATION/"parts_catalogue_report.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
print("CATALOGUE_COMPLETE " + str(image_path), flush=True)
