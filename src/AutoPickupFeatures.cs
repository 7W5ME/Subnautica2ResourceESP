using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SN2ESP {
// Silent area pickup bridge.
// The actual pickup runs in the game thread inside a small UE4SS Lua script
// installed next to the game: it calls UWEInventoryComponent.PickupItem(Actor)
// for nearby catchable fish. This class only exchanges configuration and
// status files, so the ESP never touches game code or input.
internal sealed class AutoPickupFeatures:IDisposable {
    const string LuaTemplate=@"local MOD=""AutoFish""
local BASE=[[__BASE__]]
local CFG=BASE..[[\autofish.cfg]]
local STATUS=BASE..[[\autofish.status]]
local UEHelpers=require(""UEHelpers"")
local classes={""BP_SpineyTail_C"",""BP_Pneumo_C"",""BP_JellyRing_C"",""BP_WaterSlug_C"",""BP_Sandspear_Juvenile_C"",""BP_Halfmoon_C"",""BP_Quadrate_C"",""BP_SeaOlive_C"",""BP_Geordie_C"",""BP_ElectricGeordie_C"",""BP_FlashSlug_C"",""BP_ScoutRay_C"",""BP_Houndgar_C"",""BP_Marrowbreach_C"",""BP_NibblerShark_C"",""BP_Seafrog_C"",""BP_FlashFish_C""}
local wanted={}
for _,c in ipairs(classes) do wanted[c]=true end
local enabled=true
local meters=100
local picked=0
local target=""""
local last={}
local function log(s) print(""[""..MOD..""] ""..tostring(s)..""\n"") end
local function dist(a,b) local dx,dy,dz=a.X-b.X,a.Y-b.Y,a.Z-b.Z; return math.sqrt(dx*dx+dy*dy+dz*dz)/100.0 end
local function nearest(pawn,maxm)
  local pp=pawn:K2_GetActorLocation(); local best,bestd,bestc=nil,1e18,""""
  for cls,_v in pairs(wanted) do
    local objs=FindAllOf(cls)
    if objs then for _,o in ipairs(objs) do if o:IsValid() then local p=o:K2_GetActorLocation(); local d=dist(p,pp); if d<bestd then best,bestd,bestc=o,d,cls end end end end
  end
  if best and bestd<=maxm then return best,bestd,bestc end
  return nil,0,""""
end
local function get_inv(pawn)
  local ok,c=pcall(function() return pawn.InventoryComponent end)
  if ok and c and c:IsValid() then return c end
  local list=FindAllOf(""UWEInventoryComponent"")
  if list then
    for _,x in ipairs(list) do
      if x:IsValid() then
        local ok2,o=pcall(function() return x:GetOwner() end)
        if ok2 and o==pawn then return x end
      end
    end
  end
  return nil
end
local function read_cfg()
  local f=io.open(CFG,""r"")
  if f then
    for line in f:lines() do
      local k,v=line:match(""([%w_]+)=(.*)"")
      if k==""enabled"" then enabled=(v==""1"")
      elseif k==""meters"" then meters=tonumber(v) or meters
      elseif k==""classes"" then
        local set={}
        for c in v:gmatch(""[^,]+"") do set[c]=true end
        if next(set)~=nil then wanted=set end
      end
    end
    f:close()
  end
end
local function write_status()
  local f=io.open(STATUS,""w"")
  if f then f:write(""picked=""..tostring(picked)..""\ntarget=""..tostring(target)..""\n""); f:close() end
end
local function try_pick()
  local pc=UEHelpers.GetPlayerController(); if not pc then return end
  local pawn=pc.Pawn; if not pawn then return end
  local fish,d,cls=nearest(pawn,meters); if not fish then target=""""; return end
  local now=os.clock(); if last[fish] and now-last[fish]<3 then return end; last[fish]=now
  local inv=get_inv(pawn); if not inv then return end
  local ok,res=pcall(function() return inv:PickupItem(fish,true) end)
  if ok and res then picked=picked+1; target=cls end
  log(""pickup ""..cls.."" ""..string.format(""%.1f"",d)..""m ok=""..tostring(ok).."" res=""..tostring(res))
end
RegisterKeyBind(Key.F11,function() enabled=not enabled; log(""auto=""..tostring(enabled)) end)
RegisterKeyBind(Key.F12,function() try_pick() end)
local function loop()
  pcall(read_cfg)
  if enabled then pcall(try_pick) end
  pcall(write_status)
  ExecuteWithDelay(400,loop)
end
loop()
log(""loaded v10"")
";
    readonly string cfgPath,statusPath;
    bool lastEnabled;int lastMeters;string lastClasses="";long lastWrite,lastRead,lastStatusSeen;
    internal string Status="自动摸鱼未启用";
    internal bool Applied;
    internal int Count;
    internal string CurrentTarget="";
    internal AutoPickupFeatures(){
        cfgPath=Files.PathOf("autofish.cfg");statusPath=Files.PathOf("autofish.status");
    }
    internal static void WriteConfig(Settings s){
        try{
            bool enabled=s.AutoPickupEnabled;int meters=Math.Max(3,Math.Min(300,s.AutoPickupMeters));
            string classes=string.Join(",",s.AutoPickupClasses??new List<string>());
            File.WriteAllText(Files.PathOf("autofish.cfg"),"enabled="+(enabled?1:0)+"\r\nmeters="+meters+"\r\nclasses="+classes+"\r\n",new System.Text.UTF8Encoding(false));
        }catch{}
    }
    internal static bool Install(string gameExe,string baseDir){
        if(string.IsNullOrEmpty(gameExe))return false;
        string win64=Path.GetDirectoryName(gameExe);if(string.IsNullOrEmpty(win64))return false;
        string mods=Path.Combine(win64,"ue4ss","Mods");
        if(!Directory.Exists(mods))return false;
        string script=LuaTemplate.Replace("__BASE__",baseDir.TrimEnd('\\'));
        string dir=Path.Combine(mods,"ZZAutoFish","Scripts");
        Directory.CreateDirectory(dir);
        string file=Path.Combine(dir,"main.lua");
        if(!File.Exists(file)||File.ReadAllText(file)!=script)File.WriteAllText(file,script,new System.Text.UTF8Encoding(false));
        string list=Path.Combine(mods,"mods.txt");
        if(File.Exists(list)){
            string[] lines=File.ReadAllLines(list);
            if(!lines.Any(l=>l.Trim().StartsWith("ZZAutoFish",StringComparison.OrdinalIgnoreCase))){
                if(!File.Exists(list+".bak-autofish"))File.Copy(list,list+".bak-autofish",true);
                File.AppendAllText(list,"\r\nZZAutoFish : 1\r\n");
            }
        }
        return true;
    }
    internal void Update(Settings s,long now){
        bool enabled=s.AutoPickupEnabled;int meters=Math.Max(3,Math.Min(300,s.AutoPickupMeters));
        string classes=string.Join(",",s.AutoPickupClasses??new List<string>());
        if(enabled!=lastEnabled||meters!=lastMeters||classes!=lastClasses||now-lastWrite>3000){
            try{File.WriteAllText(cfgPath,"enabled="+(enabled?1:0)+"\r\nmeters="+meters+"\r\nclasses="+classes+"\r\n",new System.Text.UTF8Encoding(false));lastWrite=now;lastEnabled=enabled;lastMeters=meters;lastClasses=classes;}catch{}
        }
        if(now-lastRead>500){
            lastRead=now;
            try{
                if(File.Exists(statusPath)){
                    int count=Count;string target=CurrentTarget;
                    foreach(string line in File.ReadAllLines(statusPath)){
                        int eq=line.IndexOf('=');if(eq<=0)continue;
                        string key=line.Substring(0,eq).Trim(),value=line.Substring(eq+1).Trim();
                        if(key=="picked")int.TryParse(value,out count);
                        else if(key=="target")target=value;
                    }
                    Count=count;CurrentTarget=target;
                    lastStatusSeen=now;
                }
            }catch{}
        }
        Applied=enabled;
        Status=!enabled
            ?"自动摸鱼已关闭"
            :(now-lastStatusSeen>2500
                ?"等待游戏内脚本 · 请按 Ctrl+R 加载（旧脚本可能仍在运行）"
                :"游戏内脚本自动摸鱼 · 已抓 "+Count+" 条"+(string.IsNullOrEmpty(CurrentTarget)?"":" · 最近 "+CurrentTarget));
    }
    public void Dispose(){}
}
}
