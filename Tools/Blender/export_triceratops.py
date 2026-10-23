"""Explicit export of the current final Blender source; does not rebuild it.

Run with Blender --background --python Tools/Blender/export_triceratops.py.
Scene/model names and Unity meta files remain unchanged. No blend is saved.
"""
from pathlib import Path
import os
import bpy

ROOT=Path(__file__).resolve().parents[2]
SOURCE=ROOT/'ArtSource/Blender/Triceratops/Triceratops_Final.blend'
OUTPUT=ROOT/'Assets/Models/TriceratopsPuzzle/Final'
STAGE=ROOT/'Temp/TriceratopsExport';STAGE.mkdir(parents=True,exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=str(SOURCE))
scene=bpy.data.scenes['Triceratops_Final'];bpy.context.window.scene=scene
rig=bpy.data.objects['Triceratops_FinalRig'];clips=('RiseUp','Roar','Walk','RoarToWalk','Fall','IdleGround')
assert all(bpy.data.objects.get('Piece_'+p) is not None and bpy.data.objects.get('Socket_'+p) is not None for p in ('Head','Torso','Pelvis','Tail','Foreleg_L','Foreleg_R','Hindleg_L','Hindleg_R'))
assert all(bpy.data.actions.get('Final_'+clip) is not None for clip in clips)
for name in ('Final_Puzzle','Final_Animated','Final_AssemblyBase'):bpy.data.collections[name].hide_viewport=False
def select(collection):
    bpy.ops.object.select_all(action='DESELECT');objects=list(bpy.data.collections[collection].objects)
    for obj in objects:obj.hide_viewport=False;obj.hide_set(False);obj.select_set(True)
    bpy.context.view_layer.objects.active=objects[0];bpy.context.view_layer.update()
def fbx(filename,animated=False):
    bpy.ops.export_scene.fbx(filepath=str(STAGE/filename),use_selection=True,object_types={'EMPTY','MESH','ARMATURE'},apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y',add_leaf_bones=False,use_armature_deform_only=False,bake_anim=animated,bake_anim_use_all_actions=False,bake_anim_use_nla_strips=animated,bake_anim_simplify_factor=0,path_mode='COPY',embed_textures=True,use_custom_props=True)
animation=rig.animation_data;animation.use_nla=False;animation.action=bpy.data.actions['Final_RiseUp'];animation.action_slot=animation.action.slots[0];scene.frame_set(1)
select('Final_Puzzle');fbx('Triceratops_Puzzle.fbx')
select('Final_AssemblyBase');fbx('Triceratops_AssemblyBase.fbx')
bpy.ops.export_scene.gltf(filepath=str(STAGE/'Triceratops_AssemblyBase.glb'),export_format='GLB',use_selection=True,use_active_scene=True,export_animations=False,export_extras=True)
animation.action=None;animation.use_nla=True
for track in animation.nla_tracks:
    track.mute=True
    for strip in track.strips:strip.name='_Preview_'+strip.name
for clip in clips:
    action=bpy.data.actions['Final_'+clip];track=animation.nla_tracks.new();track.name='Export_'+clip;strip=track.strips.new(clip,1,action);strip.action_slot=action.slots[0];strip.extrapolation='NOTHING'
select('Final_Animated');fbx('Triceratops_Animated.fbx',True)
# Publish only when all four files have been exported successfully.
for filename in ('Triceratops_Puzzle.fbx','Triceratops_Animated.fbx','Triceratops_AssemblyBase.fbx','Triceratops_AssemblyBase.glb'):
    assert (STAGE/filename).stat().st_size>1000
for filename in ('Triceratops_Puzzle.fbx','Triceratops_Animated.fbx','Triceratops_AssemblyBase.fbx','Triceratops_AssemblyBase.glb'):os.replace(STAGE/filename,OUTPUT/filename)
print('TRICERATOPS_EXPORTED: four modules updated; source and Unity meta files preserved.',flush=True)
