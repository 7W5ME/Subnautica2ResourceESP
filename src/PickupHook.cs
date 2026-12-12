using System;
using System.Linq;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;

namespace SN2ESP {
internal sealed class X64Builder {
    readonly List<byte> bytes=new List<byte>();readonly Dictionary<string,int> labels=new Dictionary<string,int>();
    readonly List<KeyValuePair<int,string>> branches=new List<KeyValuePair<int,string>>();
    internal void Emit(params byte[] b){bytes.AddRange(b);}
    internal void U64(ulong value){bytes.AddRange(BitConverter.GetBytes(value));}
    internal void Label(string name){labels.Add(name,bytes.Count);}
    internal void Branch(byte condition,string label){if(condition==0xff)Emit(0xe9);else Emit(0x0f,condition);branches.Add(new KeyValuePair<int,string>(bytes.Count,label));Emit(0,0,0,0);}
    internal byte[] Finish(){byte[] result=bytes.ToArray();foreach(var b in branches){int target;if(!labels.TryGetValue(b.Value,out target))throw new InvalidOperationException("Missing x64 label");BitConverter.GetBytes(target-b.Key-4).CopyTo(result,b.Key);}return result;}
}
// Intercepts only the AddItem CALL inside PickupItemAndGetID. The storage's
// per-item constructor resets Count to one, so changing the temporary Count
// does not grant extra items. Repeat the normal capacity-checked add instead.
internal sealed class PickupHook:IDisposable {
    readonly Reader r;readonly int pid;readonly ulong site,constructor;
    readonly byte[] original;byte[] replacement;ulong allocation;bool installed;
    internal ulong Data {get{return allocation==0?0:allocation+4096;}}
    internal PickupHook(Reader reader,int process,ulong callSite,ulong itemConstructor){r=reader;pid=process;site=callSite;constructor=itemConstructor;original=r.Read(site,5);if(original[0]!=0xe8)throw new InvalidOperationException("Pickup CALL mismatch");}
    internal static byte[] BuildStub(ulong data,ulong function){
        X64Builder b=new X64Builder();
        b.Emit(0x49,0xba);b.U64(data);                       // mov r10,data
        b.Emit(0xf0,0x41,0xff,0x42,0x20);                  // lock inc ActiveCalls
        b.Emit(0x48,0x81,0xec,0xb8,0,0,0);                // shadow, saved args, scratch GUID and item copy
        b.Emit(0x48,0x89,0x4c,0x24,0x20);                 // inventory
        b.Emit(0x48,0x89,0x54,0x24,0x28);                 // source item (never modified)
        b.Emit(0x4c,0x89,0x44,0x24,0x30);                 // original add flag
        b.Emit(0x4c,0x89,0x4c,0x24,0x38);                 // first output GUID
        b.Emit(0xc7,0x44,0x24,0x48,0x01,0,0,0);          // target count, fail-closed default
        b.Emit(0xc7,0x44,0x24,0x4c,0,0,0,0);             // successful adds
        b.Emit(0x41,0x83,0x7a,0x0c,0x01);b.Branch(0x85,"first");
        b.Emit(0x49,0x3b,0x0a);b.Branch(0x85,"first");    // local inventory only
        b.Emit(0x48,0x8b,0x52,0x20);                      // source item's type
        b.Emit(0x41,0x8b,0x42,0x10,0x85,0xc0);b.Branch(0x8e,"first");
        b.Emit(0x4d,0x8d,0x5a,0x40);
        b.Label("type_loop");b.Emit(0x49,0x39,0x13);b.Branch(0x84,"eligible");
        b.Emit(0x49,0x83,0xc3,0x08,0xff,0xc8);b.Branch(0x85,"type_loop");b.Branch(0xff,"first");
        b.Label("eligible");b.Emit(0x41,0x8b,0x42,0x08,0x83,0xf8,0x02);b.Branch(0x8c,"first");
        b.Emit(0x83,0xf8,0x64);b.Branch(0x8f,"first");    // bound even if data is corrupt
        b.Emit(0x89,0x44,0x24,0x48);
        b.Label("first");
        b.Emit(0x48,0x8b,0x4c,0x24,0x20,0x48,0x8b,0x54,0x24,0x28);
        b.Emit(0x4c,0x8b,0x44,0x24,0x30,0x4c,0x8b,0x4c,0x24,0x38);
        b.Emit(0x48,0xb8);b.U64(function);b.Emit(0xff,0xd0);
        b.Emit(0x48,0x89,0x44,0x24,0x40);                 // preserve original return, even on extra failure
        b.Emit(0x84,0xc0);b.Branch(0x84,"done");
        b.Emit(0xff,0x44,0x24,0x4c);
        b.Label("repeat");
        b.Emit(0x8b,0x44,0x24,0x4c,0x3b,0x44,0x24,0x48);b.Branch(0x8d,"record");
        b.Emit(0x49,0xba);b.U64(data);
        b.Emit(0x41,0x83,0x7a,0x0c,0x01);b.Branch(0x85,"record"); // shutdown cancels extras
        b.Emit(0x48,0x8b,0x54,0x24,0x28,0x4c,0x8d,0x5c,0x24,0x60);
        for(byte offset=0;offset<64;offset+=16){b.Emit(0x0f,0x10,0x42,offset,0x41,0x0f,0x11,0x43,offset);} // borrow source state, never destroy it
        b.Emit(0xb8,1,0,0,0,0xf0,0x49,0x0f,0xc1,0x42,0x28); // atomic allocation-unique GUID sequence
        b.Emit(0x49,0x89,0x43,0x10,0x49,0x8b,0x42,0x30,0x49,0x89,0x43,0x18);
        b.Emit(0x48,0x8b,0x4c,0x24,0x20,0x48,0x8b,0x54,0x24,0x28);
        b.Emit(0x48,0x8d,0x54,0x24,0x60);                 // independent item GUID; original type/state retained
        b.Emit(0x4c,0x8b,0x44,0x24,0x30,0x4c,0x8d,0x4c,0x24,0x50); // scratch output: preserve first GUID
        b.Emit(0x48,0xb8);b.U64(function);b.Emit(0xff,0xd0);
        b.Emit(0x84,0xc0);b.Branch(0x84,"record");         // native capacity check failed
        b.Emit(0xff,0x44,0x24,0x4c);b.Branch(0xff,"repeat");
        b.Label("record");b.Emit(0x83,0x7c,0x24,0x48,0x01);b.Branch(0x8e,"done");
        b.Emit(0x49,0xba);b.U64(data);
        b.Emit(0x41,0xc7,0x42,0x18,0x01,0,0,0);
        b.Emit(0x8b,0x44,0x24,0x4c,0x41,0x89,0x42,0x1c); // successful native adds, not temporary Count
        b.Emit(0xf0,0x41,0xff,0x42,0x14);                 // lock inc hits
        b.Label("done");b.Emit(0x49,0xba);b.U64(data);b.Emit(0xf0,0x41,0xff,0x4a,0x20);
        b.Emit(0x48,0x8b,0x44,0x24,0x40,0x48,0x81,0xc4,0xb8,0,0,0,0xc3);
        return b.Finish();
    }
    static ulong AddRelative(ulong origin,int displacement){return (ulong)((long)origin+displacement);}
    internal static int Find(byte[] bytes,byte?[] pattern){
        for(int i=0;i<=bytes.Length-pattern.Length;i++){bool match=true;for(int j=0;j<pattern.Length;j++)if(pattern[j].HasValue&&bytes[i+j]!=pattern[j].Value){match=false;break;}if(match)return i;}return -1;
    }
    internal static PickupHook Resolve(Reader r,int pid,ulong pickupNative){
        byte[] wrapper=r.Read(pickupNative,0x100);
        int at=Find(wrapper,new byte?[]{0xe8,null,null,null,null,0x48,0x8b,0x5c,0x24,0x40,0x88,0x06});
        if(at<0)throw new InvalidOperationException("拾取函数版本未匹配（wrapper）");
        ulong forward=AddRelative(pickupNative+(ulong)at+5,BitConverter.ToInt32(wrapper,at+1));
        byte[] f=r.Read(forward,0x50);at=Find(f,new byte?[]{0xe8,null,null,null,null,0x48,0x83,0xc4,0x38,0xc3});
        if(at<0)throw new InvalidOperationException("拾取函数版本未匹配（forward）");
        ulong core=AddRelative(forward+(ulong)at+5,BitConverter.ToInt32(f,at+1));
        byte[] code=r.Read(core,0x500);
        at=Find(code,new byte?[]{0x4c,0x8d,0x4c,0x24,0x60,0x4d,0x8b,0xc7,0x48,0x8d,0x54,0x24,0x50,0x48,0x8d,0x4d,0xa0,0xe8,null,null,null,null,0x4c,0x8b,0x4d,0x50,0x48,0x8d,0x55,0xa0,0x44,0x0f,0xb6,0x45,0x58,0x49,0x8b,0xcd});
        if(at<0)throw new InvalidOperationException("拾取函数版本未匹配（quantity site）");
        ulong constructionSite=core+(ulong)at+17,ctor=AddRelative(constructionSite+5,BitConverter.ToInt32(code,at+18));
        if(Find(r.Read(ctor,0x90),new byte?[]{0xc7,0x43,0x28,0x01,0,0,0})<0)throw new InvalidOperationException("拾取数量结构未匹配");
        int addOffset=at+38;
        if(code[addOffset]!=0xe8||code[addOffset+5]!=0x84||code[addOffset+6]!=0xc0)throw new InvalidOperationException("拾取入包调用未匹配");
        ulong site=core+(ulong)addOffset,add=AddRelative(site+5,BitConverter.ToInt32(code,addOffset+1));
        if(Find(r.Read(add,0x60),new byte?[]{0x4c,0x8b,0xf2})<0)throw new InvalidOperationException("拾取入包函数未匹配");
        Files.Log("pickup native-add site=0x"+site.ToString("X")+" original="+BitConverter.ToString(r.Read(site,5))+" add=0x"+add.ToString("X"));
        return new PickupHook(r,pid,site,add);
    }
    // Freeze briefly, reject executing call/stub spans, patch, and always resume every acquired thread.
    bool ChangeCall(byte[] expected,byte[] desired,bool release){
        List<IntPtr> suspended=new List<IntPtr>();IntPtr snapshot=IntPtr.Zero,raw=IntPtr.Zero;
        try {
            snapshot=Native.CreateToolhelp32Snapshot(4,0);if(snapshot==new IntPtr(-1))return false;
            Native.THREADENTRY e=new Native.THREADENTRY{Size=(uint)Marshal.SizeOf(typeof(Native.THREADENTRY))};
            List<uint> ids=new List<uint>();if(Native.Thread32First(snapshot,ref e))do{if(e.Owner==(uint)pid)ids.Add(e.Id);}while(Native.Thread32Next(snapshot,ref e));
            if(ids.Count==0)return false;
            foreach(uint id in ids){IntPtr t=Native.OpenThread(0x4a,false,id);if(t==IntPtr.Zero)return false;if(Native.SuspendThread(t)==uint.MaxValue){Native.CloseHandle(t);return false;}suspended.Add(t);}
            raw=Marshal.AllocHGlobal(0x4e0);IntPtr aligned=new IntPtr((raw.ToInt64()+15)&~15L);
            foreach(IntPtr t in suspended){Marshal.WriteInt32(aligned,0x30,0x100001);if(!Native.GetThreadContext(t,aligned))return false;ulong rip=(ulong)Marshal.ReadInt64(aligned,0xf8);if(rip>=site&&rip<site+5)return false;if(release&&rip>=allocation&&rip<allocation+4096)return false;}
            if(release&&r.I(Data+32)!=0)return false;
            if(!r.Read(site,5).SequenceEqual(expected))throw new InvalidOperationException("拾取调用点已被其他代码修改");
            uint old;if(!Native.VirtualProtectEx(r.Handle,(IntPtr)(long)site,(UIntPtr)5,0x40,out old))throw new Win32Exception();
            bool ok;
            try{ok=r.WBytes(site,desired)&&Native.FlushInstructionCache(r.Handle,(IntPtr)(long)site,(UIntPtr)5);if(!ok){r.WBytes(site,expected);Native.FlushInstructionCache(r.Handle,(IntPtr)(long)site,(UIntPtr)5);}}
            finally{uint unused;Native.VirtualProtectEx(r.Handle,(IntPtr)(long)site,(UIntPtr)5,old,out unused);}
            if(!ok)throw new InvalidOperationException("拾取调用点写入失败");
            return true;
        } finally {for(int i=suspended.Count-1;i>=0;i--){Native.ResumeThread(suspended[i]);Native.CloseHandle(suspended[i]);}if(raw!=IntPtr.Zero)Marshal.FreeHGlobal(raw);if(snapshot!=IntPtr.Zero&&snapshot!=new IntPtr(-1))Native.CloseHandle(snapshot);}
    }
    void Allocate(){
        ulong aligned=site&~0xffffUL;
        for(ulong distance=0x10000;distance<0x70000000;distance+=0x10000){
            foreach(long address in new[]{(long)aligned+(long)distance,(long)aligned-(long)distance}){
                if(address<65536||address>0x7ffffffe0000)continue;
                IntPtr p=Native.VirtualAllocEx(r.Handle,new IntPtr(address),(UIntPtr)8192,0x3000,4);
                if(p!=IntPtr.Zero){allocation=(ulong)p.ToInt64();return;}
            }
        }
        throw new InvalidOperationException("未找到拾取倍率所需的邻近内存页");
    }
    internal void Enable(ulong inventory,int multiplier,ulong[] allowed){
        if(allowed.Length>480)throw new InvalidOperationException("资源类型列表超出容量");
        if(allocation==0){
            Allocate();byte[] stub=BuildStub(Data,constructor);uint old;
            if(!r.WBytes(Data+40,Guid.NewGuid().ToByteArray()))throw new InvalidOperationException("拾取物品ID初始化失败");
            if(!r.WBytes(allocation,stub)||!Native.VirtualProtectEx(r.Handle,(IntPtr)(long)allocation,(UIntPtr)4096,0x20,out old)||!Native.FlushInstructionCache(r.Handle,(IntPtr)(long)allocation,(UIntPtr)stub.Length))throw new InvalidOperationException("拾取倍率初始化失败");
            long delta=(long)allocation-(long)site-5;if(delta<int.MinValue||delta>int.MaxValue)throw new InvalidOperationException("拾取调用距离越界");
            replacement=new byte[5];replacement[0]=0xe8;BitConverter.GetBytes((int)delta).CopyTo(replacement,1);
        }
        Disable();
        if(r.I(Data+32)!=0)throw new InvalidOperationException("拾取操作处理中，等待下次更新");
        byte[] header=new byte[20+allowed.Length*8+44];BitConverter.GetBytes(inventory).CopyTo(header,0);BitConverter.GetBytes(multiplier).CopyTo(header,8);BitConverter.GetBytes(allowed.Length).CopyTo(header,16);
        for(int i=0;i<allowed.Length;i++)BitConverter.GetBytes(allowed[i]).CopyTo(header,64+i*8);
        // Preserve counters and active-call state while updating configuration.
        if(!r.WBytes(Data,header.Take(20).ToArray())||!r.WBytes(Data+64,header.Skip(64).ToArray()))throw new InvalidOperationException("拾取倍率配置写入失败");
        if(!installed){if(!ChangeCall(original,replacement,false))throw new InvalidOperationException("等待拾取线程空闲");installed=true;}
        if(!r.WInt(Data+12,1))throw new InvalidOperationException("拾取倍率开关写入失败");
    }
    internal void Disable(){if(allocation!=0)r.WInt(Data+12,0);}
    internal int Hits {get{return Data==0?0:r.I(Data+20);}}
    internal int LastBefore {get{return Data==0?0:r.I(Data+24);}}
    internal int LastAfter {get{return Data==0?0:r.I(Data+28);}}
    internal bool Enabled {get{return installed&&r.I(Data+12)==1;}}
    internal object Evidence {get{return new{site="0x"+site.ToString("X"),original=BitConverter.ToString(original),current=BitConverter.ToString(r.Read(site,5)),code_page="0x"+allocation.ToString("X"),data_page="0x"+Data.ToString("X"),active_calls=Data==0?0:r.I(Data+32)};}}
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate ulong TestAdd(ulong inventory,ulong item,ulong flag,ulong output);
    internal static void SelfTest(){
        using(Reader memory=new Reader((int)Native.GetCurrentProcessId())){
            IntPtr page=Native.VirtualAllocEx(memory.Handle,IntPtr.Zero,(UIntPtr)8192,0x3000,4);if(page==IntPtr.Zero)throw new Win32Exception();
            try {
                ulong start=(ulong)page.ToInt64(),data=start+4096,output=data+512,inventory=data+640,type=data+768,item=data+896;
                int calls=0,units=0,capacity=1000;bool badArgs=false,disableOnFirst=false;HashSet<string> ids=new HashSet<string>();
                TestAdd native=delegate(ulong inv,ulong source,ulong flag,ulong result){
                    calls++;if(inv!=inventory||flag!=0x81||(calls==1&&source!=item)||memory.Q(source+32)!=type){badArgs=true;return 0;}
                    if(!ids.Add(BitConverter.ToString(memory.Read(source+16,16)))){badArgs=true;return 0;}
                    byte[] borrowed=memory.Read(source,64),originalSource=memory.Read(item,64);for(int i=0;i<64;i++)if((i<16||i>=32)&&borrowed[i]!=originalSource[i]){badArgs=true;return 0;}
                    if(units>=capacity)return 0;
                    units++;memory.WBytes(result,Enumerable.Repeat((byte)units,16).ToArray());
                    if(disableOnFirst)memory.WInt(data+12,0);
                    return 0x123400000001UL;
                };
                byte[] stub=BuildStub(data,(ulong)Marshal.GetFunctionPointerForDelegate(native).ToInt64());memory.WBytes(start,stub);
                Files.WriteJson("evidence/pickup-stub-bytes.json",new{code=BitConverter.ToString(stub),length=stub.Length,mode="capacity_checked_native_add"});
                byte[] state=new byte[80];BitConverter.GetBytes(inventory).CopyTo(state,0);BitConverter.GetBytes(5).CopyTo(state,8);BitConverter.GetBytes(1).CopyTo(state,12);BitConverter.GetBytes(1).CopyTo(state,16);Guid.NewGuid().ToByteArray().CopyTo(state,40);BitConverter.GetBytes(type).CopyTo(state,64);memory.WBytes(data,state);
                byte[] sentinel=Enumerable.Repeat((byte)0xa5,64).ToArray();memory.WBytes(item,sentinel);memory.WBytes(item+32,BitConverter.GetBytes(type));byte[] sourceBefore=memory.Read(item,64);
                uint old;if(!Native.VirtualProtectEx(memory.Handle,page,(UIntPtr)4096,0x20,out old)||!Native.FlushInstructionCache(memory.Handle,page,(UIntPtr)4096))throw new Win32Exception();
                TestAdd call=(TestAdd)Marshal.GetDelegateForFunctionPointer(page,typeof(TestAdd));
                Action<int,int,string> check=delegate(int wanted,int wantedCalls,string text){
                    calls=units=0;ids.Clear();memory.WBytes(output,Enumerable.Repeat((byte)0xa5,32).ToArray());
                    ulong result=call(inventory,item,0x81,output);
                    if(result!=(wanted>0?0x123400000001UL:0)||units!=wanted||calls!=wantedCalls||badArgs||memory.I(data+32)!=0||!memory.Read(item,64).SequenceEqual(sourceBefore)||memory.Read(output+16,16).Any(x=>x!=0xa5)||(wanted>0&&memory.Read(output,16).Any(x=>x!=1)))throw new InvalidOperationException("Pickup stub test: "+text);
                };
                check(5,5,"native add five times, original GUID / arguments / return preserved");
                memory.WInt(data+12,0);check(1,1,"disabled is vanilla");
                memory.WInt(data+12,1);memory.WBytes(data,BitConverter.GetBytes(inventory+8));check(1,1,"other inventory excluded");
                memory.WBytes(data,BitConverter.GetBytes(inventory));memory.WBytes(data+64,BitConverter.GetBytes(type+8));check(1,1,"nonresource excluded");
                memory.WBytes(data+64,BitConverter.GetBytes(type));memory.WInt(data+8,100);check(100,100,"custom multiplier");
                capacity=3;check(3,4,"partial capacity stops at failed add");
                int hits=memory.I(data+20);capacity=0;check(0,1,"first add failed: preserve failure, no extras");if(memory.I(data+20)!=hits)throw new InvalidOperationException("Failed pickup counted as success");
                capacity=1000;disableOnFirst=true;check(1,1,"shutdown cancels remaining adds");disableOnFirst=false;memory.WInt(data+12,1);
                memory.WInt(data+8,1);check(1,1,"one is vanilla");memory.WInt(data+8,101);check(1,1,"corrupt multiplier fails closed");
                if(memory.I(data+20)!=4||memory.I(data+24)!=1||memory.I(data+28)!=1)throw new InvalidOperationException("Pickup counters failed");
                GC.KeepAlive(native);
                Files.WriteJson("evidence/pickup-stub-selftest.json",new{passed=true,mode="capacity_checked_native_add",checks=new[]{"Win64 ABI / arguments / full return value","five successful native adds","disabled vanilla add","other players excluded","nonresource excluded","100 native adds","partial capacity / failed add stops repetition","initial failure: no extras / no success event","shutdown cancels extras","1x and corrupt multiplier: vanilla","source item unchanged / borrowed state preserved","independent GUID per extra item","first GUID and adjacent output bytes preserved","active-call count balanced","successful-add counters"}});
            } finally {Native.VirtualFreeEx(memory.Handle,page,UIntPtr.Zero,0x8000);}
        }
    }
    public void Dispose(){
        if(allocation==0)return;Disable();bool safe=!installed;
        for(int i=0;installed&&i<30;i++){try{if(ChangeCall(replacement,original,true)){installed=false;safe=true;break;}}catch(Exception e){Files.Log("pickup detach: "+e.Message);break;}Thread.Sleep(10);}
        if(safe){bool freed=Native.VirtualFreeEx(r.Handle,(IntPtr)(long)allocation,UIntPtr.Zero,0x8000);Files.Log("pickup detached: site=0x"+site.ToString("X")+" original="+BitConverter.ToString(r.Read(site,5))+" allocation_freed="+freed);allocation=0;}
        else Files.Log("pickup stub left disabled for an in-flight call; memory will be reclaimed when game exits");
    }
}
}
