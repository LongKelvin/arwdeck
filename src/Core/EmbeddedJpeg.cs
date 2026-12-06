using System.IO;
namespace A6400MediaManager.Core;

/// <summary>
/// Reads JPEG images embedded in camera files without decoding the full image:
///  - ARW (TIFF): small thumbnail + ~1616px preview
///  - JPG: 160x120 EXIF thumbnail (only the first ~64 KB of the file is read)
/// Over the a6400's USB 2.0 link this is what keeps the gallery fast.
/// </summary>
public static class EmbeddedJpeg
{
    /// <summary>Small image for the grid.</summary>
    public static byte[]? Thumbnail(string path, out int orientation) => Extract(path, false, out orientation);

    /// <summary>Largest embedded preview (used to show RAW files).</summary>
    public static byte[]? LargestPreview(string path, out int orientation) => Extract(path, true, out orientation);

    static byte[]? Extract(string path, bool wantLargest, out int orientation)
    {
        orientation = 1;
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 16384);
            using var br = new BinaryReader(fs);
            long tiffBase;
            if (br.ReadUInt16() == 0xD8FF) // JPEG SOI (FF D8 read little-endian)
            {
                tiffBase = FindExifTiff(fs, br);
                if (tiffBase < 0) return null;
            }
            else tiffBase = 0;

            var candidates = FindJpegs(fs, br, tiffBase, ref orientation);
            var pick = wantLargest
                ? candidates.OrderByDescending(c => c.len).FirstOrDefault()
                : candidates.Where(c => c.len > 1000).OrderBy(c => c.len).FirstOrDefault();
            if (pick.len == 0) return null;

            fs.Position = pick.off;
            var data = br.ReadBytes((int)pick.len);
            return data.Length > 2 && data[0] == 0xFF && data[1] == 0xD8 ? data : null;
        }
        catch { return null; }
    }

    static long FindExifTiff(FileStream fs, BinaryReader br)
    {
        fs.Position = 2;
        for (int guard = 0; guard < 20 && fs.Position < fs.Length - 4; guard++)
        {
            if (br.ReadByte() != 0xFF) return -1;
            byte marker = br.ReadByte();
            int len = (br.ReadByte() << 8) | br.ReadByte();
            long segStart = fs.Position;
            if (marker == 0xE1 && len > 8)
            {
                var hdr = br.ReadBytes(6);
                if (hdr[0] == 'E' && hdr[1] == 'x' && hdr[2] == 'i' && hdr[3] == 'f') return segStart + 6;
            }
            if (marker == 0xDA) return -1; // image data started, no EXIF
            fs.Position = segStart + len - 2;
        }
        return -1;
    }

    static List<(long off, long len)> FindJpegs(FileStream fs, BinaryReader br, long b, ref int orientation)
    {
        var found = new List<(long, long)>();
        fs.Position = b;
        var order = br.ReadUInt16();
        bool le = order == 0x4949;
        if (!le && order != 0x4D4D) return found;
        if (Rd16(br, le) != 42) return found;

        var visited = new HashSet<long>();
        var queue = new Queue<long>();
        queue.Enqueue(Rd32(br, le));

        while (queue.Count > 0 && visited.Count < 32)
        {
            long rel = queue.Dequeue();
            long ifd = b + rel;
            if (rel <= 0 || ifd >= fs.Length || !visited.Add(ifd)) continue;
            fs.Position = ifd;
            int count = Rd16(br, le);
            if (count > 1000) continue;
            long jOff = 0, jLen = 0;
            for (int i = 0; i < count; i++)
            {
                fs.Position = ifd + 2 + i * 12;
                ushort tag = Rd16(br, le), type = Rd16(br, le);
                uint n = Rd32(br, le);
                uint val = type == 3 && n == 1 ? Rd16(br, le) : Rd32(br, le);
                switch (tag)
                {
                    case 0x0112: if (visited.Count == 1 && val is >= 1 and <= 8) orientation = (int)val; break; // Orientation (IFD0)
                    case 0x0201: jOff = val; break;  // JPEGInterchangeFormat
                    case 0x0202: jLen = val; break;  // JPEGInterchangeFormatLength
                    case 0x014A:                     // SubIFDs
                        if (n == 1) queue.Enqueue(val);
                        else
                        {
                            fs.Position = b + val;
                            for (int k = 0; k < Math.Min(n, 8u); k++) queue.Enqueue(Rd32(br, le));
                        }
                        break;
                }
            }
            if (jLen > 0 && jOff > 0 && b + jOff + jLen <= fs.Length) found.Add((b + jOff, jLen));
            fs.Position = ifd + 2 + count * 12;
            queue.Enqueue(Rd32(br, le)); // next IFD in chain
        }
        return found;
    }

    static ushort Rd16(BinaryReader br, bool le)
    {
        var v = br.ReadUInt16();
        return le ? v : (ushort)((v >> 8) | (v << 8));
    }

    static uint Rd32(BinaryReader br, bool le)
    {
        var v = br.ReadUInt32();
        return le ? v : System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(v);
    }
}


