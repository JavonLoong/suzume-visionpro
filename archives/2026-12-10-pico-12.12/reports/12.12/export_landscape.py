import bpy,json,struct,math
from pathlib import Path
from mathutils import Vector

source='D:/Codex输出/铃芽之旅/结项全流程素材_20261208/07_可编辑模型/门洞与景观_比例修正版.blend'
bpy.ops.wm.open_mainfile(filepath=source)
scene=bpy.data.scenes['01_景观门洞_现有模型搭建']
bpy.context.window.scene=scene
targets=[]
for obj in bpy.data.collections['05_原有完整打印总装'].objects:
    if obj.type=='MESH':targets.append((obj,'Steel' if obj.name.startswith('S') else 'Building' if obj.name.startswith('W') else 'Base'))
for obj in bpy.data.collections['04_原有树木模型'].objects:
    if obj.type=='MESH':targets.append((obj,'Trunk' if 'tree_small_02_0' in obj.name else 'Leaves'))
for obj in bpy.data.collections['06_景观表面与灯光'].objects:
    if obj.type=='MESH' and obj.name.startswith('蓝色景观面'):targets.append((obj,'Water'))
colors={'Steel':(.28,.16,.10,1),'Building':(.72,.71,.60,1),'Base':(.43,.48,.49,1),'Trunk':(.24,.15,.07,1),'Leaves':(.20,.43,.14,1),'Water':(.035,.38,.52,1)}
limits={'Steel':6500,'Building':10000,'Base':2000,'Trunk':1200,'Leaves':2400,'Water':1000}
cache={};records=[]
out=Path('D:/suzume-release-1212/landscape.meshbin')
with out.open('wb') as stream:
    stream.write(struct.pack('<ii',1212,len(targets)))
    for obj,kind in targets:
        cache_key=(obj.data.name,kind)
        if cache_key not in cache:
            temp=bpy.data.objects.new('ExportOnly',obj.data.copy());scene.collection.objects.link(temp)
            triangles=sum(len(face.vertices)-2 for face in temp.data.polygons)
            if triangles>limits[kind]:
                modifier=temp.modifiers.new('HeadsetMesh','DECIMATE');modifier.ratio=limits[kind]/triangles
            evaluated=temp.evaluated_get(bpy.context.evaluated_depsgraph_get())
            mesh=bpy.data.meshes.new_from_object(evaluated);mesh.calc_loop_triangles()
            triangles=[tuple(triangle.vertices) for triangle in mesh.loop_triangles]
            used=sorted({index for triangle in triangles for index in triangle})
            mapping={old:new for new,old in enumerate(used)}
            cache[cache_key]=([mesh.vertices[index].co.copy() for index in used],[tuple(mapping[index] for index in triangle) for triangle in triangles])
            bpy.data.objects.remove(temp,do_unlink=True)
        vertices,triangles=cache[cache_key]
        name=(kind+'_'+obj.name).encode('utf8')
        stream.write(struct.pack('<i',len(name)));stream.write(name)
        stream.write(struct.pack('<4fii',*colors[kind],len(vertices),len(triangles)*3))
        low=[float('inf')]*3;high=[-float('inf')]*3
        for vertex in vertices:
            world=obj.matrix_world@vertex
            point=(world.x/30,(world.z-.24)/30,-world.y/30)
            stream.write(struct.pack('<3f',*point))
            for axis in range(3):low[axis]=min(low[axis],point[axis]);high[axis]=max(high[axis],point[axis])
        for triangle in triangles:stream.write(struct.pack('<3i',*triangle))
        records.append({'name':name.decode(),'vertices':len(vertices),'triangles':len(triangles),'bounds':[low,high]})
        print(name.decode(),len(triangles),flush=True)
Path('D:/suzume-release-1212/景观模型来源与网格.json').write_text(json.dumps({'source':source,'conversion':'展示坐标除以30恢复米；门底对齐原底座8毫米表面；简化网格保留全部组件','parts':records},ensure_ascii=False,indent=2),encoding='utf8')
