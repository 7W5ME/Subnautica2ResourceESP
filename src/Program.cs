using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Threading;
using System.Diagnostics;

namespace SN2ESP {
internal sealed class HotkeyWindow:NativeWindow,IDisposable {
    internal event Action<int,string> Pressed;
    internal HotkeyWindow(){CreateHandle(new CreateParams{Caption="SN2ESP hotkeys"});}
    Func<bool> active;Native.KeyboardCallback keyboardCallback;IntPtr hook;Thread pollThread;volatile bool stopping;
    readonly HashSet<uint> held=new HashSet<uint>();
    static int Map(uint key){return key==0x2d||key==0x24||key==0x78||key==0x75?1:key==0x79?2:key==0x76?3:key==0x77?4:0;}
    internal void Start(Func<bool> inputActive){
        active=inputActive;keyboardCallback=Keyboard;
        hook=Native.SetWindowsHookExW(13,keyboardCallback,Native.GetModuleHandleW(null),0);
        Files.Log("keyboard-hook="+(hook!=IntPtr.Zero)+" error="+System.Runtime.InteropServices.Marshal.GetLastWin32Error());
        pollThread=new Thread(Poll){IsBackground=true,Name="SN2 hotkey listener"};pollThread.Start();
    }
    IntPtr Keyboard(int code,IntPtr message,IntPtr data){
        if(code>=0){Native.KEYBOARD k=(Native.KEYBOARD)System.Runtime.InteropServices.Marshal.PtrToStructure(data,typeof(Native.KEYBOARD));int id=Map(k.Key);int msg=message.ToInt32();
            if(id!=0){bool down=msg==0x100||msg==0x104,up=msg==0x101||msg==0x105;
                if(up)held.Remove(k.Key);
                if(down&&active()&&held.Add(k.Key)){Native.PostMessageW(Handle,0x8001,new IntPtr(id),new IntPtr(1));}
                if((down||up)&&active())return new IntPtr(1);
            }
        }return Native.CallNextHookEx(hook,code,message,data);
    }
    void Poll(){
        uint[] keys={0x2d,0x24,0x78,0x75,0x76,0x79,0x77};bool[] previous=new bool[keys.Length];
        while(!stopping){for(int i=0;i<keys.Length;i++){bool down=(Native.GetAsyncKeyState((int)keys[i])&0x8000)!=0;if(down&&!previous[i]&&active())Native.PostMessageW(Handle,0x8001,new IntPtr(Map(keys[i])),new IntPtr(2));previous[i]=down;}Thread.Sleep(12);}
    }
    internal bool Register(int id,uint key){return Native.RegisterHotKey(Handle,id,0x4000,key);}
    protected override void WndProc(ref Message m){if((m.Msg==0x312||m.Msg==0x8001)&&Pressed!=null){int id=m.WParam.ToInt32();if(m.Msg==0x312){if(id==2||id==4||id==5)id=1;else if(id==6)id=2;}Pressed(id,m.Msg==0x312?"registered":m.LParam.ToInt32()==1?"hook":"poll");}base.WndProc(ref m);}
    public void Dispose(){stopping=true;if(pollThread!=null)pollThread.Join(200);if(hook!=IntPtr.Zero)Native.UnhookWindowsHookEx(hook);for(int i=1;i<=6;i++)Native.UnregisterHotKey(Handle,i);DestroyHandle();}
}
internal sealed class App:ApplicationContext {
    volatile Settings settings;
    readonly Engine engine;
    readonly Overlay overlay;
    readonly Menu menu;
    readonly NotifyIcon tray;
    readonly HotkeyWindow hotkeys;
    readonly System.Windows.Forms.Timer timer;
    DateTime nextEvidence=DateTime.MinValue;int renderMs;
    bool exiting;int verifying;
    readonly Dictionary<int,DateTime> lastKey=new Dictionary<int,DateTime>();
    internal App(bool verifyKeyboard){
        settings=Files.Load();engine=new Engine(delegate{return settings;});overlay=new Overlay();menu=new Menu(engine,settings);
        menu.Applied+=delegate(Settings s){settings=s;};menu.RescanRequested+=engine.Rescan;menu.QuitRequested+=Quit;
        tray=new NotifyIcon{Icon=SystemIcons.Information,Text="Subnautica 2 · 物资 ESP",Visible=true};
        ContextMenuStrip context=new ContextMenuStrip();context.Items.Add("打开世界地图",null,delegate{menu.ShowMap();});context.Items.Add("打开物资菜单",null,delegate{menu.ShowMenu();});context.Items.Add("开关物资显示",null,delegate{menu.ToggleEnabled();});context.Items.Add("退出",null,delegate{Quit();});tray.ContextMenuStrip=context;tray.DoubleClick+=delegate{menu.ShowMenu();};
        hotkeys=new HotkeyWindow();hotkeys.Pressed+=Key;
        uint[] keys={0x2d,0x75,0x76,0x78,0x24,0x79,0x77};for(int i=0;i<keys.Length;i++)if(!hotkeys.Register(i+1,keys[i]))Files.Log("registered hotkey unavailable="+(i+1));
        hotkeys.Start(delegate{uint foregroundPid;Native.GetWindowThreadProcessId(Native.GetForegroundWindow(),out foregroundPid);return foregroundPid==(uint)engine.Latest.Pid||foregroundPid==Native.GetCurrentProcessId();});
        timer=new System.Windows.Forms.Timer{Interval=33};timer.Tick+=Tick;timer.Start();engine.Start();
        menu.ShowMenu();Files.Log("UI started v2.8.2; CL142521 layout profiles; world resource catalog; world map with seeded resource points, POIs, biome polygons and player coordinates; sn2map config import; opened-crate filter; empty-locker filter; unlocked-blueprint tech filter; grouped category/type/item filters; custom backpack capacity (MaxItems + storage container capacity); player attributes (god mode, no food/water/oxygen drain, no suffocation) and infinite tool battery; Insert/F6/F9/Home=menu F8=map F10=toggle F7=rescan; input-integrity="+Native.Integrity((int)Native.GetCurrentProcessId()).ToString("X"));
        if(verifyKeyboard)StartKeyboardVerification();
    }
    void StartKeyboardVerification(){if(Interlocked.CompareExchange(ref verifying,1,0)!=0)return;Thread qa=new Thread(VerifyKeyboard){IsBackground=true,Name="SN2 keyboard verification"};qa.Start();}
    void VerifyKeyboard(){
        try{
            for(int i=0;i<100&&engine.Latest.Pid==0&&!exiting;i++)Thread.Sleep(100);
            Thread.Sleep(600);List<object> checks=new List<object>();bool passed=true;
            menu.Invoke((Action)delegate{menu.Hide();menu.FocusGame();});
            bool ready=false;for(int i=0;i<600&&!exiting;i++){uint fg;Native.GetWindowThreadProcessId(Native.GetForegroundWindow(),out fg);if(fg==(uint)engine.Latest.Pid){ready=true;break;}Thread.Sleep(100);}
            if(!ready){Files.Log("keyboard verification waiting ended: game was not foreground; no test keys sent");return;}
            byte[] keys={0x2d,0x75,0x78,0x24};string[] names={"Insert","F6","F9","Home"};
            for(int i=0;i<keys.Length;i++){
                menu.Invoke((Action)delegate{menu.Hide();menu.FocusGame();});Thread.Sleep(400);
                uint foreground;Native.GetWindowThreadProcessId(Native.GetForegroundWindow(),out foreground);bool game=foreground==(uint)engine.Latest.Pid;
                InjectKey(keys[i]);Thread.Sleep(450);
                bool opened=(bool)menu.Invoke((Func<bool>)delegate{return menu.Visible;});bool focused=Native.GetForegroundWindow()==menu.Handle;
                InjectKey(keys[i]);Thread.Sleep(450);bool closed=(bool)menu.Invoke((Func<bool>)delegate{return !menu.Visible;});
                checks.Add(new{key=names[i],game_was_foreground=game,opened=opened,focused=focused,closed=closed});passed&=game&&opened&&focused&&closed;
            }
            bool before=settings.Enabled;InjectKey(0x79);Thread.Sleep(450);bool changed=settings.Enabled!=before;InjectKey(0x79);Thread.Sleep(450);bool restored=settings.Enabled==before;passed&=changed&&restored;
            checks.Add(new{key="F10",toggled=changed,restored=restored});
            menu.Invoke((Action)delegate{Files.WriteJson("evidence/keyboard-verification.json",new{passed=passed,checks=checks,method="actual keyboard events from elevated helper while game owns foreground"});Files.Log("keyboard real-input verification="+passed);});
        }catch(Exception e){Files.Log("keyboard verification: "+e.ToString());}finally{Interlocked.Exchange(ref verifying,0);}
    }
    static void InjectKey(byte key){uint ext=key==0x2d||key==0x24?1U:0U;byte scan=(byte)Native.MapVirtualKeyW(key,0);Native.keybd_event(key,scan,ext,UIntPtr.Zero);Thread.Sleep(80);Native.keybd_event(key,scan,ext|2,UIntPtr.Zero);}
    void Key(int id,string source){
        DateTime now=DateTime.UtcNow,previous;
        if(lastKey.TryGetValue(id,out previous)&&(now-previous).TotalMilliseconds<280)return;lastKey[id]=now;
        Files.Log("key "+id+" source="+source+" menu-visible-before="+menu.Visible);
        if(id==1){if(menu.Visible){menu.Hide();menu.FocusGame();}else menu.ShowMenu();}else if(id==2)menu.ToggleEnabled();else if(id==3)engine.Rescan();else if(id==4)menu.ShowMap();
    }
    void Tick(object sender,EventArgs e){
        if(exiting)return;
        try{
            Frame f=engine.Latest;IntPtr foreground=Native.GetForegroundWindow();uint fgPid;Native.GetWindowThreadProcessId(foreground,out fgPid);
            bool gameActive=f.Pid!=0&&fgPid==f.Pid;
            Rectangle bounds=Native.GameBounds(f.Window);
            if((gameActive||menu.ContainsFocus)&&f.Camera!=null&&(DateTime.UtcNow-f.Time).TotalSeconds<1.5){Stopwatch renderClock=Stopwatch.StartNew();overlay.Render(bounds,f,settings,menu.Visible?menu.Bounds:Rectangle.Empty);renderMs=(int)renderClock.ElapsedMilliseconds;}else overlay.Hide();
            timer.Interval=settings.RefreshMs;
            if(DateTime.UtcNow>=nextEvidence){nextEvidence=DateTime.UtcNow.AddSeconds(2);Files.WriteJson("status.json",new{time=DateTimeOffset.Now.ToString("o"),version="2.8.2",render_ms=renderMs,paint_ms=overlay.PaintMs,blit_ms=overlay.BlitMs,overlay_w=bounds.Width,overlay_h=bounds.Height,pid=f.Pid,connected=f.Camera!=null,status=f.Status,resources=f.Resources.Length,actors=f.Actors,levels=f.Levels,scan_ms=f.ScanMs,scan_refresh_ms=engine.ScanRefreshMs,scan_loop_ms=engine.ScanLoopMs,catalog=engine.CatalogClasses.Length,catalog_seeded=engine.CatalogSeeded,catalog_manifest=engine.CatalogManifest,map_points=engine.SeededMap.Length,pois=engine.MapPois.Length,regions=engine.MapRegions.Length,backpack_capacity=f.BackpackCapacity,backpack_container_capacity=f.BackpackContainerCapacity,backpack_target=f.BackpackTarget,backpack_enabled=settings.BackpackEnabled,backpack_status=f.BackpackStatus,filtered_gathered=f.FilteredGathered,filtered_hidden=f.FilteredHidden,filtered_opened=f.FilteredOpened,filtered_empty=f.FilteredEmpty,filtered_used=f.FilteredUsed,filtered_unlocked=f.FilteredUnlocked,unlocked_blueprints=f.UnlockedBlueprints,drawn=overlay.Painter.Visible,eligible=overlay.Painter.Eligible,game_active=gameActive,enabled=settings.Enabled,shape=settings.Shape,distance=settings.MaxDistance,menu_visible=menu.Visible,economy=new{no_materials=settings.NoCraftMaterials,craft_applied=f.CraftApplied,craft_status=f.CraftStatus,pickup_enabled=settings.PickupMultiplierEnabled,multiplier=settings.PickupMultiplier,pickup_applied=f.PickupApplied,pickup_status=f.PickupStatus,resource_types=f.PickupResourceTypes,hits=f.PickupHits,last_before=f.PickupLastBefore,last_after=f.PickupLastAfter},visuals=new{brighten=settings.VisualBrighten,gamma=settings.VisualGamma/100.0,exposure=settings.VisualExposure,exposure_ev=settings.VisualExposureBias/100.0,clear_water=settings.VisualClearWater,no_vignette=settings.VisualNoVignette,no_motion_blur=settings.VisualNoMotionBlur,low_bloom=settings.VisualLowBloom,status=f.VisualStatus,targets=f.VisualTargets,writes=f.VisualWrites,failures=f.VisualFailures},movement=new{speed_enabled=settings.CustomMoveSpeedEnabled,speed_percent=settings.MoveSpeedPercent,dash_enabled=settings.CustomDashDistanceEnabled,dash_meters=settings.DashDistanceMeters,speed_applied=f.MoveSpeedApplied,dash_applied=f.DashDistanceApplied,no_cooldown=settings.CustomDashNoCooldown,no_cooldown_applied=f.DashNoCooldownApplied,targets=f.MovementTargets,status=f.MovementStatus},long_arm=new{enabled=settings.LongArmEnabled,meters=settings.LongArmMeters,applied=f.LongArmApplied,targets=f.LongArmTargets,status=f.LongArmStatus},auto_pickup=new{enabled=settings.AutoPickupEnabled,meters=settings.AutoPickupMeters,key=settings.AutoPickupKey,applied=f.AutoPickupApplied,count=f.AutoPickupCount,target=f.AutoPickupTarget,status=f.AutoPickupStatus},attributes=new{god=settings.GodMode,food=settings.NoFoodDrain,water=settings.NoWaterDrain,oxygen=settings.NoOxygenDrain,suffocation=settings.NoSuffocation,battery=settings.InfiniteBattery,health=f.PlayerHealth,max_health=f.PlayerMaxHealth,oxygen_value=f.PlayerOxygen,max_oxygen=f.PlayerMaxOxygen,food_value=f.PlayerFood,water_value=f.PlayerWater,status=f.AttributeStatus,battery_status=f.BatteryStatus,energy_objects=f.EnergyObjects},input_integrity=Native.Integrity((int)Native.GetCurrentProcessId()),game_integrity=Native.Integrity(f.Pid)});}
            string open=Files.PathOf("menu.request");if(File.Exists(open)){File.Delete(open);menu.ShowMenu();}
            string memoryRequest=Files.PathOf("memory.request");if(File.Exists(memoryRequest)){File.Delete(memoryRequest);menu.ShowMemory();}
            string pickupRequest=Files.PathOf("pickup.request");if(File.Exists(pickupRequest)){File.Delete(pickupRequest);menu.ShowPickup();}
            string visualRequest=Files.PathOf("visual.request");if(File.Exists(visualRequest)){string action=File.ReadAllText(visualRequest).Trim();File.Delete(visualRequest);if(action=="enable"||action=="disable")menu.ApplyVisualPreset(action=="enable");else menu.ShowVisual();}
            string visualTest=Files.PathOf("verify-visuals.request");if(File.Exists(visualTest)){File.Delete(visualTest);engine.RequestVisualVerification();}
            string economyTest=Files.PathOf("verify-economy.request");if(File.Exists(economyTest)){File.Delete(economyTest);engine.RequestEconomyVerification();}
            string movementTest=Files.PathOf("verify-movement.request");if(File.Exists(movementTest)){File.Delete(movementTest);engine.RequestMovementVerification();}
            string longArmTest=Files.PathOf("verify-longarm.request");if(File.Exists(longArmTest)){File.Delete(longArmTest);engine.RequestLongArmVerification();}
            string longArmRequest=Files.PathOf("longarm.request");if(File.Exists(longArmRequest)){Settings requestedReach=Files.Json.Deserialize<Settings>(File.ReadAllText(longArmRequest));File.Delete(longArmRequest);requestedReach.Clamp();menu.SetLongArm(requestedReach.LongArmEnabled,requestedReach.LongArmMeters);}
            string autoPickupRequest=Files.PathOf("autopickup.request");if(File.Exists(autoPickupRequest)){Settings requestedAuto=Files.Json.Deserialize<Settings>(File.ReadAllText(autoPickupRequest));File.Delete(autoPickupRequest);requestedAuto.Clamp();menu.SetAutoPickup(requestedAuto.AutoPickupEnabled,requestedAuto.AutoPickupMeters,requestedAuto.AutoPickupKey);}
            string movementRequest=Files.PathOf("movement.request");if(File.Exists(movementRequest)){Settings requestedMove=Files.Json.Deserialize<Settings>(File.ReadAllText(movementRequest));File.Delete(movementRequest);requestedMove.Clamp();menu.SetMovement(requestedMove.CustomMoveSpeedEnabled,requestedMove.MoveSpeedPercent,requestedMove.CustomDashDistanceEnabled,requestedMove.DashDistanceMeters,requestedMove.CustomDashNoCooldown);}
            string economyRequest=Files.PathOf("economy.request");if(File.Exists(economyRequest)){Settings requested=Files.Json.Deserialize<Settings>(File.ReadAllText(economyRequest));File.Delete(economyRequest);requested.Clamp();menu.SetEconomy(requested.NoCraftMaterials,requested.PickupMultiplierEnabled,requested.PickupMultiplier);}
            string filterTest=Files.PathOf("verify-filters.request");if(File.Exists(filterTest)&&f.Resources.Length>0){File.Delete(filterTest);menu.VerifyFilters();}
            string techRule=Files.PathOf("tech-rule.request");if(File.Exists(techRule)){File.Delete(techRule);menu.AddTechSiteRule();}
            string capture=Files.PathOf("capture.request");if(File.Exists(capture)){File.Delete(capture);Capture(f);}
            string verify=Files.PathOf("verify-keyboard.request");if(File.Exists(verify)){File.Delete(verify);StartKeyboardVerification();}
            string importConfig=Files.PathOf("import-config.request");
            if(File.Exists(importConfig)){try{string path=File.ReadAllText(importConfig).Trim();File.Delete(importConfig);if(path.Length>0&&File.Exists(path))menu.ApplySn2MapConfig(path);}catch(Exception importError){Files.Log("import-config request: "+importError.Message);}}
            string quit=Files.PathOf("quit.request");if(File.Exists(quit)){File.Delete(quit);Quit();}
        }catch(Exception error){Files.Log("UI tick: "+error.Message);overlay.Hide();}
    }
    void Capture(Frame f){
        Rectangle b=Native.GameBounds(f.Window);if(b.IsEmpty)return;
        using(Bitmap im=new Bitmap(b.Width,b.Height)){using(Graphics g=Graphics.FromImage(im))g.CopyFromScreen(b.Location,Point.Empty,b.Size);im.Save(Files.PathOf("evidence/live-desktop.png"),ImageFormat.Png);}
        using(Bitmap im=new Bitmap(b.Width,b.Height,PixelFormat.Format32bppPArgb))using(Graphics g=Graphics.FromImage(im))using(Painter painter=new Painter()){g.Clear(Color.Transparent);painter.Draw(g,b.Width,b.Height,f,settings,true);im.Save(Files.PathOf("evidence/live-markers.png"),ImageFormat.Png);}
        Files.Log("capture saved");
    }
    void Quit(){if(exiting)return;exiting=true;timer.Stop();overlay.Hide();menu.Hide();tray.Visible=false;ExitThread();}
    protected override void ExitThreadCore(){timer.Dispose();hotkeys.Dispose();tray.Dispose();menu.Dispose();overlay.Dispose();engine.Dispose();base.ExitThreadCore();}
}
internal static class Program {
    static void Assert(bool cond,string message){if(!cond)throw new Exception(message);}
    [STAThread] static int Main(string[] args){
        // The executable directory is the project root; every write stays inside it.
        string root=AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        Directory.SetCurrentDirectory(root);
        Directory.CreateDirectory(Files.PathOf("evidence"));Directory.CreateDirectory(Files.PathOf("icons"));
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException+=delegate(object sender,ThreadExceptionEventArgs e){Files.Log(e.Exception.ToString());};
        try{
            try{Native.SetThreadDpiAwarenessContext(new IntPtr(-4));}catch{Native.SetProcessDPIAware();}
            int pidIndex=Array.IndexOf(args,"--pid");if(pidIndex>=0&&pidIndex+1<args.Length)Engine.TargetPid=int.Parse(args[pidIndex+1]);
            if(args.Contains("--self-test")){SelfTest();return 0;}
            if(args.Contains("--visual-ui-test")){Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);using(Engine e=new Engine(delegate{return new Settings();}))using(Menu m=new Menu(e,Files.Load()))m.VerifyVisualUi();return 0;}
            if(args.Contains("--economy-ui-test")){Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);using(Engine e=new Engine(delegate{return new Settings();}))using(Menu m=new Menu(e,Files.Load()))m.VerifyEconomyUi();return 0;}
            if(args.Contains("--movement-ui-test")){Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);using(Engine e=new Engine(delegate{return new Settings();}))using(Menu m=new Menu(e,Files.Load()))m.VerifyMovementUi();return 0;}
            if(args.Contains("--longarm-ui-test")){Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);using(Engine e=new Engine(delegate{return new Settings();}))using(Menu m=new Menu(e,Files.Load()))m.VerifyLongArmUi();return 0;}
            if(args.Contains("--autopickup-ui-test")){Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);using(Engine e=new Engine(delegate{return new Settings();}))using(Menu m=new Menu(e,Files.Load()))m.VerifyAutoPickupUi();return 0;}
            if(args.Contains("--memory-ui-test")){Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);using(Engine e=new Engine(delegate{return new Settings();}))using(Menu m=new Menu(e,Files.Load()))m.VerifyMemoryUi();return 0;}
            if(args.Contains("--diagnose")){Diagnose();return 0;}
            if(args.Contains("--fish-probe")){FishProbe();return 0;}
            if(args.Contains("--fish-hover-test")){FishHoverTest();return 0;}
            if(args.Contains("--fish-force-key")){ForceKeyMode=true;FishHoverTest();return 0;}
            if(args.Contains("--fish-capsule-test")){FishCapsuleTest();return 0;}
            if(args.Contains("--fish-pull-test")){FishPullTest();return 0;}
            if(args.Contains("--input-probe")){InputProbe();return 0;}
            if(args.Contains("--inventory-probe")){InventoryProbe();return 0;}
            if(args.Contains("--inventory-capacity")){InventoryCapacity();return 0;}
            if(args.Contains("--attributes")){Attributes();return 0;}
            int capacityIndex=Array.IndexOf(args,"--set-inventory-capacity");
            if(capacityIndex>=0&&capacityIndex+1<args.Length){SetInventoryCapacity(int.Parse(args[capacityIndex+1]));return 0;}
            int configIndex=Array.IndexOf(args,"--import-config");
            if(configIndex>=0&&configIndex+1<args.Length){ImportConfig(args[configIndex+1]);return 0;}
            using(Mutex mutex=new Mutex(false,"Local\\DSHG.Subnautica2.ResourceESP.v1")){
                if(!mutex.WaitOne(0,false)){File.WriteAllText(Files.PathOf("menu.request"),"open");return 0;}
                try{Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);using(App app=new App(args.Contains("--verify-keyboard")))Application.Run(app);}finally{mutex.ReleaseMutex();}
            }return 0;
        }catch(Exception e){Files.Log(e.ToString());File.WriteAllText(Files.PathOf("error.txt"),e.ToString());if(!args.Any())MessageBox.Show(e.Message,"物资 ESP",MessageBoxButtons.OK,MessageBoxIcon.Error);return 1;}
    }
    static void SelfTest(){
        PickupHook.SelfTest();
        FilterChecks.Run();
        Camera c=new Camera{Position=new V3(0,0,0),Pitch=0,Yaw=0,Roll=0,Fov=90};PointF p;double d;
        Assert(c.Project(new V3(100,0,0),1920,1080,out p,out d)&&Math.Abs(p.X-960)<.01&&Math.Abs(p.Y-540)<.01,"projection center");
        Assert(c.Project(new V3(100,50,0),1920,1080,out p,out d)&&p.X>960,"right direction");
        Assert(c.Project(new V3(100,0,50),1920,1080,out p,out d)&&p.Y<540,"up direction");
        Assert(!c.Project(new V3(-100,0,0),1920,1080,out p,out d),"behind camera");
        c.Yaw=90;Assert(c.Project(new V3(0,100,0),1920,1080,out p,out d)&&Math.Abs(p.X-960)<.01,"yaw rotation");
        Assert(Catalog.Label("BP_WorldPopSpawnedCopper_C")=="铜","resource label");
        BoolField hidden=new BoolField{Offset=0x60,Mask=0x80},gathered=new BoolField{Offset=0x309,Mask=1};
        Assert(hidden.IsSet(0xe2)&&!hidden.IsSet(0x62),"packed actor hidden flag");Assert(gathered.IsSet(1)&&!gathered.IsSet(0),"gathered state");
        Settings s=new Settings();s.Rules.Add(new Rule("Quartz,铜","目标","#00FFFF"));Resource a=new Resource{ClassName="BP_WorldPopSpawnedCopper_C",Label="铜"};Assert(Catalog.MatchingRule(a,s)!=null,"custom keyword OR");
        s.MarkerSize=999;s.Clamp();Assert(s.MarkerSize==64,"settings clamp");
        Settings visual=new Settings();Assert(!VisualEnhancer.Active(visual),"visual defaults disabled");
        visual.VisualGamma=int.MaxValue;visual.VisualExposureBias=int.MinValue;visual.Clamp();Assert(visual.VisualGamma==440&&visual.VisualExposureBias==0,"visual clamp high/low");
        visual.VisualGamma=int.MinValue;visual.VisualExposureBias=int.MaxValue;visual.Clamp();Assert(visual.VisualGamma==220&&visual.VisualExposureBias==300,"visual clamp low/high");
        visual.VisualBrighten=visual.VisualClearWater=true;Settings cloned=visual.Clone();Assert(VisualEnhancer.Active(cloned)&&cloned.VisualClearWater&&cloned.VisualGamma==220,"visual settings persist");
        Assert(VisualEnhancer.MergeBits(0xA0,0x04,0x04)==0xA4&&VisualEnhancer.MergeBits(0xA4,0,0x04)==0xA0,"visual override masks preserve neighboring bits");
        Settings econ=new Settings();Assert(!econ.NoCraftMaterials&&!econ.PickupMultiplierEnabled&&econ.PickupMultiplier==1,"economy defaults");econ.PickupMultiplier=999;econ.Clamp();Assert(econ.PickupMultiplier==100,"pickup maximum");econ.PickupMultiplier=-1;econ.Clamp();Assert(econ.PickupMultiplier==1,"pickup minimum");
        Assert(EconomyFeatures.ResourceEligible("DA_Copper_ItemType","ItemType.Mineral",false,false),"copper eligible");
        Assert(EconomyFeatures.ResourceEligible("DA_Fiber_ItemType","ItemType.Flora",false,false),"flora eligible");
        Assert(!EconomyFeatures.ResourceEligible("DA_TitaniumIngot_ItemType","None",false,false),"crafted material excluded");
        Assert(!EconomyFeatures.ResourceEligible("DA_SurvivalMultiTool_ItemType","ItemType.Equippable.Tool.Knife",true,false),"tools excluded");
        Assert(!EconomyFeatures.ResourceEligible("DA_QuestCrystal_ItemType","ItemType.Mineral",false,true),"unique items excluded");
        Settings move=new Settings();Assert(move.MoveSpeedPercent==100&&move.DashDistanceMeters==10&&!move.CustomDashNoCooldown,"movement defaults");move.MoveSpeedPercent=9999;move.DashDistanceMeters=999;move.Clamp();Assert(move.MoveSpeedPercent==1000&&move.DashDistanceMeters==100,"movement clamp high");move.MoveSpeedPercent=-5;move.DashDistanceMeters=0;move.Clamp();Assert(move.MoveSpeedPercent==10&&move.DashDistanceMeters==1,"movement clamp low");
        Assert(Math.Abs(MovementFeatures.AccelerationFor(8.65,5000)-5000)<0.5,"dash calibration baseline");
        Assert(Math.Abs(MovementFeatures.AccelerationFor(25,5000)-11768)<3,"dash calibration 25m");
        double dash100=MovementFeatures.AccelerationFor(100,5000);Assert(dash100>35000&&dash100<37000,"dash calibration 100m");
        Assert(Math.Abs(MovementFeatures.BaselineMeters(0.4,5000)-4)<0.0001,"dash baseline distance");
        Settings reach=new Settings();Assert(!reach.LongArmEnabled&&reach.LongArmMeters==50,"long arm defaults");reach.LongArmMeters=9999;reach.Clamp();Assert(reach.LongArmMeters==2000,"long arm clamp high");reach.LongArmMeters=0;reach.Clamp();Assert(reach.LongArmMeters==2,"long arm clamp low");
        Files.WriteJson("evidence/longarm-selftest.json",new{passed=true,checks=new[]{"long arm defaults disabled / 50 m","long arm clamp 2..2000"}});
        Settings auto=new Settings();Assert(!auto.AutoPickupEnabled&&auto.AutoPickupMeters==30&&auto.AutoPickupKey=="E","auto pickup defaults");Assert(auto.AutoPickupClasses.Count==AutoPickupCatalog.Classes.Length,"auto pickup list defaults");auto.AutoPickupMeters=9999;auto.AutoPickupKey="X";auto.AutoPickupClasses=null;auto.Clamp();Assert(auto.AutoPickupMeters==300&&auto.AutoPickupKey=="E"&&auto.AutoPickupClasses.Count==AutoPickupCatalog.Classes.Length,"auto pickup clamp high/key/list");auto.AutoPickupMeters=0;auto.Clamp();Assert(auto.AutoPickupMeters==3,"auto pickup clamp low");
        Files.WriteJson("evidence/autopickup-selftest.json",new{passed=true,checks=new[]{"auto pickup defaults disabled / 30 m / E","auto pickup clamp 3..300","invalid key falls back to E"}});
        Files.WriteJson("evidence/movement-selftest.json",new{passed=true,checks=new[]{"movement defaults disabled / 1x / 10m","speed percent clamp 10..1000","dash meters clamp 1..100","dash calibration 5000->8.65m / 19500->46.6m","dash 25m maps to ~11768 cm/s2","dash 100m maps to ~35992 cm/s2"}});
        Files.WriteJson("evidence/economy-selftest.json",new{passed=true,checks=new[]{"default disabled and 1x","multiplier bounds 1..100","minerals allowed","flora allowed","crafted intermediates excluded","equipment excluded","unique items excluded"}});
        using(Bitmap image=new Bitmap(640,130,PixelFormat.Format32bppPArgb))using(Graphics g=Graphics.FromImage(image)){
            g.Clear(Color.FromArgb(15,29,39));string[] shapes={"点","菱形","图标"};string[] cats={"metal","mineral","plant","tech","organic"};
            for(int si=0;si<3;si++)for(int ci=0;ci<5;ci++)Painter.DrawMarker(g,new PointF(40+ci*120,22+si*40),shapes[si],si==2?22:14,Catalog.ColorFor(cats[ci]),cats[ci],null);
            image.Save(Files.PathOf("evidence/shapes.png"),ImageFormat.Png);
        }
        Files.WriteJson("evidence/self-test.json",new{passed=true,checks=new[]{"projection center","right/up axes","behind-camera clipping","yaw rotation","Chinese label mapping","keyword OR matching","settings clamp","backpack capacity clamp 0..500","three shapes / five icons rendering","packed actor hidden flag","gathered state","visual defaults disabled","visual parameter bounds","visual settings roundtrip","visual packed flag preservation"}});
    }
    static void Diagnose(){
        Settings s=Files.Load();using(Engine engine=new Engine(delegate{return s;})){
            Frame f=engine.ReadOnce();Rectangle b=Native.GameBounds(f.Window);if(b.IsEmpty)b=new Rectangle(0,0,1920,1080);
            int projected=0;foreach(Resource a in f.Resources){PointF p;double d;if(f.Camera.Project(a.Position,b.Width,b.Height,out p,out d)&&a.Distance<=s.MaxDistance)projected++;}
        Files.WriteJson("evidence/diagnostic.json",new{pid=f.Pid,status=f.Status,actors=f.Actors,levels=f.Levels,resources=f.Resources.Length,scan_ms=f.ScanMs,scan_refresh_ms=engine.ScanRefreshMs,scan_loop_ms=engine.ScanLoopMs,catalog=engine.CatalogClasses.Length,catalog_seeded=engine.CatalogSeeded,catalog_manifest=engine.CatalogManifest,map_points=engine.SeededMap.Length,poi_count=engine.MapPois.Length,region_count=engine.MapRegions.Length,poi_categories=engine.MapPois.GroupBy(p=>p.Category).Select(g=>new{category=g.Key,count=g.Count()}).ToArray(),poi_first=engine.MapPois.Take(10).Select(p=>new{name=p.Name,category=p.Category,x=p.X,y=p.Y,z=p.Z}).ToArray(),map_bounds=MapBounds(engine),map_first=engine.SeededMap.Take(8).Select(p=>new{cls=p.ClassName,label=p.Label,category=p.Category,x=p.Position.X,y=p.Position.Y,z=p.Position.Z}).ToArray(),map_categories=engine.SeededMap.GroupBy(p=>p.Category).Select(g=>new{category=g.Key,count=g.Count()}).ToArray(),catalog_classes=engine.CatalogClasses,catalog_entries=engine.CatalogClasses.Select(cls=>new{cls=cls,label=Catalog.Label(cls),category=Catalog.Category(cls),form=Catalog.Form(cls)}).ToArray(),backpack_capacity=f.BackpackCapacity,backpack_container_capacity=f.BackpackContainerCapacity,backpack_target=f.BackpackTarget,backpack_enabled=s.BackpackEnabled,backpack_status=f.BackpackStatus,filtered_gathered=f.FilteredGathered,filtered_hidden=f.FilteredHidden,filtered_opened=f.FilteredOpened,filtered_empty=f.FilteredEmpty,filtered_used=f.FilteredUsed,filtered_unlocked=f.FilteredUnlocked,unlocked_blueprints=f.UnlockedBlueprints,tech=engine.TechTrace,projected_within_range=projected,crates=f.Resources.Where(a=>a.ClassName.IndexOf("SupplyCrate",StringComparison.OrdinalIgnoreCase)>=0||a.ClassName.IndexOf("WorldSupplyLocker",StringComparison.OrdinalIgnoreCase)>=0).Select(a=>new{actor="0x"+a.Actor.ToString("x"),cls=a.ClassName,label=a.Label}).ToArray(),camera=new{position=f.Camera.Position,pitch=f.Camera.Pitch,yaw=f.Camera.Yaw,roll=f.Camera.Roll,fov=f.Camera.Fov},player=f.Player,classes=f.Resources.GroupBy(a=>a.ClassName).Select(g=>new{cls=g.Key,label=g.First().Label,category=g.First().Category,count=g.Count(),nearest=g.Min(a=>a.Distance)}).OrderBy(g=>g.nearest).ToArray()});
            foreach(string shape in new[]{"点","菱形","图标"})using(Bitmap im=new Bitmap(b.Width,b.Height,PixelFormat.Format32bppPArgb))using(Graphics g=Graphics.FromImage(im))using(Painter painter=new Painter()){g.Clear(Color.Transparent);Settings copy=s.Clone();copy.Shape=shape;painter.Draw(g,b.Width,b.Height,f,copy,true);im.Save(Files.PathOf("evidence/diagnostic-"+(shape=="点"?"dot":shape=="菱形"?"diamond":"icon")+".png"),ImageFormat.Png);}
        }
    }
    static bool CreatureName(string text){
        if(string.IsNullOrEmpty(text))return false;
        string[] keys={"fish","jeto","seafrog","waterslug","hillray","jellyfisher","creature","critter","fauna","swimmer","prey","eel","crab","shrimp","snail","gulper","leviathan","peeper","bladder","boomer","hoverfish","garryfish","reginald","anemonecrab","coralcrab","spinetail","spineytail","halfmoon","pneumo","quadrate","seaolive","geordie","houndgar","scoutray","jellyring","flashslug","marrowbreach","nibbler","sandspear","bluemoon","harvestmoon","urchin","mussel","seafrog"};
        string lower=text.ToLowerInvariant();
        foreach(string key in keys)if(lower.Contains(key))return true;
        return false;
    }
    static bool ForceKeyMode;
    static int RootOffset(Reader r,ulong obj){
        int off;return r.Props(r.Q(obj+16)).TryGetValue("RootComponent",out off)?off:0x1C0;
    }
    sealed class ProbeActor {
        internal ulong Ptr,Root;internal string Cls,Name,Outer;internal double Dist;internal object Fields;
    }
    static bool HasRoot(Reader r,ulong obj){
        int off;if(!r.Props(r.Q(obj+16)).TryGetValue("RootComponent",out off))return false;
        return r.Q(obj+(ulong)off)>65536;
    }
    static object[] FunctionDump(Reader r,ulong cp){
        List<object> list=new List<object>();HashSet<ulong> seen=new HashSet<ulong>();
        ulong f=r.Q(cp+0x48);
        while(f>65536&&seen.Add(f)&&seen.Count<6000){
            try{
                if(r.ClassName(r.Q(f+16))=="Function"){
                    Dictionary<string,int> props=r.Props(f);
                    ulong func=r.Q(f+0xD8);
                    Dictionary<string,object> types=new Dictionary<string,object>();
                    ulong p=r.Q(f+0x50);HashSet<ulong> ps=new HashSet<ulong>();
                    while(p>65536&&ps.Add(p)&&ps.Count<4000){
                        string pn=r.NameIndex(r.U(p+0x20));
                        if(pn.Length>0&&!types.ContainsKey(pn))types[pn]=new{t=r.ClassName(r.Q(p+16)),size=r.I(p+0x34),dim=r.I(p+0x30),ptr0="0x"+r.Q(p+0x70).ToString("X"),ptr0_name=r.Name(r.Q(p+0x70)),ptr0_cls=r.Q(p+0x70)>65536?r.ClassName(r.Q(r.Q(p+0x70)+16)):"",extra=BitConverter.ToString(r.Read(p+0x60,0x40))};
                        p=r.Q(p+0x18);
                    }
                    list.Add(new{name=r.Name(f),parms=props.OrderBy(kv=>kv.Value).Take(64).Select(kv=>new{n=kv.Key,off=kv.Value,type=types.ContainsKey(kv.Key)?types[kv.Key]:null}).ToArray(),tail=BitConverter.ToString(r.Read(f+0xA0,0x50)),func="0x"+func.ToString("X"),code=func>65536?BitConverter.ToString(r.Read(func,0x120)):""});
                }
            }catch{}
            f=r.Q(f+0x28);
        }
        return list.ToArray();
    }
    static void FishProbe(){
        int pid=Engine.TargetPid>0?Engine.TargetPid:Native.GamePid();
        if(pid==0)throw new InvalidOperationException("等待 Subnautica 2 运行");
        using(Reader r=new Reader(pid)){
            IntPtr[] modules=new IntPtr[1];uint needed;
            if(!Native.EnumProcessModulesEx(r.Handle,modules,8,out needed,3)||modules[0]==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
            ulong b=(ulong)modules[0].ToInt64();bool layout=false;
            foreach(ulong[] profile in new ulong[][]{new ulong[]{0xc43ee00,0xc50d250},new ulong[]{0xc445e00,0xc514250}}){
                r.Pool=b+profile[0];r.Objects=b+profile[1];r.ResetNames();
                if(r.NameIndex(0)!="None")continue;
                try{r.RefreshObjects();layout=true;break;}catch(InvalidDataException){}
            }
            if(!layout)throw new InvalidDataException("当前游戏版本与资源配置不匹配");
            ulong ue4ss=Native.ModuleBase(pid,"UE4SS.dll");
            string ue4ssState="";
            if(ue4ss>65536){
                ulong peInternal=ue4ss+0x135E860UL,piInternal=ue4ss+0x135E8A0UL;
                byte[] fnBytes=r.Read(peInternal,32);ulong fn0=BitConverter.ToUInt64(fnBytes,0),fn1=BitConverter.ToUInt64(fnBytes,16);
                ue4ssState="base=0x"+ue4ss.ToString("X")+" pe_internal=0x"+peInternal.ToString("X")+" q="+BitConverter.ToString(r.Read(peInternal,64))+
                    " pi_internal=0x"+piInternal.ToString("X")+" q="+BitConverter.ToString(r.Read(piInternal,64))+
                    " fn0=0x"+fn0.ToString("X")+" fn0_code="+(fn0>65536?BitConverter.ToString(r.Read(fn0,0x60)):"")+
                    " fn1=0x"+fn1.ToString("X")+" fn1_code="+(fn1>65536?BitConverter.ToString(r.Read(fn1,0x60)):"");
            }
            ulong pawn=0,controller=0;
            foreach(ulong o in r.AllObjects()){
                if((r.U(o+8)&0x30)!=0)continue;
                ulong cp=r.Q(o+16);string cn=r.ClassName(cp);
                if(cn.IndexOf("PlayerController",StringComparison.Ordinal)<0||cn.StartsWith("Default__",StringComparison.Ordinal))continue;
                int po,pv;Dictionary<string,int> props=r.Props(cp);
                if(!props.TryGetValue("Pawn",out po)||!props.TryGetValue("Player",out pv))continue;
                ulong p=r.Q(o+(ulong)po),player=r.Q(o+(ulong)pv);
                if(p<65536||player<65536)continue;
                if(r.ClassName(r.Q(player+16)).IndexOf("LocalPlayer",StringComparison.Ordinal)<0)continue;
                pawn=p;controller=o;break;
            }
            V3 playerPos=V3.Zero;
            if(pawn>65536){ulong root=r.Q(pawn+(ulong)RootOffset(r,pawn));if(root>65536)playerPos=r.Vec(root+0x220);}
            List<ProbeActor> found=new List<ProbeActor>();
            Dictionary<string,int> classCounts=new Dictionary<string,int>();
            HashSet<ulong> classIds=new HashSet<ulong>(),fishPtrs=new HashSet<ulong>();
            foreach(ulong o in r.AllObjects()){
                if((r.U(o+8)&0x30)!=0)continue;
                ulong cp=r.Q(o+16);string cn=r.ClassName(cp),nm=r.Name(o);
                if(nm.StartsWith("Default__",StringComparison.Ordinal))continue;
                if(!CreatureName(cn)||!cn.EndsWith("_C",StringComparison.Ordinal)||!HasRoot(r,o))continue;
                int count;classCounts[cn]=classCounts.TryGetValue(cn,out count)?count+1:1;classIds.Add(cp);fishPtrs.Add(o);
                int rootOff=RootOffset(r,o);ulong root=r.Q(o+(ulong)rootOff);
                V3 pos=r.Vec(root+0x220);
                double dist=playerPos.Valid&&pos.Valid?(pos-playerPos).Length/100:-1;
                Dictionary<string,int> props=r.Props(cp);
                found.Add(new ProbeActor{Ptr=o,Root=root,Cls=cn,Name=nm,Outer=r.Name(r.Q(o+32)),Dist=dist,
                    Fields=props.Where(kv=>kv.Key.IndexOf("Pickup",StringComparison.OrdinalIgnoreCase)>=0||kv.Key.IndexOf("Interact",StringComparison.OrdinalIgnoreCase)>=0||kv.Key.IndexOf("Auto",StringComparison.OrdinalIgnoreCase)>=0||kv.Key.IndexOf("Magnet",StringComparison.OrdinalIgnoreCase)>=0||kv.Key.IndexOf("ItemType",StringComparison.OrdinalIgnoreCase)>=0)
                        .Take(40).Select(kv=>new{n=kv.Key,off=kv.Value,v=BitConverter.ToString(r.Read(o+(ulong)kv.Value,12))}).ToArray()});
            }
            List<object> actors=found.OrderBy(a=>a.Dist<0?double.MaxValue:a.Dist).Take(200).Select(a=>new{ptr="0x"+a.Ptr.ToString("X"),cls=a.Cls,name=a.Name,outer=a.Outer,dist_m=Math.Round(a.Dist,2),root="0x"+a.Root.ToString("X"),fields=a.Fields}).Cast<object>().ToList();
            List<object> components=new List<object>(),pickups=new List<object>();
            foreach(ulong o in r.AllObjects()){
                if((r.U(o+8)&0x30)!=0)continue;
                ulong cp=r.Q(o+16);string cn=r.ClassName(cp),nm=r.Name(o);
                if(nm.StartsWith("Default__",StringComparison.Ordinal))continue;
                ulong outer=r.Q(o+32);if(!fishPtrs.Contains(outer))continue;
                bool interactionClass=cn=="UWEInteractComponent"||cn.IndexOf("InteractionComponent",StringComparison.OrdinalIgnoreCase)>=0;
                bool pickupClass=cn.IndexOf("Pickup",StringComparison.OrdinalIgnoreCase)>=0;
                if(!interactionClass&&!pickupClass)continue;
                Dictionary<string,int> props=r.Props(cp);
                object entry=new{ptr="0x"+o.ToString("X"),cls=cn,name=nm,outer=r.Name(outer),outer_cls=r.ClassName(r.Q(outer+16)),
                    fields=props.Where(kv=>kv.Key.IndexOf("Distance",StringComparison.OrdinalIgnoreCase)>=0||kv.Key.IndexOf("Range",StringComparison.OrdinalIgnoreCase)>=0||kv.Key.IndexOf("Radius",StringComparison.OrdinalIgnoreCase)>=0||kv.Key.IndexOf("Interact",StringComparison.OrdinalIgnoreCase)>=0||kv.Key.IndexOf("Target",StringComparison.OrdinalIgnoreCase)>=0||kv.Key.IndexOf("Enabled",StringComparison.OrdinalIgnoreCase)>=0||kv.Key.IndexOf("Tag",StringComparison.OrdinalIgnoreCase)>=0||kv.Key.IndexOf("Pickup",StringComparison.OrdinalIgnoreCase)>=0||kv.Key.IndexOf("Auto",StringComparison.OrdinalIgnoreCase)>=0||kv.Key.IndexOf("Magnet",StringComparison.OrdinalIgnoreCase)>=0)
                        .Take(60).Select(kv=>new{n=kv.Key,off=kv.Value,v=BitConverter.ToString(r.Read(o+(ulong)kv.Value,12))}).ToArray()};
                if(interactionClass)components.Add(entry);else pickups.Add(entry);
            }
            HashSet<ulong> fnClasses=new HashSet<ulong>(classIds);
            foreach(string wanted in new[]{"UWEInteractComponent","GA_Interact_C","GA_Pickup_C","SN2PickupItem","BP_BasePickupItem_C","BP_Character_01_C","UWEPersistentPickupInterface","UWEItemPickup","UWEAbilitySystemComponent","UWEInventoryComponent"}){
                foreach(ulong o in r.AllObjects()){
                    if((r.U(o+8)&0x30)!=0)continue;
                    ulong cp=r.Q(o+16);
                    if(cp>0x100000000UL&&r.ClassName(cp)==wanted){fnClasses.Add(cp);break;}
                }
            }
            List<object> functions=new List<object>();
            foreach(ulong cp in fnClasses)functions.Add(new{cls=r.ClassName(cp),ptr="0x"+cp.ToString("X"),functions=FunctionDump(r,cp)});
            foreach(string wanted in new[]{"UWEItemPickup","UWEPersistentPickupInterface"}){
                foreach(ulong o in r.AllObjects()){
                    if(r.Name(o)!=wanted)continue;
                    ulong ocp=r.Q(o+16);string ocn=r.ClassName(ocp);
                    if(ocn!="Class"&&ocn!="BlueprintGeneratedClass")continue;
                    functions.Add(new{cls=wanted+"_class",ptr="0x"+o.ToString("X"),functions=FunctionDump(r,o)});
                    break;
                }
            }
            object targetStruct=null;
            foreach(ulong o in r.AllObjects()){
                if((r.U(o+8)&0x30)!=0)continue;
                if(r.Name(o)!="UWETargetActor")continue;
                targetStruct=new{ptr="0x"+o.ToString("X"),cls=r.ClassName(r.Q(o+16)),props=r.Props(o).OrderBy(kv=>kv.Value).Select(kv=>new{n=kv.Key,off=kv.Value,hex="0x"+kv.Value.ToString("X")}).ToArray()};
                break;
            }
            object interactComponent=null;
            foreach(ulong o in r.AllObjects()){
                if((r.U(o+8)&0x30)!=0)continue;
                ulong cp=r.Q(o+16);
                if(r.ClassName(cp)!="UWEInteractComponent")continue;
                if(r.Q(o+32)!=controller)continue;
                Dictionary<string,int> props=r.Props(cp);
                interactComponent=new{ptr="0x"+o.ToString("X"),name=r.Name(o),
                    props=props.OrderBy(kv=>kv.Value).Select(kv=>new{n=kv.Key,off=kv.Value,hex="0x"+kv.Value.ToString("X"),v=BitConverter.ToString(r.Read(o+(ulong)kv.Value,24))}).ToArray(),
                    hover=props.ContainsKey("HoverTarget")?BitConverter.ToString(r.Read(o+(ulong)props["HoverTarget"],0x138)):"",
                    selected=props.ContainsKey("SelectedTarget")?BitConverter.ToString(r.Read(o+(ulong)props["SelectedTarget"],0x138)):""};
                break;
            }
            Files.WriteJson("evidence/fish-probe.json",new{pid=pid,base_addr="0x"+b.ToString("X"),ue4ss=ue4ssState,pawn="0x"+pawn.ToString("X"),controller="0x"+controller.ToString("X"),player=playerPos,
                classes=classCounts.OrderByDescending(kv=>kv.Value).Select(kv=>new{cls=kv.Key,count=kv.Value}).ToArray(),
                actors=actors,components=components,pickups=pickups,function_classes=functions,target_struct=targetStruct,interact_component=interactComponent});
            Console.WriteLine("fish probe: classes="+classCounts.Count+" actors="+actors.Count+" components="+components.Count+" pickups="+pickups.Count);
        }
    }
    static string[] PickableClasses(){
        return new[]{"BP_SpineyTail_C","BP_Pneumo_C","BP_JellyRing_C","BP_WaterSlug_C","BP_Sandspear_Juvenile_C","BP_Halfmoon_C","BP_Quadrate_C","BP_SeaOlive_C","BP_Geordie_C","BP_ElectricGeordie_C","BP_FlashSlug_C","BP_ScoutRay_C","BP_Houndgar_C","BP_Marrowbreach_C","BP_NibblerShark_C","BP_Seafrog_C","BP_FlashFish_C"};
    }
    static void FishHoverTest(){
        int pid=Engine.TargetPid>0?Engine.TargetPid:Native.GamePid();
        if(pid==0)throw new InvalidOperationException("等待 Subnautica 2 运行");
        using(Reader r=new Reader(pid)){
            IntPtr[] modules=new IntPtr[1];uint needed;
            if(!Native.EnumProcessModulesEx(r.Handle,modules,8,out needed,3)||modules[0]==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
            ulong b=(ulong)modules[0].ToInt64();bool layout=false;
            foreach(ulong[] profile in new ulong[][]{new ulong[]{0xc43ee00,0xc50d250},new ulong[]{0xc445e00,0xc514250}}){
                r.Pool=b+profile[0];r.Objects=b+profile[1];r.ResetNames();
                if(r.NameIndex(0)!="None")continue;
                try{r.RefreshObjects();layout=true;break;}catch(InvalidDataException){}
            }
            if(!layout)throw new InvalidDataException("当前游戏版本与资源配置不匹配");
            ulong pawn=0,controller=0;
            foreach(ulong o in r.AllObjects()){
                if((r.U(o+8)&0x30)!=0)continue;
                ulong cp=r.Q(o+16);string cn=r.ClassName(cp);
                if(cn.IndexOf("PlayerController",StringComparison.Ordinal)<0||cn.StartsWith("Default__",StringComparison.Ordinal))continue;
                int po,pv;Dictionary<string,int> props=r.Props(cp);
                if(!props.TryGetValue("Pawn",out po)||!props.TryGetValue("Player",out pv))continue;
                ulong p=r.Q(o+(ulong)po),player=r.Q(o+(ulong)pv);
                if(p<65536||player<65536)continue;
                if(r.ClassName(r.Q(player+16)).IndexOf("LocalPlayer",StringComparison.Ordinal)<0)continue;
                pawn=p;controller=o;break;
            }
            if(pawn<65536)throw new InvalidOperationException("未找到本机角色");
            ulong root=r.Q(pawn+(ulong)RootOffset(r,pawn));V3 playerPos=root>65536?r.Vec(root+0x220):V3.Zero;
            ulong component=0;Dictionary<string,int> compProps=null;
            HashSet<string> pickable=new HashSet<string>(PickableClasses(),StringComparer.Ordinal);
            ulong bestFish=0;string bestClass="";double bestDist=double.MaxValue;
            foreach(ulong o in r.AllObjects()){
                if((r.U(o+8)&0x30)!=0)continue;
                ulong cp=r.Q(o+16);string cn=r.ClassName(cp);
                if(cn.StartsWith("Default__",StringComparison.Ordinal))continue;
                if(component==0&&cn=="UWEInteractComponent"&&r.Q(o+32)==controller){component=o;compProps=r.Props(cp);continue;}
                if(!pickable.Contains(cn)||!HasRoot(r,o))continue;
                int ro=RootOffset(r,o);ulong rt=r.Q(o+(ulong)ro);V3 pos=r.Vec(rt+0x220);
                if(!pos.Valid)continue;
                double d=(pos-playerPos).Length/100;
                if(d<bestDist){bestDist=d;bestFish=o;bestClass=cn;}
            }
            if(component==0||compProps==null)throw new InvalidOperationException("未找到交互组件");
            if(bestFish==0)throw new InvalidOperationException("附近没有可拾取鱼类");
            // Raise every reach gate the game uses for hover/pickup before forcing the target.
            int hoverOff;if(compProps.TryGetValue("UWEMaxHoverTargetMeters",out hoverOff))r.WInt(component+(ulong)hoverOff,300);
            foreach(ulong o in r.AllObjects()){
                if((r.U(o+8)&0x30)!=0||r.Q(o+32)!=pawn)continue;
                ulong cp=r.Q(o+16);string cn=r.ClassName(cp);
                if(cn=="GA_Pickup_C"||cn=="GA_Interact_C"){
                    Dictionary<string,int> props=r.Props(cp);int io,fo;
                    if(props.TryGetValue("MaxPickupDistanceMeters",out io))r.WInt(o+(ulong)io,300);
                    if(props.TryGetValue("MaxDistance",out fo))r.WFloat(o+(ulong)fo,30000f);
                }else if(cn=="WidgetInteractionComponent"){
                    int fo;if(r.Props(cp).TryGetValue("InteractionDistance",out fo))r.WFloat(o+(ulong)fo,30000f);
                }
            }
            int forcedOff;if(!compProps.TryGetValue("ForcedHoverTargetActor",out forcedOff))throw new InvalidOperationException("交互组件缺少 ForcedHoverTargetActor");
            ulong forcedAddress=component+(ulong)forcedOff;
            r.WBytes(forcedAddress,BitConverter.GetBytes(bestFish));
            System.Threading.Thread.Sleep(700);
            List<object> abilityHover=new List<object>();
            foreach(ulong o in r.AllObjects()){
                if((r.U(o+8)&0x30)!=0||r.Q(o+32)!=pawn)continue;
                ulong cp=r.Q(o+16);string cn=r.ClassName(cp);
                if(cn!="GA_Pickup_C"&&cn!="GA_Interact_C")continue;
                int off;r.Props(cp).TryGetValue("HoverTargetActor",out off);
                abilityHover.Add(new{cls=cn,off=off,hover="0x"+(off>0?r.Q(o+(ulong)off):0).ToString("X")});
            }
            byte[] scan=r.Read(component,0x1400);
            List<object> hits=new List<object>();
            for(int i=0;i<=scan.Length-8;i+=8){
                if(BitConverter.ToUInt64(scan,i)==bestFish){
                    ulong address=component+(ulong)i;
                    hits.Add(new{off="0x"+i.ToString("X"),addr="0x"+address.ToString("X"),before=BitConverter.ToString(r.Read(address-0x38,0x38)),
                        struct_bytes=BitConverter.ToString(r.Read(address,0x138))});
                }
            }
            bool keySent=false,fishAlive=true;uint keyPid=0;
            if(ForceKeyMode){
                for(int i=0;i<3000;i++){
                    IntPtr fg=Native.GetForegroundWindow();uint owner=0;
                    if(fg!=IntPtr.Zero)Native.GetWindowThreadProcessId(fg,out owner);
                    if(owner==(uint)pid){
                        keyPid=owner;
                        Native.SendKeyboard(0x45,true);System.Threading.Thread.Sleep(40);Native.SendKeyboard(0x45,false);
                        keySent=true;break;
                    }
                    System.Threading.Thread.Sleep(200);
                }
                if(keySent){
                    System.Threading.Thread.Sleep(1500);
                    int idx=r.I(bestFish+12);
                    fishAlive=r.Valid(bestFish,idx)&&(r.U(bestFish+8)&0x30)==0;
                }
            }
            r.WBytes(forcedAddress,new byte[8]);
            Files.WriteJson("evidence/fish-hover-test.json",new{pid=pid,pawn="0x"+pawn.ToString("X"),controller="0x"+controller.ToString("X"),
                component="0x"+component.ToString("X"),component_props=compProps.OrderBy(kv=>kv.Value).Select(kv=>new{n=kv.Key,off=kv.Value}).ToArray(),
                fish="0x"+bestFish.ToString("X"),fish_class=bestClass,fish_distance_m=Math.Round(bestDist,2),ability_hover=abilityHover,hits=hits,
                key_sent=keySent,key_pid=keyPid,fish_alive_after=fishAlive});
            Console.WriteLine("fish hover test: "+bestClass+" @"+Math.Round(bestDist,2)+"m hits="+hits.Count);
        }
    }
    static ulong FindClassFunction(Reader r,ulong cp,string name){
        HashSet<ulong> classes=new HashSet<ulong>();
        while(cp>65536&&classes.Add(cp)&&classes.Count<24){
            ulong f=r.Q(cp+0x48);HashSet<ulong> seen=new HashSet<ulong>();
            while(f>65536&&seen.Add(f)&&seen.Count<8000){
                try{if(r.ClassName(r.Q(f+16))=="Function"&&r.Name(f)==name)return f;}catch{}
                f=r.Q(f+0x28);
            }
            cp=r.Q(cp+0x40);
        }
        return 0;
    }
    static bool ProcessEventCall(Reader r,ulong processEvent,ulong obj,ulong func,byte[] parms,out uint exit,out string error){
        exit=0;error="";
        IntPtr page=Native.VirtualAllocEx(r.Handle,IntPtr.Zero,(UIntPtr)0x1000,0x3000,0x40);
        if(page==IntPtr.Zero){error="VirtualAllocEx failed";return false;}
        bool release=true;
        try{
            ulong start=(ulong)page.ToInt64(),paramsAddress=start+0x800;
            List<byte> stub=new List<byte>();
            stub.AddRange(new byte[]{0x48,0xB9});stub.AddRange(BitConverter.GetBytes(obj));
            stub.AddRange(new byte[]{0x48,0xBA});stub.AddRange(BitConverter.GetBytes(func));
            stub.AddRange(new byte[]{0x49,0xB8});stub.AddRange(BitConverter.GetBytes(paramsAddress));
            stub.AddRange(new byte[]{0x48,0xB8});stub.AddRange(BitConverter.GetBytes(processEvent));
            stub.AddRange(new byte[]{0x48,0x83,0xEC,0x28,0xFF,0xD0,0x48,0x83,0xC4,0x28,0xC3});
            if(!r.WBytes(start,stub.ToArray())){error="stub write failed";return false;}
            if(!r.WBytes(paramsAddress,parms)){error="params write failed";return false;}
            uint old;Native.VirtualProtectEx(r.Handle,(IntPtr)(long)start,(UIntPtr)0x1000,0x20,out old);
            Native.FlushInstructionCache(r.Handle,(IntPtr)(long)start,(UIntPtr)stub.Count);
            uint tid;IntPtr thread=Native.CreateRemoteThread(r.Handle,IntPtr.Zero,0,(IntPtr)(long)start,IntPtr.Zero,0,out tid);
            if(thread==IntPtr.Zero){error="CreateRemoteThread failed "+System.Runtime.InteropServices.Marshal.GetLastWin32Error();return false;}
            try{
                uint wait=Native.WaitForSingleObject(thread,3000);
                if(wait!=0){release=false;error="thread wait timeout (code page left allocated)";return false;}
                Native.GetExitCodeThread(thread,out exit);
            }finally{Native.CloseHandle(thread);}
            byte[] readback=r.Read(paramsAddress,parms.Length);
            Array.Copy(readback,parms,parms.Length);
            return true;
        }finally{if(release)Native.VirtualFreeEx(r.Handle,page,UIntPtr.Zero,0x8000);}
    }
    static void FishAbilityTest(){
        int pid=Engine.TargetPid>0?Engine.TargetPid:Native.GamePid();
        if(pid==0)throw new InvalidOperationException("等待 Subnautica 2 运行");
        using(Reader r=new Reader(pid)){
            IntPtr[] modules=new IntPtr[1];uint needed;
            if(!Native.EnumProcessModulesEx(r.Handle,modules,8,out needed,3)||modules[0]==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
            ulong b=(ulong)modules[0].ToInt64();bool layout=false;
            foreach(ulong[] profile in new ulong[][]{new ulong[]{0xc43ee00,0xc50d250},new ulong[]{0xc445e00,0xc514250}}){
                r.Pool=b+profile[0];r.Objects=b+profile[1];r.ResetNames();
                if(r.NameIndex(0)!="None")continue;
                try{r.RefreshObjects();layout=true;break;}catch(InvalidDataException){}
            }
            if(!layout)throw new InvalidDataException("当前游戏版本与资源配置不匹配");
            ulong processEvent=b+0x15E6D20UL;
            byte[] prologue=r.Read(processEvent,12);
            if(prologue[0]!=0x40||prologue[1]!=0x55||prologue[2]!=0x56){throw new InvalidDataException("ProcessEvent 版本未匹配");}
            ulong pawn=0,controller=0;
            foreach(ulong o in r.AllObjects()){
                if((r.U(o+8)&0x30)!=0)continue;
                ulong cp=r.Q(o+16);string cn=r.ClassName(cp);
                if(cn.IndexOf("PlayerController",StringComparison.Ordinal)<0||cn.StartsWith("Default__",StringComparison.Ordinal))continue;
                int po,pv;Dictionary<string,int> props=r.Props(cp);
                if(!props.TryGetValue("Pawn",out po)||!props.TryGetValue("Player",out pv))continue;
                ulong p=r.Q(o+(ulong)po),player=r.Q(o+(ulong)pv);
                if(p<65536||player<65536)continue;
                if(r.ClassName(r.Q(player+16)).IndexOf("LocalPlayer",StringComparison.Ordinal)<0)continue;
                pawn=p;controller=o;break;
            }
            if(pawn<65536)throw new InvalidOperationException("未找到本机角色");
            ulong root=r.Q(pawn+(ulong)RootOffset(r,pawn));V3 playerPos=root>65536?r.Vec(root+0x220):V3.Zero;
            ulong component=0,asc=0,pickup=0;Dictionary<string,int> compProps=null;
            HashSet<string> pickable=new HashSet<string>(PickableClasses(),StringComparer.Ordinal);
            ulong bestFish=0;string bestClass="";double bestDist=double.MaxValue;
            foreach(ulong o in r.AllObjects()){
                if((r.U(o+8)&0x30)!=0)continue;
                ulong cp=r.Q(o+16);string cn=r.ClassName(cp);
                if(cn.StartsWith("Default__",StringComparison.Ordinal))continue;
                if(component==0&&cn=="UWEInteractComponent"&&r.Q(o+32)==controller){component=o;compProps=r.Props(cp);continue;}
                if(cn=="GA_Pickup_C"&&r.Q(o+32)==pawn){pickup=o;continue;}
                if(asc==0&&cn.IndexOf("AbilitySystemComponent",StringComparison.Ordinal)>=0){
                    ulong outer=r.Q(o+32);
                    if(outer==pawn||outer==controller||r.ClassName(r.Q(outer+16)).IndexOf("PlayerState",StringComparison.Ordinal)>=0)asc=o;
                }
                if(!pickable.Contains(cn)||!HasRoot(r,o))continue;
                int ro=RootOffset(r,o);ulong rt=r.Q(o+(ulong)ro);V3 pos=r.Vec(rt+0x220);
                if(!pos.Valid)continue;
                double d=(pos-playerPos).Length/100;
                if(d<bestDist){bestDist=d;bestFish=o;bestClass=cn;}
            }
            if(component==0)throw new InvalidOperationException("未找到交互组件");
            if(bestFish==0)throw new InvalidOperationException("附近没有可拾取鱼类");
            int hoverOff;if(compProps.TryGetValue("UWEMaxHoverTargetMeters",out hoverOff))r.WInt(component+(ulong)hoverOff,300);
            ulong pickupFunc=0,ascFunc=0;int pickupParms=8;
            if(pickup>65536){
                pickupFunc=FindClassFunction(r,r.Q(pickup+16),"K2_ActivateAbility");
                if(pickupFunc>65536)pickupParms=Math.Max(8,(int)BitConverter.ToUInt16(r.Read(pickupFunc+0xB6,2),0));
            }
            if(asc>65536)ascFunc=FindClassFunction(r,r.Q(asc+16),"TryActivateAbilityByClass");
            int forcedOff;compProps.TryGetValue("ForcedHoverTargetActor",out forcedOff);
            ulong forcedAddress=component+(ulong)forcedOff;
            r.WBytes(forcedAddress,BitConverter.GetBytes(bestFish));
            System.Threading.Thread.Sleep(300);
            byte[] parms=new byte[Math.Max(pickupParms,16)];
            bool called=false;uint exit=0;string error="";int returnOffset=-1;
            if(asc>65536&&ascFunc>65536){
                ulong abilityClass=r.Q(pickup+16);
                BitConverter.GetBytes(abilityClass).CopyTo(parms,0);parms[8]=1;
                returnOffset=(int)BitConverter.ToUInt16(r.Read(ascFunc+0xB8,2),0);
                called=ProcessEventCall(r,processEvent,asc,ascFunc,parms,out exit,out error);
            }else if(pickupFunc>65536){
                Array.Clear(parms,0,parms.Length);
                returnOffset=(int)BitConverter.ToUInt16(r.Read(pickupFunc+0xB8,2),0);
                called=ProcessEventCall(r,processEvent,pickup,pickupFunc,parms,out exit,out error);
            }else error="没有可调用的能力函数";
            System.Threading.Thread.Sleep(1500);
            int fishIndex=r.I(bestFish+12);uint fishFlags=r.U(bestFish+8);
            bool valid=r.Valid(bestFish,fishIndex);
            bool destroyed=false,hidden=false;
            try{
                BoolField field;
                if(r.TryBoolField(r.Q(bestFish+16),"bActorIsBeingDestroyed",out field))destroyed=field.IsSet(r.Read(bestFish+(ulong)field.Offset,1)[0]);
                if(r.TryBoolField(r.Q(bestFish+16),"bHidden",out field))hidden=field.IsSet(r.Read(bestFish+(ulong)field.Offset,1)[0]);
            }catch{}
            r.WBytes(forcedAddress,new byte[8]);
            object returnValue=null;
            if(called&&returnOffset>=0&&returnOffset<parms.Length)returnValue=parms[returnOffset];
            string ascClass=asc>65536?r.ClassName(r.Q(asc+16)):"";
            Files.WriteJson("evidence/fish-ability-test.json",new{pid=pid,process_event="0x"+processEvent.ToString("X"),pawn="0x"+pawn.ToString("X"),controller="0x"+controller.ToString("X"),
                component="0x"+component.ToString("X"),asc="0x"+asc.ToString("X"),asc_class=ascClass,pickup="0x"+pickup.ToString("X"),pickup_func="0x"+pickupFunc.ToString("X"),asc_func="0x"+ascFunc.ToString("X"),
                fish="0x"+bestFish.ToString("X"),fish_class=bestClass,fish_distance_m=Math.Round(bestDist,2),
                called=called,exit_code=exit,error=error,return_offset=returnOffset,return_value=returnValue,
                fish_valid=valid,fish_flags="0x"+fishFlags.ToString("X"),fish_destroyed=destroyed,fish_hidden=hidden});
            Console.WriteLine("fish ability test: "+bestClass+" called="+called+" error="+error+" valid="+valid+" destroyed="+destroyed);
        }
    }
    static void InputProbe(){
        int pid=Engine.TargetPid>0?Engine.TargetPid:Native.GamePid();
        if(pid==0)throw new InvalidOperationException("等待 Subnautica 2 运行");
        using(Reader r=new Reader(pid)){
            IntPtr[] modules=new IntPtr[1];uint needed;
            if(!Native.EnumProcessModulesEx(r.Handle,modules,8,out needed,3)||modules[0]==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
            ulong b=(ulong)modules[0].ToInt64();bool layout=false;
            foreach(ulong[] profile in new ulong[][]{new ulong[]{0xc43ee00,0xc50d250},new ulong[]{0xc445e00,0xc514250}}){
                r.Pool=b+profile[0];r.Objects=b+profile[1];r.ResetNames();
                if(r.NameIndex(0)!="None")continue;
                try{r.RefreshObjects();layout=true;break;}catch(InvalidDataException){}
            }
            if(!layout)throw new InvalidDataException("当前游戏版本与资源配置不匹配");
            ulong pawn=0;
            foreach(ulong o in r.AllObjects()){
                if((r.U(o+8)&0x30)!=0)continue;
                ulong cp=r.Q(o+16);string cn=r.ClassName(cp);
                if(cn.IndexOf("PlayerController",StringComparison.Ordinal)<0||cn.StartsWith("Default__",StringComparison.Ordinal))continue;
                int po;if(!r.Props(cp).TryGetValue("Pawn",out po))continue;
                ulong p=r.Q(o+(ulong)po);
                if(p<65536||r.ClassName(r.Q(p+16)).IndexOf("Character",StringComparison.OrdinalIgnoreCase)<0)continue;
                pawn=p;break;
            }
            Dictionary<string,ulong> actions=new Dictionary<string,ulong>();
            Dictionary<string,string> actionNames=new Dictionary<string,string>();
            foreach(ulong o in r.AllObjects()){
                if((r.U(o+8)&0x30)!=0||r.Q(o+32)!=pawn)continue;
                ulong cp=r.Q(o+16);string cn=r.ClassName(cp);
                if(cn!="GA_Pickup_C"&&cn!="GA_Interact_C")continue;
                int off;if(!r.Props(cp).TryGetValue("InputAction",out off))continue;
                ulong action=r.Q(o+(ulong)off);
                if(action<65536)continue;
                actions[cn]=action;actionNames[cn]=r.Name(action);
            }
            List<object> contexts=new List<object>();
            foreach(ulong o in r.AllObjects()){
                if((r.U(o+8)&0x30)!=0)continue;
                ulong cp=r.Q(o+16);
                if(r.ClassName(cp)!="InputMappingContext")continue;
                int off;if(!r.Props(cp).TryGetValue("Mappings",out off))continue;
                ulong data=r.Q(o+(ulong)off);int count=r.I(o+(ulong)off+8);
                if(data<65536||count<=0||count>500)continue;
                int bytes=Math.Min(count*0x60,0x20000);
                byte[] raw=r.Read(data,bytes);
                List<object> hits=new List<object>();
                foreach(KeyValuePair<string,ulong> pair in actions){
                    for(int j=0;j<=raw.Length-16;j+=8){
                        if(BitConverter.ToUInt64(raw,j)!=pair.Value)continue;
                        uint nameIndex=BitConverter.ToUInt32(raw,j+8);
                        string keyName=r.NameIndex(nameIndex);
                        hits.Add(new{action=pair.Key,action_name=actionNames[pair.Key],offset="0x"+j.ToString("X"),key=keyName,key_index=nameIndex});
                    }
                }
                contexts.Add(new{ptr="0x"+o.ToString("X"),name=r.Name(o),count=count,data="0x"+data.ToString("X"),hits=hits,raw=BitConverter.ToString(raw,0,Math.Min(raw.Length,0xC0))});
            }
            Files.WriteJson("evidence/input-probe.json",new{pid=pid,pawn="0x"+pawn.ToString("X"),actions=actions.Select(kv=>new{ability=kv.Key,action="0x"+kv.Value.ToString("X"),name=actionNames[kv.Key]}).ToArray(),contexts=contexts});
            Console.WriteLine("input probe: actions="+actions.Count+" contexts="+contexts.Count);
        }
    }
    static void FishCapsuleTest(){
        int pid=Engine.TargetPid>0?Engine.TargetPid:Native.GamePid();
        if(pid==0)throw new InvalidOperationException("等待 Subnautica 2 运行");
        using(Reader r=new Reader(pid)){
            IntPtr[] modules=new IntPtr[1];uint needed;
            if(!Native.EnumProcessModulesEx(r.Handle,modules,8,out needed,3)||modules[0]==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
            ulong b=(ulong)modules[0].ToInt64();bool layout=false;
            foreach(ulong[] profile in new ulong[][]{new ulong[]{0xc43ee00,0xc50d250},new ulong[]{0xc445e00,0xc514250}}){
                r.Pool=b+profile[0];r.Objects=b+profile[1];r.ResetNames();
                if(r.NameIndex(0)!="None")continue;
                try{r.RefreshObjects();layout=true;break;}catch(InvalidDataException){}
            }
            if(!layout)throw new InvalidDataException("当前游戏版本与资源配置不匹配");
            ulong pawn=0,controller=0;
            foreach(ulong o in r.AllObjects()){
                if((r.U(o+8)&0x30)!=0)continue;
                ulong cp=r.Q(o+16);string cn=r.ClassName(cp);
                if(cn.IndexOf("PlayerController",StringComparison.Ordinal)<0||cn.StartsWith("Default__",StringComparison.Ordinal))continue;
                int po;if(!r.Props(cp).TryGetValue("Pawn",out po))continue;
                ulong p=r.Q(o+(ulong)po);
                if(p<65536)continue;
                pawn=p;controller=o;break;
            }
            if(pawn<65536)throw new InvalidOperationException("未找到本机角色");
            ulong root=r.Q(pawn+(ulong)RootOffset(r,pawn));V3 playerPos=root>65536?r.Vec(root+0x220):V3.Zero;
            ulong component=0;Dictionary<string,int> compProps=null;
            foreach(ulong o in r.AllObjects()){
                if((r.U(o+8)&0x30)!=0)continue;
                ulong cp=r.Q(o+16);
                if(r.ClassName(cp)!="UWEInteractComponent"||r.Q(o+32)!=controller)continue;
                component=o;compProps=r.Props(cp);break;
            }
            if(component==0)throw new InvalidOperationException("未找到交互组件");
            int hoverOff,hoverCapsuleOff;compProps.TryGetValue("UWEMaxHoverTargetMeters",out hoverOff);compProps.TryGetValue("UWEMaxHoverTargetCapsuleHeightMeters",out hoverCapsuleOff);
            int originalHover=r.I(component+(ulong)hoverOff),originalCapsule=r.I(component+(ulong)hoverCapsuleOff);
            for(int i=0;i<3000;i++){
                IntPtr fg=Native.GetForegroundWindow();uint owner=0;if(fg!=IntPtr.Zero)Native.GetWindowThreadProcessId(fg,out owner);
                if(owner==(uint)pid)break;
                System.Threading.Thread.Sleep(200);
            }
            List<object> results=new List<object>();
            foreach(int height in new[]{300,1500,5000}){
                r.WInt(component+(ulong)hoverOff,300);r.WInt(component+(ulong)hoverCapsuleOff,height);
                System.Threading.Thread.Sleep(400);
                ulong bestFish=0;string bestClass="";double bestDist=double.MaxValue;int bestIndex=0;
                foreach(ulong o in r.AllObjects()){
                    if((r.U(o+8)&0x30)!=0)continue;
                    ulong cp=r.Q(o+16);string cn=r.ClassName(cp);
                    if(!PickableClasses().Contains(cn)||!HasRoot(r,o))continue;
                    ulong rt=r.Q(o+(ulong)RootOffset(r,o));V3 pos=r.Vec(rt+0x220);
                    if(!pos.Valid)continue;
                    double d=(pos-playerPos).Length/100;
                    if(d<bestDist){bestDist=d;bestFish=o;bestClass=cn;bestIndex=r.I(o+12);}
                }
                bool picked=false;
                if(bestFish>65536){
                    Native.SendKeyboard(0x45,true);System.Threading.Thread.Sleep(40);Native.SendKeyboard(0x45,false);
                    System.Threading.Thread.Sleep(1000);
                    picked=!r.Valid(bestFish,bestIndex)||(r.U(bestFish+8)&0x30)!=0;
                }
                results.Add(new{height_m=height,fish="0x"+bestFish.ToString("X"),cls=bestClass,distance_m=Math.Round(bestDist,2),picked=picked});
                if(picked)break;
            }
            r.WInt(component+(ulong)hoverOff,originalHover);r.WInt(component+(ulong)hoverCapsuleOff,originalCapsule);
            Files.WriteJson("evidence/capsule-test.json",new{pid=pid,pawn="0x"+pawn.ToString("X"),component="0x"+component.ToString("X"),original_hover=originalHover,original_capsule=originalCapsule,results=results});
            Console.WriteLine("capsule test done");
        }
    }
    static void FishPullTest(){
        int pid=Engine.TargetPid>0?Engine.TargetPid:Native.GamePid();
        if(pid==0)throw new InvalidOperationException("等待 Subnautica 2 运行");
        using(Reader r=new Reader(pid)){
            IntPtr[] modules=new IntPtr[1];uint needed;
            if(!Native.EnumProcessModulesEx(r.Handle,modules,8,out needed,3)||modules[0]==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
            ulong b=(ulong)modules[0].ToInt64();bool layout=false;
            foreach(ulong[] profile in new ulong[][]{new ulong[]{0xc43ee00,0xc50d250},new ulong[]{0xc445e00,0xc514250}}){
                r.Pool=b+profile[0];r.Objects=b+profile[1];r.ResetNames();
                if(r.NameIndex(0)!="None")continue;
                try{r.RefreshObjects();layout=true;break;}catch(InvalidDataException){}
            }
            if(!layout)throw new InvalidDataException("当前游戏版本与资源配置不匹配");
            ulong pawn=0,controller=0;
            foreach(ulong o in r.AllObjects()){
                if((r.U(o+8)&0x30)!=0)continue;
                ulong cp=r.Q(o+16);string cn=r.ClassName(cp);
                if(cn.IndexOf("PlayerController",StringComparison.Ordinal)<0||cn.StartsWith("Default__",StringComparison.Ordinal))continue;
                int po;if(!r.Props(cp).TryGetValue("Pawn",out po))continue;
                ulong p=r.Q(o+(ulong)po);
                if(p<65536)continue;
                pawn=p;controller=o;break;
            }
            if(pawn<65536)throw new InvalidOperationException("未找到本机角色");
            int camOff;r.Props(r.Q(controller+16)).TryGetValue("PlayerCameraManager",out camOff);if(camOff<=0)camOff=0x390;
            ulong camMgr=r.Q(controller+(ulong)camOff);
            byte[] cd=r.Read(camMgr+0x1580+0x10,0x40);
            V3 camera=new V3(BitConverter.ToDouble(cd,0),BitConverter.ToDouble(cd,8),BitConverter.ToDouble(cd,16));
            double pitch=BitConverter.ToDouble(cd,24)*Math.PI/180,yaw=BitConverter.ToDouble(cd,32)*Math.PI/180;
            ulong playerRoot=r.Q(pawn+(ulong)RootOffset(r,pawn));V3 playerPos=r.Vec(playerRoot+0x220);
            ulong fish=0;double best=double.MaxValue;string fishClass="";
            foreach(ulong o in r.AllObjects()){
                if((r.U(o+8)&0x30)!=0)continue;
                ulong cp=r.Q(o+16);string cn=r.ClassName(cp);
                if(!PickableClasses().Contains(cn)||!HasRoot(r,o))continue;
                ulong rt=r.Q(o+(ulong)RootOffset(r,o));V3 pos=r.Vec(rt+0x220);
                if(!pos.Valid)continue;
                double d=(pos-playerPos).Length/100;
                if(d<best){best=d;fish=o;fishClass=cn;}
            }
            if(fish==0)throw new InvalidOperationException("附近没有可拾取鱼类");
            ulong fishRoot=r.Q(fish+(ulong)RootOffset(r,fish));
            V3 original=r.Vec(fishRoot+0x220);
            double fx=Math.Cos(pitch)*Math.Cos(yaw),fy=Math.Cos(pitch)*Math.Sin(yaw),fz=Math.Sin(pitch);
            V3 target=new V3(camera.X+fx*150,camera.Y+fy*150,camera.Z+fz*150);
            byte[] buf=new byte[24];BitConverter.GetBytes(target.X).CopyTo(buf,0);BitConverter.GetBytes(target.Y).CopyTo(buf,8);BitConverter.GetBytes(target.Z).CopyTo(buf,16);
            r.WBytes(fishRoot+0x220,buf);
            System.Threading.Thread.Sleep(80);
            V3 after80=r.Vec(fishRoot+0x220);
            System.Threading.Thread.Sleep(500);
            V3 after580=r.Vec(fishRoot+0x220);
            byte[] restore=new byte[24];BitConverter.GetBytes(original.X).CopyTo(restore,0);BitConverter.GetBytes(original.Y).CopyTo(restore,8);BitConverter.GetBytes(original.Z).CopyTo(restore,16);
            r.WBytes(fishRoot+0x220,restore);
            Files.WriteJson("evidence/fish-pull-test.json",new{pid=pid,fish="0x"+fish.ToString("X"),fish_class=fishClass,distance_m=Math.Round(best,2),fish_root="0x"+fishRoot.ToString("X"),
                camera=camera,original=original,target=target,after_80ms=after80,after_580ms=after580,
                delta_80=Math.Round((after80-target).Length,1),delta_580=Math.Round((after580-target).Length,1)});
            Console.WriteLine("pull test: "+fishClass+" d80="+Math.Round((after80-target).Length,1)+" d580="+Math.Round((after580-target).Length,1));
        }
    }
    static void ImportConfig(string path){
        Settings s=Files.Load();
        using(Engine engine=new Engine(delegate{return s;}))
        using(WorldMap map=new WorldMap(engine,delegate{return s;})) {
            int applied=map.ApplySn2MapConfig(path);
            Files.WriteJson("evidence/sn2map-import-cli.json",new{file=Path.GetFileName(path),applied=applied,hidden=map.HiddenPoiCategories});
        }
    }
    static void InventoryProbe(){
        Settings s=Files.Load();
        using(Engine engine=new Engine(delegate{return s;})) {
            InventoryInfo[] list=engine.InspectInventories();
            Files.WriteJson("evidence/inventory-probe.json",new{pawn="0x"+engine.PlayerPawnPtr.ToString("X"),count=list.Length,class_properties=engine.InventoryClassProperties(),inventories=list});
        }
    }
    static void InventoryCapacity(){
        Settings s=Files.Load();
        using(Engine engine=new Engine(delegate{return s;})) {
            int container;
            int current=engine.ReadBackpackCapacity(out container);
            Files.WriteJson("evidence/inventory-capacity.json",new{ok=true,current=current,container=container});
        }
    }
    static void Attributes(){
        Settings s=Files.Load();
        using(Engine engine=new Engine(delegate{return s;})) {
            Frame f=engine.ReadAttributesOnce(s);
            Files.WriteJson("evidence/attributes.json",new{
                ok=true,pid=f.Pid,
                health=f.PlayerHealth,max_health=f.PlayerMaxHealth,
                oxygen=f.PlayerOxygen,max_oxygen=f.PlayerMaxOxygen,
                food=f.PlayerFood,water=f.PlayerWater,
                god=f.GodMode,food_off=f.NoFoodDrain,water_off=f.NoWaterDrain,
                oxygen_off=f.NoOxygenDrain,suffocation_off=f.NoSuffocation,battery=f.InfiniteBattery,
                energy_objects=f.EnergyObjects,status=f.AttributeStatus,battery_status=f.BatteryStatus
            });
        }
    }
    static void SetInventoryCapacity(int capacity){
        Settings s=Files.Load();
        using(Engine engine=new Engine(delegate{return s;})) {
            int before,after,containerBefore,containerAfter;
            bool ok=engine.SetBackpackCapacity(capacity,out before,out after,out containerBefore,out containerAfter);
            Files.WriteJson("evidence/inventory-capacity.json",new{ok=ok,requested=capacity,before=before,after=after,container_before=containerBefore,container_after=containerAfter});
        }
    }
    static object MapBounds(Engine engine){
        MapPoint[] points=engine.SeededMap;if(points==null||points.Length==0)return null;
        double minX=double.MaxValue,maxX=double.MinValue,minY=double.MaxValue,maxY=double.MinValue,minZ=double.MaxValue,maxZ=double.MinValue;
        foreach(MapPoint point in points){
            minX=Math.Min(minX,point.Position.X);maxX=Math.Max(maxX,point.Position.X);
            minY=Math.Min(minY,point.Position.Y);maxY=Math.Max(maxY,point.Position.Y);
            minZ=Math.Min(minZ,point.Position.Z);maxZ=Math.Max(maxZ,point.Position.Z);
        }
        return new{min_x=minX,max_x=maxX,min_y=minY,max_y=maxY,min_z=minZ,max_z=maxZ,width=maxX-minX,height=maxY-minY};
    }
}
}

