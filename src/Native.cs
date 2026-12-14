using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace SN2ESP {
internal static class Native {
    [DllImport("advapi32.dll",SetLastError=true)] static extern bool OpenProcessToken(IntPtr process,uint access,out IntPtr token);
    [DllImport("advapi32.dll",SetLastError=true)] static extern bool GetTokenInformation(IntPtr token,int type,IntPtr buffer,int length,out int needed);
    [DllImport("advapi32.dll")] static extern IntPtr GetSidSubAuthorityCount(IntPtr sid);
    [DllImport("advapi32.dll")] static extern IntPtr GetSidSubAuthority(IntPtr sid,uint index);
    internal static int Integrity(int pid){
        if(pid<=0)return 0;IntPtr p=OpenProcess(0x1000,false,pid),t=IntPtr.Zero,b=IntPtr.Zero;
        try{if(p==IntPtr.Zero||!OpenProcessToken(p,8,out t))return 0;int size;GetTokenInformation(t,25,IntPtr.Zero,0,out size);if(size<16||size>4096)return 0;b=Marshal.AllocHGlobal(size);if(!GetTokenInformation(t,25,b,size,out size))return 0;IntPtr sid=Marshal.ReadIntPtr(b);byte count=Marshal.ReadByte(GetSidSubAuthorityCount(sid));return count>0?Marshal.ReadInt32(GetSidSubAuthority(sid,(uint)count-1)):0;}
        finally{if(b!=IntPtr.Zero)Marshal.FreeHGlobal(b);if(t!=IntPtr.Zero)CloseHandle(t);if(p!=IntPtr.Zero)CloseHandle(p);}
    }
    [DllImport("kernel32.dll", SetLastError=true)] internal static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] internal static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, UIntPtr size, out UIntPtr read);
    [DllImport("kernel32.dll", SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] internal static extern bool WriteProcessMemory(IntPtr process, IntPtr address, byte[] buffer, UIntPtr size, out UIntPtr written);
    [DllImport("kernel32.dll")] internal static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern IntPtr VirtualAllocEx(IntPtr process,IntPtr address,UIntPtr size,uint allocation,uint protect);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern bool VirtualFreeEx(IntPtr process,IntPtr address,UIntPtr size,uint type);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern bool VirtualProtectEx(IntPtr process,IntPtr address,UIntPtr size,uint protect,out uint old);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern bool FlushInstructionCache(IntPtr process,IntPtr address,UIntPtr size);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern IntPtr OpenThread(uint access,bool inherit,uint id);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern uint SuspendThread(IntPtr thread);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern uint ResumeThread(IntPtr thread);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern bool GetThreadContext(IntPtr thread,IntPtr context);
    [StructLayout(LayoutKind.Sequential)] internal struct THREADENTRY {internal uint Size,Usage,Id,Owner;internal int BasePriority,DeltaPriority;internal uint Flags;}
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern bool Thread32First(IntPtr snapshot,ref THREADENTRY entry);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern bool Thread32Next(IntPtr snapshot,ref THREADENTRY entry);
    [DllImport("kernel32.dll")] internal static extern uint GetCurrentProcessId();
    [DllImport("kernel32.dll")] internal static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern IntPtr CreateRemoteThread(IntPtr process,IntPtr attributes,uint stackSize,IntPtr start,IntPtr parameter,uint flags,out uint threadId);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern uint WaitForSingleObject(IntPtr handle,uint milliseconds);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern bool GetExitCodeThread(IntPtr thread,out uint exitCode);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] internal static extern IntPtr GetModuleHandleW(string name);
    internal delegate IntPtr KeyboardCallback(int code,IntPtr message,IntPtr data);
    [DllImport("user32.dll",SetLastError=true)] internal static extern IntPtr SetWindowsHookExW(int type,KeyboardCallback callback,IntPtr module,uint thread);
    [DllImport("user32.dll")] internal static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] internal static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr message,IntPtr data);
    [DllImport("user32.dll")] internal static extern bool PostMessageW(IntPtr window,uint message,IntPtr wParam,IntPtr lParam);
    [DllImport("user32.dll")] internal static extern bool AttachThreadInput(uint from,uint to,bool attach);
    [DllImport("user32.dll")] internal static extern bool BringWindowToTop(IntPtr h);
    [DllImport("user32.dll")] internal static extern bool ShowWindow(IntPtr h,int command);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
    [DllImport("user32.dll")] internal static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
    [DllImport("user32.dll")] internal static extern void mouse_event(uint flags,int dx,int dy,uint data,UIntPtr extra);
    [StructLayout(LayoutKind.Sequential)] internal struct KEYBDINPUT {public ushort VirtualKey,ScanCode;public uint Flags,Time;public IntPtr Extra;}
    [StructLayout(LayoutKind.Sequential)] internal struct MOUSEINPUT {public int X,Y;public uint Data,Flags,Time;public IntPtr Extra;}
    [StructLayout(LayoutKind.Explicit,Size=40)] internal struct INPUT {[FieldOffset(0)]public uint Type;[FieldOffset(8)]public KEYBDINPUT Keyboard;[FieldOffset(8)]public MOUSEINPUT Mouse;}
    [DllImport("user32.dll",SetLastError=true)] internal static extern uint SendInput(uint count,INPUT[] inputs,int size);
    internal static void SendKeyboard(ushort virtualKey,bool down){
        INPUT[] inputs=new INPUT[1];
        inputs[0].Type=1;
        inputs[0].Keyboard.VirtualKey=virtualKey;
        inputs[0].Keyboard.ScanCode=(ushort)MapVirtualKeyW(virtualKey,0);
        inputs[0].Keyboard.Flags=down?0u:2u;
        SendInput(1,inputs,Marshal.SizeOf(typeof(INPUT)));
    }
    internal static void SendMouseMove(int dx,int dy){
        INPUT[] inputs=new INPUT[1];
        inputs[0].Type=0;inputs[0].Mouse.X=dx;inputs[0].Mouse.Y=dy;inputs[0].Mouse.Flags=1;
        SendInput(1,inputs,Marshal.SizeOf(typeof(INPUT)));
    }
    internal static void SendMouseButton(bool right,bool down){
        INPUT[] inputs=new INPUT[1];
        inputs[0].Type=0;inputs[0].Mouse.Flags=(uint)(right?(down?0x0008:0x0010):(down?0x0002:0x0004));
        SendInput(1,inputs,Marshal.SizeOf(typeof(INPUT)));
    }
    [DllImport("user32.dll")] internal static extern uint MapVirtualKeyW(uint code,uint map);
    [StructLayout(LayoutKind.Sequential)] internal struct KEYBOARD {internal uint Key,Scan,Flags,Time;internal UIntPtr Extra;}
    internal static void Foreground(IntPtr h){Foreground(h,true);}
    internal static void Foreground(IntPtr h,bool topmost){
        if(IsIconic(h))ShowWindow(h,9);
        if(topmost)SetWindowPos(h,new IntPtr(-1),0,0,0,0,0x43);BringWindowToTop(h);
        if(SetForegroundWindow(h))return;
        uint unused;uint foreground=GetWindowThreadProcessId(GetForegroundWindow(),out unused),current=GetCurrentThreadId();
        bool attached=foreground!=0&&foreground!=current&&AttachThreadInput(current,foreground,true);
        try{BringWindowToTop(h);SetForegroundWindow(h);}finally{if(attached)AttachThreadInput(current,foreground,false);}
    }
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern bool GetExitCodeProcess(IntPtr h,out uint code);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] internal static extern bool QueryFullProcessImageName(IntPtr h,uint flags,StringBuilder name,ref uint size);
    [DllImport("psapi.dll",SetLastError=true)] internal static extern bool EnumProcessModulesEx(IntPtr h,IntPtr[] modules,uint size,out uint needed,uint filter);
    internal delegate bool EnumWindowCallback(IntPtr h,IntPtr state);
    [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumWindowCallback callback,IntPtr state);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr h);
    internal static string ProcessPath(IntPtr h){StringBuilder b=new StringBuilder(1024);uint len=1024;return QueryFullProcessImageName(h,0,b,ref len)?b.ToString():"";}
    internal static IntPtr GameWindow(int pid){IntPtr found=IntPtr.Zero;EnumWindows(delegate(IntPtr h,IntPtr unused){uint p;GetWindowThreadProcessId(h,out p);if(p==(uint)pid&&IsWindowVisible(h)&&GameBounds(h).Width>100){found=h;return false;}return true;},IntPtr.Zero);return found;}
    internal static int WindowGamePid(){int found=0;EnumWindows(delegate(IntPtr h,IntPtr unused){if(!IsWindowVisible(h))return true;uint pid;GetWindowThreadProcessId(h,out pid);IntPtr p=OpenProcess(0x1000,false,(int)pid);if(p==IntPtr.Zero)return true;try{string path=ProcessPath(p);if(path.EndsWith("\\Subnautica2-Win64-Shipping.exe",StringComparison.OrdinalIgnoreCase)){found=(int)pid;return false;}}finally{CloseHandle(p);}return true;},IntPtr.Zero);return found;}
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern IntPtr CreateToolhelp32Snapshot(uint flags,uint pid);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] internal struct MODULEENTRY {
        public uint Size,ModuleId,ProcessId,GlobalUsage,ProcessUsage;
        public IntPtr Base;public uint BaseSize;public IntPtr ModuleHandle;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)]public string Module;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string ExePath;
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] internal static extern bool Module32FirstW(IntPtr snapshot,ref MODULEENTRY entry);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] internal static extern bool Module32NextW(IntPtr snapshot,ref MODULEENTRY entry);
    internal static ulong ModuleBase(int pid,string name){
        IntPtr s=CreateToolhelp32Snapshot(0x18,(uint)pid);if(s==new IntPtr(-1))return 0;
        try{
            MODULEENTRY e=new MODULEENTRY{Size=(uint)Marshal.SizeOf(typeof(MODULEENTRY))};
            if(Module32FirstW(s,ref e))do{if(string.Equals(e.Module,name,StringComparison.OrdinalIgnoreCase))return (ulong)e.Base.ToInt64();}while(Module32NextW(s,ref e));
            return 0;
        }finally{CloseHandle(s);}
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] internal static extern bool Process32FirstW(IntPtr snapshot,ref PROCESSENTRY entry);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] internal static extern bool Process32NextW(IntPtr snapshot,ref PROCESSENTRY entry);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] internal struct PROCESSENTRY {public uint Size,Usage,Id;public UIntPtr Heap;public uint ModuleId,Threads,ParentId;public int Priority;public uint Flags;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string Exe;}
    internal static int GamePid(){
        int visible=WindowGamePid();if(visible>0)return visible;
        IntPtr s=CreateToolhelp32Snapshot(2,0);if(s==new IntPtr(-1)){Files.Log("snapshot error="+Marshal.GetLastWin32Error());return 0;}
        try{PROCESSENTRY e=new PROCESSENTRY{Size=(uint)Marshal.SizeOf(typeof(PROCESSENTRY))};
            if(Process32FirstW(s,ref e))do{if(string.Equals(e.Exe,"Subnautica2-Win64-Shipping.exe",StringComparison.OrdinalIgnoreCase))return (int)e.Id;}while(Process32NextW(s,ref e));
            else Files.Log("process-first error="+Marshal.GetLastWin32Error()+" size="+e.Size);
        }finally{CloseHandle(s);}return 0;
    }
    [DllImport("user32.dll")] internal static extern bool GetClientRect(IntPtr h, out RECT rect);
    [DllImport("user32.dll")] internal static extern bool ClientToScreen(IntPtr h, ref POINT point);
    [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr h,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr h,int id);
    [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] internal static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] internal static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] internal static extern int ReleaseDC(IntPtr h,IntPtr dc);
    [DllImport("gdi32.dll")] internal static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] internal static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] internal static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] internal static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")] internal static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool UpdateLayeredWindow(IntPtr h,IntPtr dst,ref POINT position,ref SIZE size,IntPtr source,ref POINT sourcePosition,uint key,ref BLENDFUNCTION blend,uint flags);
    [StructLayout(LayoutKind.Sequential)] internal struct RECT { public int Left,Top,Right,Bottom; }
    [StructLayout(LayoutKind.Sequential)] internal struct POINT { public int X,Y; public POINT(int x,int y) { X=x;Y=y; } }
    [StructLayout(LayoutKind.Sequential)] internal struct SIZE { public int Width,Height; public SIZE(int w,int h) { Width=w;Height=h; } }
    [StructLayout(LayoutKind.Sequential,Pack=1)] internal struct BLENDFUNCTION { public byte Operation,Flags,Alpha,Format; }
    [StructLayout(LayoutKind.Sequential)] internal struct BITMAPINFO { public uint Size; public int Width,Height; public ushort Planes,BitCount; public uint Compression,ImageSize; public int XPels,YPels; public uint Used,Important; }
    internal static Rectangle GameBounds(IntPtr h) {
        RECT r; POINT p=new POINT(0,0);
        if(h==IntPtr.Zero || IsIconic(h) || !GetClientRect(h,out r) || !ClientToScreen(h,ref p)) return Rectangle.Empty;
        return new Rectangle(p.X,p.Y,r.Right-r.Left,r.Bottom-r.Top);
    }
}
}
