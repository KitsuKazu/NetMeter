using Microsoft.Win32;
using System.Net;
using System.Net.NetworkInformation;
using SharpPcap;
using SharpPcap.LibPcap;

namespace Meter;
public sealed class Capture(Pipeline pipe):IDisposable
{
    readonly List<ICaptureDevice> devices=[];
    public Adapter[] Options {get;private set;}=[];
    public static bool Installed=>File.Exists(Path.Combine(Environment.SystemDirectory,"Npcap","wpcap.dll"));
    Func<string>? error;
    public string Error => error?.Invoke() ?? "";
    public string Active {get;private set;}="";
    public long Drops {get;private set;}
    long previous;
    public int Gaps {get;private set;}
    public DateTime? LastGap {get;private set;}
    public bool StatsAvailable {get;private set;}
    static bool Physical(string id){
        using var root=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}");
        if(root!=null)foreach(string key in root.GetSubKeyNames().Where(s=>int.TryParse(s,out _))){
            using var card=root.OpenSubKey(key);
            if(string.Equals(card?.GetValue("NetCfgInstanceId") as string,id,StringComparison.OrdinalIgnoreCase))
                return ((int)(card?.GetValue("Characteristics")??0)&4)!=0;
        }
        return false;
    }
    static IPNetwork Prefix(UnicastIPAddressInformation a){
        var b=a.Address.GetAddressBytes();
        for(int i=a.PrefixLength;i<b.Length*8;i++)b[i/8]&=(byte)~(128>>(i%8));
        return new IPNetwork(new IPAddress(b),a.PrefixLength);
    }
    public void Start(string manual){
        Dispose();
        error=null;Active="";
        try{
            var cards=NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.NetworkInterfaceType!=NetworkInterfaceType.Loopback && (n.OperationalStatus==OperationalStatus.Up && n.GetIPProperties().UnicastAddresses.Count>0 || n.Id==manual)).ToArray();
            Options=cards.Select(n=>new Adapter(n.Id,n.Name+" · "+n.Description,Physical(n.Id),n.OperationalStatus==OperationalStatus.Up,
                n.GetIPProperties().GatewayAddresses.Any(g=>!g.Address.Equals(IPAddress.Any)&&!g.Address.Equals(IPAddress.IPv6Any)))).ToArray();
            var selected=Options.Where(a=>a.Select(manual)).ToArray();
            if(selected.Length==0){error=()=>Ui.T("Нет активного выхода. Выберите адаптер в настройках.","No active connection. Choose an adapter in Settings.");return;}
            if(!Installed){
                error=()=>Ui.T("Нет Npcap. Установите драйвер и перезапустите NetMeter.","Npcap missing. Install the driver and restart NetMeter.");return;
            }
            var addresses=cards.Where(n=>n.OperationalStatus==OperationalStatus.Up).SelectMany(n=>n.GetIPProperties().UnicastAddresses).ToArray();
            var net=new Network(addresses.Select(a=>a.Address),addresses.Where(a=>a.PrefixLength>0).Select(Prefix));
            var list=LibPcapLiveDeviceList.New();
            foreach(var a in selected){
                var d=list.FirstOrDefault(x=>x.Name.EndsWith(a.Id,StringComparison.OrdinalIgnoreCase));
                if(d==null){error=()=>Ui.T("Npcap не видит адаптер ","Npcap cannot find adapter ")+a.Name;continue;}
                try{
                    d.Open(new DeviceConfiguration{Snaplen=80,ReadTimeout=250,Mode=DeviceModes.None});
                    int link=(int)d.LinkType;
                    if(link is not (1 or 12 or 101 or 228 or 229)){error=()=>Ui.T("Неподдерживаемый тип канала ","Unsupported link type ")+link;d.Close();continue;}
                    d.OnPacketArrival+=(object sender,PacketCapture e)=>{
                        if(e.Header is PcapHeader h)pipe.Accept(e.Data,h.PacketLength,link,net,h.Timeval.Date.ToLocalTime());
                        else Interlocked.Increment(ref pipe.Unsupported);
                    };
                    d.StartCapture();devices.Add(d);
                    Active+=a.Name.Split(" · ")[0]+" ";
                }catch{d.Close();throw;}
            }
        }catch(Exception e){error=()=>Ui.T("Сбой захвата. Проверьте Npcap и права доступа. ","Capture failed. Check Npcap and permissions. ")+e.GetType().Name;}
    }
    public bool Poll(){
        try{
            StatsAvailable=devices.Count>0;
            long total=previous;
            foreach(var d in devices){
                if(!d.Started)return false;
                if(d.Statistics is {} s)total+=s.DroppedPackets;
                else StatsAvailable=false;
            }
            Drops=total;
        }catch{StatsAvailable=false;}
        return true;
    }
    public void Dispose(){
        if(devices.Count>0){Gaps++;LastGap=DateTime.Now;Poll();previous=Drops;}
        foreach(var d in devices){
            try{d.StopCapture();}catch{}
            try{d.Close();}catch{}
        }
        devices.Clear();
    }
}
