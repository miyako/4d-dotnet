using System.Security.Cryptography;
using System.Text;

namespace FourD.Offline;

/// <summary>
/// Partition identity for offline data. Partitions are physically isolated database files keyed
/// by profile, application, user and installation identity.
/// </summary>
public sealed record FourDPartition(
    string ProfileName,
    string ApplicationName,
    string UserIdentity,
    string InstallationId)
{
    public string Key
    {
        get
        {
            var material = string.Join("\u001f", ProfileName, ApplicationName, UserIdentity, InstallationId);
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(material));
            return Convert.ToHexString(hash)[..32].ToLowerInvariant();
        }
    }

    public string FileName => $"fourd-{Key}.db";

    public static FourDPartition FromContext(FourDContext context, string installationId,
        string applicationName = "app")
    {
        ArgumentNullException.ThrowIfNull(context);
        return new FourDPartition(
            context.ProfileName,
            context.Application?.Name ?? applicationName,
            context.User?.Identity ?? context.Session?.UserIdentity ?? "anonymous",
            string.IsNullOrWhiteSpace(installationId) ? "unknown-installation" : installationId);
    }

    public string ResolvePath(string rootDirectory)
    {
        Directory.CreateDirectory(rootDirectory);
        return Path.Combine(rootDirectory, FileName);
    }
}
