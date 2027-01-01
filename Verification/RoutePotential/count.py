from pathlib import Path
import subprocess, re, collections, csv, hashlib, os
out=Path(__file__).resolve().parent
os.chdir(out.parents[1])
src=Path("Unity/Assets/Scripts/Player/Verification")
commands={k:set(re.findall(r'case\s+"(\w+)"', (src/f).read_text(encoding='utf8'))) for k,f in [('MECH','MechanicsQA.cs'),('DRV','HerbWalkQA.cs')]}
rows=[]
for file in subprocess.check_output(['git','ls-files','Verification/Routes/*/route.input']).decode().splitlines():
 p=Path(file)
 raw=p.read_bytes().strip()
 ops={l.split()[0] for l in raw.decode('utf-8-sig','replace').splitlines() if l.strip() and not l.strip().startswith('#')}
 log=p.with_name('player.log').read_bytes().decode('utf8','replace')
 start=re.search(r'(?m)^MECH MAP (\S+)\.unr state=(GState\d+)',log)
 k='json' if raw.startswith(b'[') else 'MECH' if start else 'DRV' if 'DRV ' in log else 'other'
 stamp=re.search(r'(?m)^Campaign build ([^\r\n]+)',log)
 unknown=ops-commands.get(k,set())
 exitfile=p.with_name('exit.txt')
 ok=exitfile.exists() and exitfile.read_bytes().strip()==b'0'
 rows.append(dict(id=hashlib.sha256(raw).hexdigest()[:20],driver=k,map=start[1] if start else '',state=start[2] if start else '',build=stamp[1] if stamp else '',exit0=int(ok),unknown=' '.join(sorted(unknown)) if k in commands else '?',probe=int(bool(ops & set('health wandstate duelstate candystate potionstate swordstate crabs gnomes spongifypads lumosfixtures targets'.split()))),file=file))
with (out/'routes.csv').open('w',newline='',encoding='utf8') as f:
 w=csv.DictWriter(f,fieldnames=rows[0]);w.writeheader();w.writerows(rows)
print(len(rows),len({r['id'] for r in rows}))
for k in commands:
 a=[r for r in rows if r['driver']==k]
 print(k,len(a),len({r['id'] for r in a}),collections.Counter(x for r in a for x in r['unknown'].split()).most_common(15))
print('compatible',len({r['id'] for r in rows if not r['unknown']}))
a=[r for r in rows if r['driver']=='MECH' and not r['unknown'] and r['build'] and r['exit0']]
pairs=collections.Counter((r['id'],r['map'],r['state'],r['build']) for r in a)
b=[r for r in a if pairs[r['id'],r['map'],r['state'],r['build']]>=2]
for rs in (a,b,[r for r in b if r['probe']]):
 print(len(rs),len({r['id'] for r in rs}),len({(r['id'],r['map'],r['state']) for r in rs}),len({r['map'] for r in rs}))
health=collections.defaultdict(list)
for r in b:
 log=Path(r['file']).with_name('player.log').read_text(encoding='utf8',errors='replace')
 values=re.findall(r'^MECH HEALTH (\d+)\s*$',log,re.M)
 if values and 'MECH CMD stop' in log:
  health[r['id'],r['map'],r['state'],r['build']].append(tuple(values))
for changed in (False,True):
 print('stable health, change required',changed,len({key[0] for key,v in health.items() if len(v)>=2 and len(set(v))==1 and (not changed or len(set(v[0]))>1)}))
