using System.Net;
using System.Buffers.Binary;
using System.Threading.Channels;

namespace Meter;
public enum Kind { Russia, Foreign, Unknown }
public enum Result { Ok, Skip, Invalid, Short, Jumbo, Unsupported }
public record struct Packet(IPAddress Source, IPAddress Target, int Bytes);
public record struct Bucket(DateOnly Day, Kind Group, bool Sent);
public record Adapter(string Id,string Name,bool Physical,bool Active,bool Gateway)
{
    public bool Auto => Active && Physical && Gateway && !new[]{"vpn","tailscale","wireguard","virtual","loopback","tunnel","tap-windows"}.Any(s=>Name.Contains(s,StringComparison.OrdinalIgnoreCase));
    public bool Select(string manual)=>manual=="" ? Auto : Active && Id==manual;
}
public static class Parser
{
    static int U16(ReadOnlySpan<byte> b,int pos)=> BinaryPrimitives.ReadUInt16BigEndian(b[pos..]);
    public static Result Read(ReadOnlySpan<byte> b,long wire,int link,out Packet packet)
    {
        packet=default;
        if(wire<b.Length)return Result.Invalid;
        int offset=0,type;
        if(link==1){
            if(wire<14)return Result.Invalid;
            if(b.Length<14)return Result.Short;
            offset=14;
            type=U16(b,12);
            while(type is 0x8100 or 0x88a8 or 0x9100){
                offset+=4;
                if(wire<offset)return Result.Invalid;
                if(b.Length<offset)return Result.Short;
                type=U16(b,offset-2);
            }
            if(type is not (0x800 or 0x86dd))return Result.Skip;
        }else if(link is 12 or 101 or 228 or 229){
            if(wire<1)return Result.Invalid;
            if(b.IsEmpty)return Result.Short;
            type=link==228?0x800:link==229?0x86dd:b[0]>>4==4?0x800:0x86dd;
        }else return Result.Unsupported;
        bool v4=type==0x800;
        int min=v4?20:40;
        if(wire<offset+min)return Result.Invalid;
        if(b.Length<offset+min)return Result.Short;
        b=b[offset..];
        if(b[0]>>4!=(v4?4:6))return Result.Invalid;
        int header=v4?(b[0]&15)*4:40;
        int length=v4?U16(b,2):40+U16(b,4);
        if(header<min || length<header || length>wire-offset)return Result.Invalid;
        if(!v4 && length==40 && b[6]==0)return Result.Jumbo;
        int size=v4?4:16;
        packet=new(new(b.Slice(min-size*2,size)),new(b.Slice(min-size,size)),length);
        return Result.Ok;
    }
}
public sealed class Network(IEnumerable<IPAddress> local,IEnumerable<IPNetwork> prefixes)
{
    readonly HashSet<IPAddress> mine=new(local.Select(Normal));
    readonly IPNetwork[] lan=prefixes.ToArray();
    static IPAddress Normal(IPAddress a)=>a.IsIPv4MappedToIPv6?a.MapToIPv4():a;
    static readonly IPNetwork[] Reserved=("0.0.0.0/8 10.0.0.0/8 100.64.0.0/10 127.0.0.0/8 169.254.0.0/16 172.16.0.0/12 "+
        "192.0.0.0/24 192.0.2.0/24 192.88.99.0/24 192.168.0.0/16 198.18.0.0/15 198.51.100.0/24 203.0.113.0/24 224.0.0.0/3 "+
        "2001::/23 2001:db8::/32 2002::/16 3fff::/20").Split(' ').Select(s=>IPNetwork.Parse(s)).ToArray();
    static readonly IPNetwork Global=IPNetwork.Parse("2000::/3");
    public (IPAddress Remote,bool Sent)? Route(Packet p){
        var a=Normal(p.Source);var b=Normal(p.Target);
        bool sent=mine.Contains(a);
        if(sent==mine.Contains(b))return null;
        var remote=sent?b:a;
        if(remote.AddressFamily==System.Net.Sockets.AddressFamily.InterNetworkV6 && !Global.Contains(remote))return null;
        foreach(var n in Reserved)if(n.Contains(remote))return null;
        foreach(var n in lan)if(n.Contains(remote))return null;
        return (remote,sent);
    }
}
public sealed class GeoCache(int capacity=32768)
{
    readonly Dictionary<IPAddress,Kind> cache=new();
    Func<IPAddress,string?> lookup=_=>null;
    public void Replace(Func<IPAddress,string?> next){lock(cache){lookup=next;cache.Clear();}}
    public Kind Get(IPAddress ip){
        lock(cache){
            if(cache.TryGetValue(ip,out var k))return k;
            if(cache.Count>=capacity)cache.Clear();
            return cache[ip]=lookup(ip) switch {"RU"=>Kind.Russia,{Length:2}=>Kind.Foreign,_=>Kind.Unknown};
        }
    }
}
public sealed class Pipeline(GeoCache geo, Action<Bucket,int> add,int capacity=65536,TimeProvider? clock=null)
{
    readonly Channel<(Packet Packet,Network Network,DateOnly Day)> queue=Channel.CreateBounded<(Packet,Network,DateOnly)>(new BoundedChannelOptions(capacity){SingleReader=true});
    public long Lost,Invalid,Short,Jumbo,Unsupported;
    public void Accept(ReadOnlySpan<byte> data,long wire,int link,Network net,DateTime? time=null){
        switch(Parser.Read(data,wire,link,out var p)){
            case Result.Ok:
                if(!queue.Writer.TryWrite((p,net,DateOnly.FromDateTime(time??(clock??TimeProvider.System).GetLocalNow().DateTime))))Interlocked.Increment(ref Lost);
                break;
            case Result.Short:Interlocked.Increment(ref Short);break;
            case Result.Invalid:Interlocked.Increment(ref Invalid);break;
            case Result.Jumbo:Interlocked.Increment(ref Jumbo);break;
            case Result.Unsupported:Interlocked.Increment(ref Unsupported);break;
        }
    }
    public void Complete()=>queue.Writer.TryComplete();
    public async Task Run(){
        await foreach(var item in queue.Reader.ReadAllAsync().ConfigureAwait(false))
            if(item.Network.Route(item.Packet) is {} r)
                add(new(item.Day,geo.Get(r.Remote),r.Sent),item.Packet.Bytes);
    }
}
public readonly record struct Quota(long Used,long Limit){
    public decimal Percent=>Limit>0?100m*Used/Limit:0;
    public string Color=>Percent switch {>=95=>"#DC3545",>=85=>"#EB701B",>=70=>"#D6A000",_=>"#008B83"};
    public static DateOnly Month(DateOnly day)=>day.AddDays(1-day.Day);
    public static DateOnly Monday(DateOnly day)=>day.AddDays(-(((int)day.DayOfWeek+6)%7));
}
