#nullable enable
namespace AgentKeys.Core;

using System.Security.Cryptography;
using System.Text;

/// <summary>The avatar that an agent has in OpenBot, as PNG pictures in the sizes that the keys use. A new version is a new object.</summary>
public sealed class Portrait(string version, IReadOnlyDictionary<int, byte[]> pictures)
{
    /// <summary>The sides in pixels, for keys of 80, 116 and 143 px. The pictures in assets/avatars have the same.</summary>
    public static readonly IReadOnlyList<int> Sides = [46, 67, 83];

    public const int MaxBytes = 512 * 1024;

    /// <summary>OpenBot's own mark of this avatar. It changes with the avatar.</summary>
    public string Version { get; } = version;

    public IReadOnlyDictionary<int, byte[]> Pictures { get; } = pictures;

    /// <summary>A PNG with exactly this side. Anything else is not drawn.</summary>
    public static bool IsPicture(byte[] data, int side) =>
        data.Length is > 33 and <= MaxBytes && data.AsSpan(0, 8).SequenceEqual(Signature)
        && System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16)) == side && System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(20)) == side;

    private static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Saved, so that a key keeps the avatar while OpenBot is off.</summary>
    public void Save(string folder, string agentId)
    {
        Directory.CreateDirectory(folder);
        foreach (var (side, data) in this.Pictures)
        {
            var file = FileOf(folder, agentId, side);
            File.Delete(file + ".new");
            using (var stream = new FileStream(file + ".new", new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite }))
            {
                stream.Write(data);
            }

            File.Move(file + ".new", file, true);
        }
    }

    /// <summary>Null when a picture is missing or damaged: then the plugin asks OpenBot again.</summary>
    public static Portrait? Load(string folder, string agentId, string version)
    {
        var pictures = new Dictionary<int, byte[]>();
        foreach (var side in Sides)
        {
            var file = new FileInfo(FileOf(folder, agentId, side));
            if (!file.Exists || file.Length > MaxBytes || File.ReadAllBytes(file.FullName) is not { } data || !IsPicture(data, side))
            {
                return null;
            }

            pictures[side] = data;
        }

        return new Portrait(version, pictures);
    }

    public static void Delete(string folder, string agentId)
    {
        foreach (var side in Sides)
        {
            File.Delete(FileOf(folder, agentId, side));
        }
    }

    // An id can have letters that a file name cannot.
    private static string FileOf(string folder, string agentId, int side) =>
        Path.Combine(folder, $"{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(agentId)))[..24]}-{side}.png");
}
