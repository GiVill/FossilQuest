"""Render a side view from the final source without saving over it."""
import bpy
import hashlib
import json
from pathlib import Path
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "ArtSource/Blender/Triceratops/Triceratops_Final.blend"
OUTPUT = SOURCE.parent / "Previews/Triceratops_Final_Profile.png"
source_hash = hashlib.sha256(SOURCE.read_bytes()).hexdigest()
bpy.ops.wm.open_mainfile(filepath=str(SOURCE))
scene = bpy.data.scenes["Triceratops_Final"]
bpy.context.window.scene = scene
scene.frame_set(407)  # Standing reward pose, Roar frame 195 in the NLA sequence.
bpy.data.collections["Final_Animated"].hide_render = False
bpy.data.collections["Final_Puzzle"].hide_render = True
for name in ("Final_HighResolutionArchive", "Final_FlatBaseArchive", "Final_CarvedBaseArchive"):
    bpy.data.collections[name].hide_render = True
body = bpy.data.objects["Triceratops_Skeleton"]
evaluated = body.evaluated_get(bpy.context.evaluated_depsgraph_get())
points = [evaluated.matrix_world @ v.co for v in evaluated.data.vertices]
for obj in bpy.data.collections["Final_AssemblyBase"].objects:
    if obj.type == "MESH":
        points.extend(obj.matrix_world @ v.co for v in obj.data.vertices)
low = Vector([min(p[i] for p in points) for i in range(3)])
high = Vector([max(p[i] for p in points) for i in range(3)])
target = Vector((0, (low.y+high.y)/2, (low.z+high.z)/2))
data = bpy.data.cameras.new("Profile_Camera")
camera = bpy.data.objects.new("Profile_Camera", data)
scene.collection.objects.link(camera)
camera.location = target + Vector((12, 0, 1.05))
camera.rotation_euler = (target-camera.location).to_track_quat("-Z", "Y").to_euler()
data.type = "ORTHO"
data.ortho_scale = max((high.y-low.y)*1.18, (high.z-low.z)*16/9*1.30)
scene.camera = camera
# Extend the studio floor beyond the shallow side-view camera's horizon.
floor = bpy.data.objects.get("Comparison_Floor")
if floor:
    floor.scale.x *= 100
    floor.scale.y *= 100

for name, pos, energy, size in (
    ("Final_Key", (4,-4,7), 1450, 4),
    ("Final_Fill", (5,4,5), 950, 5),
):
    light = bpy.data.objects[name]
    light.location = pos
    light.data.energy, light.data.size = energy, size
    light.rotation_euler = (target-light.location).to_track_quat("-Z", "Y").to_euler()
rim_data = bpy.data.lights.new("Profile_Rim", "AREA")
rim_data.energy, rim_data.size = 1000, 4
rim = bpy.data.objects.new("Profile_Rim", rim_data)
scene.collection.objects.link(rim)
rim.location = (-4,1,6)
rim.rotation_euler = (target-rim.location).to_track_quat("-Z", "Y").to_euler()
scene.render.engine = "CYCLES"
scene.cycles.samples = 48
scene.cycles.use_denoising = True
scene.cycles.adaptive_threshold = .02
try:
    pref = bpy.context.preferences.addons["cycles"].preferences
    pref.compute_device_type = "OPTIX"
    pref.get_devices()
    if any(d.type == "OPTIX" for d in pref.devices):
        for device in pref.devices:
            device.use = device.type == "OPTIX"
        scene.cycles.device = "GPU"
except Exception:
    pass
scene.render.resolution_x, scene.render.resolution_y = 1920,1080
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = "PNG"
scene.render.image_settings.color_mode = "RGB"
scene.render.filepath = str(OUTPUT)
bpy.ops.render.render(write_still=True)
assert hashlib.sha256(SOURCE.read_bytes()).hexdigest() == source_hash
(SOURCE.parent/"Presentation/profile_render_report.json").write_text(json.dumps({
    "source":str(SOURCE),"source_sha256":source_hash,"image":str(OUTPUT),
    "frame":407,"camera_position":list(camera.location),"camera_target":list(target),
    "view":"side profile with 5 degree elevation to show base",
    "resolution":[1920,1080],"original_source_unchanged":True,
},indent=2),encoding="utf-8")
print("PROFILE_COMPLETE " + str(OUTPUT),flush=True)
