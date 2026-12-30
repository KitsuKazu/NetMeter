using System.ComponentModel;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Data;
namespace NetMeter;
public sealed class ViewModel(Session s):INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public int Period{get;set;}=2;
    public string Mode=>s.Demo?T("Демо","Demo"):"";
    public string Today=>T("Сегодня","Today");
    public string Week=>T("Неделя","Week");
    public string Month=>T("Месяц","Month");
    public string History=>T("История","History");
    public string Settings=>T("Настройки","Settings");
    public string MonthLabel=>T("За текущий месяц","This month");
    public string International=>T("Зарубежный трафик","International traffic");
    public string[] Labels => Ui.English
        ? ["Traffic","Russia","International","Unknown","Total","↓ Received","↑ Sent"]
        : ["Трафик","Российский","Зарубежный","Не определён","Всего","↓ Получено","↑ Отправлено"];
    public string Status=>s.Demo?"":string.Join(" · ",new[]{s.Error,s.Geo.Ready?"":T("Нет базы MMDB · откройте настройки","Missing MMDB · open Settings")}.Where(v=>v!=""));
    public static string Gb(long n)=>TrafficFormat.Volume(n,Ui.English);
    public static string Left(Quota q)=>q.Limit<=0?T("Без лимита","No cap"):(q.Used>q.Limit?T("Перерасход ","Over by "):T("Осталось ","Remaining "))+Gb(Math.Abs(q.Limit-q.Used));
    Quota Q=>s.Usage;
    public string Used=>Gb(Q.Used)+(Q.Limit>0?T(" из "," of ")+(Q.Limit/1e9m).ToString("0.#########",Ui.Culture)+T(" ГБ"," GB"):"");
    public string Remaining=>Left(Q);
    public string Percent=>Q.Limit>0?$"{decimal.Floor(Q.Percent)}%":"∞";
    public Brush Accent=>Paint("#00ADA0");
    public Brush Color=>Paint(Q.Color);
    public static Brush Paint(string hex)=>SystemParameters.HighContrast?SystemColors.WindowTextBrush:(Brush)new BrushConverter().ConvertFromString(hex)!;
    public Geometry Arc{
        get{
            double percent=Q.Limit==0?100:(double)Q.Percent;
            if(percent>=100)return new EllipseGeometry(new Point(48,48),43.5,43.5);
            if(percent<=0)return Geometry.Empty;
            double a=percent*Math.PI/50;
            var g=new StreamGeometry();
            using var c=g.Open();c.BeginFigure(new(48,4.5),false,false);
            c.ArcTo(new(48+43.5*Math.Sin(a),48-43.5*Math.Cos(a)),new(43.5,43.5),0,percent>50,SweepDirection.Clockwise,true,false);
            return g;
        }
    }
    public string Down=>$"↓ {s.Rates[0][59].ToString("N1",Ui.Culture)} "+T("Мбит/с","Mbps");
    public string Up=>$"↑ {s.Rates[1][59].ToString("N1",Ui.Culture)} "+T("Мбит/с","Mbps");
    public string[] Values{get;private set;}=[];
    public void Refresh(){
        var d=Session.Today;
        Values=s.Db.Sum(Period switch{0=>d,1=>Quota.Monday(d),_=>Quota.Month(d)},d).Select(Gb).ToArray();
        PropertyChanged?.Invoke(this,new(null));
    }
}
public sealed class Chart:FrameworkElement{
    public double[] Data=[];
    public string Ink="#0084F5";
    protected override void OnRender(DrawingContext dc){
        if(Data.Length<2)return;
        var brush=(SolidColorBrush)ViewModel.Paint(Ink);
        var fill=new LinearGradientBrush(brush.Color,Colors.Transparent,90){Opacity=.29};
        double max=Math.Max(.01,Data.Max());
        var g=new StreamGeometry();
        using(var c=g.Open()){
            c.BeginFigure(new(0,ActualHeight),true,false);
            for(int i=0;i<Data.Length;i++)c.LineTo(new(i*ActualWidth/(Data.Length-1),ActualHeight-2-Data[i]/max*(ActualHeight-5)),i>0,true);
            c.LineTo(new(ActualWidth,ActualHeight),false,false);
        }
        dc.DrawGeometry(fill,new Pen(brush,1.45){LineJoin=PenLineJoin.Round},g);
    }
}
public partial class Popup:Window
{
    readonly Session session;
    readonly Action<bool> open;
    readonly ViewModel vm;
    public long LastBlur=long.MinValue/2;
    public Popup(Session s,Action<bool> show){
        session=s;open=show;vm=new(s);vm.Refresh();InitializeComponent();DataContext=vm;
        Down.Data=s.Rates[0];Up.Data=s.Rates[1];Up.Ink="#9655ED";
        string[] colors=["","#0084F5","#00B5A4","#889AB8"];
        foreach(int width in new[]{125,103,114})Table.ColumnDefinitions.Add(new(){Width=new GridLength(width,GridUnitType.Star)});
        for(int i=0;i<5;i++){
            Table.RowDefinitions.Add(new(){Height=new(23)});
            for(int j=0;j<3;j++){
                var t=new TextBlock{FontWeight=i is 0 or 4?FontWeights.SemiBold:FontWeights.Normal,
                    FontSize=i==0?12.5:13.5,TextAlignment=j==0?TextAlignment.Left:TextAlignment.Right,
                    Margin=new(j==0&&i>0?18:0,0,0,0)};
                if(j==0)t.SetBinding(TextBlock.TextProperty,new Binding($"Labels[{i}]"));
                else if(i==0)t.SetBinding(TextBlock.TextProperty,new Binding($"Labels[{4+j}]"));
                else t.SetBinding(TextBlock.TextProperty,new Binding($"Values[{2*(i-1)+j-1}]"));
                Grid.SetColumn(t,j);Grid.SetRow(t,i);Table.Children.Add(t);
            }
            if(i is >0 and <4){
                var dot=new System.Windows.Shapes.Ellipse{Width=9,Height=9,HorizontalAlignment=HorizontalAlignment.Left,Fill=ViewModel.Paint(colors[i])};
                Grid.SetRow(dot,i);Table.Children.Add(dot);
            }
        }
        Deactivated+=(_,_)=>{if(IsVisible){LastBlur=Environment.TickCount64;Hide();}};
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape)Hide();};
        s.Changed+=()=>{if(IsVisible)Refresh();};
        Refresh();
    }
    public void Refresh(){
        vm.Refresh();Down.InvalidateVisual();Up.InvalidateVisual();
        Foreground=SystemParameters.HighContrast?SystemColors.WindowTextBrush:ViewModel.Paint("#102039");
        if(!IsVisible)Panel.Background=SystemParameters.HighContrast?SystemColors.WindowBrush:ViewModel.Paint("#EEF5FC");
    }
    void Period(object sender,RoutedEventArgs e){vm.Period=int.Parse((string)((Button)sender).Tag);vm.Refresh();}
    void Settings(object sender,RoutedEventArgs e)=>open(true);
    void History(object sender,RoutedEventArgs e)=>open(false);
    [StructLayout(LayoutKind.Sequential)]struct AccentPolicy{public int State,Flags;public uint Color;public int Animation;}
    [StructLayout(LayoutKind.Sequential)]struct Attribute{public int Id;public nint Value;public int Size;}
    [DllImport("user32")]static extern bool SetWindowCompositionAttribute(nint window,ref Attribute attr);
    [DllImport("user32")]static extern bool SetWindowPos(nint h,nint order,int x,int y,int w,int height,uint flags);
    void Glass(nint handle){
        bool enabled=session.Settings.Glass&&!SystemParameters.HighContrast&&
            Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","EnableTransparency",1) is 1;
        var policy=new AccentPolicy{State=enabled?4:0,Flags=2,Color=0x9AFCECDD};
        var a=new Attribute{Id=19,Size=Marshal.SizeOf<AccentPolicy>()};
        a.Value=Marshal.AllocHGlobal(a.Size);
        try{
            Marshal.StructureToPtr(policy,a.Value,false);
            if(SetWindowCompositionAttribute(handle,ref a)&&enabled)Panel.Background=ViewModel.Paint("#A9E3F0FF");
        }catch(EntryPointNotFoundException){}finally{Marshal.FreeHGlobal(a.Value);}
    }
    public void Reveal(System.Drawing.Point p,System.Drawing.Rectangle area,double scale){
        Refresh();UpdateLayout();
        var h=new WindowInteropHelper(this).EnsureHandle();
        Glass(h);
        void Place(){
            int width=(int)Math.Ceiling(Width*scale),height=(int)Math.Ceiling((ActualHeight>0?ActualHeight:410)*scale);
            int x=Math.Clamp(p.X-width/2,area.Left,Math.Max(area.Left,area.Right-width));
            int y=p.Y<area.Top+height?p.Y+(int)(14*scale):Math.Min(p.Y-(int)(14*scale),area.Bottom)-(int)(6*scale)-height;
            SetWindowPos(h,-1,x,Math.Clamp(y,area.Top,Math.Max(area.Top,area.Bottom-height)),0,0,0x11);
        }
        Place();Show();UpdateLayout();Place();Activate();
    }
}
