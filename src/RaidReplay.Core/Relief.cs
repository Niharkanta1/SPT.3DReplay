using System.IO.Compression;
using System.Text.Json.Nodes;

namespace RaidReplay.Core;

/// <summary>
/// The heights of a map in a tenth of the space, without losing any. Each height is written as the difference to its left neighbour, and on
/// a floor all places that are the same as outside are 0. The low bytes of all places come first, then the high ones. scene.js reads it.
/// </summary>
public static class Relief
{
    private const string Raw = ".heights.gz";
    private const string Small = ".relief.gz";
    private const string Outside = "outside";

    /// <param name="outside">The heights from outside, when this is a floor.</param>
    public static byte[] Pack(ushort[] heights, int wide, ushort[]? outside)
    {
        var packed = new byte[heights.Length * 2];
        for (int i = 0; i < heights.Length; i++)
        {
            int written = 0;
            if (outside is null || heights[i] != outside[i])
            {
                int step = heights[i] - (i % wide == 0 ? 0 : heights[i - 1]);
                written = (step < 0 ? (-step * 2) - 1 : step * 2) + (outside is null ? 0 : 1);
            }

            if (written > ushort.MaxValue)
            {
                throw new InvalidDataException("The heights of this map differ too much.");
            }

            packed[i] = (byte)written;
            packed[heights.Length + i] = (byte)(written >> 8);
        }

        return packed;
    }

    public static ushort[] Unpack(byte[] packed, int wide, ushort[]? outside)
    {
        var heights = new ushort[packed.Length / 2];
        for (int i = 0; i < heights.Length; i++)
        {
            int written = packed[i] | (packed[heights.Length + i] << 8);
            if (outside is not null && written-- == 0)
            {
                heights[i] = outside[i];
                continue;
            }

            int step = (written & 1) == 1 ? -(written + 1) / 2 : written / 2;
            heights[i] = (ushort)((i % wide == 0 ? 0 : heights[i - 1]) + step);
        }

        return heights;
    }

    /// <summary>Packs all heights of one map and checks them before the large files go.</summary>
    public static void PackMap(string folder)
    {
        string about = Path.Combine(folder, "model.json");
        JsonNode model = JsonNode.Parse(File.ReadAllText(about))!;
        string[] files = Directory.GetFiles(folder, "*" + Raw);
        if (files.Length == 0)
        {
            return;
        }

        int wide = (int)model["wide"]!;
        ushort[] outside = Read(Path.Combine(folder, Outside + Raw));
        foreach (string file in files)
        {
            ushort[]? other = Path.GetFileName(file) == Outside + Raw ? null : outside;
            ushort[] heights = Read(file);
            string target = file[..^Raw.Length] + Small;
            using (var gzip = new GZipStream(File.Create(target), CompressionLevel.SmallestSize))
            {
                gzip.Write(Pack(heights, wide, other));
            }

            if (!Unpack(Bytes(target), wide, other).AsSpan().SequenceEqual(heights))
            {
                throw new InvalidDataException($"{target} is not the same as before.");
            }
        }

        model["relief"] = true;
        File.WriteAllText(about, model.ToJsonString());
        Array.ForEach(files, File.Delete);
    }

    private static ushort[] Read(string file)
    {
        byte[] bytes = Bytes(file);
        var heights = new ushort[bytes.Length / 2];
        Buffer.BlockCopy(bytes, 0, heights, 0, bytes.Length);
        return heights;
    }

    private static byte[] Bytes(string file)
    {
        using var gzip = new GZipStream(File.OpenRead(file), CompressionMode.Decompress);
        using var all = new MemoryStream();
        gzip.CopyTo(all);
        return all.ToArray();
    }
}
