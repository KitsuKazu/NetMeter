using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

using System.Text.Json;

namespace Meter;

public static class StartupCopy
{
    const string Manifest = "startup-files.json";
    const string Signature = "startup-files.sig";

    public static string Prepare(string source, string localAppData, byte[] modulus)
    {
        // The build key is embedded in the running app. Never use a key from the source folder.
        using var key = RSA.Create();
        key.ImportParameters(new RSAParameters { Modulus = modulus, Exponent = [1, 0, 1] });
        var manifest = ReadSmall(Path.Combine(source, Manifest), 1_000_000);
        var signature = ReadSmall(Path.Combine(source, Signature), 1024);
        if (!key.VerifyData(manifest, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
            throw new InvalidDataException("Invalid package signature.");

        var files = JsonSerializer.Deserialize<Dictionary<string, string>>(manifest)
                    ?? throw new InvalidDataException();
        if (!files.ContainsKey("NetMeter.exe") || !files.ContainsKey("NetMeter.dll"))
            throw new InvalidDataException();
        foreach (var name in files.Keys)
            if (name.Split('/', '\\').Any(part => part is "" or "." or ".." ||
                part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
                throw new InvalidDataException();

        var root = Path.Combine(localAppData, "NetMeter", "Startup");
        string build = "startup-" + Convert.ToHexString(SHA256.HashData(manifest))[..20];
        var target = Path.Combine(root, build);
        string exe = Path.Combine(target, "NetMeter.exe");
        if (exe.Length > 257) throw new PathTooLongException();

        CheckFolder(localAppData, false);
        foreach (string dir in new[] {Path.GetDirectoryName(root)!, root})
        {
            Directory.CreateDirectory(dir);
            CheckFolder(dir, false);
        }

        if (Directory.Exists(target))
        {
            CheckFolder(target);
            VerifyTree(target, files, manifest, signature);
            return exe;
        }

        string stage = Path.Combine(root, ".install-" + Guid.NewGuid().ToString("N"));
        var acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(true, false);
        using var identity = WindowsIdentity.GetCurrent();
        foreach (var sid in new[] {identity.User!, new SecurityIdentifier("S-1-5-18"), new SecurityIdentifier("S-1-5-32-544")})
            acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(stage).Create(acl);
        try
        {
            CheckFolder(stage);
            foreach (var (name, hash) in files)
            {
                string dest = Path.Combine(stage, name);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                using var input = File.OpenRead(Path.Combine(source, name));
                using var output = new FileStream(dest, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
                if (input.Length > 256_000_000) throw new InvalidDataException();
                input.CopyTo(output);
                output.Position = 0;
                CheckHash(output, hash);
            }
            File.WriteAllBytes(Path.Combine(stage, Manifest), manifest);
            File.WriteAllBytes(Path.Combine(stage, Signature), signature);
            Directory.Move(stage, target);
            return exe;
        }
        finally
        {
            if (Directory.Exists(stage)) Directory.Delete(stage, true);
        }
    }

    static void CheckFolder(string path, bool checkFiles = true)
    {
        if (!StartupSafety.CanEnable(path, checkFiles)) throw new UnauthorizedAccessException();
    }

    static byte[] ReadSmall(string file, int maximum)
    {
        using var input = File.OpenRead(file);
        if (input.Length > maximum) throw new InvalidDataException();
        byte[] bytes = new byte[input.Length];
        input.ReadExactly(bytes);
        return bytes;
    }

    static void CheckHash(Stream input, string expected)
    {
        if (!Convert.ToHexString(SHA256.HashData(input)).Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Package file changed.");
    }

    static void VerifyTree(string target, Dictionary<string,string> files, byte[] manifest, byte[] signature)
    {
        var expected = files.ToDictionary(p => p.Key.Replace('/', '\\'), p => p.Value, StringComparer.OrdinalIgnoreCase);
        expected.Add(Manifest, Convert.ToHexString(SHA256.HashData(manifest)));
        expected.Add(Signature, Convert.ToHexString(SHA256.HashData(signature)));
        var pending = new Stack<string>();
        pending.Push(target);
        while (pending.TryPop(out var dir))
        {
            foreach (var entry in new DirectoryInfo(dir).EnumerateFileSystemInfos())
            {
                if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
                if (entry is DirectoryInfo sub)
                {
                    CheckFolder(sub.FullName);
                    pending.Push(sub.FullName);
                    continue;
                }
                if (!expected.Remove(Path.GetRelativePath(target, entry.FullName), out var hash))
                    throw new InvalidDataException();
                using var stream = File.OpenRead(entry.FullName);
                CheckHash(stream, hash);
            }
        }
        if (expected.Count != 0) throw new InvalidDataException();
    }
}
