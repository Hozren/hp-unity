import bpy,sys,unittest
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[2]/'Art/Faculty'))
from roster import *
class Rigs(unittest.TestCase):
    def test_outfits(self):
        bpy.ops.wm.open_mainfile(filepath=str(ROOT/'Art/Faculty/Faculty.blend'))
        scene=bpy.context.scene
        self.assertEqual(scene.name,'Faculty')
        for key in NAMES:
            with self.subTest(k=key):
                rig=scene.objects[mesh(key)].parent
                body=scene.objects[mesh(key)]
                head=joint(body,'Head')
                group=body.vertex_groups[head.name].index
                pts=[v.co for v in body.data.vertices if any(g.group==group and g.weight>.4 for g in v.groups)]
                self.assertGreater(len(pts),40)
                print("SCALP",key,tuple(round(n,3) for n in head.head_local),
                      *(tuple(round(fn(p[j] for p in pts),3) for j in range(3)) for fn in (min,max)))
                for i in range(12):
                    level=max(p.z for p in pts)-.075*i
                    layer=[p for p in pts if abs(p.z-level)<.04]
                    if layer:print("SLICE",key,*(round(n,3) for n in (level,min(p.x for p in layer),max(p.x for p in layer),max(p.y for p in layer))))
                parts=list(rig.children)
                glasses=key in ('ProfDumbledore','dumbledore','ProfMcGonagall')
                self.assertCountEqual([o['piece'] for o in parts],['shoe','shoe','robe','lining','clothes','hand','hand','hair']+['spectacles']*int(glasses))
                robe=next(o for o in parts if o['piece']=='robe')
                backing=next(o for o in parts if o['piece']=='lining')
                self.assertGreater(len(robe.data.polygons),80)
                self.assertEqual(len(robe.data.vertices),len(backing.data.vertices))
                gaps=[(a.co-b.co).length for a,b in zip(robe.data.vertices,backing.data.vertices)]
                print('FIT',key,min(gaps),max(gaps))
                self.assertLessEqual(max(gaps),.0081)
                self.assertGreater(sum(gaps)/len(gaps),.0039)
                for o in parts:
                    self.assertTrue(all(v.groups for v in o.data.vertices))
                    if o['piece']=='spectacles':
                        self.assertGreater(len(o.data.polygons),1900)
                        self.assertEqual(o.data.materials[1]['slot'],'lens')
                    elif o['piece']=='hair':
                        values=[a.value for a in o.data.attributes['Detail'].data]
                        self.assertTrue(.25<min(values)<.8 and 1<max(values)<1.6)
                        if key in ('ProfDumbledore','dumbledore','ProfFlitwick','Hagrid'):
                            self.assertIsNotNone(o.data.uv_layers.get('Beard'))
                            self.assertGreater(sum(p.material_index>0 for p in o.data.polygons),300)
                        self.assertGreater(len(o.data.polygons),500)
                        self.assertIn(head.name,o.vertex_groups)
                        self.assertTrue(o.data.materials[0]['slot'].startswith('hair_'))
                        self.assertTrue(all(abs(sum(g.weight for g in v.groups)-1)<.0001 for v in o.data.vertices))
                    elif o['piece']=='hand':
                        import bmesh
                        bm=bmesh.new()
                        bm.from_mesh(o.data)
                        self.assertTrue(all(e.is_manifold and e.is_contiguous for e in bm.edges),key)
                        self.assertEqual(len(bm.verts)-len(bm.edges)+len(bm.faces),2,key)
                        self.assertTrue(all(f.calc_area()>1e-12 for f in bm.faces),key)
                        bm.free()
                        ids=list(o['finger_ranges'])
                        self.assertEqual(len(ids),10)
                        ends=[]
                        for a,b in zip(ids[::2],ids[1::2]):
                            self.assertGreater(b-a,100)
                            ends.append(o.data.vertices[b-1].co.copy())
                            self.assertTrue(any('Finger' in o.vertex_groups[g.group].name for g in o.data.vertices[b-1].groups))
                        for i,tip in enumerate(ends):
                            for other in ends[i+1:]:self.assertGreater((tip-other).length,.012)
                        self.assertTrue(all(abs(sum(g.weight for g in v.groups)-1)<.0001 for v in o.data.vertices))
                    elif o['piece']=='shoe':
                        self.assertEqual('Court shoe' in o.name,key in WOMEN)
                        self.assertGreater(len(o.data.polygons),700)
                        boots=key in ('Filch','ProfDumbledore','dumbledore')
                        self.assertEqual(o['style'],'pump' if key in WOMEN else 'boot' if boots else 'lace')
                        self.assertEqual(len(o.vertex_groups),3 if boots or key in WOMEN else 2)
                        if boots:
                            self.assertGreater(o['shaft'],.5)
                            welt={v for p in o.data.polygons if p.material_index==2 for v in p.vertices}
                            self.assertLess(max((o.data.vertices[e.vertices[0]].co-o.data.vertices[e.vertices[1]].co).length
                                for e in o.data.edges if all(v in welt for v in e.vertices)),.16)
                        if key in WOMEN:
                            self.assertGreater(o['rise'],.15)
                            self.assertTrue(any(p.material_index==4 for p in o.data.polygons))
                        self.assertTrue(all(abs(sum(g.weight for g in v.groups)-1)<.0001 for v in o.data.vertices))
                    else:
                        for mat in o.data.materials:
                            self.assertTrue(any(n.type=='TEX_IMAGE' and n.image.packed_file for n in mat.node_tree.nodes))
    def test_snape(self):
        import hashlib
        bpy.ops.wm.open_mainfile(filepath=str(ROOT/'Art/Faculty/Faculty.blend'))
        for i,digest in enumerate(('45596878b3ff31ccd4ba0e3cf922bd639981819dcef4c0be15d99704f7d9c7ff','0f11639aa6b500eb635289caa923c6e5486f7b086d5295a195c6ba1749abad78')):
            tex=ROOT/f'Unity/Assets/Scripts/Player/Resources/Faculty/Snape{i}.bytes'
            self.assertEqual(hashlib.sha256(tex.read_bytes()).hexdigest(),digest)
            mat=bpy.context.scene.objects['skProfSnapeMesh'].data.materials[i]
            image=next(n.image for n in mat.node_tree.nodes if n.type=='TEX_IMAGE')
            self.assertEqual(image.packed_file.data,tex.read_bytes())
    def test_input(self):
        for k in NAMES:
            with self.subTest(k=k):
                o=hp2_import.import_mesh(bpy.context,mesh(k))
                print(k,len(o.data.vertices),[m.name for m in o.data.materials])
                print('bones',[(n,tuple(round(x,2) for x in joint(o,n).head_local)) for n in ['Pelvis','Neck','L Foot','L Calf','L Toe0']])
                for i,m in enumerate(o.data.materials):
                    pp=[p for p in o.data.polygons if p.material_index==i]
                    if not pp:continue
                    print(i,len(pp),round(min(p.center.z for p in pp),2),round(max(p.center.z for p in pp),2),[sum(abs(p.center.z-z)<.07 for p in pp) for z in (.06,.18,.34,.7,1.1,1.45)])
                from collections import defaultdict
                for s in ('L','R'):
                    h=joint(o,s+' Hand')
                    bones=[b for b in h.children_recursive if 'finger' in b.name.lower()]
                    def pos(v):return tuple(round(c,3) for c in v)
                    ids={g.index for g in o.vertex_groups if g.name in {b.name for b in [h,*bones]}}
                    vs=[v.co for v in o.data.vertices if sum(w.weight for w in v.groups if w.group in ids)>.55]
                    print('HAND',k,s,pos(h.head_local),len(bones),[(b.name.split()[-1],pos(b.head_local-h.head_local)) for b in bones[:4]],len(vs),pos(sum(vs,h.head_local*0)/max(1,len(vs))-h.head_local))
                    self.assertGreater(len(vs),3)
                adjacency=defaultdict(set)
                for f in o.data.polygons:
                    for v in f.vertices:adjacency[v].add(f.index)
                remaining=set(range(len(o.data.polygons)))
                def bounds(fs):
                    pts=[o.data.vertices[v].co for i in fs for v in o.data.polygons[i].vertices]
                    return '/'.join(f'{min(p[j] for p in pts):.2f}:{max(p[j] for p in pts):.2f}' for j in (2,0,1))
                while remaining:
                    todo=[min(remaining)];fs=set()
                    while todo:
                        i=todo.pop()
                        if i not in remaining:continue
                        remaining.remove(i);fs.add(i)
                        for v in o.data.polygons[i].vertices:todo.extend(adjacency[v]&remaining)
                    if len(fs)>=6 and any(o.data.polygons[i].center.z<joint(o,'Neck').head_local.z*.85 for i in fs):
                        print('PATCH',k,min(fs),len(fs),bounds(fs))
                bypos=defaultdict(list)
                for f in o.data.polygons:
                    bypos[tuple(sorted(tuple(round(c,4) for c in o.data.vertices[i].co) for i in f.vertices))].append(f)
                print('DOUBLE',k,sum(len(a)-1 for a in bypos.values()))
                z=joint(o,'L Foot').head_local.z
                for i,m in enumerate(o.data.materials):
                    pp=[p.index for p in o.data.polygons if p.material_index==i and p.center.z<z*1.35]
                    if pp:print('LOW',k,i,bounds(pp))
                self.assertGreater(len(o.data.polygons),80)
r=unittest.main(argv=[__file__],exit=False,verbosity=2)
if not r.result.wasSuccessful():raise RuntimeError('Rigs')
