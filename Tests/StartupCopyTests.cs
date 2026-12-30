using System.Security.Cryptography;
using System.Text.Json;
using Meter;

namespace Tests;

public sealed class StartupCopyTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("NetMeter-").FullName;
    readonly RSA key = RSA.Create(2048);
    string Source => Path.Combine(root, "Извлечено с пробелами");
    string Profile => Path.Combine(root, "user");
    string Prepare() => StartupCopy.Prepare(Source, Profile, key.ExportParameters(false).Modulus!);

    public StartupCopyTests()
    {
        Directory.CreateDirectory(Source);
        Directory.CreateDirectory(Profile);
        Package("v1");
    }

    void Package(string version, string? extra = null)
    {
        var entries = new Dictionary<string, string>();
        foreach (var name in new[] {"NetMeter.exe", "NetMeter.dll", "ru/example.resources.dll", "test.mmdb"})
        {
            string path = Path.Combine(Source, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, version);
            entries[name] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
        }
        if (extra != null) entries[extra] = entries["NetMeter.exe"];
        byte[] manifest = JsonSerializer.SerializeToUtf8Bytes(entries);
        File.WriteAllBytes(Path.Combine(Source,"startup-files.json"),manifest);
        File.WriteAllBytes(Path.Combine(Source,"startup-files.sig"),
            key.SignData(manifest, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    [Fact]
    public void ReuseIndependentOfSourceAndIgnoreUnrelatedFiles()
    {
        File.WriteAllText(Path.Combine(Source,"other.dll"),"unrelated");
        var first = Prepare();
        Assert.Equal(first,Prepare());
        var dir = Path.GetDirectoryName(first)!;
        Assert.True(StartupSafety.CanEnable(dir));
        Assert.False(File.Exists(Path.Combine(dir,"other.dll")));
        Assert.True(File.Exists(Path.Combine(dir,"ru","example.resources.dll")));
        Assert.True(File.Exists(Path.Combine(dir,"test.mmdb")));
        Directory.Move(Source, Path.Combine(root,"moved"));
        Assert.Equal("v1",File.ReadAllText(first));
    }

    [Fact]
    public void NewBuildGetsItsOwnCopy()
    {
        var first = Prepare();
        Package("v2");
        var next = Prepare();
        Assert.NotEqual(first,next);
        Assert.Equal("v2",File.ReadAllText(next));
        Assert.Equal("v1",File.ReadAllText(first));
    }

    [Fact]
    public void RejectModifiedManifest()
    {
        File.AppendAllText(Path.Combine(Source,"startup-files.json")," ");
        Assert.Throws<InvalidDataException>(()=>Prepare());
    }

    [Fact]
    public void RejectUnexpectedPath()
    {
        Package("v2","../elsewhere.dll");
        Assert.Throws<InvalidDataException>(()=>Prepare());
    }

    [Fact]
    public void FailedUpdatePreservesPreviousCopy()
    {
        var first = Prepare();
        Package("v2");
        File.AppendAllText(Path.Combine(Source,"NetMeter.dll"),"changed");
        Assert.Throws<InvalidDataException>(()=>Prepare());
        Assert.Equal("v1",File.ReadAllText(first));
        Assert.Single(Directory.GetDirectories(Path.GetDirectoryName(Path.GetDirectoryName(first)!)!));
    }

    [Fact]
    public void RecheckExistingCopy()
    {
        File.AppendAllText(Prepare(),"changed");
        Assert.Throws<InvalidDataException>(()=>Prepare());
    }

    public void Dispose()
    {
        key.Dispose();
        Directory.Delete(root,true);
    }
}
