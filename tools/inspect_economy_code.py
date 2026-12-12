"""Read-only x64 disassembly. Requires capstone (pip install capstone)."""
import argparse
from pathlib import Path
import sys
from probe import Reader,k

def main():
    ap=argparse.ArgumentParser();ap.add_argument('pid',type=int);ap.add_argument('addresses',nargs='+');ap.add_argument('--size',type=lambda x:int(x,0),default=0x180);ap.add_argument('--dependency-dir')
    args=ap.parse_args()
    if args.dependency_dir:sys.path.insert(0,args.dependency_dir)
    import capstone
    r=Reader(args.pid)
    try:
        md=capstone.Cs(capstone.CS_ARCH_X86,capstone.CS_MODE_64);md.detail=True
        rows=[]
        for raw in args.addresses:
            address=int(raw,0);rows.append('FUNCTION '+hex(address))
            for ins in md.disasm(r.read(address,args.size),address):
                text=f'{ins.address:#x}: {ins.bytes.hex():<25} {ins.mnemonic:8} {ins.op_str}'
                for operand in ins.operands:
                    if operand.type==capstone.x86.X86_OP_MEM and operand.mem.base==capstone.x86.X86_REG_RIP:
                        p=ins.address+ins.size+operand.mem.disp;text+=f' [RIP={p:#x} data={r.read(p,16).hex()}]'
                rows.append(text)
        text='\n'.join(rows);print(text)
        path=Path(__file__).resolve().parents[1]/'evidence'/('economy-disasm-'+args.addresses[0].replace('0x','')+'.txt')
        path.write_text(text,encoding='utf8')
    finally:k.CloseHandle(r.h)

if __name__=='__main__':main()
