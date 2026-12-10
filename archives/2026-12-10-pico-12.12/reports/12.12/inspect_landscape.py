import bpy,json
from pathlib import Path
bpy.ops.wm.open_mainfile(filepath='D:/Codex输出/铃芽之旅/结项全流程素材_20261208/07_可编辑模型/门洞与景观_比例修正版.blend')
scene=bpy.data.scenes['01_景观门洞_现有模型搭建']
bpy.context.window.scene=scene
rows=[]
for collection in scene.collection.children:
    rows.append({'collection':collection.name,'objects':[{'name':obj.name,'type':obj.type,'vertices':len(obj.data.vertices) if obj.type=='MESH' else 0,'location':list(obj.location),'size':list(obj.dimensions)} for obj in collection.objects]})
Path('D:/suzume-release-1212/landscape_inventory.json').write_text(json.dumps(rows,ensure_ascii=False,indent=2),encoding='utf8')
