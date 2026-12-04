using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

internal sealed partial class Navigator
{
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder name,int count);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint command);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int command);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attribute,out int value,int bytes);
    delegate bool EnumProc(IntPtr h,IntPtr context);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback,IntPtr context);
    readonly Stopwatch contentClock=Stopwatch.StartNew();
    bool attached,needsLoad;
    static bool ShellSurface(IntPtr window){
        if(window==IntPtr.Zero)return true; // Brief transition between foreground windows.
        var name=new StringBuilder(128);GetClassName(window,name,name.Capacity);
        switch(name.ToString()){
            case "Shell_TrayWnd":case "Shell_SecondaryTrayWnd":case "NotifyIconOverflowWindow":
            case "TopLevelWindowForOverflowXamlIsland":return true;
        }
        int pid;GetWindowThreadProcessId(window,out pid);
        try{using(var p=Process.GetProcessById(pid)){
            switch(p.ProcessName.ToLowerInvariant()){
                case "shellexperiencehost":case "startmenuexperiencehost":case "shellhost":case "searchhost":return true;
            }
        }}catch(ArgumentException){}catch(InvalidOperationException){}
        return false;
    }
    static bool AvailableHost(IntPtr h){
        int cloaked;
        return h!=IntPtr.Zero && IsWindow(h) && IsWindowVisible(h) && !IsIconic(h)
            && (DwmGetWindowAttribute(h,14,out cloaked,4)!=0 || cloaked==0);
    }
    void Conceal(){
        if(!Visible)return;
        copyMenu.Close();HideBubble();Hide();
    }
    void BindWindow(IntPtr target){
        if(target==host)return;
        host=target;offset=Point.Empty;needsLoad=true;generation++;
        HideBubble();search.Clear();catalog=new System.Collections.Generic.List<Turn>();
        keys=new string[0];folder="";identity="";current=-1;landing="";Render(-1);
        status.Text="正在读取当前窗口的目录…";
    }
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
    // Insert immediately above Codex without overtaking an intervening shell window.
    void AboveHost(){
        var previous=GetWindow(host,3);
        for(var h=previous;h!=IntPtr.Zero;h=GetWindow(h,3)){
            if(h==Handle)return;
        }
        if(previous!=IntPtr.Zero && (GetWindowLong(previous,-20)&8)!=0)previous=IntPtr.Zero;
        SetWindowPos(Handle,previous,0,0,0,0,0x13);
    }
    bool FollowWindow(IntPtr foreground){
        bool active=foreground!=IntPtr.Zero && IsHost(foreground);
        if(active && host!=foreground){
            if(busy){if(navigation!=null)navigation.Cancel();attached=false;Conceal();return false;}
            BindWindow(foreground);
        }
        if(active)attached=true;
        bool own=foreground==Handle || (bubble.IsHandleCreated && foreground==bubble.Handle) ||
            copyMenu.Visible || tray.ContextMenuStrip.Visible;
        bool retain=attached && (own || ShellSurface(foreground));
        if(!active && !retain)attached=false;
        if(!(active||retain) || !AvailableHost(host)){Conceal();return false;}
        WindowBounds b;GetWindowRect(host,out b);
        var area=Rectangle.Intersect(Screen.FromHandle(host).WorkingArea,Rectangle.FromLTRB(b.L,b.T,b.R,b.B));
        if(area.Width<52 || area.Height<182){Conceal();return false;}
        PlacePalette();waitingForHost=false;if(!Visible)Show();AboveHost();
        return active||own;
    }
    static IntPtr FindHostWindow(){
        IntPtr candidate=IntPtr.Zero;
        EnumWindows(delegate(IntPtr h,IntPtr ignored){
            if(!IsWindowVisible(h) || GetWindow(h,4)!=IntPtr.Zero || !IsHost(h))return true;
            candidate=h;return false;
        },IntPtr.Zero);return candidate;
    }
    void Recall(){
        var target=IsWindow(host) && IsHost(host)?host:FindHostWindow();
        if(target==IntPtr.Zero){tray.ShowBalloonTip(2200,"指令导航","请先打开 Codex 桌面窗口。",ToolTipIcon.Info);return;}
        if(target!=host && !busy)BindWindow(target);
        attached=target==host;
        if(IsIconic(target))ShowWindowAsync(target,9);
        SetForegroundWindow(target);
        // Activation/restoration can be asynchronous. The normal watch handles
        // completion without making unrelated windows yield focus again.
        FollowWindow(GetForegroundWindow());
    }
}
