using System.Buffers.Binary;

namespace ArenaBoost.Server.Services;

// checks that uploaded bytes really are a PNG, JPEG or WebP picture (by their content, never by the name or the
// type the browser sent) and strips what pictures carry besides the picture: EXIF (phone photos keep the GPS
// position there), XMP, comments and text. A JPEG keeps only its rotation, so phone photos aren't shown sideways.
public static class ImageFiles
{
    // the cleaned picture and its content type, or null when the bytes aren't a picture we take
    public static (string ContentType, byte[] Data)? Clean(byte[] data)
    {
        try
        {
            if (IsPng(data)) return Png(data) is { } png ? ("image/png", png) : null;
            if (IsJpeg(data)) return Jpeg(data) is { } jpeg ? ("image/jpeg", jpeg) : null;
            if (IsWebp(data)) return Webp(data) is { } webp ? ("image/webp", webp) : null;
            return null;
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException or ArgumentException)
        {
            return null; // cut short or malformed
        }
    }

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static bool IsPng(byte[] d) => d.AsSpan().StartsWith(PngSignature);
    private static bool IsJpeg(byte[] d) => d.Length > 3 && d[0] == 0xFF && d[1] == 0xD8 && d[2] == 0xFF;
    private static bool IsWebp(byte[] d) => d.Length > 12 && d.AsSpan(0, 4).SequenceEqual("RIFF"u8) && d.AsSpan(8, 4).SequenceEqual("WEBP"u8);

