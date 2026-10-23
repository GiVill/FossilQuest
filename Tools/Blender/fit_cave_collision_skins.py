"""Fit two thin, rotated box guides to each rock, preserving visual geometry."""
import math
import bpy
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

FLOOR = -.26592708
DIRECTIONS = {
    'Cave_Rock_01_EntranceSouth': (0,1,0),
    'Cave_Rock_02_SideSouth': (0,1,0),
    'Cave_Rock_03_Roof': (0,0,-1),
    'Cave_Rock_04_SideNorth': (0,-1,0),
    'Cave_Rock_05_EntranceNorth': (0,-1,0),
    'Cave_Rock_06_Back': (1,0,0),
}
# Vertex indices match the ordering from the three nested sign loops below.
CUBE_FACES = [(0,2,3,1),(4,5,7,6),(0,1,5,4),(2,6,7,3),(0,4,6,2),(1,3,7,5)]


def plans(margin=.12, thickness=.12):
    graph = bpy.context.evaluated_depsgraph_get()
    output = []
    for name, direction in DIRECTIONS.items():
        rock = bpy.data.objects[name]
        evaluated = rock.evaluated_get(graph)
        mesh = evaluated.to_mesh(); mesh.calc_loop_triangles()
        points = [evaluated.matrix_world@v.co for v in mesh.vertices]
        triangles = []
        for tri in mesh.loop_triangles:
            a,b,c = [points[i] for i in tri.vertices]
            cross = (b-a).cross(c-a)
            if cross.length > 1e-8:
                triangles.append((cross.normalized(), cross.length*.5, (a+b+c)/3))
        evaluated.to_mesh_clear()
        for side, sign in (('Inner',1),('Outer',-1)):
            desired = Vector(direction)*sign
            candidates = [(n,area,p) for n,area,p in triangles if n.dot(desired)>.55
                          and (name.endswith('_Roof') or p.z>FLOOR+.45)]
            assert candidates, (name,side)
            primary = max(candidates,key=lambda row:row[1]*row[0].dot(desired)**2)[0]
            patch = [(n,area,p) for n,area,p in candidates if n.dot(primary)>math.cos(math.radians(25))]
            normal = sum((n*area for n,area,_ in patch),Vector()).normalized()
            reference = sum((p*area for _,area,p in patch),Vector())/sum(area for _,area,_ in patch)
            u = Vector((0,0,1)).cross(normal)
            if u.length<.05: u=Vector((1,0,0))-normal*normal.x
            u.normalize(); v=normal.cross(u).normalized()
            us=[p.dot(u) for p in points]; vs=[p.dot(v) for p in points]
            center=u*((min(us)+max(us))/2)+v*((min(vs)+max(vs))/2)+normal*(reference.dot(normal)-.02)
            size=Vector((max(us)-min(us)+2*margin,max(vs)-min(vs)+2*margin,thickness))
            if name=='Cave_Rock_01_EntranceSouth' and side=='Inner':
                # Extend only this skin's ends to meet the adjoining slab at
                # floor height; global enlargement would needlessly fill air.
                size.x+=.56
            rotation=Matrix((u,v,normal)).transposed()
            output.append({'name':'COL_'+name+'_'+side,'source_rock':name,'side':side,
                           'center':center,'size':size,'rotation':rotation})
    return output


def corners(plan):
    return [plan['center']+plan['rotation']@Vector((x*plan['size'].x*.5,y*plan['size'].y*.5,z*plan['size'].z*.5))
            for z in (-1,1) for y in (-1,1) for x in (-1,1)]


def test_plans(proposed):
    pts, faces = [], []
    for plan in proposed:
        offset=len(pts); pts.extend(corners(plan))
        for a,b,c,d in CUBE_FACES: faces.extend(((offset+a,offset+b,offset+c),(offset+a,offset+c,offset+d)))
    for name in ('COL_Cave_EntranceSeal_South','COL_Cave_EntranceSeal_North'):
        obj=bpy.data.objects[name]; obj.data.calc_loop_triangles(); offset=len(pts)
        pts.extend(obj.matrix_world@v.co for v in obj.data.vertices)
        faces.extend(tuple(offset+i for i in t.vertices) for t in obj.data.loop_triangles)
    tree=BVHTree.FromPolygons(pts,faces,all_triangles=True)
    misses=[]; rays=0
    for x,y in ((-13.2,3),(-15,3),(-16,3),(-15,2.5),(-15,3.5)):
        for height in (.1,1.65,2.2):
            for angle in range(0,360,3):
                a=math.radians(angle); direction=Vector((math.cos(a),math.sin(a),0)); rays+=1
                if tree.ray_cast(Vector((x,y,FLOOR+height)),direction,30)[0] is None:
                    permitted=False
                    if direction.x>1e-6:
                        distance=(-11.4-x)/direction.x; y_cross=y+direction.y*distance
                        permitted=distance>0 and 2.1<=y_cross<=3.9
                    if not permitted: misses.append({'x':x,'y':y,'height':height,'angle':angle})
    blocked=[]
    for index in range(65):
        x=-9.6-index*.1
        # Check a conservative 0.60 m wide, 2.20 m tall body by its corners
        # and boundary edges against the rotated box slabs.
        for plan in proposed:
            inv=plan['rotation'].transposed()
            # Separating-axis test: a world-axis body box against the rotated slab.
            center=Vector((x,3,FLOOR+1.125)); half=Vector((.30,.30,1.075))
            delta=plan['center']-center; axes=[Vector((1,0,0)),Vector((0,1,0)),Vector((0,0,1))]
            slab_axes=[plan['rotation'].col[i].copy() for i in range(3)]
            axes+=slab_axes+[a.cross(b) for a in axes[:3] for b in slab_axes]
            separated=False
            for axis in axes:
                if axis.length_squared<1e-10: continue
                radius_body=sum(abs(axis[i])*half[i] for i in range(3))
                radius_slab=sum(abs(axis.dot(slab_axes[i]))*plan['size'][i]*.5 for i in range(3))
                if abs(delta.dot(axis))>radius_body+radius_slab:
                    separated=True; break
            if not separated: blocked.append({'x':x,'box':plan['name']})
    return {'rays':rays,'misses':misses,'body_samples':65,'blocked':blocked}


def create_plans(proposed):
    collection=bpy.data.collections['COLLISION_Cave']
    created=[]
    for plan in proposed:
        bpy.ops.mesh.primitive_cube_add(size=1,location=plan['center'])
        obj=bpy.context.object; obj.name=plan['name']
        obj.rotation_euler=plan['rotation'].to_euler(); obj.dimensions=plan['size']
        bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
        for previous in list(obj.users_collection): previous.objects.unlink(obj)
        collection.objects.link(obj); obj.display_type='WIRE'; obj.show_in_front=True; obj.hide_render=True
        obj.color=(.1,.7,1,1) if plan['side']=='Inner' else (1,.5,.1,1)
        obj['source_rock']=plan['source_rock']; obj['collision_role']=plan['side']+' thin surface'
        obj['unity_collider']='BoxCollider'; obj['unity_mesh_renderer']='DISABLED'
        created.append(obj)
    bpy.context.view_layer.update()
    return created
