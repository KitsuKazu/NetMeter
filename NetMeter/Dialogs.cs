using System.Windows.Media;
using System.Windows.Threading;
namespace NetMeter;
public static class Dialogs
{
    const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run";
    static Window Create(string title,Session s,StackPanel body)=>new(){
        Title="NetMeter 0.1 · "+title+(s.Demo?" · Демо":""),Width=488,Height=Math.Min(700,SystemParameters.WorkArea.Height*.94),
        MinWidth=420,WindowStartupLocation=WindowStartupLocation.CenterScreen,FontFamily=new("Segoe UI Variable Text, Segoe UI"),
        FontSize=14,Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},
        Background=SystemParameters.HighContrast?SystemColors.WindowBrush:Brushes.AliceBlue,Foreground=ViewModel.Paint("#102039")
    };
    static TextBlock Label(Panel panel,string title,bool bold=false){
        var t=new TextBlock{Text=title,TextWrapping=TextWrapping.Wrap,FontSize=bold?16:13,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,Margin=new(0,bold?12:5,0,6)};
        panel.Children.Add(t);return t;
    }
    static Button Button(Panel panel,string text,Action action){
        var b=new Button{Content=text,Padding=new(10,5,10,5),Margin=new(0,5,6,5)};
        panel.Children.Add(b);b.Click+=(_,_)=>action();return b;
    }
    static CheckBox Check(Panel panel,string text,bool value){
        var c=new CheckBox{Content=text,IsChecked=value,Margin=new(0,6,15,4)};
        panel.Children.Add(c);return c;
    }
    public static Window Settings(Session s){
        var panel=new StackPanel{Margin=new(22,5,22,18)};
        var win=Create("Настройки",s,panel);
        var opt=s.Settings;
        Label(panel,"Зарубежный трафик за месяц",true);
        Label(panel,"Лимит в ГБ · оставьте пустым для отключения");
        var limit=new TextBox{Text=opt.Limit==0?"":(opt.Limit/1e9m).ToString("0.#########"),Padding=new(5)};
        panel.Children.Add(limit);
        Label(panel,"Уведомлять один раз за месяц");
        var alerts=new WrapPanel();panel.Children.Add(alerts);
        var checks=new[]{50,80,90,100}.ToDictionary(n=>n,n=>Check(alerts,n+"%",opt.Alerts?.Contains(n)==true));
        Label(panel,"Интерфейс захвата",true);
        var card=new ComboBox{Padding=new(5),ItemsSource=new[]{new Adapter("","Автоматически · физические подключения",false,false,false)}.Concat(s.Capture.Options),
            DisplayMemberPath="Name",SelectedValuePath="Id",SelectedValue=opt.Adapter,IsEnabled=!s.Demo};
        panel.Children.Add(card);
        if(card.SelectedIndex<0)card.SelectedIndex=0;
        var glass=Check(panel,"Прозрачный фон",opt.Glass);
        bool auto=!s.Demo && Registry.CurrentUser.OpenSubKey(Run)?.GetValue("NetMeter")!=null;
        var startup=Check(panel,"Запускать при входе в Windows",auto);startup.IsEnabled=!s.Demo;
        Button(panel,"Сохранить настройки",()=>{
            try{
                long bytes=0;
                if(!string.IsNullOrWhiteSpace(limit.Text)){
                    if(!decimal.TryParse(limit.Text.Trim().Replace('.',','),NumberStyles.AllowDecimalPoint,CultureInfo.GetCultureInfo("ru-RU"),out var gb)||gb<.000000001m||gb>9000000000m){
                        MessageBox.Show(win,"Укажите положительный лимит до 9 млрд ГБ.");return;
                    }
                    bytes=(long)(gb*1e9m);
                }
                if(!s.Demo && auto!=startup.IsChecked){
                    using var run=Registry.CurrentUser.CreateSubKey(Run);
                    if(startup.IsChecked==true)run.SetValue("NetMeter","\""+Environment.ProcessPath+"\"");
                    else run.DeleteValue("NetMeter",false);
                }
                s.Apply(new(bytes,(string?)card.SelectedValue??"",glass.IsChecked==true,checks.Where(k=>k.Value.IsChecked==true).Select(k=>k.Key).ToArray()));
                win.Close();
            }catch{MessageBox.Show(win,"Не удалось сохранить. Проверьте права на папку данных и автозапуск.");}
        });
        if(!s.Demo){
            Label(panel,"Геолокация",true);
            Label(panel,"В комплекте · IP Geolocation by DB-IP (db-ip.com) · CC BY 4.0");
            var status=Label(panel,s.Geo.Fault?"Ошибка базы. Импортируйте MMDB заново.":s.Geo.Status);
            var actions=new WrapPanel();panel.Children.Add(actions);
            Button(actions,"Выбрать MMDB…",()=>{
                var file=new OpenFileDialog{Filter="MaxMind (*.mmdb)|*.mmdb"};
                if(file.ShowDialog(win)!=true)return;
                try{s.Geo.Load(file.FileName,true);status.Text=s.Geo.Status;}
                catch{MessageBox.Show(win,"Не удалось импортировать. Выберите исправную базу Country или City.");}
            });
            var expand=new Expander{Header="Загрузить GeoLite2 Country с MaxMind",Margin=new(0,8,0,4)};
            var credentials=new StackPanel();expand.Content=credentials;panel.Children.Add(expand);
            Label(credentials,"ID аккаунта и лицензионный ключ. Пустые поля используют сохранённые данные.");
            var id=new TextBox{Padding=new(3)};credentials.Children.Add(id);
            var key=new PasswordBox{Padding=new(3),Margin=new(0,4,0,0)};credentials.Children.Add(key);
            var remember=Check(credentials,"Сохранить в диспетчере учётных данных Windows",false);
            var buttons=new WrapPanel();credentials.Children.Add(buttons);
            bool busy=false;
            win.Closing+=(_,e)=>{if(busy && !Application.Current.Dispatcher.HasShutdownStarted)e.Cancel=true;};
            Button(buttons,"Загрузить и заменить",async ()=>{
                if(MessageBox.Show(win,"Отправить данные авторизации MaxMind и заменить локальную базу после проверки?","GeoLite2",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                busy=true;panel.IsEnabled=false;status.Text="Загрузка…";
                try{
                    var (user,secret)=id.Text==""&&key.Password==""?Vault.Read():(id.Text.Trim(),key.Password);
                    key.Clear();
                    await s.Geo.Download(user,secret);
                    status.Text=s.Geo.Status;
                    if(remember.IsChecked==true)Vault.Save(user,secret);
                }catch{status.Text=s.Geo.Status;MessageBox.Show(win,"Проверьте ID, ключ, доступ к MaxMind и целостность базы. Доступен импорт MMDB.");}
                finally{panel.IsEnabled=true;busy=false;}
            });
            Button(buttons,"Забыть ключ",()=>{try{Vault.Forget();key.Clear();id.Clear();}catch{MessageBox.Show(win,"Не удалось удалить ключ.");}});
        }
        Label(panel,"Диагностика",true);
        var diag=Label(panel,"");
        void Update(){
            var c=s.Capture;var p=s.Pipe;
            diag.Text=$"{s.State}\nИнтерфейсы · {c.Active}\nНачало учёта · {s.Db.Since}\nСеанс · {s.Started:g}   Разрывы · {c.Gaps} {c.LastGap:g}\nПотери Npcap · {(c.StatsAvailable?c.Drops.ToString():"н/д")}   Очередь · {p.Lost}\nПовреждено · {p.Invalid}   Неполные заголовки · {p.Short}\nJumbo · {p.Jumbo}   Не поддержано · {p.Unsupported}";
        }
        Update();s.Changed+=Update;win.Closed+=(_,_)=>s.Changed-=Update;
        return win;
    }
    public static Window History(Session s){
        var panel=new StackPanel{Margin=new(22,5,22,18)};
        var win=Create("Статистика",s,panel);
        Label(panel,"Трафик по дням",true);
        var dates=new WrapPanel();panel.Children.Add(dates);
        var a=new DatePicker{SelectedDate=DateTime.Today.AddDays(-29),Language=System.Windows.Markup.XmlLanguage.GetLanguage("ru-RU")};
        var b=new DatePicker{SelectedDate=DateTime.Today,Language=a.Language};
        dates.Children.Add(a);Label(dates,"   —   ");dates.Children.Add(b);
        Label(panel,"Длина полосы показывает весь трафик за день.");
        var body=new StackPanel();panel.Children.Add(body);
        void Draw(){
            body.Children.Clear();
            if(a.SelectedDate is not {} start||b.SelectedDate is not {} end||start>end){Label(body,"Проверьте даты.");return;}
            var rows=s.Db.Daily(DateOnly.FromDateTime(start),DateOnly.FromDateTime(end));
            if(rows.Count==0){Label(body,"Нет наблюдений за этот период.");return;}
            var max=rows.Values.Max(x=>x[0]+x[1]);
            foreach(var (day,v) in rows.Reverse()){
                Label(body,$"{day:dd.MM.yyyy}     ↓ {ViewModel.Gb(v[0])}    ↑ {ViewModel.Gb(v[1])}    Заруб. {ViewModel.Gb(v[2])}");
                body.Children.Add(new ProgressBar{Maximum=Math.Max(1,max),Value=v[0]+v[1],Height=8,Foreground=ViewModel.Paint("#008B83")});
            }
        }
        a.SelectedDateChanged+=(_,_)=>Draw();b.SelectedDateChanged+=(_,_)=>Draw();Draw();return win;
    }
}