    // PNG: a signature, then chunks (length, type, data, CRC); the text, EXIF and time chunks are dropped
    private static byte[]? Png(byte[] d)
    {
        string[] drop = ["tEXt", "zTXt", "iTXt", "eXIf", "tIME"];
        using var output = new MemoryStream();
        output.Write(PngSignature);
        var pos = PngSignature.Length;
        var first = true;
        while (pos + 12 <= d.Length)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(pos));
            if (length < 0 || pos + 12 + length > d.Length) return null;
            var type = System.Text.Encoding.ASCII.GetString(d, pos + 4, 4);
            if (first && type != "IHDR") return null;
            first = false;
            if (!drop.Contains(type)) output.Write(d, pos, 12 + length);
            pos += 12 + length;
            if (type == "IEND") return output.ToArray();
        }
        return null; // no IEND
    }

    // JPEG: segments up to the start of the scan, then the image data as is. APP0 (JFIF), APP2 (colour profile)
    // and APP14 (Adobe colour) stay; APP1 (EXIF, XMP), the other APPn and comments go.
    private static byte[]? Jpeg(byte[] d)
    {
        using var output = new MemoryStream();
        output.Write([0xFF, 0xD8]);
        var pos = 2;
        var orientation = 0;
        var wroteOrientation = false;
        while (pos + 4 <= d.Length)
        {
            if (d[pos] != 0xFF) return null;
            var marker = d[pos + 1];
            if (marker == 0xFF) { pos++; continue; } // fill byte
            if (marker is 0x01 or >= 0xD0 and <= 0xD7) { output.Write(d, pos, 2); pos += 2; continue; }
            var length = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(pos + 2));
            if (length < 2 || pos + 2 + length > d.Length) return null;
            var body = d.AsSpan(pos + 4, length - 2);

            // the rotation goes right after JFIF, in an EXIF block of its own that holds nothing else
            if (marker != 0xE0 && !wroteOrientation)
            {
                if (orientation == 0) orientation = FindOrientation(d, pos);
                if (orientation is > 1 and <= 8) output.Write(OrientationOnlyExif(orientation));
                wroteOrientation = true;
            }

            if (marker == 0xDA) // start of scan: the rest is the picture
            {
                output.Write(d, pos, d.Length - pos);
                return output.ToArray();
            }
            var keep = marker is 0xE0 or 0xE2 or 0xEE || marker is < 0xE0 and not 0xFE;
            if (marker == 0xE1 && orientation == 0) orientation = ExifOrientation(body);
            if (keep) output.Write(d, pos, 2 + length);
            pos += 2 + length;
        }
        return null; // no image data
    }

    // the orientation from the first EXIF segment at or after pos (the scan has not started yet)
    private static int FindOrientation(byte[] d, int pos)
    {
        while (pos + 4 <= d.Length && d[pos] == 0xFF)
        {
            var marker = d[pos + 1];
            if (marker == 0xDA) return 0;
            if (marker == 0xFF || marker is 0x01 or >= 0xD0 and <= 0xD7) { pos += marker == 0xFF ? 1 : 2; continue; }
            var length = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(pos + 2));
            if (length < 2 || pos + 2 + length > d.Length) return 0;
            if (marker == 0xE1 && ExifOrientation(d.AsSpan(pos + 4, length - 2)) is var o and > 0) return o;
            pos += 2 + length;
        }
        return 0;
    }

    // reads tag 0x0112 from IFD0 of an "Exif\0\0" block; 0 when there's none
    private static int ExifOrientation(ReadOnlySpan<byte> app1)
    {
        if (app1.Length < 14 || !app1[..6].SequenceEqual("Exif\0\0"u8)) return 0;
        var tiff = app1[6..];
        var little = tiff[0] == (byte)'I';
        ushort U16(ReadOnlySpan<byte> s) => little ? BinaryPrimitives.ReadUInt16LittleEndian(s) : BinaryPrimitives.ReadUInt16BigEndian(s);
        uint U32(ReadOnlySpan<byte> s) => little ? BinaryPrimitives.ReadUInt32LittleEndian(s) : BinaryPrimitives.ReadUInt32BigEndian(s);
        var ifd = (int)U32(tiff[4..]);
        if (ifd < 8 || ifd + 2 > tiff.Length) return 0;
        var count = U16(tiff[ifd..]);
        for (var i = 0; i < count; i++)
        {
            var entry = ifd + 2 + i * 12;
            if (entry + 12 > tiff.Length) return 0;
            if (U16(tiff[entry..]) == 0x0112) return U16(tiff[(entry + 8)..]);
        }
        return 0;
    }

    // an APP1 segment whose EXIF holds only the orientation tag
    private static byte[] OrientationOnlyExif(int orientation)
    {
        byte[] exif =
        [
            0xFF, 0xE1, 0x00, 0x22, // APP1, length 34
            (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0,
            (byte)'M', (byte)'M', 0x00, 0x2A, 0x00, 0x00, 0x00, 0x08, // big-endian TIFF, IFD0 at 8
            0x00, 0x01, // one entry
            0x01, 0x12, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, (byte)orientation, 0x00, 0x00, // orientation, SHORT, 1
            0x00, 0x00, 0x00, 0x00, // no next IFD
        ];
        return exif;
    }

    // WebP: RIFF chunks; EXIF and XMP go, and the extended header stops saying they're there
    private static byte[]? Webp(byte[] d)
    {
        using var output = new MemoryStream();
        output.Write("RIFF\0\0\0\0WEBP"u8);
        var end = Math.Min(d.Length, 8 + (int)BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(4)));
        var pos = 12;
        var image = false;
        while (pos + 8 <= end)
        {
            var type = System.Text.Encoding.ASCII.GetString(d, pos, 4);
            var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(pos + 4));
            var padded = size + (size & 1);
            if (size < 0 || pos + 8 + size > end) return null;
            if (type is "VP8 " or "VP8L") image = true;
            if (type is not ("EXIF" or "XMP "))
            {
                var start = output.Position;
                output.Write(d, pos, 8 + Math.Min(padded, end - pos - 8));
                if (type == "VP8X" && size >= 1)
                {
                    output.Position = start + 8;
                    output.WriteByte((byte)(d[pos + 8] & ~0x0C)); // the EXIF and XMP flags
                    output.Seek(0, SeekOrigin.End);
                }
            }
            pos += 8 + padded;
        }
        if (!image) return null;
        var bytes = output.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)(bytes.Length - 8));
        return bytes;
    }
}
