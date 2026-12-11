import argparse, ctypes as C, os, struct, json, re, pathlib, sys, time
from ctypes import wintypes as W

k=C.WinDLL('kernel32',use_last_error=True)
k.OpenProcess.argtypes=[W.DWORD,W.BOOL,W.DWORD]; k.OpenProcess.restype=W.HANDLE
k.ReadProcessMemory.argtypes=[W.HANDLE,C.c_void_p,C.c_void_p,C.c_size_t,C.POINTER(C.c_size_t)]; k.ReadProcessMemory.restype=W.BOOL
k.CloseHandle.argtypes=[W.HANDLE]
k.QueryFullProcessImageNameW.argtypes=[W.HANDLE,W.DWORD,W.LPWSTR,C.POINTER(W.DWORD)]; k.QueryFullProcessImageNameW.restype=W.BOOL

REPO=pathlib.Path(__file__).resolve().parents[1]

def process_path(pid):
    h=k.OpenProcess(0x1000,False,pid)
    if not h: raise C.WinError(C.get_last_error())
    try:
        buf=C.create_unicode_buffer(32768); n=W.DWORD(len(buf))
        if not k.QueryFullProcessImageNameW(h,0,buf,C.byref(n)): raise C.WinError(C.get_last_error())
        return pathlib.Path(buf.value)
    finally:
        k.CloseHandle(h)

class Reader:
    def __init__(self,pid):
        self.h=k.OpenProcess(0x410,False,pid)
        if not self.h: raise C.WinError(C.get_last_error())
        self.names={}; self.pool=0
    def read(self,p,n):
        if p<0x10000: return b'\0'*n
        b=C.create_string_buffer(n); got=C.c_size_t()
        if not k.ReadProcessMemory(self.h,p,b,n,C.byref(got)) or got.value!=n: return b'\0'*n
        return b.raw
    def q(self,p): return struct.unpack('<Q',self.read(p,8))[0]
    def i(self,p): return struct.unpack('<i',self.read(p,4))[0]
    def u(self,p): return struct.unpack('<I',self.read(p,4))[0]
    def fname(self,idx):
        if idx in self.names: return self.names[idx]
        b=self.q(self.pool+16+(idx>>16)*8)
        p=b+(idx&65535)*2; h=struct.unpack('<H',self.read(p,2))[0]; n=h>>6
        if not 0<n<1024: return ''
        s=self.read(p+2,n*(2 if h&1 else 1)).decode('utf-16le' if h&1 else 'utf8',errors='replace')
        self.names[idx]=s; return s
    def name(self,p): return self.fname(self.u(p+0x18)) if p else ''
    def cls(self,p): return self.name(self.q(p+0x10))
    def props(self,cl):
        result={}; seen=set()
        while cl and cl not in seen:
            seen.add(cl); f=self.q(cl+0x50); fs=set()
            while f and f not in fs and len(fs)<1000:
                fs.add(f); name=self.fname(self.u(f+0x20)); off=self.i(f+0x44)
                if name: result.setdefault(name,off)
                f=self.q(f+0x18)
            cl=self.q(cl+0x40)
        return result

def main():
    import capstone
    ap=argparse.ArgumentParser(description='Dump UE object/FName information from a running Subnautica 2 process.')
    ap.add_argument('--pid',type=int,required=True,help='PID of Subnautica2-Win64-Shipping.exe')
    ap.add_argument('--base',default='0',help='Optional module base address (informational)')
    ap.add_argument('--game-dir',help='Directory containing ue4ss/UE4SS.log; defaults to the process directory or SN2_GAME_DIR')
    args=ap.parse_args()
    pid=args.pid; base=int(args.base,0)
    game=pathlib.Path(args.game_dir or os.environ.get('SN2_GAME_DIR') or process_path(pid).parent)
    log=(game/'ue4ss/UE4SS.log').read_text(encoding='utf8',errors='replace')
    fn=int(re.search(r'Found FName::ToString: (0x[0-9a-f]+)',log)[1],16)
    go=int(re.search(r'Found GUObjectArray: (0x[0-9a-f]+)',log)[1],16)
    r=Reader(pid); md=capstone.Cs(capstone.CS_ARCH_X86,capstone.CS_MODE_64); md.detail=True
    for ins in md.disasm(r.read(fn,200),fn):
        if ins.mnemonic=='lea' and 'rip' in ins.op_str:
            target=ins.address+ins.size+ins.operands[1].mem.disp
            b=r.q(target+16)
            if r.read(b+2,4)==b'None': r.pool=target; break
    print('POOL',hex(r.pool),'GO',hex(go),'base',hex(base),flush=True)
    if not r.pool: raise RuntimeError('Name pool validation failed')
    print('GO_RAW',r.read(go,0x60).hex(),flush=True)
    chunks=r.q(go+0x10); count=r.i(go+0x24)
    print('CHUNKS',hex(chunks),'COUNT',count,'chunk0',hex(r.q(chunks)),flush=True)
    objects=[]; tally={}
    for start in range(0,count,65536):
        block=r.q(chunks+8*(start//65536)); n=min(65536,count-start)
        data=r.read(block,n*24)
        for j in range(n):
            p=struct.unpack_from('<Q',data,j*24+8)[0]
            # UE 5.7 packs flags in low three bits and stores pointer shifted right.
            if p: objects.append((start+j,p))
    print('SAMPLES',[(i,hex(p),r.name(p),r.cls(p)) for i,p in objects[:12]],flush=True)
    classes={}; selected=[]
    for i,p in objects:
        raw=r.read(p,0x28)
        if struct.unpack_from('<i',raw,12)[0]!=i: continue
        cp=struct.unpack_from('<Q',raw,16)[0]
        if cp not in classes: classes[cp]=r.name(cp)
        cn=classes[cp]
        if any(x in cn for x in ['PlayerController','CameraManager','World','ResourceNode','SpawnedQuartz','SpawnedCopper','SpawnedTitanium','PlayerCharacter']):
            nm=r.fname(struct.unpack_from('<I',raw,24)[0])
            if nm.startswith('Default__'): continue
            selected.append({'index':i,'ptr':hex(p),'name':nm,'class':cn,'class_ptr':hex(cp)})
    print('VALID_CLASSES',len(classes),'SELECTED',len(selected),flush=True)
    print(json.dumps(selected[:70],ensure_ascii=False,indent=1),flush=True)
    wanted={}
    for cp,cn in classes.items():
        if cn in ['World','Level','BP_UWEPlayerController_C','UWEPlayerController','PlayerController','UWECameraManager','PlayerCameraManager','BP_PlayerCharacter_C','UWEPlayerCharacter','SceneComponent','CameraComponent']:
            wanted[cn]={'class_ptr':hex(cp),'props':r.props(cp)}
    print('PROPERTIES',json.dumps(wanted,ensure_ascii=False,indent=1),flush=True)
    out={'pid':pid,'base':hex(base),'pool':hex(r.pool),'objects':hex(go),'count':count,'selected':selected,'classes':wanted}
    (REPO/'evidence').mkdir(exist_ok=True)
    (REPO/'evidence/probe.json').write_text(json.dumps(out,ensure_ascii=False,indent=2),encoding='utf8')

if __name__=='__main__': main()
