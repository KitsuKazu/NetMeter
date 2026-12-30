using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using System.Security.Cryptography;
using MaxMind.Db;
using System.Runtime.InteropServices;
namespace Meter;
public sealed class Geo(GeoCache cache,string file):IDisposable
{
    Reader? reader;
    string database = "";
    bool bundledCopy, failedImport;
    public string Status => reader == null ? Ui.T("Нет базы MMDB · страна не определена","No MMDB · country unknown")
        : database + (!bundledCopy ? "" : failedImport
            ? Ui.T(" · используется комплектная база из-за ошибки импорта"," · using bundled copy after import error")
            : Ui.T(" · из комплекта"," · bundled"));
    public volatile bool Fault;
    public bool Ready=>reader!=null && !Fault;
    static string? Iso(Dictionary<string,object>? row)=>row?.GetValueOrDefault("country") is IDictionary<string,object> country && country.TryGetValue("iso_code",out var code)?code as string:null;
    public const string BundledName = "dbip-country-lite-2026-12.mmdb";

    public void LoadStartup(string applicationDirectory)
    {
        failedImport = false;
        if (File.Exists(file))
        {
            try { Load(file, false); return; }
            catch { failedImport = true; }
        }

        string bundled = Path.Combine(applicationDirectory, BundledName);
        if (File.Exists(bundled))
        {
            try
            {
                Load(bundled, false);
                bundledCopy = true;
                return;
            }
            catch { Fault = true; }
        }
        Fault |= failedImport;
    }

    public void Load(string source,bool install){
        using var stream=File.OpenRead(source);
        if(stream.Length>256_000_000)throw new InvalidDataException();
        var next=new Reader(stream);
        try{
            if(!(next.Metadata.DatabaseType.Contains("Country")||next.Metadata.DatabaseType.Contains("City"))||
                !next.FindAll<Dictionary<string,object>>().Take(10000).Any(n=>Iso(n.Data)?.Length==2))throw new InvalidDataException();
            if(install){
                string temp=file+".tmp";
                try{
                    stream.Position=0;
                    using(var f=File.Create(temp)){stream.CopyTo(f);f.Flush(true);}
                    File.Move(temp,file,true);
                }finally{File.Delete(temp);}
            }
            cache.Replace(ip=>{
                try{return Iso(next.Find<Dictionary<string,object>>(ip));}
                catch{Fault=true;return null;}
            });
            reader?.Dispose();reader=next;
            Fault=false;bundledCopy=false;database=$"{next.Metadata.DatabaseType} · {next.Metadata.BuildDate:dd.MM.yyyy}";
        }catch{next.Dispose();throw;}
    }
    public void Dispose(){cache.Replace(_=>null);reader?.Dispose();}
    public async Task Download(string id,string secret){
        if(!id.All(char.IsAsciiDigit)||id.Length==0||string.IsNullOrWhiteSpace(secret))throw new ArgumentException();
        using var http=new HttpClient{MaxResponseContentBufferSize=32_000_000,Timeout=TimeSpan.FromSeconds(60)};
        const string url="https://download.maxmind.com/geoip/databases/GeoLite2-Country/download?suffix=tar.gz";
        // HttpClient clears Authorization on redirects to the download CDN.
        http.DefaultRequestHeaders.Authorization=new("Basic",Convert.ToBase64String(Encoding.UTF8.GetBytes(id+":"+secret)));
        var hash=(await http.GetStringAsync(url+".sha256")).Split(' ',StringSplitOptions.RemoveEmptyEntries)[0].Trim();
        var data=await http.GetByteArrayAsync(url);
        if(!Convert.ToHexString(SHA256.HashData(data)).Equals(hash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
        using var gz=new GZipStream(new MemoryStream(data),CompressionMode.Decompress);
        using var tar=new TarReader(gz);
        while(tar.GetNextEntry() is {} e){
            if(e.Length>64_000_000)throw new InvalidDataException();
            if(e.EntryType!=TarEntryType.RegularFile || Path.GetFileName(e.Name)!="GeoLite2-Country.mmdb" || e.DataStream==null)continue;
            string temp=file+".download";
            try{
                using(var f=File.Create(temp))await e.DataStream.CopyToAsync(f);
                Load(temp,true);return;
            }finally{File.Delete(temp);}
        }
        throw new InvalidDataException();
    }
}
public static class Vault
{
    const string Key="NetMeter/GeoLite2";
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Credential{
        public int Flags,Type;public string Target,Comment;public long LastWritten;public int Size;public IntPtr Blob;
        public int Persist,Count;public IntPtr Attributes;public string Alias,User;
    }
    [DllImport("advapi32",CharSet=CharSet.Unicode)]static extern bool CredWriteW(ref Credential c,int flags);
    [DllImport("advapi32",CharSet=CharSet.Unicode)]static extern bool CredReadW(string key,int type,int flags,out IntPtr ptr);
    [DllImport("advapi32")]static extern void CredFree(IntPtr p);
    [DllImport("advapi32",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool CredDeleteW(string key,int type,int flags);
    public static void Forget(){if(!CredDeleteW(Key,1,0)&&Marshal.GetLastWin32Error()!=1168)throw new IOException();}
    public static (string Id,string Secret) Read(){
        if(!CredReadW(Key,1,0,out var ptr))return ("","");
        try{var c=Marshal.PtrToStructure<Credential>(ptr);return(c.User,Marshal.PtrToStringUni(c.Blob,c.Size/2)!);}
        finally{CredFree(ptr);}
    }
    public static void Save(string id,string secret){
        var c=new Credential{Type=1,Target=Key,User=id,Persist=2,Size=secret.Length*2,Blob=Marshal.StringToCoTaskMemUni(secret)};
        try{if(!CredWriteW(ref c,0))throw new IOException();}
        finally{Marshal.ZeroFreeCoTaskMemUnicode(c.Blob);}
    }
}
