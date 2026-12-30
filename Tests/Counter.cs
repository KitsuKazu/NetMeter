using Meter;
using System.Net;
using System.Buffers.Binary;
namespace Tests;
public class Counter
{
    const string Pc="192.168.1.10",V6="2001:4860::10";
    static readonly Network Net=new([IPAddress.Parse(Pc),IPAddress.Parse(V6)],[IPNetwork.Parse("192.168.1.0/24"),IPNetwork.Parse("2001:4860::/64")]);
    static byte[] Frame(string src,string dst,int length,bool vlan=false){
        bool v6=src.Contains(':');
        int o=vlan?18:14;
        byte[] b=new byte[length+o];
        if(vlan)b[12]=0x81;
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(o-2),(ushort)(v6?0x86dd:0x800));
        b[o]=(byte)(v6?0x60:0x45);b[o+(v6?6:9)]=17;
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(o+(v6?4:2)),(ushort)(v6?length-40:length));
        IPAddress.Parse(src).GetAddressBytes().CopyTo(b,o+(v6?8:12));
        IPAddress.Parse(dst).GetAddressBytes().CopyTo(b,o+(v6?24:16));
        return b;
    }
    class Clock:TimeProvider{
        public override TimeZoneInfo LocalTimeZone=>TimeZoneInfo.Utc;
        public override DateTimeOffset GetUtcNow()=>new(2026,12,31,23,59,59,TimeSpan.Zero);
    }
    [Fact]public async Task Series(){
        var geo=new GeoCache();geo.Replace(ip=>ip.ToString() switch {"8.8.8.8"=>"US","2606:4700::1111"=>"RU",_=>null});
        using var store=new Ledger(":memory:");
        var pipe=new Pipeline(geo,(k,v)=>store.Add(k,v),clock:new Clock());
        var real=new Adapter("1","Ethernet",true,true,true);
        var virtualCard=new Adapter("2","VPN",false,true,true);
        foreach(var a in new[]{real,virtualCard}.Where(a=>a.Select(""))){
            void Send(byte[] b)=>pipe.Accept(b.AsSpan(0,Math.Min(80,b.Length)),b.Length,1,Net);
            Send(Frame("8.8.8.8",Pc,1500));Send(Frame("8.8.8.8",Pc,1500));
            Send(Frame(V6,"2606:4700::1111",1000));Send(Frame(Pc,"1.1.1.1",80));
            foreach(string ip in new[]{"192.168.1.1","224.0.0.1","127.0.0.1","169.254.1.1","255.255.255.255","100.65.1.2",Pc})Send(Frame(Pc,ip,90));
            Send(Frame(V6,"2001:4860::12",100));Send(Frame("8.8.8.8","1.1.1.1",150));
        }
        pipe.Complete();await pipe.Run();
        var day=new DateOnly(2026,12,31);
        Assert.Equal(new long[]{0,1000,3000,0,0,80,3000,1080},store.Sum(day,day));
        Assert.Equal(4080,store.Received+store.Sent);
    }
    [Fact]public void Headers(){
        var b=Frame(Pc,"8.8.8.8",1500,true);b[24]=0x20;
        Assert.Equal(Result.Ok,Parser.Read(b.AsSpan(0,38),1518,1,out var p));Assert.Equal(1500,p.Bytes);
        Assert.Equal(Result.Short,Parser.Read(b.AsSpan(0,32),1518,1,out _));
        Assert.Equal(Result.Invalid,Parser.Read(b.AsSpan(0,38),1500,1,out _));
        Assert.Equal(Result.Unsupported,Parser.Read(b,b.Length,42,out _));
        b[18]=0x44;Assert.Equal(Result.Invalid,Parser.Read(b,b.Length,1,out _));
        var v=Frame(V6,"2606:4700::1111",40);v[20]=0;
        Assert.Equal(Result.Jumbo,Parser.Read(v,70000,1,out _));
        for(int i=0;i<v.Length;i++)Assert.Equal(Result.Invalid,Parser.Read(v.AsSpan(0,i),i,1,out _));
    }
    [Fact]public async Task Load(){
        var pipe=new Pipeline(new(),(_,_)=>{},64);
        var b=Frame(Pc,"8.8.8.8",80);
        for(int i=0;i<100000;i++)pipe.Accept(b,b.Length,1,Net);
        pipe.Complete();await pipe.Run();Assert.Equal(99936,pipe.Lost);
    }
    [Fact]public void Change(){
        var g=new GeoCache();var ip=IPAddress.Parse("8.8.8.8");
        Assert.Equal(Kind.Unknown,g.Get(ip));g.Replace(_=>"RU");Assert.Equal(Kind.Russia,g.Get(ip));
        g.Replace(_=>"US");Assert.Equal(Kind.Foreign,g.Get(ip));
    }
    [Fact]public void Restart(){
        var f=Path.GetTempFileName();var d=new DateOnly(2026,12,31);
        try{
            using(var db=new Ledger(f)){
                db.Add(new(d,Kind.Russia,true),6000000000);db.Flush();db.Flush();
                db.Add(new(d.AddDays(1),Kind.Unknown,false),1);
                Assert.True(db.NotifyOnce(d,80,new(4,5)));
            }
            using var next=new Ledger(f);
            Assert.False(next.NotifyOnce(d,80,new(4,5)));Assert.True(next.NotifyOnce(d.AddDays(1),80,new(4,5)));
            Assert.Equal(6000000000,next.Sum(Quota.Month(d),d)[7]);
            Assert.Equal(1,next.Sum(Quota.Month(d.AddDays(1)),d.AddDays(1))[6]);
            Assert.Equal(new DateOnly(2026,12,28),Quota.Monday(d.AddDays(3)));
        }finally{File.Delete(f);}
    }
    [Theory]
    [InlineData(0,0)][InlineData(6999,0)][InlineData(7000,1)][InlineData(8499,1)][InlineData(8500,2)]
    [InlineData(9499,2)][InlineData(9500,3)][InlineData(10000,3)][InlineData(12000,3)]
    public void Colors(int value,int index){
        Assert.Equal(new[]{"#008B83","#D6A000","#EB701B","#DC3545"}[index],new Quota(value,10000).Color);
        Assert.Equal("#008B83",new Quota(value,0).Color);
    }
    [Fact]public void Fixture(){
        var source=Path.Combine(AppContext.BaseDirectory,"test.mmdb");
        var f=Path.GetTempFileName();
        try{
            var cache=new GeoCache();using var geo=new Geo(cache,f);geo.Load(source,true);
            Assert.Equal(Kind.Foreign,cache.Get(IPAddress.Parse("81.2.69.160")));
            geo.Load(f,false);
        }finally{File.Delete(f);}
    }
}

