global using static Meter.Ui;
global using System;
global using System.Linq;
global using System.Collections.Generic;
global using System.Windows;
global using System.Windows.Controls;

global using Meter;
global using System.Runtime.InteropServices;
global using System.Windows.Interop;
global using System.Globalization;
global using System.Threading.Tasks;
global using Microsoft.Win32;
using System.IO;
using System.Net.NetworkInformation;
using System.Text.Json;
using System.Diagnostics;
using System.Windows.Threading;
using System.Threading;
namespace NetMeter;
public record Options(long Limit=0,string Adapter="",bool Glass=true,int[]? Alerts=null,string? Language=null);
public sealed class Session:IDisposable
{
    static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NetMeter");
    static readonly string Config=Path.Combine(Folder,"settings.json");
    static readonly string Database=Path.Combine(Folder,"Country.mmdb");
    public readonly bool Demo;
    public readonly Ledger Db;
    public readonly Geo Geo;
    public readonly Pipeline Pipe;
    public readonly Capture Capture;
    public Options Settings {get;private set;}=new();
    public string StorageError="";
    public DateTime Started=DateTime.Now;
    readonly Task consumer;
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromSeconds(1)};
    readonly Stopwatch watch=Stopwatch.StartNew();
    long down,up;
    int refresh,seconds;
    public readonly double[][] Rates=[new double[60],new double[60]];
    public event Action? Changed;
    public event Action<string>? Alert;
    public Quota Usage {get;private set;}
    public static DateOnly Today=>DateOnly.FromDateTime(DateTime.Now);
    public string Error=>StorageError!=""?StorageError:Capture.Error;
    public string State=>Demo?T("Демо","Demo"):Error!=""?Error:!Geo.Ready ? T("Нет базы MMDB · страна не определена","No MMDB · country unknown"):T("Захват · ","Capturing · ")+Capture.Active;
    public Session(bool demo){
        Demo=demo;
        if(!demo)Directory.CreateDirectory(Folder);
        Db=new(demo?":memory:":Path.Combine(Folder,"traffic.db"));
        var cache=new GeoCache();
        Geo=new(cache,Database);
        Pipe=new(cache,(key,n)=>Db.Add(key,n));
        consumer=Task.Run(Pipe.Run);
        Capture=new(Pipe);
        if(demo){
            Settings=new(50000000000);
            long[] amounts=[1246,82,324,31,2,1];
            int days=Today.Day;
            for(int i=0;i<6;i++){
                long total=amounts[i]*100000000;
                for(int j=1;j<=days;j++){
                    long weight=days*(days+1)/2;
                    Db.Add(new(Today.AddDays(j-days),(Kind)(i/2),i%2==1),total*j*(j+1)/2/weight-total*(j-1)*j/2/weight);
                }
            }
            for(int j=0;j<60;j++)for(int i=0;i<2;i++)Rates[i][j]=(i==0?84.3:12.1)*(0.28+j*.011+.13*Math.Sin(j*.44+i)+.09*Math.Cos(j*1.7));
            Rates[0][59]=84.3;Rates[1][59]=12.1;
        }else{
            if(File.Exists(Config))try{Settings=JsonSerializer.Deserialize<Options>(File.ReadAllText(Config))??new();}catch{StorageError=T("Проверьте настройки и сохраните заново.","Review your settings and save again.");}
            Ui.Select(Settings.Language);
            Geo.LoadStartup(AppContext.BaseDirectory);
            Capture.Start(Settings.Adapter);
            NetworkChange.NetworkAddressChanged+=NetworkChanged;
            NetworkChange.NetworkAvailabilityChanged+=Availability;
            SystemEvents.PowerModeChanged+=Power;
        }
        Calculate();
        timer.Tick+=Tick;timer.Start();
    }
    void NetworkChanged(object? s,EventArgs e)=>Interlocked.Exchange(ref refresh,2);
    void Availability(object? s,NetworkAvailabilityEventArgs e)=>NetworkChanged(s,e);
    void Power(object sender,PowerModeChangedEventArgs e){if(e.Mode==PowerModes.Resume)NetworkChanged(sender,e);}
    public void Apply(Options next){
        if(!Demo){
            File.WriteAllText(Config+".tmp",JsonSerializer.Serialize(next));
            File.Move(Config+".tmp",Config,true);StorageError="";
            if(Settings.Adapter!=next.Adapter||Capture.Error!="")Capture.Start(next.Adapter);
        }
        Ui.Select(next.Language);Settings=next;Calculate();Changed?.Invoke();
    }
    void Calculate(){
        var values=Db.Sum(Quota.Month(Today),Today);
        Usage=new(values[2]+values[3],Settings.Limit);
    }
    void Tick(object? s,EventArgs e){
        if(!Demo){
            if(refresh>0 && Interlocked.Decrement(ref refresh)==0)Capture.Start(Settings.Adapter);
            var elapsed=watch.Elapsed.TotalSeconds;watch.Restart();
            long a=Interlocked.Read(ref Db.Received),b=Interlocked.Read(ref Db.Sent);
            for(int i=0;i<2;i++){
                var r=Rates[i];int shift=Math.Clamp((int)Math.Round(elapsed),1,60);
                Array.Copy(r,shift,r,0,60-shift);Array.Clear(r,60-shift,shift);
                r[59]=elapsed>3?0:(i==0?a-down:b-up)*8/elapsed/1e6;
            }
            down=a;up=b;
            if(++seconds%5==0){
                if(!Capture.Poll() || (seconds%30==0 && Capture.Error!="" && Capture.Installed))Capture.Start(Settings.Adapter);
                try{Db.Flush();if(StorageError.Contains("SQLite"))StorageError="";}
                catch{StorageError=T("Ошибка записи SQLite · проверьте свободное место","SQLite write failed · check free disk space");}
            }
        }
        Calculate();
        try{
            var fired=(Settings.Alerts??[]).Where(t=>Db.NotifyOnce(Today,t,Usage)).ToArray();
            if(fired.Length>0)Alert?.Invoke(T("Достигнут порог ","Reached ")+string.Join("% / ",fired)+T("% месячного лимита","% of your monthly cap"));
        }catch{StorageError=T("Ошибка записи уведомлений SQLite","Could not save alerts to SQLite");}
        Changed?.Invoke();
    }
    public void Dispose(){
        timer.Stop();
        if(!Demo){
            NetworkChange.NetworkAddressChanged-=NetworkChanged;NetworkChange.NetworkAvailabilityChanged-=Availability;SystemEvents.PowerModeChanged-=Power;
        }
        Capture.Dispose();Pipe.Complete();consumer.GetAwaiter().GetResult();Geo.Dispose();Db.Dispose();
    }
}
