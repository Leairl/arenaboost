using System.Buffers.Binary;
using System.Text;
using ArenaBoost.Server.Services;

namespace ArenaBoost.Server.Tests;

// uploaded pictures are checked by their bytes and lose what they carry besides the picture
public class ImageFilesTests
{
    public static byte[] Png(params (string Type, string Data)[] extra)
    {
        var o = new MemoryStream();
        o.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        void Chunk(string type, byte[] data)
        {
            var len = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(len, (uint)data.Length);
            o.Write(len); o.Write(Encoding.ASCII.GetBytes(type)); o.Write(data); o.Write(new byte[4]);
        }
        Chunk("IHDR", new byte[13]);
        foreach (var (type, data) in extra) Chunk(type, Encoding.ASCII.GetBytes(data));
        Chunk("IDAT", [1, 2, 3, 4]);
        Chunk("IEND", []);
        return o.ToArray();
    }

    private static byte[] Segment(byte marker, byte[] body)
    {
        var s = new byte[4 + body.Length];
        s[0] = 0xFF; s[1] = marker;
        BinaryPrimitives.WriteUInt16BigEndian(s.AsSpan(2), (ushort)(body.Length + 2));
        body.CopyTo(s, 4);
        return s;
    }

    // a phone-style JPEG: JFIF, EXIF with a rotation and a GPS block, a comment, then the picture
    private static byte[] Jpeg(bool exif = true)
    {
        var o = new MemoryStream();
        o.Write([0xFF, 0xD8]);
        o.Write(Segment(0xE0, [.. "JFIF\0"u8, 1, 1, 0, 0, 1, 0, 1, 0, 0]));
        if (exif)
        {
            byte[] tiff =
            [
                .. "II*\0"u8, 8, 0, 0, 0, // little-endian, IFD0 at 8
                2, 0,
                0x12, 0x01, 3, 0, 1, 0, 0, 0, 6, 0, 0, 0, // orientation 6
                0x25, 0x88, 4, 0, 1, 0, 0, 0, 38, 0, 0, 0, // GPS IFD pointer
                0, 0, 0, 0,
                .. "GPSLAT 51.5072N"u8,
            ];
            o.Write(Segment(0xE1, [.. "Exif\0\0"u8, .. tiff]));
        }
        o.Write(Segment(0xFE, "secret comment"u8.ToArray()));
        o.Write(Segment(0xDB, new byte[65]));
        o.Write(Segment(0xDA, [1, 1, 0, 0x3F, 0]));
        o.Write([0x12, 0x34, 0x56, 0xFF, 0xD9]);
        return o.ToArray();
    }

    private static byte[] Webp()
    {
        var o = new MemoryStream();
        void Chunk(string type, byte[] data)
        {
            o.Write(Encoding.ASCII.GetBytes(type));
            var len = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(len, (uint)data.Length);
            o.Write(len); o.Write(data);
            if (data.Length % 2 == 1) o.WriteByte(0);
        }
        o.Write("RIFF\0\0\0\0WEBP"u8);
        Chunk("VP8X", [0x0C, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
        Chunk("VP8 ", [1, 2, 3]);
        Chunk("EXIF", "GPSLAT 51.5072N"u8.ToArray());
        Chunk("XMP ", "<x:creator>me</x:creator>"u8.ToArray());
        var bytes = o.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)(bytes.Length - 8));
        return bytes;
    }

    private static bool Has(byte[] data, string text) => data.AsSpan().IndexOf(Encoding.ASCII.GetBytes(text)) >= 0;

    [Fact]
    public void Png_loses_its_text_and_exif()
    {
        var (type, data) = ImageFiles.Clean(Png(("tEXt", "Author\0me"), ("eXIf", "GPSLAT"), ("pHYs", "123456789")))!.Value;
        Assert.Equal("image/png", type);
        Assert.False(Has(data, "Author"));
        Assert.False(Has(data, "GPSLAT"));
        Assert.True(Has(data, "pHYs"));
        Assert.True(Has(data, "IEND"));
    }

    [Fact]
    public void Jpeg_loses_gps_and_comments_but_keeps_its_rotation()
    {
        var (type, data) = ImageFiles.Clean(Jpeg())!.Value;
        Assert.Equal("image/jpeg", type);
        Assert.False(Has(data, "GPSLAT"));
        Assert.False(Has(data, "secret"));
        Assert.True(data.AsSpan().IndexOf(new byte[] { 0x01, 0x12, 0x00, 0x03, 0, 0, 0, 1, 0, 6 }) >= 0);
        Assert.True(data.AsSpan().EndsWith(new byte[] { 0x12, 0x34, 0x56, 0xFF, 0xD9 }));

        var plain = ImageFiles.Clean(Jpeg(exif: false))!.Value.Data;
        Assert.False(Has(plain, "Exif"));
    }

    [Fact]
    public void Webp_loses_exif_and_xmp()
    {
        var (type, data) = ImageFiles.Clean(Webp())!.Value;
        Assert.Equal("image/webp", type);
        Assert.False(Has(data, "GPSLAT"));
        Assert.False(Has(data, "creator"));
        Assert.Equal(data.Length - 8, (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4)));
        Assert.Equal(0, data[20] & 0x0C);
    }

    [Theory]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>")]
    [InlineData("<html><body>hi</body></html>")]
    [InlineData("GIF89a")]
    [InlineData("")]
    public void Other_files_are_refused(string content)
    {
        Assert.Null(ImageFiles.Clean(Encoding.UTF8.GetBytes(content)));
    }

    [Fact]
    public void Cut_short_files_are_refused()
    {
        var png = Png();
        Assert.Null(ImageFiles.Clean(png[..^8]));
        var jpeg = Jpeg();
        Assert.Null(ImageFiles.Clean(jpeg[..40]));
    }
}
