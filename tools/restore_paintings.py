"""Build full-size display masters and HD map textures from local project art."""
from collections import defaultdict
import csv
import hashlib
import os
from pathlib import Path
import subprocess
import tempfile

from PIL import Image
from pack_texture_utx import build_package, parse_dds
from painting_exports import exports

ROOT = Path(__file__).resolve().parents[1]
INV = ROOT/'PaintingInventory'
ART = INV/'Restoration'
MODEL = 'realesrgan-x4plus'
EXE = Path(os.environ.get('REALESRGAN', ROOT.parent/'_out/upscale/realesrgan/realesrgan-ncnn-vulkan.exe'))
# One-based positions in baseline.csv, in reading order of each new atlas.
SLOTS = [46,48,52,56,54,86, 141,191,75,28,51,132,
         24,167,93,45,79,121, 29,85,140,63,162,43]


def table(path):
    with path.open(encoding='utf-8-sig',newline='') as f:
        return list(csv.DictReader(f))


def enhance(jobs):
    """One Vulkan session, with a persistent input fingerprint per derivative."""
    with tempfile.TemporaryDirectory() as temp:
        src, dest = Path(temp)/'src', Path(temp)/'dest'
        src.mkdir()
        dest.mkdir()
        pending = {}
        copies = []
        for original,target,minimum in jobs:
            im = original.convert('RGB')
            ratio = max(1,minimum/4/min(im.size))
            if ratio>1:
                im = im.resize(tuple(round(x*ratio) for x in im.size),Image.Resampling.LANCZOS)
            key = hashlib.sha256(str(im.size).encode()+im.tobytes()+MODEL.encode()).hexdigest()
            cache = ROOT/'Verification/PortraitRestoration/cache'/(key+'.png')
            cache.parent.mkdir(exist_ok=True,parents=True)
            copies.append((cache,target))
            if not cache.is_file():
                im.save(src/(key+'.png'))
                pending[key] = im.size
            target.parent.mkdir(exist_ok=True,parents=True)
        if pending:
            print('Restoring',len(pending),'different paintings',flush=True)
            subprocess.run([str(EXE),'-i',str(src),'-o',str(dest),'-n',MODEL,'-s','4','-f','png','-j','2:2:2'],
                           cwd=EXE.parent,check=True,timeout=1800)
            for key,size in pending.items():
                with Image.open(dest/(key+'.png')) as im:
                    if im.size != tuple(4*x for x in size):
                        raise ValueError(key)
                    im.convert('RGB').save(cache.parent/(key+'.png'))
        for cache,target in copies:
            with Image.open(cache) as result:
                result.save(target)


def masters():
    rows = table(ART/'baseline.csv')
    # The HP1 frame detector clipped the sitter's hair or the lower canvas.
    crops = {'peter128.png': (4,4,124,121), 'aspen128.png': (11,11,117,116),
             'daryle128.png': (5,6,121,122), 'JC_redband_128.png': (13,12,115,116),
             'AP_Unicorn_128.png': (13,13,115,116)}
    jobs = []
    for i,row in enumerate(rows,1):
        name = row['clean_file']
        path = ART/'Masters'/name
        path.parent.mkdir(exist_ok=True)
        if i in SLOTS:
            atlas,cell = divmod(SLOTS.index(i),6)
            x,y = (cell%2)*512,(cell//2)*512
            with Image.open(ART/f'academy{atlas+1}.png') as sheet:
                if sheet.size!=(1024,1536):
                    raise ValueError(sheet.size)
                sheet.crop((x,y,x+512,y+512)).convert('RGB').save(path)
            continue
        original = INV/'CleanPortraits'/name
        if row['group']=='aic_portrait':
            original = INV/'External/AIC/Portraits'/row['detail']
        if row['group']=='wikimedia_portrait':
            original = INV/'External/Wikimedia/Portraits'/row['detail']
        if row['group']=='hp1_portraits' and row['detail'] in crops:
            with Image.open(INV/row['source']) as raw:
                jobs.append((raw.crop(crops[row['detail']]),path,768))
            continue
        with Image.open(original) as source:
            if min(source.size)>=512:
                source.convert('RGB').save(path)
            else:
                jobs.append((source.copy(),path,768))
    enhance(jobs)


def map_packages():
    panels = table(ROOT/'Verification/PortraitOverhaul/panels.csv')
    removed = {p['placement_id'] for p in panels}
    active = {p['texture'] for p in table(INV/'placements.csv') if p['id'] not in removed}
    jobs = []
    with tempfile.TemporaryDirectory() as temp:
        for row in table(INV/'textures.csv'):
            if row['texture'] in active and row['kind']!='skin':
                jobs.append((Image.open(INV/row['png']).convert('RGB'),Path(temp)/(row['texture']+'.png'),512))
        enhance(jobs)
        packages = defaultdict(list)
        masks = {}
        for _,path,_ in jobs:
            package,name = path.stem.split('.',1)
            dds = path.with_suffix('.dds')
            with Image.open(path) as im:
                # Inventory PNG rows follow Unreal. The runtime DXT decoder
                # inverts Y before SetPixelData, unlike the palette decoder.
                im.transpose(Image.Transpose.FLIP_TOP_BOTTOM).convert('RGB').save(dds,pixel_format='DXT1')
            w,h,blocks = parse_dds(dds)
            packages[package.lower()].append((name,w,h,5,blocks))
            if package not in masks:
                masks[package] = dict(exports(ROOT/'GameData/TexturesHD'/(package+'.utx'),include_masks=True))
            alpha = masks[package].get(name.lower()+'_m')
            if alpha is not None:
                with Image.open(path) as im:
                    im = im.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
                    # Alpha came from a packed override, already in DXT order.
                    im.putalpha(alpha.resize(im.size,Image.Resampling.NEAREST))
                    im.save(dds,pixel_format='DXT5')
                w,h,blocks = parse_dds(dds)
                packages[package.lower()].append((name+'_m',w,h,7,blocks))
        for package,entries in packages.items():
            target = ROOT/'GameData/TexturesHD'/(package+'.partPortraits.utx')
            target.write_bytes(build_package(entries))


if __name__=='__main__':
    map_packages()
    import sys
    if '--maps-only' not in sys.argv:
        masters()
