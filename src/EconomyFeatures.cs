using System;
using System.Linq;
using System.Collections.Generic;

namespace SN2ESP {
internal sealed class EconomyFeatures:IDisposable {
    readonly Reader r;readonly int pid;ulong settingsStruct,craftStruct,pickupNative;
    ulong config,configClass,configField;int configIndex;byte configOriginal,configLast,configMask;bool noCostApplied;
    PickupHook pickup;ulong[] resourceTypes=new ulong[0];long nextDiscover,nextUpdate;
    int appliedMultiplier;ulong appliedInventory;
    internal string CraftStatus="免材料合成未启用",PickupStatus="拾取倍率未启用";
    internal int ResourceTypes {get{return resourceTypes.Length;}}
    internal int PickupHits {get{return pickup==null?0:pickup.Hits;}}
    internal int PickupLastBefore {get{return pickup==null?0:pickup.LastBefore;}}
    internal int PickupLastAfter {get{return pickup==null?0:pickup.LastAfter;}}
    internal bool CraftApplied {get{return noCostApplied;}}
    internal bool PickupApplied {get{return pickup!=null&&pickup.Enabled;}}
    internal EconomyFeatures(Reader reader,int process){r=reader;pid=process;}
    internal static bool ResourceEligible(string name,string tag,bool tool,bool unique){
        if(tool||unique||string.IsNullOrEmpty(name))return false;
        string n=name.ToLowerInvariant();tag=tag??"";
        if(tag.StartsWith("ItemType.Equippable",StringComparison.OrdinalIgnoreCase)||tag.StartsWith("ItemType.Carryable",StringComparison.OrdinalIgnoreCase)||tag.StartsWith("ItemType.Battery",StringComparison.OrdinalIgnoreCase)||tag.StartsWith("ItemType.PowerCell",StringComparison.OrdinalIgnoreCase))return false;
        if(tag.StartsWith("ItemType.Mineral",StringComparison.OrdinalIgnoreCase)||tag.StartsWith("ItemType.Flora",StringComparison.OrdinalIgnoreCase))return true;
        if(new[]{"ingot","wire","mesh","glass","chip","battery","powercell","plasteel","equipment","upgrade","tool","tank","module","cooked","cured"}.Any(n.Contains))return false;
        string category=Catalog.Category(name);
        return category=="metal"||category=="mineral"||category=="plant"||category=="organic";
    }
    bool InWorld(ulong o,ulong world){HashSet<ulong> seen=new HashSet<ulong>();while(o>65536&&seen.Add(o)&&seen.Count<16){if(o==world)return true;o=r.Q(o+32);}return false;}
    bool ValidConfig(){return config>65536&&r.Valid(config,configIndex)&&r.Q(config+16)==configClass&&(r.U(config+8)&0x30)==0;}
    void Discover(ulong world){
        List<ulong> allowed=new List<ulong>();ulong found=0,foundClass=0;int index=0;
        foreach(ulong o in r.AllObjects()){
            ulong cp=r.Q(o+16);string cn=r.ClassName(cp);
            if(cn=="ScriptStruct"){
                string name=r.Name(o);if(name=="UWEGameConfigSettings")settingsStruct=o;else if(name=="UWECraftingSettings")craftStruct=o;continue;
            }
            if(cn=="Function"&&r.Name(o)=="PickupItem"&&r.Name(r.Q(o+32))=="UWEInventoryComponent"){pickupNative=r.Q(o+0xd8);continue;}
            if((r.U(o+8)&0x30)!=0)continue;
            if(cn=="UWEGameConfigComponent"&&InWorld(o,world)){found=o;foundClass=cp;index=r.I(o+12);}
            if(cn!="UWEItemType")continue;
            Dictionary<string,int> props=r.Props(cp);int tagOffset;
            string tag=props.TryGetValue("TypeTag",out tagOffset)?r.NameIndex(r.U(o+(ulong)tagOffset)):"";
            if(ResourceEligible(r.Name(o),tag,r.Bool(o,cp,"bTool"),r.Bool(o,cp,"bUnique")))allowed.Add(o);
        }
        if(found!=config){RestoreCraft();config=found;configClass=foundClass;configIndex=index;configField=0;}
        if(ValidConfig()&&settingsStruct>65536&&craftStruct>65536){
            int gameOffset,craftOffset;BoolField flag;
            if(r.Props(configClass).TryGetValue("GameSettings",out gameOffset)&&r.Props(settingsStruct).TryGetValue("CraftingSettings",out craftOffset)&&r.TryBoolField(craftStruct,"bEnableNoCost",out flag)&&flag.Mask!=0){configField=config+(ulong)(gameOffset+craftOffset+flag.Offset);configMask=flag.Mask;}
        }
        resourceTypes=allowed.Distinct().Take(480).ToArray();
    }
    void RestoreCraft(){
        if(!noCostApplied)return;
        if(ValidConfig()&&configField>0){byte[] b;if(r.TryRead(configField,1,out b)&&(b[0]&configMask)==(configLast&configMask)){
            byte restored=VisualEnhancer.MergeBits(b[0],configOriginal,configMask);
            if(!r.WBytes(configField,new[]{restored})){CraftStatus="免材料恢复失败，等待重试";return;}
        }}
        noCostApplied=false;
    }
    internal void Update(Settings s,ulong world,ulong inventory,long now){
        if(now<nextUpdate)return;nextUpdate=now+150;
        bool wantPickup=s.PickupMultiplierEnabled&&s.PickupMultiplier>1;
        try {
            if((s.NoCraftMaterials||wantPickup)&&now>=nextDiscover){Discover(world);nextDiscover=now+3000;appliedMultiplier=0;}
            if(s.NoCraftMaterials){
                if(!ValidConfig()||configField==0)CraftStatus="等待当前世界的合成配置";
                else {
                    byte[] value;if(!r.TryRead(configField,1,out value))throw new InvalidOperationException("读取合成配置失败");
                    if(!noCostApplied)configOriginal=value[0];
                    else if((value[0]&configMask)!=(configLast&configMask))configOriginal=VisualEnhancer.MergeBits(configOriginal,value[0],configMask);
                    byte next=VisualEnhancer.MergeBits(value[0],configMask==255?(byte)1:configMask,configMask);
                    if(!r.WBytes(configField,new[]{next}))throw new InvalidOperationException("免材料合成写入失败");
                    configLast=next;noCostApplied=true;CraftStatus="免材料合成已应用 · 保留原有蓝图解锁条件";
                }
            } else {RestoreCraft();if(!noCostApplied)CraftStatus="免材料合成已关闭 · 原参数已恢复";}
        } catch(Exception e){if(CraftStatus!=e.Message)Files.Log("craft settings: "+e.Message);CraftStatus=e.Message;}
        try {
            if(!wantPickup){if(pickup!=null)pickup.Disable();appliedMultiplier=0;PickupStatus="拾取倍率已关闭 · 原版 1 倍";return;}
            if(inventory<65536){PickupStatus="等待本机玩家背包";return;}
            if(pickupNative<65536||resourceTypes.Length==0){PickupStatus="正在定位拾取路径与资源类型";return;}
            if(pickup==null)pickup=PickupHook.Resolve(r,pid,pickupNative);
            if(appliedMultiplier!=s.PickupMultiplier||appliedInventory!=inventory||!pickup.Enabled){pickup.Enable(inventory,s.PickupMultiplier,resourceTypes);appliedMultiplier=s.PickupMultiplier;appliedInventory=inventory;}
            PickupStatus="资源拾取 "+s.PickupMultiplier+" 倍 · "+resourceTypes.Length+" 种材料 · 已触发 "+pickup.Hits+" 次"+(pickup.Hits>0?" · 最近原生入包成功 "+pickup.LastAfter+" 次":"");
        } catch(Exception e){if(pickup!=null)pickup.Disable();appliedMultiplier=0;if(PickupStatus!=e.Message)Files.Log("pickup multiplier: "+e.Message);PickupStatus=e.Message;}
    }
    internal object Verify(Settings saved,ulong world,ulong inventory,long now){
        Settings off=saved.Clone();off.NoCraftMaterials=false;off.PickupMultiplierEnabled=false;nextUpdate=0;Update(off,world,inventory,now);
        byte baseline=0;bool beforeValid=ValidConfig()&&configField>0;if(beforeValid)baseline=r.Read(configField,1)[0];
        bool craft=false,restored=false,enabled=false,disabled=false;
        try {
            Settings on=off.Clone();on.NoCraftMaterials=true;nextUpdate=0;nextDiscover=0;Update(on,world,inventory,now+=5000);
            if(!beforeValid&&ValidConfig()&&configField>0){baseline=configOriginal;beforeValid=true;}
            craft=noCostApplied&&configField>0&&(r.Read(configField,1)[0]&configMask)!=0;
            nextUpdate=0;Update(off,world,inventory,now+=5000);restored=beforeValid&&(r.Read(configField,1)[0]&configMask)==(baseline&configMask);
            on.NoCraftMaterials=false;on.PickupMultiplierEnabled=true;on.PickupMultiplier=5;nextUpdate=0;Update(on,world,inventory,now+=5000);
            enabled=pickup!=null&&pickup.Enabled&&r.I(pickup.Data+8)==5&&r.Q(pickup.Data)==inventory&&r.I(pickup.Data+16)>0;
            nextUpdate=0;Update(off,world,inventory,now+=5000);disabled=pickup!=null&&!pickup.Enabled;
        } finally {nextUpdate=0;Update(saved,world,inventory,now+5000);nextUpdate=nextDiscover=0;}
        return new{passed=craft&&restored&&enabled&&disabled,craft_enabled=craft,craft_restored=restored,pickup_enabled_5x=enabled,pickup_disabled=disabled,resource_types=resourceTypes.Length,craft_field="0x"+configField.ToString("X"),pickup_hook=pickup==null?null:pickup.Evidence,scope="runtime flags, validated callsite, configuration and restoration; real inventory gains need a pickup"};
    }
    public void Dispose(){try{RestoreCraft();}finally{if(pickup!=null){pickup.Dispose();pickup=null;}}}
}
}
