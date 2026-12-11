using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Sxs.Core.Vision;

/// <summary>그림을 PNG 로 적는다 (이름 그림을 파일로 남길 때). 줄 필터 없이 그대로 눌러 담는 가장 단순한 꼴.</summary>
public static class PngWriter
{
    /// <param name="alpha">투명도 칸을 넣을지 (에뮬레이터가 찍은 화면은 투명도 칸이 있다 — 그 꼴을 흉내 낼 때).</param>
    /// <param name="level">눌러 담는 정도 (큰 화면을 많이 남길 때는 SmallestSize).</param>
    public static byte[] ToPng(this Picture picture, bool alpha = false, CompressionLevel level = CompressionLevel.Fastest)
    {
        int bpp = alpha ? 4 : 3;
        var raw = new byte[picture.Height * (1 + picture.Width * bpp)];
        int o = 0;
        for (int y = 0; y < picture.Height; y++)
        {
            raw[o++] = 0;       // 줄 필터 없음
            for (int x = 0; x < picture.Width; x++)
            {
                int i = (y * picture.Width + x) * 3;
                raw[o++] = picture.Rgb[i];
                raw[o++] = picture.Rgb[i + 1];
                raw[o++] = picture.Rgb[i + 2];
                if (alpha) raw[o++] = 255;
            }
        }
        using var packed = new MemoryStream();
        using (var z = new ZLibStream(packed, level, leaveOpen: true)) z.Write(raw);

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, picture.Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), picture.Height);
        header[8] = 8;                          // 한 칸 8비트
        header[9] = (byte)(alpha ? 6 : 2);      // 색 꼴: 2 = RGB · 6 = RGBA
        Chunk(png, "IHDR", header);
        Chunk(png, "IDAT", packed.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void Chunk(Stream png, string type, byte[] body)
    {
        var head = new byte[8];
        BinaryPrimitives.WriteInt32BigEndian(head, body.Length);
        Encoding.ASCII.GetBytes(type, head.AsSpan(4));
        png.Write(head);
        png.Write(body);
        uint crc = Crc(head.AsSpan(4), 0xFFFFFFFF);
        crc = Crc(body, crc) ^ 0xFFFFFFFF;
        var tail = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(tail, crc);
        png.Write(tail);
    }

    private static uint Crc(ReadOnlySpan<byte> data, uint crc)
    {
        foreach (byte value in data)
        {
            crc ^= value;
            for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
        }
        return crc;
    }
}
