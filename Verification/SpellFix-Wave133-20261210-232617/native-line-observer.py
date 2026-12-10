import math,struct,sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().with_name('python')))
import pefile
from unicorn import Uc,UC_ARCH_X86,UC_MODE_64,UC_HOOK_CODE
from unicorn.x86_const import *
p=pefile.PE('hp2_orig/System/Engine.dll')
base=p.OPTIONAL_HEADER.ImageBase
def f(value):return struct.unpack('<f',struct.pack('<f',value))[0]
def pf(*args):return struct.pack('<'+'f'*len(args),*args)
def ptr(i):return struct.pack('<Q',i)
mem=0x100000
stack=mem+0x2fff8
hitbuf,actor,vtable,ret,sqrt,capability,begin,end,extent=[mem+x for x in [0x1000,0x3000,0x4000,0x5000,0x5010,0x6000,0x7000,0x7010,0x7020]]
uc=Uc(UC_ARCH_X86,UC_MODE_64)
uc.mem_map(base,0x400000)
uc.mem_write(base,p.get_memory_mapped_image())
uc.mem_map(mem,0x40000)
uc.mem_write(ret,b'\xc3')
uc.mem_write(sqrt,b'\xc3')
uc.mem_write(vtable+0x168,ptr(base+0x185d0))
uc.mem_write(base+0x19a158,ptr(capability))
uc.mem_write(base+0x19a248,ptr(sqrt))
uc.mem_write(base+0x19a1f0,ptr(mem+0x8000))
uc.mem_write(mem+0x8020,pf(0.,0.,0.,0.,1.,0.,0.,0.,0.,1.,0.,0.,0.,0.,1.,0.))
def sqrt_double(uc,address,size,data):
    bits=uc.reg_read(UC_X86_REG_XMM0)
    value=struct.unpack('<d',ptr(bits&((1<<64)-1)))[0]
    bits=struct.unpack('<Q',struct.pack('<d',math.sqrt(value)))[0]
    uc.reg_write(UC_X86_REG_XMM0,bits)
uc.hook_add(UC_HOOK_CODE,sqrt_double,begin=sqrt,end=sqrt)
def call(rva,args,extra):
    uc.reg_write(UC_X86_REG_RSP,stack)
    uc.mem_write(stack,ptr(ret)+b'\x00'*32+b''.join(map(ptr,extra)))
    for reg,value in zip((UC_X86_REG_RCX,UC_X86_REG_RDX,UC_X86_REG_R8,UC_X86_REG_R9),args):
        uc.reg_write(reg,value)
    try: uc.emu_start(base+rva,ret,count=100000)
    except Exception: print("fault rva",hex(uc.reg_read(UC_X86_REG_RIP)-base));raise
    assert uc.reg_read(UC_X86_REG_RIP)==ret
    return uc.reg_read(UC_X86_REG_RAX)
def hit(c,span,cap,rot,kind,start,finish,avx):
    uc.mem_write(actor,ptr(vtable)+bytes(0x800))
    uc.mem_write(actor+0x300,pf(*c))
    uc.mem_write(actor+0x310,struct.pack('<iii',*rot))
    uc.mem_write(actor+0x428,pf(1.))
    uc.mem_write(actor+0x460,pf(1.,1.,1.))
    uc.mem_write(actor+0x568,pf(span,0.,cap))
    uc.mem_write(actor+0x574,bytes([kind]))
    uc.mem_write(begin,pf(*start,0.))
    uc.mem_write(end,pf(*finish,0.))
    uc.mem_write(extent,pf(0.,0.,0.,0.))
    uc.mem_write(hitbuf,bytes(0x100))
    uc.mem_write(capability,struct.pack('<I',avx))
    status=call(0xee340 if kind==0 else 0xef260,(0,hitbuf,actor,end),(begin,extent,0))
    result=bytes(uc.mem_read(hitbuf,0x40))
    return status,struct.unpack_from('<f',result,0x38)[0],result[0x38:0x3c][::-1].hex()
def angles(vector):
    x,y,z=vector
    return math.atan2(z,math.hypot(x,y))*65536/math.tau,math.atan2(y,x)*65536/math.tau
def direction(pitch,yaw):
    pitch*=math.tau/65536
    yaw*=math.tau/65536
    return [math.cos(pitch)*math.cos(yaw),math.cos(pitch)*math.sin(yaw),math.sin(pitch)]
targets=[
((31.9552001953125,-3922.014404296875,407.6229553222656),30.,35.,(0,49208,0),0),
((109.96385955810547,-3895.07080078125,395.4159851074219),95.,10.,(0,0,16328),1),
((-49.17950439453125,-3894.23046875,395.4159851074219),95.,10.,(0,0,16328),1)]
def check(start,finish,avx=1):
    records=[hit(*target,start,finish,avx) for target in targets]
    order=','.join(str(k) for k,(status,t,b) in sorted(enumerate(records),key=lambda item:(item[1][0],item[1][1])) if not status)
    return (order,records)
def readbits(value):
    return [struct.unpack('>f',bytes.fromhex(piece))[0] for piece in value.split(',')]
def toUU(v,unit):
    return tuple(f(a/unit) for a in (v[2],v[0],v[1]))
def advance(start,vector,distance):
    return tuple(f(f(x)+f(f(y)*f(distance))) for x,y in zip(start,vector))
log=Path(sys.argv[1]).read_text(encoding='utf-8-sig',errors='replace')
frames=[dict(x.split('=',1) for x in line.split()[4:]) for line in log.splitlines() if line.startswith('DIRECT TIE 372 BITS ')]
samplekeys=set()
for row in frames:
    start=toUU(readbits(row['rayOrigin']),f(.0254))
    vector=toUU(readbits(row['rayDir']),1.)
    distance=readbits(row['limit'])[0]/f(.0254)
    p,y=angles(vector)
    print(f"frame {row['frame']} start UU {start} direction {vector} limit {distance} rotator pitch {p:.7f} yaw {y:.7f}")
    for label,endpoint in [('rayLimitedEnd',toUU(readbits(row['rayLimitedEnd']),f(.0254))),('worldEnd',toUU(readbits(row['worldEnd']),f(.0254))),('512UU',advance(start,vector,512))]:
        print('continuous',label,*[check(start,endpoint,avx) for avx in (0,1)])
    key=(start,round(p),round(y))
    if key in samplekeys:continue
    samplekeys.add(key)
    for clip in (distance,512.):
        for avx in [0,1]:
            samples=[]
            for qp in range(round(p)-3,round(p)+4):
                for qy in range(round(y)-4,round(y)+5):
                    order,records=check(start,advance(start,direction(qp,qy),clip),avx)
                    if all(not r[0] for r in records[:2]):samples.append((qp,qy,order,records))
            print('quantized',f'{clip:.7f}',avx,'both',len(samples),'equal',sum(r[3][0][2]==r[3][1][2] for r in samples))
            for r in sorted(samples,key=lambda r:abs(r[3][0][1]-r[3][1][1]))[:2]:
                print('closest',r)



