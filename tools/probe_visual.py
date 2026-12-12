"""Read-only live rendering-property inventory. Writes evidence inside the project."""
import ctypes as C
import json
from pathlib import Path
import struct
import sys
from ctypes import wintypes as W
from probe import Reader, k

def module_base(pid):
    api=C.WinDLL('psapi',use_last_error=True)
    api.EnumProcessModulesEx.argtypes=[W.HANDLE,C.POINTER(C.c_void_p),W.DWORD,C.POINTER(W.DWORD),W.DWORD]
    api.EnumProcessModulesEx.restype=W.BOOL
    h=k.OpenProcess(0x410,False,pid)
    if not h: raise C.WinError(C.get_last_error())
    try:
        modules=(C.c_void_p*1)(); needed=W.DWORD()
        if not api.EnumProcessModulesEx(h,modules,C.sizeof(modules),C.byref(needed),3): raise C.WinError(C.get_last_error())
        return modules[0]
    finally: k.CloseHandle(h)

def main():
    k.CreateToolhelp32Snapshot.argtypes = [W.DWORD, W.DWORD]
    k.CreateToolhelp32Snapshot.restype = W.HANDLE
    k.Module32FirstW.argtypes = [W.HANDLE, C.c_void_p]
    k.Module32NextW.argtypes = [W.HANDLE, C.c_void_p]
    pid = int(sys.argv[1])
    r = Reader(pid)
    try:
        base = module_base(pid)
        for pool, objects in [(0xc43ee00,0xc50d250),(0xc445e00,0xc514250)]:
            r.pool = base + pool
            r.names.clear()
            if r.fname(0) == 'None':
                go = base + objects
                break
        else:
            raise RuntimeError('Unsupported layout')
        count = r.i(go+0x24)
        assert 1000 < count < 5000000
        chunks = r.q(go+0x10)
        classes, examples, structs = {}, {}, {}
        for start in range(0,count,65536):
            data = r.read(r.q(chunks+8*(start//65536)), min(65536,count-start)*24)
            for j in range(len(data)//24):
                o = struct.unpack_from('<Q',data,j*24+8)[0]
                if o < 65536: continue
                raw = r.read(o,40)
                if struct.unpack_from('<i',raw,12)[0] != start+j: continue
                cp = struct.unpack_from('<Q',raw,16)[0]
                cn = r.name(cp)
                if cn in ('ScriptStruct','Class'):
                    name = r.name(o)
                    if name in ('PostProcessSettings','UnderwaterPostProcessSettings','WeightedBlendables','WeightedBlendable','Engine','GameEngine'): structs[name] = o
                if any(t.lower() in cn.lower() for t in ('Fog','PostProcess','CameraComponent','Water','Biome','CameraManager','LocalPlayer','GameViewport','GameEngine')):
                    if cp not in classes: classes[cp] = {'class':cn,'props':r.props(cp)}
                    name = r.name(o)
                    if not name.startswith('Default__') and not (r.u(o+8)&0x30):
                        examples.setdefault(cn,[])
                        if len(examples[cn]) < 6:
                            values = {}
                            for n,off in classes[cp]['props'].items():
                                if any(t.lower() in n.lower() for t in ('fog','exposure','brightness','gamma','postprocess','underwater','scatter','absorp')):
                                    rawvalue=r.read(o+off,16)
                                    values[n]={'offset':hex(off),'raw':rawvalue.hex(),'float':struct.unpack_from('<f',rawvalue)[0]}
                            examples[cn].append({'object':hex(o),'name':name,'values':values})
        for name,p in structs.items():
            classes[p]={'class':name,'props':r.props(p)}
        metadata={}
        for name,p in structs.items():
            if name not in ('PostProcessSettings','UnderwaterPostProcessSettings','WeightedBlendables','WeightedBlendable'): continue
            fields=[]; f=r.q(p+0x50); seen=set()
            while f>65536 and f not in seen:
                seen.add(f)
                fields.append({'name':r.fname(r.u(f+0x20)),'type':r.fname(r.u(r.q(f+8))),'offset':r.i(f+0x44),'size':r.i(f+0x40),'meta':r.read(f+0x70,16).hex()})
                f=r.q(f+0x18)
            metadata[name]=fields
        out={'pid':pid,'base':hex(base),'classes':list(classes.values()),'examples':examples,'metadata':metadata}
        path=Path(__file__).resolve().parents[1]/'evidence'/'visual-probe.json'
        path.write_text(json.dumps(out,ensure_ascii=False,indent=2,allow_nan=True),encoding='utf8')
        print('EVIDENCE',path)
        for entry in classes.values():
            print(entry['class'], {n:hex(off) for n,off in entry['props'].items() if any(t.lower() in n.lower() for t in ('fog','exposure','brightness','gamma','postprocess','underwater','scatter','absorp','bloom','motionblur','vignette'))})
        print('LIVE_COUNTS', {n:len(v) for n,v in examples.items()})
    finally:
        k.CloseHandle(r.h)

if __name__ == '__main__':
    main()
