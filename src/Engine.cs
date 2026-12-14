using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace SN2ESP {
internal struct BoolField {
    internal int Offset;internal byte Mask;
    internal bool IsSet(byte value){return Mask!=0&&(value&Mask)!=0;}
}
internal sealed class Reader:IDisposable {
    internal IntPtr Handle; internal ulong Pool,Objects; internal int Count;
    readonly Dictionary<uint,string> names=new Dictionary<uint,string>();
    readonly Dictionary<ulong,string> classes=new Dictionary<ulong,string>();
    readonly Dictionary<ulong,Dictionary<string,int>> properties=new Dictionary<ulong,Dictionary<string,int>>();
    readonly Dictionary<ulong,Dictionary<string,BoolField>> boolFields=new Dictionary<ulong,Dictionary<string,BoolField>>();
    readonly Dictionary<int,ulong> chunks=new Dictionary<int,ulong>();
    internal Reader(int pid) { Handle=Native.OpenProcess(0x438,false,pid);if(Handle==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(); }
    internal byte[] Read(ulong address,int size) {
        byte[] b=new byte[size];if(address<65536 || address>0x7fffffffffffUL) return b;
        UIntPtr got; if(!Native.ReadProcessMemory(Handle,(IntPtr)(long)address,b,(UIntPtr)size,out got) || got.ToUInt64()!=(ulong)size) Array.Clear(b,0,size);
        return b;
    }
    internal bool TryRead(ulong address,int size,out byte[] bytes) {
        bytes=new byte[size];UIntPtr got;
        return address>=65536&&address<=0x7fffffffffffUL&&Handle!=IntPtr.Zero&&Native.ReadProcessMemory(Handle,(IntPtr)(long)address,bytes,(UIntPtr)size,out got)&&got.ToUInt64()==(ulong)size;
    }
    internal ulong Q(ulong p) { return BitConverter.ToUInt64(Read(p,8),0); }
    internal int I(ulong p) { return BitConverter.ToInt32(Read(p,4),0); }
    internal uint U(ulong p) { return BitConverter.ToUInt32(Read(p,4),0); }
    internal bool WInt(ulong p,int value) {
        byte[] b=BitConverter.GetBytes(value);UIntPtr written;
        return Native.WriteProcessMemory(Handle,(IntPtr)(long)p,b,(UIntPtr)b.Length,out written)&&written.ToUInt64()==(ulong)b.Length;
    }
    internal bool WFloat(ulong p,float value) {
        byte[] b=BitConverter.GetBytes(value);UIntPtr written;
        return Native.WriteProcessMemory(Handle,(IntPtr)(long)p,b,(UIntPtr)b.Length,out written)&&written.ToUInt64()==(ulong)b.Length;
    }
    internal bool WBytes(ulong p,byte[] b) {
        UIntPtr written;
        return Native.WriteProcessMemory(Handle,(IntPtr)(long)p,b,(UIntPtr)b.Length,out written)&&written.ToUInt64()==(ulong)b.Length;
    }
    internal bool WVec3(ulong p,V3 value) {
        byte[] b=new byte[24];
        BitConverter.GetBytes(value.X).CopyTo(b,0);
        BitConverter.GetBytes(value.Y).CopyTo(b,8);
        BitConverter.GetBytes(value.Z).CopyTo(b,16);
        UIntPtr written;
        return Native.WriteProcessMemory(Handle,(IntPtr)(long)p,b,(UIntPtr)24,out written)&&written.ToUInt64()==24;
    }
    internal V3 Vec(ulong p) { byte[] b=Read(p,24);return new V3(BitConverter.ToDouble(b,0),BitConverter.ToDouble(b,8),BitConverter.ToDouble(b,16)); }
    internal string NameIndex(uint idx) {
        string text;if(names.TryGetValue(idx,out text))return text;
        if((idx>>16)>8191)return "";
        ulong block=Q(Pool+16+8*(idx>>16));if(block==0)return "";
        ulong entry=block+2*(idx&65535);ushort h=BitConverter.ToUInt16(Read(entry,2),0);int len=h>>6;
        if(len<1||len>1023)return "";
        text=((h&1)!=0 ? Encoding.Unicode:Encoding.UTF8).GetString(Read(entry+2,len*((h&1)!=0?2:1)));
        names[idx]=text;return text;
    }
    internal string Name(ulong o) { return o==0 ? "":NameIndex(U(o+0x18)); }
    internal string ClassName(ulong cp) { string n;if(!classes.TryGetValue(cp,out n))classes[cp]=n=Name(cp);return n; }
    internal Dictionary<string,int> Props(ulong cp) {
        Dictionary<string,int> d;if(properties.TryGetValue(cp,out d))return d;
        d=new Dictionary<string,int>();Dictionary<string,BoolField> bools=new Dictionary<string,BoolField>();HashSet<ulong> seen=new HashSet<ulong>();ulong c=cp;
        while(c>65536 && seen.Add(c) && seen.Count<100) {
            ulong f=Q(c+0x50);HashSet<ulong> fields=new HashSet<ulong>();
            while(f>65536 && fields.Add(f) && fields.Count<2000) {
                byte[] b=Read(f,0x48);string n=NameIndex(BitConverter.ToUInt32(b,0x20));int off=BitConverter.ToInt32(b,0x44);
                if(n.Length>0 && off>=0 && off<0x20000 && !d.ContainsKey(n))d[n]=off;
                if(n.Length>0&&!bools.ContainsKey(n)&&NameIndex(U(Q(f+8)))=="BoolProperty"){
                    byte[] meta=Read(f+0x70,4);bools[n]=new BoolField{Offset=off+meta[1],Mask=meta[3]};
                }
                f=BitConverter.ToUInt64(b,0x18);
            }
            c=Q(c+0x40);
        }
        properties[cp]=d;boolFields[cp]=bools;return d;
    }
    internal int Offset(ulong cp,string name,int fallback) { int v;return Props(cp).TryGetValue(name,out v)?v:fallback; }
    internal bool Bool(ulong obj,ulong cp,string name){Props(cp);BoolField field;return boolFields[cp].TryGetValue(name,out field)&&field.IsSet(Read(obj+(ulong)field.Offset,1)[0]);}
    internal bool TryBoolField(ulong cp,string name,out BoolField field){Props(cp);return boolFields[cp].TryGetValue(name,out field);}
    internal void ResetNames(){names.Clear();classes.Clear();properties.Clear();boolFields.Clear();}
    internal void RefreshObjects() {
        Count=I(Objects+0x24);if(Count<1000 || Count>5000000)throw new InvalidDataException("对象表校验失败");
        ulong list=Q(Objects+0x10);chunks.Clear();
        int n=(Count+65535)/65536;byte[] b=Read(list,n*8);
        for(int i=0;i<n;i++)chunks[i]=BitConverter.ToUInt64(b,i*8);
    }
    internal bool Valid(ulong p,int index) {
        ulong chunk;if(index<0||index>=Count||!chunks.TryGetValue(index>>16,out chunk))return false;
        return Q(chunk+(ulong)(index&65535)*24+8)==p && I(p+12)==index;
    }
    internal IEnumerable<ulong> AllObjects() {
        RefreshObjects();
        foreach(KeyValuePair<int,ulong> pair in chunks) {
            int n=Math.Min(65536,Count-pair.Key*65536);byte[] b=Read(pair.Value,n*24);
            for(int j=0;j<n;j++) { ulong p=BitConverter.ToUInt64(b,j*24+8);if(p>65536)yield return p; }
        }
    }
    public void Dispose() { if(Handle!=IntPtr.Zero){Native.CloseHandle(Handle);Handle=IntPtr.Zero;} }
}
internal sealed class Engine:IDisposable {
    internal static int TargetPid;
    readonly Func<Settings> getSettings;
    volatile bool stop,forceScan;
    internal volatile Frame Latest=new Frame();
    internal int ScanRefreshMs{get{return scanRefreshMs;}}
    internal int ScanLoopMs{get{return scanLoopMs;}}
    Thread thread;Reader r;int pid;IntPtr gameWindow;
    VisualEnhancer visuals;
    EconomyFeatures economy;int pendingEconomyVerification;
    internal void RequestEconomyVerification(){Interlocked.Exchange(ref pendingEconomyVerification,1);}
    int pendingVisualVerification;
    internal void RequestVisualVerification(){Interlocked.Exchange(ref pendingVisualVerification,1);}
    MovementFeatures movement;int pendingMovementVerification;
    internal void RequestMovementVerification(){Interlocked.Exchange(ref pendingMovementVerification,1);}
    InteractionFeatures interactions;int pendingLongArmVerification;
    internal void RequestLongArmVerification(){Interlocked.Exchange(ref pendingLongArmVerification,1);}
    AutoPickupFeatures autoPickup;
    ulong pc,pawn,cam,world;
    int pcIndex,pcCamera=0x390,pcPawn=0x318,rootOffset=0x1c0,cacheOffset=0x1580,levelsOffset=0x1c8;
    struct StorageRef { public ulong Ptr; public int Offset; }
    readonly List<StorageRef> storages=new List<StorageRef>();
    HashSet<int> filledInventories; bool storageDirty;
    long nextStorageDiscover;
    ulong backpackPtr,backpackClass,backpackPawn,backpackContainerField;int backpackMaxOffset,backpackId;
    int pendingCapacity,knownCapacity,knownContainerCapacity,knownTarget,baselineCapacity,baselineContainerCapacity;bool customApplied;string backpackStatus="";
    long nextCapacityRead,nextCapacityAuto;
    ulong healthSet,survivalSet;long nextAttributeDiscover,nextAttributeSync,nextBatterySync;
    bool godApplied,foodApplied,waterApplied,suffocationApplied;
    float playerHealth,playerMaxHealth,playerOxygen,playerMaxOxygen,playerFood,playerWater;
    int energyObjects;string attributeStatus="",batteryStatus="";
    readonly HashSet<ulong> energyPtrs=new HashSet<ulong>();
    long nextEnergyDiscover;ulong energyPawn;
    long nextTeammateRefresh;
    V3 tpTarget;DateTime tpUntil;bool tpActive;
    static readonly DateTime Epoch=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
    static long NowMs(){return (long)(DateTime.UtcNow-Epoch).TotalMilliseconds;}
    Resource[] tracked=new Resource[0];int actorCount,levelCount,scanMs,scanRefreshMs,scanLoopMs,filteredGathered,filteredHidden,filteredOpened,filteredEmpty,filteredUsed,filteredUnlocked;
    HashSet<string> unlockedBlueprints=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    ulong recipesVm;long nextUnlockRefresh;
    internal string[] TechTrace=new string[0];
    internal string[] CatalogClasses=new string[0];internal int CatalogSeeded,CatalogManifest;
    internal string[] TechCatalog=new string[0];
    internal Teammate[] Teammates=new Teammate[0];
    internal MapPoint[] SeededMap=new MapPoint[0];
    internal Poi[] MapPois=new Poi[0];
    internal MapRegion[] MapRegions=new MapRegion[0];
    static readonly Regex SeededClassPattern=new Regex("BP_[A-Za-z0-9_]+?_C(?=_|$)");
    string lastError="";
    internal Engine(Func<Settings> getter) {getSettings=getter;LoadMapLayers();}
    internal void Start() { thread=new Thread(Loop);thread.IsBackground=true;thread.Name="SN2 resource reader";thread.Start(); }
    void LoadMapLayers(){
        try {
            string dir=AppDomain.CurrentDomain.BaseDirectory;
            string path=Path.Combine(dir,"data","pois.json");
            if(File.Exists(path)) {
                PoiFile file=Files.Json.Deserialize<PoiFile>(File.ReadAllText(path));
                if(file!=null&&file.Pois!=null)MapPois=file.Pois;
            }
            path=Path.Combine(dir,"data","regions.json");
            if(File.Exists(path)) {
                RegionFile file=Files.Json.Deserialize<RegionFile>(File.ReadAllText(path));
                if(file!=null&&file.Regions!=null)MapRegions=file.Regions;
            }
            Files.Log("map layers: pois="+MapPois.Length+" regions="+MapRegions.Length);
        } catch(Exception e) { Files.Log("map layers: "+e.Message); }
    }
    internal void Rescan() {forceScan=true;}
    internal ulong PlayerPawnPtr { get { return pawn; } }
    internal InventoryInfo[] InspectInventories() {
        if(r==null)Attach();
        List<InventoryInfo> list=new List<InventoryInfo>();
        foreach(ulong o in r.AllObjects()) {
            if(o<65536)continue;
            ulong cp;try{cp=r.Q(o+16);}catch{continue;}
            string cn;try{cn=r.ClassName(cp);}catch{continue;}
            if(cn.IndexOf("Inventory",StringComparison.OrdinalIgnoreCase)<0)continue;
            string name;try{name=r.Name(o);}catch{continue;}
            if(name.StartsWith("Default__",StringComparison.Ordinal))continue;
            Dictionary<string,int> props;try{props=r.Props(cp);}catch{continue;}
            int idOff,maxOff;bool hasId=props.TryGetValue("InventoryId",out idOff),hasMax=props.TryGetValue("MaxItems",out maxOff);
            ulong outer=r.Q(o+0x20);
            StringBuilder fields=new StringBuilder();
            for(int off=0x100;off<0x1A0;off+=4) {
                if(off%16==0){if(fields.Length>0)fields.Append(' ');fields.Append(off.ToString("X3")).Append(':');}
                else fields.Append(',');
                fields.Append(r.I(o+(ulong)off));
            }
            list.Add(new InventoryInfo{
                Ptr=o,Outer=outer,Name=name,Class=cn,
                OuterName=outer>65536?r.Name(outer):"",
                OuterClass=outer>65536?r.ClassName(r.Q(outer+16)):"",
                HasInventoryId=hasId,InventoryId=hasId?r.I(o+(ulong)idOff):0,
                HasMaxItems=hasMax,MaxItems=hasMax?r.I(o+(ulong)maxOff):0,
                Fields=fields.ToString()
            });
        }
        return list.OrderBy(x=>x.Outer!=pawn).ThenBy(x=>x.Class).ThenBy(x=>x.Name).ToArray();
    }
    struct PlayerInventoryRef { public ulong Ptr,Class;public int MaxOffset,IdOffset,Id,Max; }
    PlayerInventoryRef FindPlayerInventory() {
        if(r==null)Attach();
        if(backpackPtr>65536&&backpackPawn==pawn&&r.Q(backpackPtr+16)==backpackClass&&r.Q(backpackPtr+0x20)==pawn) {
            return new PlayerInventoryRef{Ptr=backpackPtr,Class=backpackClass,IdOffset=0,MaxOffset=backpackMaxOffset,Id=backpackId,Max=r.I(backpackPtr+(ulong)backpackMaxOffset)};
        }
        foreach(ulong o in r.AllObjects()) {
            if(o<65536)continue;
            ulong cp;try{cp=r.Q(o+16);}catch{continue;}
            if(r.ClassName(cp)!="UWEInventoryComponent")continue;
            if(r.Q(o+0x20)!=pawn)continue;
            Dictionary<string,int> props;try{props=r.Props(cp);}catch{continue;}
            int idOff,maxOff;
            if(!props.TryGetValue("InventoryId",out idOff)||!props.TryGetValue("MaxItems",out maxOff))continue;
            int id=r.I(o+(ulong)idOff);if(id<0)continue;
            backpackPtr=o;backpackClass=cp;backpackPawn=pawn;backpackMaxOffset=maxOff;backpackId=id;
            return new PlayerInventoryRef{Ptr=o,Class=cp,IdOffset=idOff,MaxOffset=maxOff,Id=id,Max=r.I(o+(ulong)maxOff)};
        }
        throw new InvalidOperationException("未找到玩家背包 InventoryComponent");
    }
    bool TryFindBackpackContainer(int id,out ulong field,out int capacity) {
        field=0;capacity=-1;
        for(int attempt=0;attempt<2;attempt++) {
            if(storages.Count==0) { try{DiscoverStorages();}catch{} }
            foreach(StorageRef s in storages) {
                ulong cp;try{cp=r.Q(s.Ptr+16);}catch{continue;}
                if(r.ClassName(cp)!="UWEInventoryStorage")continue;
                int off;try{off=r.Offset(cp,"StorageContainers",752);}catch{continue;}
                ulong data=r.Q(s.Ptr+(ulong)off);int num=r.I(s.Ptr+(ulong)off+8),cap=r.I(s.Ptr+(ulong)off+12);
                if(data<65536||num<1||num>4096||cap<num||cap>8192)continue;
                int n=Math.Min(num,4096);byte[] buf=r.Read(data,n*0x38);
                for(int i=0;i<n;i++) {
                    if(BitConverter.ToInt32(buf,i*0x38)!=id)continue;
                    field=data+(ulong)(i*0x38)+0x30;capacity=BitConverter.ToInt32(buf,i*0x38+0x30);
                    return true;
                }
            }
            storages.Clear();try{DiscoverStorages();}catch{}
        }
        return false;
    }
    internal int ReadBackpackCapacity(out int containerCapacity) {
        PlayerInventoryRef inv=FindPlayerInventory();
        ulong field;int cap;
        if(TryFindBackpackContainer(inv.Id,out field,out cap)) { backpackContainerField=field;containerCapacity=cap; }
        else { backpackContainerField=0;containerCapacity=-1; }
        return inv.Max;
    }
    internal bool SetBackpackCapacity(int capacity,out int before,out int after,out int containerBefore,out int containerAfter) {
        if(capacity<5||capacity>500)throw new ArgumentOutOfRangeException("capacity","背包容量需在 5..500");
        PlayerInventoryRef inv=FindPlayerInventory();
        before=inv.Max;
        bool wrote=r.WInt(inv.Ptr+(ulong)inv.MaxOffset,capacity);
        after=r.I(inv.Ptr+(ulong)inv.MaxOffset);
        ulong field;int cap;containerBefore=-1;containerAfter=-1;
        bool hasContainer=TryFindBackpackContainer(inv.Id,out field,out cap);
        if(hasContainer) {
            containerBefore=cap;
            r.WInt(field,capacity);
            containerAfter=r.I(field);
        }
        Files.Log("inventory capacity: id="+inv.Id+" ptr=0x"+inv.Ptr.ToString("X")+" component "+before+" -> "+capacity+" write="+wrote+" readback="+after+" container "+containerBefore+" -> "+containerAfter);
        return wrote&&after==capacity&&hasContainer&&containerAfter==capacity;
    }
    internal void RequestBackpackCapacity(int capacity) { Interlocked.Exchange(ref pendingCapacity,capacity); }
    internal void RequestBackpackRestore() { Interlocked.Exchange(ref pendingCapacity,-1); }
    void UpdateBackpack(Settings s,long now) {
        if(now>=nextCapacityRead) {
            try {
                knownCapacity=ReadBackpackCapacity(out knownContainerCapacity);
                if(!customApplied) {
                    baselineCapacity=knownCapacity>=5&&knownCapacity<=500?knownCapacity:0;
                    baselineContainerCapacity=knownContainerCapacity>=5&&knownContainerCapacity<=500?knownContainerCapacity:-1;
                } else {
                    if(knownCapacity>=5&&knownCapacity<=500&&knownCapacity!=knownTarget)baselineCapacity=knownCapacity;
                    if(knownContainerCapacity>=5&&knownContainerCapacity<=500&&knownContainerCapacity!=knownTarget)baselineContainerCapacity=knownContainerCapacity;
                }
                backpackStatus=knownCapacity<=0?"未找到玩家背包"
                    :(customApplied?"已启用自定义容量 · 原始 "+(baselineCapacity>0?baselineCapacity+" 格":"未知")
                    :(knownContainerCapacity<0?"已找到玩家背包 · 容器上限未找到":(knownContainerCapacity==knownCapacity?"已找到玩家背包":"组件 "+knownCapacity+" / 容器 "+knownContainerCapacity)));
            } catch(Exception e) {
                knownCapacity=0;knownContainerCapacity=-1;backpackStatus=e.Message;
            }
            nextCapacityRead=now+2000;
        }
        int request=Interlocked.Exchange(ref pendingCapacity,0);
        if(request!=0)nextCapacityAuto=now+2000;
        if(request<0) {
            if(baselineCapacity>=5) {
                try {
                    int before,after,containerBefore,containerAfter;SetBackpackCapacity(baselineCapacity,out before,out after,out containerBefore,out containerAfter);
                    knownCapacity=after;knownContainerCapacity=containerAfter;
                    bool restored=after==baselineCapacity&&(baselineContainerCapacity<5||containerAfter==baselineContainerCapacity);
                    if(restored) { customApplied=false;knownTarget=0;backpackStatus="已关闭自定义容量 · 已恢复 "+after+" 格"; }
                    else backpackStatus="恢复原始容量失败";
                } catch(Exception e) {
                    backpackStatus=e.Message;Files.Log("capacity restore: "+e.Message);
                }
            } else {
                customApplied=false;knownTarget=0;backpackStatus="已关闭自定义容量（原始容量未知，跟随游戏）";
            }
        } else if(request>0) {
            if(baselineCapacity<5) {
                try {
                    int current=ReadBackpackCapacity(out knownContainerCapacity);
                    if(current>=5) { baselineCapacity=current;if(knownContainerCapacity>=5)baselineContainerCapacity=knownContainerCapacity; }
                } catch {}
            }
            try {
                int before,after,containerBefore,containerAfter;bool ok=SetBackpackCapacity(request,out before,out after,out containerBefore,out containerAfter);
                knownCapacity=after;knownContainerCapacity=containerAfter;knownTarget=request;customApplied=ok;
                backpackStatus=ok?("已启用 · 已写入 "+before+" → "+after+" · 容器 "+containerBefore+" → "+containerAfter):"写入失败";
            } catch(Exception e) {
                backpackStatus=e.Message;Files.Log("capacity: "+e.Message);
            }
        }
        Settings live=getSettings();
        bool enableNow=live!=null&&live.BackpackEnabled&&live.BackpackCapacity>=5;
        if(enableNow) {
            bool mismatch=customApplied&&knownCapacity>0&&(knownCapacity!=live.BackpackCapacity||(knownContainerCapacity>=0&&knownContainerCapacity!=live.BackpackCapacity));
            bool notApplied=!customApplied&&knownCapacity>0&&baselineCapacity>=5;
            if((mismatch||notApplied)&&request==0&&now>=nextCapacityAuto) { pendingCapacity=live.BackpackCapacity;nextCapacityAuto=now+2000; }
        } else if(customApplied&&baselineCapacity>=5&&request==0&&now>=nextCapacityAuto) {
            pendingCapacity=-1;nextCapacityAuto=now+2000;
        }
    }
    static int PropOffset(Dictionary<string,int> props,string name,int fallback) {
        int value;return props!=null&&props.TryGetValue(name,out value)?value:fallback;
    }
    static bool EnergyValue(float value) {
        return !float.IsNaN(value) && !float.IsInfinity(value) && value>=-1000000 && value<1e7;
    }
    bool ValidPlayerAttributeSet(ulong set,string className) {
        if(set<65536||set>=0x7FF000000000UL)return false;
        try { return r.Q(set+0x20)==pawn && r.ClassName(r.Q(set+0x10))==className; } catch { return false; }
    }
    void EnsureAttributeSets() {
        bool healthOk=ValidPlayerAttributeSet(healthSet,"UWEHealthAttributeSet");
        bool survivalOk=ValidPlayerAttributeSet(survivalSet,"UWESurvivalAttributeSet");
        if(healthOk&&survivalOk)return;
        long now=NowMs();if(now<nextAttributeDiscover)return;nextAttributeDiscover=now+2000;
        ulong foundHealth=0,foundSurvival=0;
        foreach(ulong o in r.AllObjects()) {
            if(o<65536||o>=0x7FF000000000UL)continue;
            ulong cp;try{cp=r.Q(o+0x10);}catch{continue;}
            string cn;try{cn=r.ClassName(cp);}catch{continue;}
            if(cn!="UWEHealthAttributeSet"&&cn!="UWESurvivalAttributeSet")continue;
            if(r.Q(o+0x20)!=pawn)continue;
            string nm;try{nm=r.Name(o);}catch{nm="";}
            if(nm.StartsWith("Default__",StringComparison.Ordinal))continue;
            if(cn=="UWEHealthAttributeSet")foundHealth=o;else foundSurvival=o;
            if(foundHealth!=0&&foundSurvival!=0)break;
        }
        if(foundHealth!=0)healthSet=foundHealth;
        if(foundSurvival!=0)survivalSet=foundSurvival;
        if(foundHealth!=0||foundSurvival!=0)Files.Log("attribute sets: health=0x"+healthSet.ToString("X")+" survival=0x"+survivalSet.ToString("X")+" pawn=0x"+pawn.ToString("X"));
    }
    float AttrCurrent(ulong set,int offset) {
        if(set==0)return 0;
        return BitConverter.ToSingle(r.Read(set+(ulong)offset+12,4),0);
    }
    bool SetAttr(ulong set,int offset,float value) {
        bool baseWrite=r.WFloat(set+(ulong)offset+8,value);
        bool currentWrite=r.WFloat(set+(ulong)offset+12,value);
        return baseWrite&&currentWrite;
    }
    void UpdateAttributes(Settings s,long now) {
        if(s==null)return;
        bool active=s.GodMode||s.NoFoodDrain||s.NoWaterDrain||s.NoOxygenDrain||s.NoSuffocation;
        if(now<nextAttributeSync)return;nextAttributeSync=now+100;
        try {
            EnsureAttributeSets();
            if(healthSet==0&&survivalSet==0){attributeStatus="等待玩家属性集 / 进入存档";return;}
            if(healthSet!=0) {
                Dictionary<string,int> hp=r.Props(r.Q(healthSet+0x10));
                int healthOff=PropOffset(hp,"Health",0x50),maxHealthOff=PropOffset(hp,"MaxHealth",0x60);
                playerHealth=AttrCurrent(healthSet,healthOff);
                playerMaxHealth=AttrCurrent(healthSet,maxHealthOff);
                List<int> multipliers=new List<int>();
                foreach(KeyValuePair<string,int> pair in hp)
                    if(pair.Key.StartsWith("DamageMultiplier",StringComparison.Ordinal))multipliers.Add(pair.Value);
                if(s.GodMode) {
                    foreach(int offset in multipliers)SetAttr(healthSet,offset,0f);
                    if(playerMaxHealth>0) {
                        r.WFloat(healthSet+(ulong)healthOff+12,playerMaxHealth);
                        playerHealth=AttrCurrent(healthSet,healthOff);
                    }
                    godApplied=true;
                } else if(godApplied) {
                    foreach(int offset in multipliers)SetAttr(healthSet,offset,1f);
                    godApplied=false;
                }
            }
            if(survivalSet!=0) {
                Dictionary<string,int> sv=r.Props(r.Q(survivalSet+0x10));
                int oxygenOff=PropOffset(sv,"Oxygen",0x48),maxOxygenOff=PropOffset(sv,"MaxOxygen",0x58);
                int foodOff=PropOffset(sv,"Food",0x68);
                int maxFoodOff=PropOffset(sv,"MaxFood",0x78);
                int starvationOff=PropOffset(sv,"StarvationRateScalar",0x88);
                int waterOff=PropOffset(sv,"Water",0x98);
                int maxWaterOff=PropOffset(sv,"MaxWater",0xA8);
                int dehydrationOff=PropOffset(sv,"DehydrationRateScalar",0xB8);
                int suffocationOff=PropOffset(sv,"SuffocationRateScalar",0xE8);
                playerFood=AttrCurrent(survivalSet,foodOff);
                playerWater=AttrCurrent(survivalSet,waterOff);
                playerOxygen=AttrCurrent(survivalSet,oxygenOff);
                playerMaxOxygen=AttrCurrent(survivalSet,maxOxygenOff);
                if(s.NoFoodDrain) {
                    SetAttr(survivalSet,starvationOff,0f);
                    float maxFood=AttrCurrent(survivalSet,maxFoodOff);
                    if(maxFood>0) {
                        r.WFloat(survivalSet+(ulong)foodOff+8,maxFood);
                        r.WFloat(survivalSet+(ulong)foodOff+12,maxFood);
                        playerFood=AttrCurrent(survivalSet,foodOff);
                    }
                    foodApplied=true;
                }
                else if(foodApplied) { SetAttr(survivalSet,starvationOff,1f);foodApplied=false; }
                if(s.NoWaterDrain) {
                    SetAttr(survivalSet,dehydrationOff,0f);
                    float maxWater=AttrCurrent(survivalSet,maxWaterOff);
                    if(maxWater>0) {
                        r.WFloat(survivalSet+(ulong)waterOff+8,maxWater);
                        r.WFloat(survivalSet+(ulong)waterOff+12,maxWater);
                        playerWater=AttrCurrent(survivalSet,waterOff);
                    }
                    waterApplied=true;
                }
                else if(waterApplied) { SetAttr(survivalSet,dehydrationOff,1f);waterApplied=false; }
                if(s.NoSuffocation) {
                    SetAttr(survivalSet,suffocationOff,0f);
                    if(AttrCurrent(survivalSet,oxygenOff)<1f)r.WFloat(survivalSet+(ulong)oxygenOff+12,1f);
                    suffocationApplied=true;
                }
                else if(suffocationApplied) { SetAttr(survivalSet,suffocationOff,1f);suffocationApplied=false; }
                if(s.NoOxygenDrain) {
                    float maxOxygen=AttrCurrent(survivalSet,maxOxygenOff);
                    if(maxOxygen>0)r.WFloat(survivalSet+(ulong)oxygenOff+12,maxOxygen);
                    playerOxygen=AttrCurrent(survivalSet,oxygenOff);
                }
            }
            List<string> states=new List<string>();
            if(s.GodMode)states.Add("无敌");
            if(s.NoFoodDrain)states.Add("饱食度");
            if(s.NoWaterDrain)states.Add("水分");
            if(s.NoOxygenDrain)states.Add("氧气");
            if(s.NoSuffocation)states.Add("不窒息");
            attributeStatus=states.Count>0?"已启用 "+string.Join(" / ",states.ToArray()):"玩家属性未启用";
        } catch(Exception e) {
            attributeStatus=e.Message;Files.Log("attributes: "+e.Message);
        }
    }
    bool TopEnergy(ulong o,int energyOffset,int maxOffset) {
        float directMax=BitConverter.ToSingle(r.Read(o+(ulong)maxOffset,4),0);
        if(EnergyValue(directMax)&&directMax>0) {
            float current=BitConverter.ToSingle(r.Read(o+(ulong)energyOffset,4),0);
            if(EnergyValue(current)&&current+0.01f<directMax)r.WFloat(o+(ulong)energyOffset,directMax);
            return true;
        }
        float gasMax=BitConverter.ToSingle(r.Read(o+(ulong)maxOffset+12,4),0);
        if(EnergyValue(gasMax)&&gasMax>0) {
            float current=BitConverter.ToSingle(r.Read(o+(ulong)energyOffset+12,4),0);
            if(EnergyValue(current)&&current+0.01f<gasMax) {
                r.WFloat(o+(ulong)energyOffset+8,gasMax);
                r.WFloat(o+(ulong)energyOffset+12,gasMax);
            }
            return true;
        }
        return false;
    }
    void DiscoverEnergyObjects() {
        Stopwatch watch=Stopwatch.StartNew();
        energyPtrs.Clear();
        foreach(ulong o in r.AllObjects()) {
            if(o<65536||o>=0x7FF000000000UL)continue;
            ulong cp;try{cp=r.Q(o+0x10);}catch{continue;}
            Dictionary<string,int> props;try{props=r.Props(cp);}catch{continue;}
            int energyOffset,maxOffset;
            if(!props.TryGetValue("EnergyLevel",out energyOffset)||!props.TryGetValue("MaxEnergyLevel",out maxOffset))continue;
            string nm;try{nm=r.Name(o);}catch{nm="";}
            if(nm.StartsWith("Default__",StringComparison.Ordinal))continue;
            energyPtrs.Add(o);
        }
        Files.Log("energy objects="+energyPtrs.Count+" scan="+watch.ElapsedMilliseconds+"ms");
    }
    void UpdateBattery(Settings s,long now) {
        if(s==null||!s.InfiniteBattery) {
            if(energyObjects!=0||batteryStatus.Length>0||energyPtrs.Count>0){energyObjects=0;batteryStatus="";energyPtrs.Clear();nextEnergyDiscover=0;}
            return;
        }
        try {
            if(now>=nextEnergyDiscover||energyPawn!=pawn) {
                DiscoverEnergyObjects();nextEnergyDiscover=now+30000;energyPawn=pawn;
            }
            if(now<nextBatterySync)return;nextBatterySync=now+500;
            int topped=0;List<ulong> dead=null;
            foreach(ulong o in energyPtrs) {
                ulong cp;try{cp=r.Q(o+0x10);}catch{continue;}
                Dictionary<string,int> props;try{props=r.Props(cp);}catch{continue;}
                int energyOffset,maxOffset;
                if(!props.TryGetValue("EnergyLevel",out energyOffset)||!props.TryGetValue("MaxEnergyLevel",out maxOffset)) {
                    if(dead==null)dead=new List<ulong>();
                    dead.Add(o);continue;
                }
                if(TopEnergy(o,energyOffset,maxOffset))topped++;
            }
            if(dead!=null)foreach(ulong o in dead)energyPtrs.Remove(o);
            energyObjects=topped;
            batteryStatus=topped>0?"已充满 "+topped+" 个工具 / 电池":"未发现可充电物品";
        } catch(Exception e) {
            batteryStatus=e.Message;Files.Log("battery: "+e.Message);
        }
    }
    internal Frame ReadAttributesOnce(Settings s) {
        Attach();
        long now=NowMs();
        nextAttributeDiscover=0;nextAttributeSync=0;nextBatterySync=0;
        UpdateAttributes(s,now);
        UpdateBattery(s,now);
        Files.Log("attributes once: pawn=0x"+pawn.ToString("X")+" healthSet=0x"+healthSet.ToString("X")+" survivalSet=0x"+survivalSet.ToString("X")+" status="+attributeStatus);
        return new Frame {
            Time=DateTime.UtcNow,PlayerHealth=playerHealth,PlayerMaxHealth=playerMaxHealth,
            PlayerOxygen=playerOxygen,PlayerMaxOxygen=playerMaxOxygen,PlayerFood=playerFood,PlayerWater=playerWater,
            GodMode=s!=null&&s.GodMode,NoFoodDrain=s!=null&&s.NoFoodDrain,NoWaterDrain=s!=null&&s.NoWaterDrain,
            NoOxygenDrain=s!=null&&s.NoOxygenDrain,NoSuffocation=s!=null&&s.NoSuffocation,InfiniteBattery=s!=null&&s.InfiniteBattery,
            EnergyObjects=energyObjects,AttributeStatus=attributeStatus,BatteryStatus=batteryStatus,
            Pid=pid,Status="已连接当前存档"
        };
    }
    internal Dictionary<string,Dictionary<string,int>> InventoryClassProperties() {
        if(r==null)Attach();
        Dictionary<string,Dictionary<string,int>> result=new Dictionary<string,Dictionary<string,int>>(StringComparer.Ordinal);
        foreach(ulong o in r.AllObjects()) {
            if(o<65536)continue;
            ulong cp;try{cp=r.Q(o+16);}catch{continue;}
            string cn;try{cn=r.ClassName(cp);}catch{continue;}
            if(cn!="UWEInventoryComponent"||result.ContainsKey(cn))continue;
            try{result[cn]=r.Props(cp);}catch{}
            if(result.Count>0)break;
        }
        return result;
    }
    internal void Attach() {
        // .NET Framework can truncate performance-counter process names at 15 chars.
        pid=TargetPid>0?TargetPid:Native.GamePid();
        if(pid==0)throw new InvalidOperationException("等待 Subnautica 2 运行");
        r=new Reader(pid);if(!Native.ProcessPath(r.Handle).EndsWith("\\Subnautica2-Win64-Shipping.exe",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("所选进程与游戏路径不匹配");
        IntPtr[] modules=new IntPtr[1];uint needed;if(!Native.EnumProcessModulesEx(r.Handle,modules,8,out needed,3)||modules[0]==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
        ulong b=(ulong)modules[0].ToInt64();gameWindow=Native.GameWindow(pid);
        // Layout profiles: pool and object-table RVAs for each supported build.
        ulong[][] profiles={new ulong[]{0xc43ee00,0xc50d250},new ulong[]{0xc445e00,0xc514250}};
        bool layout=false;
        foreach(ulong[] profile in profiles) {
            r.Pool=b+profile[0];r.Objects=b+profile[1];r.ResetNames();
            if(r.NameIndex(0)!="None")continue;
            try{r.RefreshObjects();layout=true;break;}catch(InvalidDataException){}
        }
        if(!layout)throw new InvalidDataException("当前游戏版本与资源配置不匹配（需更新读取配置）");
        visuals=new VisualEnhancer(r);
        economy=new EconomyFeatures(r,pid);
        movement=new MovementFeatures(r);
        interactions=new InteractionFeatures(r);
        autoPickup=new AutoPickupFeatures();
        try{bool installed=AutoPickupFeatures.Install(Native.ProcessPath(r.Handle),Files.Dir);Files.Log("autofish mod installed="+installed);}catch(Exception e){Files.Log("autofish install: "+e.Message);}
        Files.Log("attached pid="+pid+" base=0x"+b.ToString("X")+" objects="+r.Count);
        healthSet=survivalSet=0;energyPtrs.Clear();nextAttributeDiscover=0;nextEnergyDiscover=0;energyPawn=0;
        FindPlayer();
        try{BuildWorldCatalog();}catch(Exception e){Files.Log("catalog: "+e.Message);}
        try{BuildTechCatalog();}catch(Exception e){Files.Log("tech catalog: "+e.Message);}
        try{RefreshUnlockedBlueprints();}catch(Exception e){Files.Log("unlocks: "+e.Message);}
        nextUnlockRefresh=NowMs()+60000;
        try{DiscoverStorages();}catch(Exception e){Files.Log("storages: "+e.Message);storageDirty=true;}
    }
    void FindPlayer() {
        foreach(ulong o in r.AllObjects()) {
            byte[] header=r.Read(o,0x28);uint flags=BitConverter.ToUInt32(header,8);
            if((flags&0x30)!=0)continue;
            ulong cp=BitConverter.ToUInt64(header,16);string cn=r.ClassName(cp);
            if(!cn.Contains("PlayerController") || cn.Contains("Default__"))continue;
            int po=r.Offset(cp,"Pawn",0x318),co=r.Offset(cp,"PlayerCameraManager",0x390),pl=r.Offset(cp,"Player",0x378);
            ulong p=r.Q(o+(ulong)po),c=r.Q(o+(ulong)co),player=r.Q(o+(ulong)pl);
            string playerClass=r.ClassName(r.Q(player+16));
            if(p<65536||c<65536||!playerClass.Contains("LocalPlayer"))continue;
            ulong level=r.Q(o+0x20),w=r.Q(level+0xc0);
            if(r.ClassName(r.Q(w+16))!="World")continue;
            pc=o;pcIndex=BitConverter.ToInt32(header,12);pawn=p;cam=c;world=w;pcPawn=po;pcCamera=co;
            rootOffset=r.Offset(r.Q(p+16),"RootComponent",0x1c0);
            cacheOffset=r.Offset(r.Q(c+16),"CameraCachePrivate",0x1580);
            levelsOffset=r.Offset(r.Q(w+16),"Levels",0x1c8);
            Files.Log("player=0x"+pc.ToString("X")+" world=0x"+world.ToString("X")+" camera=0x"+cam.ToString("X")+" cache=0x"+cacheOffset.ToString("X"));
            return;
        }
        throw new InvalidOperationException("等待进入存档 / 角色生成");
    }
    void RefreshTeammates(V3 player) {
        List<Teammate> found=new List<Teammate>();
        foreach(ulong o in r.AllObjects()) {
            if(o<65536||o==pawn)continue;
            ulong cp=r.Q(o+16);string cn;
            try{cn=r.ClassName(cp);}catch{continue;}
            if(cn!="BP_Character_01_C")continue;
            string nm=r.Name(o);
            if(nm.StartsWith("Default__",StringComparison.Ordinal))continue;
            int psOff,ctOff;
            if(!r.Props(cp).TryGetValue("PlayerState",out psOff))continue;
            ulong ps=r.Q(o+(ulong)psOff);
            if(ps<65536)continue; // no player state => cinematic / NPC puppet
            string controllerName="",stateName="";
            if(r.Props(cp).TryGetValue("Controller",out ctOff)) {
                ulong ct=r.Q(o+(ulong)ctOff);
                if(ct>65536)controllerName=r.Name(ct);
            }
            stateName=r.Name(ps);
            ulong root=r.Q(o+(ulong)rootOffset);
            if(root<65536)continue;
            V3 pos=r.Vec(root+0x220);
            if(!pos.Valid||pos.Length<1)continue;
            string name=ReadPlayerName(ps);
            found.Add(new Teammate{Pawn=o,Root=root,Position=pos,Distance=(pos-player).Length/100,Name=name,Controller=controllerName,PlayerState=stateName});
        }
        Teammates=found.OrderBy(t=>t.Distance).ToArray();
    }
    string ReadPlayerName(ulong ps) {
        try {
            ulong cp=r.Q(ps+16);int off;
            if(!r.Props(cp).TryGetValue("PlayerNamePrivate",out off))return "队友";
            ulong data=r.Q(ps+(ulong)off);int len=r.I(ps+(ulong)off+8);
            if(data<65536||len<=0||len>64)return "队友";
            string text=Encoding.Unicode.GetString(r.Read(data,(len-1)*2));
            return string.IsNullOrEmpty(text)?"队友":text;
        } catch { return "队友"; }
    }
    internal string TeleportTo(Teammate target) {
        if(r==null)Attach();
        if(target==null||target.Pawn<65536)throw new InvalidDataException("目标不存在");
        ulong root=r.Q(target.Pawn+(ulong)rootOffset);
        if(root<65536)throw new InvalidDataException("目标根组件无效");
        V3 pos=r.Vec(root+0x220);
        if(!pos.Valid)throw new InvalidDataException("目标坐标无效");
        return TeleportTo(pos);
    }
    internal string TeleportTo(V3 pos) {
        if(r==null)Attach();
        ulong myRoot=r.Q(pawn+(ulong)rootOffset);
        if(myRoot<65536)throw new InvalidDataException("本地根组件无效");
        V3 above=new V3(pos.X,pos.Y,pos.Z+250);
        ulong cp=r.Q(pawn+16);ulong mv=0;
        try{int off;if(r.Props(cp).TryGetValue("CharacterMovement",out off))mv=r.Q(pawn+(ulong)off);}catch{}
        if(mv>65536) {
            // server ignores client position errors without this; force client-authoritative placement
            byte cur=r.Read(mv+0x566,1)[0];
            if((cur&0x02)==0)r.WBytes(mv+0x566,new byte[]{(byte)(cur|0x02)});
            r.WVec3(mv+0xe0,V3.Zero); // zero velocity so physics does not drag back
        }
        if(!r.WVec3(myRoot+0x220,above))throw new InvalidDataException("写入坐标失败");
        tpTarget=above;tpUntil=DateTime.UtcNow.AddSeconds(2);tpActive=true;
        Files.Log("teleport -> "+above.X.ToString("0")+","+above.Y.ToString("0")+","+above.Z.ToString("0")+" hold 2s");
        return "已传送到 "+(above.X/100).ToString("0.0")+", "+(above.Y/100).ToString("0.0")+", "+(above.Z/100).ToString("0.0")+" m";
    }
    void UpdateTeleportHold() {
        if(!tpActive)return;
        if(DateTime.UtcNow>tpUntil||!tpTarget.Valid){tpActive=false;return;}
        try {
            ulong root=r.Q(pawn+(ulong)rootOffset);
            if(root>65536) {
                V3 cur=r.Vec(root+0x220);
                if(Math.Abs(cur.X-tpTarget.X)>100||Math.Abs(cur.Y-tpTarget.Y)>100) {
                    r.WVec3(root+0x220,tpTarget);
                    ulong cp=r.Q(pawn+16);int off;
                    if(r.Props(cp).TryGetValue("CharacterMovement",out off)) {
                        ulong mv=r.Q(pawn+(ulong)off);
                        if(mv>65536)r.WVec3(mv+0xe0,V3.Zero);
                    }
                }
            }
        } catch(Exception e){Files.Log("tp hold: "+e.Message);}
    }
    void DiscoverStorages() {
        List<StorageRef> found=new List<StorageRef>();
        foreach(ulong o in r.AllObjects()) {
            if(o<65536)continue;
            ulong cp=r.Q(o+16);if(r.ClassName(cp)!="UWEInventoryStorage")continue;
            if(r.Name(o).StartsWith("Default__",StringComparison.Ordinal))continue;
            found.Add(new StorageRef{Ptr=o,Offset=FindItemsOffset(o)});
        }
        storages.Clear();storages.AddRange(found);storageDirty=found.Count==0;
        Files.Log("inventory storages="+found.Count+(found.Count>0?" itemsOffset=0x"+found[0].Offset.ToString("X"):""));
    }
    int FindItemsOffset(ulong storage) {
        for(int off=0x100;off<0x2000;off+=8) {
            ulong data=r.Q(storage+(ulong)off);int num=r.I(storage+(ulong)off+8),cap=r.I(storage+(ulong)off+12);
            if(num<1||num>2000||cap<num||cap>4000||data<65536)continue;
            byte[] head=r.Read(data,0x40);
            if(BitConverter.ToInt32(head,0)!=-1||BitConverter.ToInt32(head,4)!=-1||BitConverter.ToInt32(head,8)!=-1)continue;
            int owner=BitConverter.ToInt32(head,0x0C);
            if(owner<0||owner>4096)continue;
            return off;
        }
        return 0x410;
    }
    void RefreshFilled() {
        if(storages.Count==0){filledInventories=null;return;}
        HashSet<int> set=new HashSet<int>();bool known=false;
        foreach(StorageRef s in storages) {
            ulong cp=r.Q(s.Ptr+16);
            if(r.ClassName(cp)!="UWEInventoryStorage"){storageDirty=true;continue;}
            ulong data=r.Q(s.Ptr+(ulong)s.Offset);
            int num=r.I(s.Ptr+(ulong)s.Offset+8),cap=r.I(s.Ptr+(ulong)s.Offset+12);
            if(num<0||num>2000||cap<num||cap>4000){storageDirty=true;continue;}
            known=true;if(num==0)continue;
            int n=Math.Min(num,2000);byte[] buf=r.Read(data,n*0x40);
            for(int i=0;i<n;i++) {
                int owner=BitConverter.ToInt32(buf,i*0x40+0x0C);
                int qty=BitConverter.ToInt32(buf,i*0x40+0x28);
                if(owner>=0&&qty>0)set.Add(owner);
            }
        }
        filledInventories=known?set:null;
    }
    bool HasLockerItems(ulong actor,ulong cp) {
        if(filledInventories==null){int so=r.Offset(cp,"StartupItems",728);return r.I(actor+(ulong)so+8)>0;} // fallback: StartupItems count
        ulong inv=r.Q(actor+(ulong)r.Offset(cp,"Inventory",752));
        if(inv<65536)return false;
        int id=r.I(inv+296);
        return id>=0&&filledInventories.Contains(id);
    }
    Camera ReadCamera() {
        cam=r.Q(pc+(ulong)pcCamera);pawn=r.Q(pc+(ulong)pcPawn);
        if(cam<65536||pawn<65536)throw new InvalidOperationException("正在切换场景，等待角色");
        byte[] d=r.Read(cam+(ulong)cacheOffset+0x10,0x40);
        Camera c=new Camera { Position=new V3(BitConverter.ToDouble(d,0),BitConverter.ToDouble(d,8),BitConverter.ToDouble(d,16)),Pitch=BitConverter.ToDouble(d,24),Yaw=BitConverter.ToDouble(d,32),Roll=BitConverter.ToDouble(d,40),Fov=BitConverter.ToSingle(d,48) };
        if(!c.Valid)throw new InvalidDataException("等待有效相机画面");
        return c;
    }
    bool Candidate(string name,Settings s) {
        return Catalog.IsResource(name) || s.Rules.Any(rule=>rule.Enabled && rule.Keyword.Length>0 && rule.Keyword.Split(new[]{',',';','，'},StringSplitOptions.RemoveEmptyEntries).Any(k=>k.Trim().Length>0 && name.IndexOf(k.Trim(),StringComparison.OrdinalIgnoreCase)>=0));
    }
    string ScanDataName(ulong actor,ulong cp){
        try {
            int off;if(!r.Props(cp).TryGetValue("UWEAssetData",out off))return null;
            ulong comp=r.Q(actor+(ulong)off);if(comp<65536)return null;
            ulong ccp=r.Q(comp+16);int uoff;
            ulong userData=0;
            if(r.Props(ccp).TryGetValue("AssetUserData",out uoff)) {
                // UActorComponent::AssetUserData is TArray<TObjectPtr<UAssetUserData>>.
                ulong list=r.Q(comp+(ulong)uoff);int an=r.I(comp+(ulong)uoff+8),acap=r.I(comp+(ulong)uoff+12);
                if(list>=65536&&an>=1&&an<16&&acap>=an)userData=r.Q(list);
            }
            if(userData<65536)userData=r.Q(comp+40); // legacy single-pointer layout (BP subclass)
            if(userData<65536)return null;
            ulong ucp=r.Q(userData+16);int doff;
            if(!r.Props(ucp).TryGetValue("DataAssets",out doff))return null;
            ulong data=r.Q(userData+(ulong)doff);int n=r.I(userData+(ulong)doff+8),cap=r.I(userData+(ulong)doff+12);
            if(data<65536||n<1||n>64||cap<n)return null;
            byte[] buf=r.Read(data,n*8);
            for(int i=0;i<n;i++) {
                ulong p=BitConverter.ToUInt64(buf,i*8);if(p<65536)continue;
                string cn=r.ClassName(r.Q(p+16));
                if(cn.IndexOf("ScanData",StringComparison.OrdinalIgnoreCase)>=0)return r.Name(p);
            }
            ulong first=BitConverter.ToUInt64(buf,0);
            return first>65536?r.Name(first):null;
        } catch(Exception e) { Files.Log("scan data: "+e.Message);return null; }
    }
    int ScanSeededResourceClasses(HashSet<string> set){
        ulong array=0;int total=0;
        foreach(ulong o in r.AllObjects()) {
            if(o<65536)continue;
            ulong cp=r.Q(o+16);
            if(r.ClassName(cp)!="UWESeededResourceSpatialData")continue;
            int off=r.Offset(cp,"ResourceData",40);
            int n=r.I(o+(ulong)off+8);ulong d=r.Q(o+(ulong)off);
            if(n>1000&&d>=65536){array=d;total=n;break;}
        }
        if(array==0)return 0;
        HashSet<ulong> candidates=new HashSet<ulong>();
        int chunk=1<<16;long bytes=(long)total*0x100;
        for(long off=0;off<bytes;off+=chunk) {
            int len=(int)Math.Min(chunk,bytes-off);
            byte[] part=r.Read(array+(ulong)off,len);
            for(int i=0;i+8<=len;i+=8) {
                ulong v=BitConverter.ToUInt64(part,i);
                if(v>=0x20000000000UL&&v<=0x21000000000UL)candidates.Add(v);
            }
        }
        Regex rx=new Regex("BP_[A-Za-z0-9_]+?_C(?=_|$)");
        foreach(ulong v in candidates) {
            byte[] s=r.Read(v,96);if(s[0]<0x20||s[0]>=0x7F)continue;
            int len=0;while(len<96&&s[len]>=0x20&&s[len]<0x7F)len++;
            if(len<8)continue;
            string text=Encoding.ASCII.GetString(s,0,len);
            if(text.IndexOf("BP_",StringComparison.Ordinal)<0)continue;
            foreach(Match m in rx.Matches(text))if(m.Value.Length>5&&Catalog.IsResource(m.Value))set.Add(m.Value);
        }
        return set.Count;
    }
    string ReadSeededName(ulong ptr){
        if(ptr<0x20000000000UL||ptr>0x22000000000UL)return null;
        byte[] b=r.Read(ptr,192);int n=0;
        while(n<b.Length&&b[n]>=0x20&&b[n]<0x7F)n++;
        if(n<12)return null;
        string text=Encoding.ASCII.GetString(b,0,n);
        return text.IndexOf("BP_",StringComparison.Ordinal)>=0?text:null;
    }
    internal static bool MapCoordinate(double v){return !double.IsNaN(v)&&!double.IsInfinity(v)&&Math.Abs(v)<5000000;}
    internal static bool MapScale(double v){return !double.IsNaN(v)&&!double.IsInfinity(v)&&v>0.01&&v<100;}
    void BuildSeededMap(){
        List<MapPoint> points=new List<MapPoint>(8192);
        ulong array=0;int total=0;
        foreach(ulong o in r.AllObjects()) {
            if(o<65536)continue;
            ulong cp=r.Q(o+16);
            if(r.ClassName(cp)!="UWESeededResourceSpatialData")continue;
            int off=r.Offset(cp,"ResourceData",40);
            int n=r.I(o+(ulong)off+8);ulong d=r.Q(o+(ulong)off);
            if(n>1000&&d>=65536){array=d;total=n;break;}
        }
        if(array==0){SeededMap=new MapPoint[0];Files.Log("seeded map: ResourceData not found");return;}
        HashSet<string> seen=new HashSet<string>(StringComparer.Ordinal);
        int noName=0,noClass=0,rejected=0;
        int chunk=4096;
        for(int start=0;start<total;start+=chunk) {
            int count=Math.Min(chunk,total-start);
            byte[] data=r.Read(array+(ulong)start*0x100,count*0x100);
            for(int e=0;e<count;e++) {
                int baseOff=e*0x100;
                for(int off=0;off<=0xA8;off+=8) {
                    double q0=BitConverter.ToDouble(data,baseOff+off),q1=BitConverter.ToDouble(data,baseOff+off+8),q2=BitConverter.ToDouble(data,baseOff+off+16),q3=BitConverter.ToDouble(data,baseOff+off+24);
                    double norm=q0*q0+q1*q1+q2*q2+q3*q3;
                    if(norm<0.9||norm>1.1)continue;
                    double x=BitConverter.ToDouble(data,baseOff+off+0x20),y=BitConverter.ToDouble(data,baseOff+off+0x28),z=BitConverter.ToDouble(data,baseOff+off+0x30);
                    if(!MapCoordinate(x)||!MapCoordinate(y)||!MapCoordinate(z))continue;
                    if(Math.Abs(x)<1000&&Math.Abs(y)<1000)continue;
                    double sx=BitConverter.ToDouble(data,baseOff+off+0x40),sy=BitConverter.ToDouble(data,baseOff+off+0x48),sz=BitConverter.ToDouble(data,baseOff+off+0x50);
                    if(!MapScale(sx)||!MapScale(sy)||!MapScale(sz))continue;
                    string raw=null;
                    for(int p=0;p<=0xF8;p+=8){
                        ulong ptr=BitConverter.ToUInt64(data,baseOff+p);
                        raw=ReadSeededName(ptr);
                        if(raw!=null)break;
                    }
                    if(raw==null){noName++;break;}
                    Match match=SeededClassPattern.Match(raw);
                    if(!match.Success){noClass++;break;}
                    string cls=match.Value;
                    if(!Catalog.IsResource(cls)){rejected++;break;}
                    string key=cls+"|"+Math.Round(x/50.0)+"|"+Math.Round(y/50.0)+"|"+Math.Round(z/50.0);
                    if(!seen.Add(key))break;
                    points.Add(new MapPoint{Position=new V3(x,y,z),ClassName=cls,Label=Catalog.Label(cls),Category=Catalog.Category(cls)});
                    break;
                }
            }
        }
        SeededMap=points.ToArray();
        Files.Log("seeded map="+SeededMap.Length+" total="+total+" no-name="+noName+" no-class="+noClass+" rejected="+rejected);
    }
    void BuildWorldCatalog(){
        HashSet<string> set=new HashSet<string>(StringComparer.Ordinal);
        CatalogSeeded=ScanSeededResourceClasses(set);
        try{BuildSeededMap();}catch(Exception e){SeededMap=new MapPoint[0];Files.Log("seeded map: "+e.Message);}
        string gameExe=Native.ProcessPath(r.Handle);
        if(string.IsNullOrEmpty(gameExe))try{gameExe=Process.GetProcessById(pid).MainModule.FileName;}catch{}
        try{CatalogManifest=Catalog.AddManifestClasses(gameExe,set);}catch(Exception e){CatalogManifest=0;Files.Log("catalog manifest: "+e.Message);}
        foreach(ulong o in r.AllObjects()) {
            if(o<65536||o>=0x7FF000000000UL)continue;
            ulong cp=r.Q(o+16);
            if(r.ClassName(cp)!="BlueprintGeneratedClass")continue;
            string nm=r.Name(o);
            if(nm.Length<4||!nm.StartsWith("BP_",StringComparison.Ordinal))continue;
            if(!Catalog.IsResource(nm))continue;
            set.Add(nm);
        }
        CatalogClasses=set.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        Files.Log("world catalog="+CatalogClasses.Length+" seeded="+CatalogSeeded+" manifest="+CatalogManifest+" exe="+gameExe);
    }
    void BuildTechCatalog() {
        HashSet<string> set=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(ulong o in r.AllObjects()) {
            if(o<65536||o>=0x7FF000000000UL)continue;
            ulong cp=r.Q(o+16);
            if(r.ClassName(cp)!="BlueprintGeneratedClass")continue;
            string nm=r.Name(o);
            if(nm.Length<5||!nm.StartsWith("BP_",StringComparison.Ordinal)||nm.EndsWith("_C",StringComparison.Ordinal)==false)continue;
            if(nm.IndexOf("Default__",StringComparison.OrdinalIgnoreCase)>=0)continue;
            if(!Catalog.IsTechSite(nm))continue;
            set.Add(nm);
        }
        TechCatalog=set.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        Files.Log("tech catalog="+TechCatalog.Length);
    }
    bool TechUnlocked(ulong actor,ulong cp,string className,out string scanData){
        scanData=null;if(unlockedBlueprints.Count==0)return false;
        scanData=ScanDataName(actor,cp);
        return TechFilter.IsUnlocked(className,scanData,unlockedBlueprints);
    }
    void AddUnlockKeys(ulong o,ulong cp,string property,HashSet<string> keys){
        int off;if(!r.Props(cp).TryGetValue(property,out off))return;
        ulong data=r.Q(o+(ulong)off);int n=r.I(o+(ulong)off+8),cap=r.I(o+(ulong)off+12);
        if(data<65536||n<1||n>4096||cap<n)return;
        byte[] buf=r.Read(data,n*16); // TArray<TSoftObjectPtr<>> stride 0x10: object pointer + weak serial
        for(int i=0;i<n;i++) {
            ulong p=BitConverter.ToUInt64(buf,i*16);
            if(p<65536||r.Q(p+16)<65536)continue;
            string nm=r.Name(p);if(nm.Length==0||nm.StartsWith("Default__",StringComparison.Ordinal))continue;
            string cls=r.ClassName(r.Q(p+16));
            if(cls.IndexOf("Recipe",StringComparison.OrdinalIgnoreCase)<0&&cls.IndexOf("Construct",StringComparison.OrdinalIgnoreCase)<0)continue;
            string signature=TechFilter.Signature(nm);
            if(signature.Length>=4)keys.Add(signature);
        }
    }
    void RefreshUnlockedBlueprints(){
        HashSet<string> keys=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ulong vm=0,vmcp=0;
        if(recipesVm>=65536&&recipesVm<0x7FF000000000UL) {
            ulong cp=r.Q(recipesVm+16);
            if(cp>=65536&&r.ClassName(cp)=="SN2RecipesListViewModel"&&r.Name(recipesVm).IndexOf("RecipesListViewModel",StringComparison.Ordinal)>=0){vm=recipesVm;vmcp=cp;}
        }
        if(vm==0) {
            foreach(ulong o in r.AllObjects()) {
                if(o<65536||o>=0x7FF000000000UL)continue; // skip CDO templates living in the module image
                ulong cp=r.Q(o+16);
                if(r.ClassName(cp)!="SN2RecipesListViewModel")continue;
                string nm=r.Name(o);
                if(nm.StartsWith("Default__",StringComparison.Ordinal)||nm.IndexOf("RecipesListViewModel",StringComparison.Ordinal)<0)continue;
                HashSet<string> trial=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                AddUnlockKeys(o,cp,"UnlockedRecipes",trial);
                if(trial.Count==0)continue;
                vm=o;vmcp=cp;keys=trial;
                AddUnlockKeys(o,cp,"UnlockedBuilderActions",keys);
                break;
            }
        }
        if(vm==0){if(unlockedBlueprints.Count==0)unlockedBlueprints=keys;return;}
        recipesVm=vm;
        if(keys.Count==0){
            AddUnlockKeys(vm,vmcp,"UnlockedRecipes",keys);
            AddUnlockKeys(vm,vmcp,"UnlockedBuilderActions",keys);
        }
        if(keys.Count>0)unlockedBlueprints=keys;
        Files.Log("unlocked blueprints="+unlockedBlueprints.Count+" vm=0x"+vm.ToString("X"));
    }
    bool Collectible(ulong actor,ulong cp,ulong root,string className,out string reason){
        if(Catalog.IsTechSite(className)) {
            int off;if(r.Props(cp).TryGetValue("InteractedPlayers",out off)) {
                int used=r.I(actor+(ulong)off+8);
                if(used>0){reason="used";return false;}
            }
        }
        if(r.ClassName(cp).IndexOf("WorldSupplyLocker",StringComparison.OrdinalIgnoreCase)>=0&&!HasLockerItems(actor,cp)){reason="empty";return false;}
        if(r.Bool(actor,cp,"CrateHasBeenOpened")){reason="opened";return false;}
        if(r.Bool(actor,cp,"bHasBeenGathered")){reason="gathered";return false;}
        if(r.Bool(actor,cp,"bActorIsBeingDestroyed")||(r.U(actor+8)&0x18000)!=0){reason="destroyed";return false;}
        if(r.Bool(actor,cp,"bHidden")){reason="hidden";return false;}
        ulong rootClass=r.Q(root+16);
        if(rootClass>65536&&r.Bool(root,rootClass,"bHiddenInGame")){reason="hidden";return false;}
        if(Catalog.Category(className)=="tech"&&!Catalog.IsTechSite(className)) {
            string scanData;
            if(TechUnlocked(actor,cp,className,out scanData)){reason="unlocked";return false;}
        }
        reason="";return true;
    }
    bool scanRunning;List<ulong> scanLevels=new List<ulong>();int scanLevel;HashSet<ulong> scanActors=new HashSet<ulong>();List<Resource> scanFound=new List<Resource>();List<string> scanTrace=new List<string>();Stopwatch scanClock=new Stopwatch();
    void BeginScan(Settings s) {
        scanClock.Restart();r.RefreshObjects();scanRefreshMs=(int)scanClock.ElapsedMilliseconds;
        filteredGathered=filteredHidden=filteredOpened=filteredEmpty=filteredUsed=filteredUnlocked=0;
        if(NowMs()>=nextUnlockRefresh){try{RefreshUnlockedBlueprints();}catch(Exception e){Files.Log("unlocks: "+e.Message);}nextUnlockRefresh=NowMs()+60000;}
        if(storageDirty||storages.Count==0||NowMs()>=nextStorageDiscover){try{DiscoverStorages();}catch(Exception e){Files.Log("storages: "+e.Message);}nextStorageDiscover=NowMs()+30000;}
        RefreshFilled();
        ulong array=r.Q(world+(ulong)levelsOffset);int n=r.I(world+(ulong)levelsOffset+8);
        if(n<1||n>8192)throw new InvalidDataException("等待世界区块加载");
        byte[] data=r.Read(array,n*8);HashSet<ulong> levels=new HashSet<ulong>();
        levels.Add(r.Q(world+0x30));for(int i=0;i<n;i++)levels.Add(BitConverter.ToUInt64(data,i*8));
        scanLevels.Clear();foreach(ulong level in levels)if(level>=65536)scanLevels.Add(level);
        scanLevel=0;scanActors.Clear();scanFound.Clear();scanTrace.Clear();scanRunning=true;
    }
    // Process levels in small time slices so a scan never freezes the overlay.
    bool StepScan(Settings s,V3 player) {
        Stopwatch slice=Stopwatch.StartNew();
        while(scanLevel<scanLevels.Count) {
            ulong level=scanLevels[scanLevel++];
            foreach(uint ao in new uint[]{0xa0,0xb0}) {
                byte[] ar=r.Read(level+ao,16);ulong ptr=BitConverter.ToUInt64(ar,0);int count=BitConverter.ToInt32(ar,8),cap=BitConverter.ToInt32(ar,12);
                if(count<1||count>100000||cap<count||cap>200000)continue;
                byte[] entries=r.Read(ptr,count*8);
                for(int j=0;j<count;j++) {
                    ulong a=BitConverter.ToUInt64(entries,j*8);if(a<65536||!scanActors.Add(a))continue;
                    byte[] head=r.Read(a,0x28);ulong cp=BitConverter.ToUInt64(head,16);
                    string cn=r.ClassName(cp);if(!Candidate(cn,s))continue;
                    if((BitConverter.ToUInt32(head,8)&0x30)!=0 || BitConverter.ToUInt64(head,32)!=level)continue;
                    ulong root=r.Q(a+(ulong)rootOffset);if(root<65536)continue;
                    if(Catalog.Category(cn)=="tech"&&scanTrace.Count<80){string sd;bool unlocked=TechUnlocked(a,cp,cn,out sd);scanTrace.Add(cn+" | "+(sd??"-")+" | "+(unlocked?"已解锁→隐藏":"未解锁→显示"));}
                    string reason;if(!Collectible(a,cp,root,cn,out reason)){if(reason=="opened")filteredOpened++;else if(reason=="gathered")filteredGathered++;else if(reason=="empty")filteredEmpty++;else if(reason=="used")filteredUsed++;else if(reason=="unlocked")filteredUnlocked++;else filteredHidden++;continue;}
                    V3 pos=r.Vec(root+0x220);if(!pos.Valid || pos.Length<1)continue;
                    double dist=(pos-player).Length/100;if(dist>2100)continue;
                    int ix=BitConverter.ToInt32(head,12);if(!r.Valid(a,ix))continue;
                    scanFound.Add(new Resource{Actor=a,Index=ix,Class=cp,Root=root,ClassName=cn,Label=Catalog.Label(cn),Category=Catalog.Category(cn),Position=pos,Distance=dist});
                }
            }
            if(slice.ElapsedMilliseconds>=40)break;
        }
        if(scanLevel<scanLevels.Count)return false;
        tracked=scanFound.OrderBy(a=>a.Distance).Take(5000).ToArray();actorCount=scanActors.Count;levelCount=scanLevels.Count;
        scanLoopMs=(int)scanClock.ElapsedMilliseconds-scanRefreshMs;scanMs=scanRefreshMs+scanLoopMs;TechTrace=scanTrace.ToArray();scanRunning=false;return true;
    }
    void FullScan(Settings s,V3 player){BeginScan(s);while(!StepScan(s,player)){}}
    Resource[] UpdateResources(V3 player) {
        if(storages.Count>0)RefreshFilled();
        List<Resource> list=new List<Resource>();
        foreach(Resource a in tracked) {
            if(!r.Valid(a.Actor,a.Index)||r.Q(a.Actor+16)!=a.Class)continue;
            ulong root=r.Q(a.Actor+(ulong)rootOffset);if(root<65536)continue;
            string reason;if(!Collectible(a.Actor,a.Class,root,a.ClassName,out reason))continue;
            V3 p=r.Vec(root+0x220);if(!p.Valid||p.Length<1)continue;
            list.Add(new Resource{Actor=a.Actor,Root=root,Class=a.Class,Index=a.Index,ClassName=a.ClassName,Label=a.Label,Category=a.Category,Position=p,Distance=(p-player).Length/100});
        }
        return list.OrderBy(a=>a.Distance).ToArray();
    }
    void Loop() {
        long nextScan=0,nextUpdate=0;Stopwatch clock=Stopwatch.StartNew();Resource[] resources=new Resource[0];
        while(!stop) {
            try {
                if(r==null) { Attach();nextScan=0;nextUpdate=0; }
                uint exitCode;if(!Native.GetExitCodeProcess(r.Handle,out exitCode)||exitCode!=259)throw new InvalidOperationException("游戏已退出，等待重新启动");
                if(!r.Valid(pc,pcIndex))throw new InvalidOperationException("角色已切换，重新连接");
                Camera camera=ReadCamera();V3 player=r.Vec(r.Q(pawn+(ulong)rootOffset)+0x220);
                Settings s=getSettings();long now=clock.ElapsedMilliseconds;
                UpdateBackpack(s,now);
                UpdateAttributes(s,now);
                UpdateBattery(s,now);
                visuals.Update(s,pawn,NowMs());
                movement.Update(s,pawn,NowMs());
                interactions.Update(s,pawn,NowMs());
                autoPickup.Update(s,NowMs());
                ulong economyInventory=0;
                if((s.PickupMultiplierEnabled&&s.PickupMultiplier>1)||pendingEconomyVerification!=0){try{economyInventory=FindPlayerInventory().Ptr;}catch{}}
                economy.Update(s,world,economyInventory,NowMs());
                if(Interlocked.Exchange(ref pendingEconomyVerification,0)!=0)Files.WriteJson("evidence/economy-live-test.json",economy.Verify(s,world,economyInventory,NowMs()));
                if(Interlocked.Exchange(ref pendingVisualVerification,0)!=0)Files.WriteJson("evidence/visual-live-test.json",visuals.Verify(s,pawn));
                if(Interlocked.Exchange(ref pendingMovementVerification,0)!=0)Files.WriteJson("evidence/movement-live-test.json",movement.Verify(s,pawn));
                if(Interlocked.Exchange(ref pendingLongArmVerification,0)!=0)Files.WriteJson("evidence/longarm-live-test.json",interactions.Verify(s,pawn));
                UpdateTeleportHold();
                if(gameWindow==IntPtr.Zero)gameWindow=Native.GameWindow(pid);Latest=new Frame { Time=DateTime.UtcNow,Camera=camera,Player=player,Resources=resources,Teammates=Teammates,Actors=actorCount,Levels=levelCount,ScanMs=scanMs,FilteredGathered=filteredGathered,FilteredHidden=filteredHidden,FilteredOpened=filteredOpened,FilteredEmpty=filteredEmpty,FilteredUsed=filteredUsed,FilteredUnlocked=filteredUnlocked,UnlockedBlueprints=unlockedBlueprints.Count,BackpackCapacity=knownCapacity,BackpackContainerCapacity=knownContainerCapacity,BackpackTarget=knownTarget,BackpackStatus=backpackStatus,PlayerHealth=playerHealth,PlayerMaxHealth=playerMaxHealth,PlayerOxygen=playerOxygen,PlayerMaxOxygen=playerMaxOxygen,PlayerFood=playerFood,PlayerWater=playerWater,GodMode=s.GodMode,NoFoodDrain=s.NoFoodDrain,NoWaterDrain=s.NoWaterDrain,NoOxygenDrain=s.NoOxygenDrain,NoSuffocation=s.NoSuffocation,InfiniteBattery=s.InfiniteBattery,EnergyObjects=energyObjects,AttributeStatus=attributeStatus,BatteryStatus=batteryStatus,Pid=pid,Window=gameWindow,Status="已连接当前存档" };
                Latest.VisualStatus=visuals.Status;Latest.VisualTargets=visuals.Targets;Latest.VisualWrites=visuals.Writes;Latest.VisualFailures=visuals.Failures;
                Latest.MovementStatus=movement.Status;Latest.MoveSpeedApplied=movement.SpeedApplied;Latest.DashDistanceApplied=movement.DashApplied;Latest.DashNoCooldownApplied=movement.NoCooldownApplied;Latest.MovementTargets=movement.Targets;
                Latest.LongArmStatus=interactions.Status;Latest.LongArmApplied=interactions.Applied;Latest.LongArmTargets=interactions.Targets;
                Latest.AutoPickupStatus=autoPickup.Status;Latest.AutoPickupApplied=autoPickup.Applied;Latest.AutoPickupCount=autoPickup.Count;Latest.AutoPickupTarget=autoPickup.CurrentTarget;
                Latest.CraftStatus=economy.CraftStatus;Latest.PickupStatus=economy.PickupStatus;Latest.CraftApplied=economy.CraftApplied;Latest.PickupApplied=economy.PickupApplied;
                Latest.PickupHits=economy.PickupHits;Latest.PickupLastBefore=economy.PickupLastBefore;Latest.PickupLastAfter=economy.PickupLastAfter;Latest.PickupResourceTypes=economy.ResourceTypes;
                if(!scanRunning&&(forceScan||now>=nextScan)){forceScan=false;BeginScan(s);} if(scanRunning&&StepScan(s,player)){nextScan=clock.ElapsedMilliseconds+5000;nextUpdate=0;}
                try{if(now>=nextTeammateRefresh){RefreshTeammates(player);nextTeammateRefresh=now+3000;}}catch(Exception te){Files.Log("teammates: "+te.Message);}
                if(now>=nextUpdate) { resources=UpdateResources(player);nextUpdate=clock.ElapsedMilliseconds+100; }

                lastError="";Thread.Sleep(15);
            } catch(Exception e) {
                Latest=new Frame{Status=e.Message};if(lastError!=e.Message){Files.Log(e.ToString());lastError=e.Message;}
                if(economy!=null){economy.Dispose();economy=null;}
                if(visuals!=null){visuals.Dispose();visuals=null;}
                if(movement!=null){movement.Dispose();movement=null;}
                if(autoPickup!=null){autoPickup.Dispose();autoPickup=null;}
                if(interactions!=null){interactions.Dispose();interactions=null;}
                if(r!=null){r.Dispose();r=null;}
                tracked=new Resource[0];pc=cam=pawn=world=0;
                for(int i=0;i<15&&!stop;i++)Thread.Sleep(100);
            }
        }
        if(economy!=null){economy.Dispose();economy=null;}
        if(visuals!=null){visuals.Dispose();visuals=null;}
        if(movement!=null){movement.Dispose();movement=null;}
        if(autoPickup!=null){autoPickup.Dispose();autoPickup=null;}
        if(interactions!=null){interactions.Dispose();interactions=null;}
        if(r!=null)r.Dispose();
    }
    internal Frame ReadOnce() {
        Attach();Settings s=getSettings();Camera c=ReadCamera();V3 p=r.Vec(r.Q(pawn+(ulong)rootOffset)+0x220);FullScan(s,p);
        long now=NowMs();
        UpdateBackpack(s,now);UpdateAttributes(s,now);UpdateBattery(s,now);
        try{RefreshTeammates(p);}catch{}
        return new Frame { Camera=c,Player=p,Resources=UpdateResources(p),Teammates=Teammates,Actors=actorCount,Levels=levelCount,ScanMs=scanMs,FilteredGathered=filteredGathered,FilteredHidden=filteredHidden,FilteredOpened=filteredOpened,FilteredEmpty=filteredEmpty,FilteredUsed=filteredUsed,FilteredUnlocked=filteredUnlocked,UnlockedBlueprints=unlockedBlueprints.Count,BackpackCapacity=knownCapacity,BackpackContainerCapacity=knownContainerCapacity,BackpackTarget=knownTarget,BackpackStatus=backpackStatus,PlayerHealth=playerHealth,PlayerMaxHealth=playerMaxHealth,PlayerOxygen=playerOxygen,PlayerMaxOxygen=playerMaxOxygen,PlayerFood=playerFood,PlayerWater=playerWater,GodMode=s.GodMode,NoFoodDrain=s.NoFoodDrain,NoWaterDrain=s.NoWaterDrain,NoOxygenDrain=s.NoOxygenDrain,NoSuffocation=s.NoSuffocation,InfiniteBattery=s.InfiniteBattery,EnergyObjects=energyObjects,AttributeStatus=attributeStatus,BatteryStatus=batteryStatus,Pid=pid,Window=gameWindow,Status="已连接当前存档" };
    }
    public void Dispose() {stop=true;if(thread!=null){thread.Join(5000);}else{if(movement!=null)movement.Dispose();if(autoPickup!=null)autoPickup.Dispose();if(interactions!=null)interactions.Dispose();if(economy!=null)economy.Dispose();if(visuals!=null)visuals.Dispose();if(r!=null)r.Dispose();}}
}
}
