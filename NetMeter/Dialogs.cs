using System.Windows.Media;
using System.Reflection;
namespace NetMeter;
public static class Dialogs
{
    const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run";
    static Window Create(string title,Session s,StackPanel body)=>new(){
        Title="NetMeter 0.2 · "+title+(s.Demo?T(" · Демо"," · Demo"):""),Width=488,Height=Math.Min(700,SystemParameters.WorkArea.Height*.94),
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
        var win=Create(T("Настройки","Settings"),s,panel);
        var opt=s.Settings;
        Label(panel,"Language / Язык",true);
        var language=new ComboBox{ItemsSource=new[]{"English","Русский"},SelectedIndex=Ui.English?0:1,Padding=new(5)};
        panel.Children.Add(language);
        Label(panel,T("Зарубежный трафик за месяц","Monthly international usage"),true);
        Label(panel,T("Лимит в ГБ · оставьте пустым для отключения","Monthly cap in GB · leave blank to disable"));
        var limit=new TextBox{Text=opt.Limit==0?"":(opt.Limit/1e9m).ToString("0.#########",Ui.Culture),Padding=new(5)};
        panel.Children.Add(limit);
        Label(panel,T("Уведомлять один раз за месяц","Notify once a month at each selected threshold"));
        var alerts=new WrapPanel();panel.Children.Add(alerts);
        var checks=new[]{50,80,90,100}.ToDictionary(n=>n,n=>Check(alerts,n+"%",opt.Alerts?.Contains(n)==true));
        Label(panel,T("Интерфейс захвата","Network adapter"),true);
        var card=new ComboBox{Padding=new(5),ItemsSource=new[]{new Adapter("",T("Автоматически · физические подключения","Automatic · physical adapters"),false,false,false)}.Concat(s.Capture.Options),
            DisplayMemberPath="Name",SelectedValuePath="Id",SelectedValue=opt.Adapter,IsEnabled=!s.Demo};
        panel.Children.Add(card);
        if(card.SelectedIndex<0)card.SelectedIndex=0;
        var glass=Check(panel,T("Прозрачный фон","Translucent background"),opt.Glass);
        using var runKey = s.Demo ? null : Registry.CurrentUser.OpenSubKey(Run);
        bool auto=runKey?.GetValue("NetMeter")!=null;
        var startup=Check(panel,T("Запускать при входе в Windows","Start when I sign in to Windows"),auto);
        startup.IsEnabled=!s.Demo;
        if(!s.Demo)
            Label(panel,T("Для автозапуска NetMeter сохранит защищённую копию программы в профиле Windows.",
                "NetMeter will keep a private copy in your Windows profile for startup."));
        bool saving=false;
        win.Closing+=(_,e)=>{if(saving && !Application.Current.Dispatcher.HasShutdownStarted)e.Cancel=true;};
        Button(panel,T("Сохранить настройки","Save settings"),async ()=>{
            if(saving)return;
            try{
                long bytes=0;
                if(!string.IsNullOrWhiteSpace(limit.Text)){
                    if(!decimal.TryParse(limit.Text.Trim().Replace('.',','),NumberStyles.AllowDecimalPoint,CultureInfo.GetCultureInfo("ru-RU"),out var gb)||gb<.000000001m||gb>9000000000m){
                        MessageBox.Show(win,T("Укажите положительный лимит до 9 млрд ГБ.","Enter a positive cap of up to 9 billion GB."));return;
                    }
                    bytes=(long)(gb*1e9m);
                }
                saving=true;
                panel.IsEnabled=false;
                bool enable=startup.IsChecked==true;
                string? command=null;
                if(!s.Demo && enable){
                    try{
                        var modulus=typeof(Dialogs).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                            .SingleOrDefault(a=>a.Key=="StartupPublicKey")?.Value;
                        if(string.IsNullOrEmpty(modulus)) throw new System.IO.InvalidDataException();
                        var profile=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                        string exe=await Task.Run(()=>StartupCopy.Prepare(AppContext.BaseDirectory,profile,Convert.FromHexString(modulus)));
                        command="\""+exe+"\"";
                    }catch(Exception ex){
                        MessageBox.Show(win,T("Не удалось подготовить копию для автозапуска. Распакуйте ZIP полностью и проверьте свободное место и права на папку профиля.",
                            "Could not prepare the startup copy. Extract the entire ZIP and check available space and profile permissions.")+"\n"+ex.GetType().Name);
                        return;
                    }
                }
                s.Apply(new(bytes,(string?)card.SelectedValue??"",glass.IsChecked==true,checks.Where(k=>k.Value.IsChecked==true).Select(k=>k.Key).ToArray(),language.SelectedIndex==0?"en":"ru"));
                if(!s.Demo && (auto || enable)){
                    using var run=Registry.CurrentUser.CreateSubKey(Run);
                    if(enable)run.SetValue("NetMeter",command!);
                    else run.DeleteValue("NetMeter",false);
                }
                saving=false;
                win.Close();
            }catch{MessageBox.Show(win,T("Не удалось сохранить. Проверьте права на папку данных и автозапуск.","Could not save settings. Check the data folder and startup permissions."));}
            finally{saving=false;panel.IsEnabled=true;}
        });
        if(!s.Demo){
            Label(panel,T("Геолокация","IP geolocation"),true);
            Label(panel,T("В комплекте · IP Geolocation by DB-IP (db-ip.com) · CC BY 4.0","Bundled · IP Geolocation by DB-IP (db-ip.com) · CC BY 4.0"));
            var status=Label(panel,s.Geo.Fault?T("Ошибка базы. Импортируйте MMDB заново.","Database error. Import a valid MMDB file."):s.Geo.Status);
            var actions=new WrapPanel();panel.Children.Add(actions);
            Button(actions,T("Выбрать MMDB…","Choose MMDB…"),()=>{
                var file=new OpenFileDialog{Filter="MaxMind (*.mmdb)|*.mmdb"};
                if(file.ShowDialog(win)!=true)return;
                try{s.Geo.Load(file.FileName,true);status.Text=s.Geo.Status;}
                catch{MessageBox.Show(win,T("Не удалось импортировать. Выберите исправную базу Country или City.","Import failed. Choose a valid Country or City database."));}
            });
            var expand=new Expander{Header=T("Загрузить GeoLite2 Country с MaxMind","Download GeoLite2 Country from MaxMind"),Margin=new(0,8,0,4)};
            var credentials=new StackPanel();expand.Content=credentials;panel.Children.Add(expand);
            Label(credentials,T("ID аккаунта и лицензионный ключ. Пустые поля используют сохранённые данные.","Account ID and license key. Leave both blank to use saved credentials."));
            var id=new TextBox{Padding=new(3)};credentials.Children.Add(id);
            var key=new PasswordBox{Padding=new(3),Margin=new(0,4,0,0)};credentials.Children.Add(key);
            var remember=Check(credentials,T("Сохранить в диспетчере учётных данных Windows","Save in Windows Credential Manager"),false);
            var buttons=new WrapPanel();credentials.Children.Add(buttons);
            bool busy=false;
            win.Closing+=(_,e)=>{if(busy && !Application.Current.Dispatcher.HasShutdownStarted)e.Cancel=true;};
            Button(buttons,T("Загрузить и заменить","Download and replace"),async ()=>{
                if(MessageBox.Show(win,T("Отправить данные авторизации MaxMind и заменить локальную базу после проверки?","Send credentials to MaxMind and replace the local database after verification?"),"GeoLite2",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                busy=true;panel.IsEnabled=false;status.Text=T("Загрузка…","Downloading…");
                try{
                    var (user,secret)=id.Text==""&&key.Password==""?Vault.Read():(id.Text.Trim(),key.Password);
                    key.Clear();
                    await s.Geo.Download(user,secret);
                    status.Text=s.Geo.Status;
                    if(remember.IsChecked==true)Vault.Save(user,secret);
                }catch{status.Text=s.Geo.Status;MessageBox.Show(win,T("Проверьте ID, ключ, доступ к MaxMind и целостность базы. Доступен импорт MMDB.","Check your ID, key, MaxMind connection and database integrity. You can also import an MMDB file."));}
                finally{panel.IsEnabled=true;busy=false;}
            });
            Button(buttons,T("Забыть ключ","Forget key"),()=>{try{Vault.Forget();key.Clear();id.Clear();}catch{MessageBox.Show(win,T("Не удалось удалить ключ.","Could not remove the key."));}});
        }
        Label(panel,T("Диагностика","Diagnostics"),true);
        var diag=Label(panel,"");
        void Update(){
            var c=s.Capture;var p=s.Pipe;
            diag.Text=Ui.English
                ? $"{s.State}\nAdapters · {c.Active}\nTracking since · {s.Db.Since}\nSession · {s.Started.ToString("g",Ui.Culture)}   Gaps · {c.Gaps} {c.LastGap?.ToString("g",Ui.Culture)}\nNpcap drops · {(c.StatsAvailable?c.Drops.ToString():"n/a")}   Queue drops · {p.Lost}\nInvalid · {p.Invalid}   Short headers · {p.Short}\nJumbo · {p.Jumbo}   Unsupported · {p.Unsupported}"
                : $"{s.State}\nИнтерфейсы · {c.Active}\nНачало учёта · {s.Db.Since}\nСеанс · {s.Started:g}   Разрывы · {c.Gaps} {c.LastGap:g}\nПотери Npcap · {(c.StatsAvailable?c.Drops.ToString():"н/д")}   Очередь · {p.Lost}\nПовреждено · {p.Invalid}   Неполные заголовки · {p.Short}\nJumbo · {p.Jumbo}   Не поддержано · {p.Unsupported}";
        }
        Update();s.Changed+=Update;win.Closed+=(_,_)=>s.Changed-=Update;
        return win;
    }
    public static Window History(Session s){
        var panel=new StackPanel{Margin=new(22,5,22,18)};
        var win=Create(T("Статистика","History"),s,panel);
        Label(panel,T("Трафик по дням","Daily traffic"),true);
        var dates=new WrapPanel();panel.Children.Add(dates);
        var a=new DatePicker{SelectedDate=DateTime.Today.AddDays(-29),Language=System.Windows.Markup.XmlLanguage.GetLanguage(Ui.Language)};
        var b=new DatePicker{SelectedDate=DateTime.Today,Language=a.Language};
        dates.Children.Add(a);Label(dates,"   —   ");dates.Children.Add(b);
        Label(panel,T("Длина полосы показывает весь трафик за день.","Each bar shows total usage for the day."));
        var body=new StackPanel();panel.Children.Add(body);
        void Draw(){
            body.Children.Clear();
            if(a.SelectedDate is not {} start||b.SelectedDate is not {} end||start>end){Label(body,T("Проверьте даты.","Check the selected dates."));return;}
            var rows=s.Db.Daily(DateOnly.FromDateTime(start),DateOnly.FromDateTime(end));
            if(rows.Count==0){Label(body,T("Нет наблюдений за этот период.","No data for this period."));return;}
            var max=rows.Values.Max(x=>x[0]+x[1]);
            foreach(var (day,v) in rows.Reverse()){
                Label(body,$"{day.ToString("d",Ui.Culture)}     ↓ {ViewModel.Gb(v[0])}    ↑ {ViewModel.Gb(v[1])}    {T("Заруб.","Intl.")} {ViewModel.Gb(v[2])}");
                body.Children.Add(new ProgressBar{Maximum=Math.Max(1,max),Value=v[0]+v[1],Height=8,Foreground=ViewModel.Paint("#008B83")});
            }
        }
        a.SelectedDateChanged+=(_,_)=>Draw();b.SelectedDateChanged+=(_,_)=>Draw();Draw();return win;
    }
}
