using System.Security.AccessControl;
using System.Security.Principal;
using Meter;

namespace Tests;

public class StartupSafetyTests
{
    [Theory]
    [InlineData("S-1-5-11", FileSystemRights.Modify, true)]
    [InlineData("S-1-1-0", FileSystemRights.Write, true)]
    [InlineData("S-1-5-32-545", FileSystemRights.ChangePermissions, true)]
    [InlineData("S-1-5-32-545", FileSystemRights.ReadAndExecute, false)]
    [InlineData("S-1-5-18", FileSystemRights.FullControl, false)]
    [InlineData("S-1-5-32-544", FileSystemRights.FullControl, false)]
    public void CheckRules(string sid, FileSystemRights rights, bool expected)
    {
        var rule = new FileSystemAccessRule(new SecurityIdentifier(sid), rights, AccessControlType.Allow);
        Assert.Equal(expected, StartupSafety.AllowsSharedWrite(rule));
    }

    [Fact]
    public void MissingDirectoryCannotEnableStartup() =>
        Assert.False(StartupSafety.CanEnable(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString())));
}
