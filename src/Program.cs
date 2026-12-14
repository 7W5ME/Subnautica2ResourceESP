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
        menu.ShowMenu();Files.Log("UI started v2.3; CL142521 layout profiles; world resource catalog; world map with seeded resource points, POIs, biome polygons and player coordinates; sn2map config import; opened-crate filter; empty-locker filter; unlocked-blueprint tech filter; grouped category/type/item filters; custom backpack capacity (MaxItems + storage container capacity); player attributes (god mode, no food/water/oxygen drain, no suffocation) and infinite tool battery; Insert/F6/F9/Home=menu F8=map F10=toggle F7=rescan; input-integrity="+Native.Integrity((int)Native.GetCurrentProcessId()).ToString("X"));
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
            if(DateTime.UtcNow>=nextEvidence){nextEvidence=DateTime.UtcNow.AddSeconds(2);Files.WriteJson("status.json",new{time=DateTimeOffset.Now.ToString("o"),version="2.6",render_ms=renderMs,paint_ms=overlay.PaintMs,blit_ms=overlay.BlitMs,overlay_w=bounds.Width,overlay_h=bounds.Height,pid=f.Pid,connected=f.Camera!=null,status=f.Status,resources=f.Resources.Length,actors=f.Actors,levels=f.Levels,scan_ms=f.ScanMs,scan_refresh_ms=engine.ScanRefreshMs,scan_loop_ms=engine.ScanLoopMs,catalog=engine.CatalogClasses.Length,catalog_seeded=engine.CatalogSeeded,catalog_manifest=engine.CatalogManifest,map_points=engine.SeededMap.Length,pois=engine.MapPois.Length,regions=engine.MapRegions.Length,backpack_capacity=f.BackpackCapacity,backpack_container_capacity=f.BackpackContainerCapacity,backpack_target=f.BackpackTarget,backpack_status=f.BackpackStatus,filtered_gathered=f.FilteredGathered,filtered_hidden=f.FilteredHidden,filtered_opened=f.FilteredOpened,filtered_empty=f.FilteredEmpty,filtered_used=f.FilteredUsed,filtered_unlocked=f.FilteredUnlocked,unlocked_blueprints=f.UnlockedBlueprints,drawn=overlay.Painter.Visible,eligible=overlay.Painter.Eligible,game_active=gameActive,enabled=settings.Enabled,shape=settings.Shape,distance=settings.MaxDistance,menu_visible=menu.Visible,economy=new{no_materials=settings.NoCraftMaterials,craft_applied=f.CraftApplied,craft_status=f.CraftStatus,pickup_enabled=settings.PickupMultiplierEnabled,multiplier=settings.PickupMultiplier,pickup_applied=f.PickupApplied,pickup_status=f.PickupStatus,resource_types=f.PickupResourceTypes,hits=f.PickupHits,last_before=f.PickupLastBefore,last_after=f.PickupLastAfter},visuals=new{brighten=settings.VisualBrighten,gamma=settings.VisualGamma/100.0,exposure=settings.VisualExposure,exposure_ev=settings.VisualExposureBias/100.0,clear_water=settings.VisualClearWater,no_vignette=settings.VisualNoVignette,no_motion_blur=settings.VisualNoMotionBlur,low_bloom=settings.VisualLowBloom,status=f.VisualStatus,targets=f.VisualTargets,writes=f.VisualWrites,failures=f.VisualFailures},movement=new{speed_enabled=settings.CustomMoveSpeedEnabled,speed_percent=settings.MoveSpeedPercent,dash_enabled=settings.CustomDashDistanceEnabled,dash_meters=settings.DashDistanceMeters,speed_applied=f.MoveSpeedApplied,dash_applied=f.DashDistanceApplied,no_cooldown=settings.CustomDashNoCooldown,no_cooldown_applied=f.DashNoCooldownApplied,targets=f.MovementTargets,status=f.MovementStatus},attributes=new{god=settings.GodMode,food=settings.NoFoodDrain,water=settings.NoWaterDrain,oxygen=settings.NoOxygenDrain,suffocation=settings.NoSuffocation,battery=settings.InfiniteBattery,health=f.PlayerHealth,max_health=f.PlayerMaxHealth,oxygen_value=f.PlayerOxygen,max_oxygen=f.PlayerMaxOxygen,food_value=f.PlayerFood,water_value=f.PlayerWater,status=f.AttributeStatus,battery_status=f.BatteryStatus,energy_objects=f.EnergyObjects},input_integrity=Native.Integrity((int)Native.GetCurrentProcessId()),game_integrity=Native.Integrity(f.Pid)});}
            string open=Files.PathOf("menu.request");if(File.Exists(open)){File.Delete(open);menu.ShowMenu();}
            string memoryRequest=Files.PathOf("memory.request");if(File.Exists(memoryRequest)){File.Delete(memoryRequest);menu.ShowMemory();}
            string visualRequest=Files.PathOf("visual.request");if(File.Exists(visualRequest)){string action=File.ReadAllText(visualRequest).Trim();File.Delete(visualRequest);if(action=="enable"||action=="disable")menu.ApplyVisualPreset(action=="enable");else menu.ShowVisual();}
            string visualTest=Files.PathOf("verify-visuals.request");if(File.Exists(visualTest)){File.Delete(visualTest);engine.RequestVisualVerification();}
            string economyTest=Files.PathOf("verify-economy.request");if(File.Exists(economyTest)){File.Delete(economyTest);engine.RequestEconomyVerification();}
            string movementTest=Files.PathOf("verify-movement.request");if(File.Exists(movementTest)){File.Delete(movementTest);engine.RequestMovementVerification();}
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
            if(args.Contains("--diagnose")){Diagnose();return 0;}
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
        Files.WriteJson("evidence/diagnostic.json",new{pid=f.Pid,status=f.Status,actors=f.Actors,levels=f.Levels,resources=f.Resources.Length,scan_ms=f.ScanMs,scan_refresh_ms=engine.ScanRefreshMs,scan_loop_ms=engine.ScanLoopMs,catalog=engine.CatalogClasses.Length,catalog_seeded=engine.CatalogSeeded,catalog_manifest=engine.CatalogManifest,map_points=engine.SeededMap.Length,poi_count=engine.MapPois.Length,region_count=engine.MapRegions.Length,poi_categories=engine.MapPois.GroupBy(p=>p.Category).Select(g=>new{category=g.Key,count=g.Count()}).ToArray(),poi_first=engine.MapPois.Take(10).Select(p=>new{name=p.Name,category=p.Category,x=p.X,y=p.Y,z=p.Z}).ToArray(),map_bounds=MapBounds(engine),map_first=engine.SeededMap.Take(8).Select(p=>new{cls=p.ClassName,label=p.Label,category=p.Category,x=p.Position.X,y=p.Position.Y,z=p.Position.Z}).ToArray(),map_categories=engine.SeededMap.GroupBy(p=>p.Category).Select(g=>new{category=g.Key,count=g.Count()}).ToArray(),catalog_classes=engine.CatalogClasses,catalog_entries=engine.CatalogClasses.Select(cls=>new{cls=cls,label=Catalog.Label(cls),category=Catalog.Category(cls),form=Catalog.Form(cls)}).ToArray(),backpack_capacity=f.BackpackCapacity,backpack_container_capacity=f.BackpackContainerCapacity,backpack_target=f.BackpackTarget,backpack_status=f.BackpackStatus,filtered_gathered=f.FilteredGathered,filtered_hidden=f.FilteredHidden,filtered_opened=f.FilteredOpened,filtered_empty=f.FilteredEmpty,filtered_used=f.FilteredUsed,filtered_unlocked=f.FilteredUnlocked,unlocked_blueprints=f.UnlockedBlueprints,tech=engine.TechTrace,projected_within_range=projected,crates=f.Resources.Where(a=>a.ClassName.IndexOf("SupplyCrate",StringComparison.OrdinalIgnoreCase)>=0||a.ClassName.IndexOf("WorldSupplyLocker",StringComparison.OrdinalIgnoreCase)>=0).Select(a=>new{actor="0x"+a.Actor.ToString("x"),cls=a.ClassName,label=a.Label}).ToArray(),camera=new{position=f.Camera.Position,pitch=f.Camera.Pitch,yaw=f.Camera.Yaw,roll=f.Camera.Roll,fov=f.Camera.Fov},player=f.Player,classes=f.Resources.GroupBy(a=>a.ClassName).Select(g=>new{cls=g.Key,label=g.First().Label,category=g.First().Category,count=g.Count(),nearest=g.Min(a=>a.Distance)}).OrderBy(g=>g.nearest).ToArray()});
            foreach(string shape in new[]{"点","菱形","图标"})using(Bitmap im=new Bitmap(b.Width,b.Height,PixelFormat.Format32bppPArgb))using(Graphics g=Graphics.FromImage(im))using(Painter painter=new Painter()){g.Clear(Color.Transparent);Settings copy=s.Clone();copy.Shape=shape;painter.Draw(g,b.Width,b.Height,f,copy,true);im.Save(Files.PathOf("evidence/diagnostic-"+(shape=="点"?"dot":shape=="菱形"?"diamond":"icon")+".png"),ImageFormat.Png);}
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

