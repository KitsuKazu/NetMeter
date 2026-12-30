using System.Security.AccessControl;
using System.Security.Principal;

namespace Meter;

public static class StartupSafety
{
    const FileSystemRights WriteAccess = FileSystemRights.WriteData |
        FileSystemRights.AppendData | FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles |
        FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;

    public static bool AllowsSharedWrite(FileSystemAccessRule rule)
    {
        if (rule.AccessControlType != AccessControlType.Allow ||
            (rule.PropagationFlags & PropagationFlags.InheritOnly) != 0 ||
            (rule.FileSystemRights & WriteAccess) == 0) return false;
        var sid = (SecurityIdentifier)rule.IdentityReference.Translate(typeof(SecurityIdentifier));
        return sid.IsWellKnown(WellKnownSidType.WorldSid) ||
               sid.IsWellKnown(WellKnownSidType.AuthenticatedUserSid) ||
               sid.IsWellKnown(WellKnownSidType.BuiltinUsersSid) ||
               sid.IsWellKnown(WellKnownSidType.BuiltinGuestsSid) ||
               sid.IsWellKnown(WellKnownSidType.InteractiveSid);
    }

    static bool Check(FileSystemInfo item)
    {
        if ((item.Attributes & FileAttributes.ReparsePoint) != 0) return false;
        FileSystemSecurity acl = item is DirectoryInfo dir ? dir.GetAccessControl() : ((FileInfo)item).GetAccessControl();
        var raw = new RawSecurityDescriptor(acl.GetSecurityDescriptorBinaryForm(), 0);
        return raw.DiscretionaryAcl != null &&
            !acl.GetAccessRules(true, true, typeof(SecurityIdentifier))
                .Cast<FileSystemAccessRule>().Any(AllowsSharedWrite);
    }

    public static bool CanEnable(string folder, bool checkFiles = true)
    {
        try
        {
            var dir = new DirectoryInfo(folder);
            if (dir.FullName.StartsWith(@"\\", StringComparison.Ordinal) ||
                new DriveInfo(dir.Root.FullName).DriveType != DriveType.Fixed || !Check(dir)) return false;
            return !checkFiles || dir.EnumerateFiles().Where(f => f.Extension.ToLowerInvariant() is ".exe" or ".dll" or ".json")
                .All(Check);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or
            System.Security.SecurityException or NotSupportedException or ArgumentException)
        {
            return false;
        }
    }
}
