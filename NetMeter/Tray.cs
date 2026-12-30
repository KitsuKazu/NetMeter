using System.Windows.Threading;
using System.Threading;
using Forms=System.Windows.Forms;
namespace NetMeter;
internal sealed class Tray:IDisposable
{
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Data{
        public int Size;public nint Window;public int Id,Flags,Message;public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string Tip;
        public int State,Mask;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)]public string Info;
        public int Timeout;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)]public string Title;
        public int Kind;public Guid Guid;public nint Balloon;
    }
    [StructLayout(LayoutKind.Sequential)]struct Identifier{public int Size;public nint Window;public int Id;public Guid Guid;}
    [DllImport("shell32",CharSet=CharSet.Unicode)]static extern bool Shell_NotifyIconW(int op,ref Data data);
    [DllImport("shell32")]static extern int Shell_NotifyIconGetRect(ref Identifier id,out System.Drawing.Rectangle rect);
    [DllImport("user32",ExactSpelling=true)]static extern nint LoadIconW(nint instance,nint resource);
    [DllImport("user32")]static extern bool GetCursorPos(out System.Drawing.Point position);
    [DllImport("user32",CharSet=CharSet.Unicode)]static extern int RegisterWindowMessage(string name);
    [DllImport("user32")]static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("shcore")]static extern int GetDpiForMonitor(nint monitor,int type,out uint x,out uint y);
    [DllImport("user32")]static extern nint MonitorFromPoint(System.Drawing.Point point,int flags);
    readonly HwndSource source=new(new HwndSourceParameters("NetMeter.Tray"){WindowStyle=unchecked((int)0x80000000),Width=1,Height=1});
    readonly int taskbar=RegisterWindowMessage("TaskbarCreated");
    readonly Session session;
    Popup? popup;
    ContextMenu? menu;
    Window? other;
    Data data;
    bool added;
    string last="";
    public Tray(Session model){
        session=model;
        
        source.AddHook(Hook);
        data=new(){Size=Marshal.SizeOf<Data>(),Id=1,Window=source.Handle,Message=0x8001};
        session.Changed+=Update;session.Alert+=Balloon;
        Update();
    }
    ContextMenu MakeMenu(){
        var menu=new ContextMenu();
        foreach(string name in new[]{T("Статистика","History"),T("Настройки","Settings"),T("Выход","Exit")}){
            var item=new MenuItem{Header=name};menu.Items.Add(item);
            item.Click+=(_,_)=>{if(name==T("Выход","Exit"))Application.Current.Shutdown();else Open(name==T("Настройки","Settings"));};
        }
        return menu;
    }
    void Open(bool settings){
        popup?.Hide();
        if(other!=null){other.Activate();return;}
        other=settings?Dialogs.Settings(session):Dialogs.History(session);
        other.Closed+=(_,_)=>{other=null;menu=null;};other.Show();other.Activate();
    }
    System.Drawing.Point Anchor(){
        Identifier id=new(){Size=Marshal.SizeOf<Identifier>(),Window=source.Handle,Id=1};
        // Native RECT contains right and bottom coordinates in its final fields.
        if(added && Shell_NotifyIconGetRect(ref id,out var r)==0)return new((r.X+r.Width)/2,(r.Y+r.Height)/2);
        GetCursorPos(out var point);return point;
    }
    static double Scale(System.Drawing.Point p)=>GetDpiForMonitor(MonitorFromPoint(p,2),0,out var dpi,out _)==0 && dpi>0?Math.Clamp(dpi/96d,1,8):1;
    nint Hook(nint hwnd,int message,nint w,nint l,ref bool handled){
        if(message==0x10){handled=true;Application.Current.Dispatcher.BeginInvoke(Application.Current.Shutdown);return 0;}
        if(message==taskbar){added=false;Update();}
        if(message==data.Message && (int)l==0x202){
            popup??=new(session,Open);if(popup.IsVisible)popup?.Hide();
            else if(Environment.TickCount64-popup.LastBlur>240){
                var p=Anchor();SetForegroundWindow(hwnd);
                popup.Reveal(p,Forms.Screen.FromPoint(p).WorkingArea,Scale(p));
            }
        }
        if(message==data.Message && (int)l==0x205){
            SetForegroundWindow(hwnd);menu??=MakeMenu();menu.IsOpen=true;
        }
        return 0;
    }
    void Balloon(string text){
        data.Flags=16;data.Title=session.Demo?T("NetMeter · Демо","NetMeter · Demo"):"NetMeter";data.Info=text;data.Kind=1;
        Shell_NotifyIconW(1,ref data);
    }
    void Update(){
        var q=session.Usage;
        var tip=$"NetMeter · {ViewModel.Gb(q.Used)}\n{ViewModel.Left(q)}\n{session.State}";
        if(tip.Length>127)tip=tip[..127];
        int size=(int)Math.Round(16*Scale(Anchor()));
        string key=$"{size}/{q.Color}/{Math.Min(100,(int)Math.Min(100,q.Percent))}/{q.Limit>0}/{session.Error!=""}";
        if(added && last==key && data.Tip==tip)return;
        data.Flags=1|4;data.Tip=tip;
        bool owned=false;
        if(!added || key!=last){
            data.Icon=TrayIcon.Create(size,q,session.Error!="");
            owned=data.Icon!=0;
            if(!owned)data.Icon=LoadIconW(0,32512);
            data.Flags|=2;
        }
        try{added=Shell_NotifyIconW(added?1:0,ref data);last=key;}
        finally{if(owned)TrayIcon.DestroyIcon(data.Icon);data.Icon=0;}
    }
    public void Dispose(){Shell_NotifyIconW(2,ref data);source.Dispose();}
    [STAThread]static void Main(string[] args){
        using var mutex=new Mutex(true,@"Local\NetMeter.User."+System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value,out bool owner);
        if(!owner)return;
        Ui.Select(null);
        string stage=T("Запуск","Startup");
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        try{
            stage=T("Инициализация счётчика","Meter initialization");
            using var session=new Session(args.Contains("--demo"));
            stage=T("Значок в трее","Tray icon");
            using var tray=new Tray(session);
            stage=T("Работа интерфейса","User interface");
            app.Run();
        }catch(Exception ex){
            MessageBox.Show($"{stage} · {ex.GetType().Name} (0x{ex.HResult:X8})\n{ex.Message}","NetMeter",MessageBoxButton.OK,MessageBoxImage.Error);
        }
    }
}
