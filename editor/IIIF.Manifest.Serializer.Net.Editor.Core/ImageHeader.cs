using IIIF.Manifests.Serializer.Properties;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     Reads the size of an image from the start of its file, without decoding it, which would need a native library.
/// </summary>
internal static class ImageHeader
{
    private const int OrientationTag = 0x0112;

    public static (ImageFormat Format, int Width, int Height) Read(Stream file)
    {
        if (!file.CanSeek)
        {
            using var copy = new MemoryStream();
            file.CopyTo(copy);
            return Read(copy, 0);
        }

        var start = file.Position;
        try
        {
            return Read(file, start);
        }
        finally
        {
            file.Position = start;
        }
    }

    private static (ImageFormat Format, int Width, int Height) Read(Stream file, long start)
    {
        var reader = new Reader(file, start);
        try
        {
            var (format, width, height) = reader.ReadAscii(0, 4) switch
            {
                "\u0089PNG" => (ImageFormat.Png, reader.ReadUInt32(16), reader.ReadUInt32(20)),
                "GIF8" => (ImageFormat.Gif, reader.ReadUInt16(6, true), reader.ReadUInt16(8, true)),
                "RIFF" when reader.ReadAscii(8, 4) == "WEBP" => ReadWebp(reader),
                "II*\0" or "MM\0*" => ReadTiff(reader),
                _ when reader.ReadUInt16(0) == 0xFFD8 => ReadJpeg(reader),
                _ => throw new InvalidDataException("The file isn't a JPEG, PNG, GIF, WebP, or TIFF image.")
            };
            if (width is 0 or > int.MaxValue || height is 0 or > int.MaxValue) throw new InvalidDataException("The image has no valid size.");

            return (format, (int)width, (int)height);
        }
        catch (EndOfStreamException exception)
        {
            throw new InvalidDataException("The image file is incomplete.", exception);
        }
    }

    private static (ImageFormat, uint, uint) ReadWebp(Reader reader)
    {
        switch (reader.ReadAscii(12, 4))
        {
            case "VP8X":
                return (ImageFormat.Webp, (reader.ReadUInt32(24, true) & 0xFFFFFF) + 1, (reader.ReadUInt32(26, true) >> 8) + 1);
            case "VP8L":
                var bits = reader.ReadUInt32(21, true);
                return (ImageFormat.Webp, (bits & 0x3FFF) + 1, ((bits >> 14) & 0x3FFF) + 1);
            case "VP8 ":
                return (ImageFormat.Webp, reader.ReadUInt16(26, true) & 0x3FFFu, reader.ReadUInt16(28, true) & 0x3FFFu);
            default:
                throw new InvalidDataException("The WebP image has an unknown format.");
        }
    }

    private static (ImageFormat, uint, uint) ReadTiff(Reader reader)
    {
        var tags = ReadTags(reader, 0);
        if (!tags.TryGetValue(0x0100, out var width) || !tags.TryGetValue(0x0101, out var height)) throw new InvalidDataException("The TIFF image has no size.");

        return Orient(ImageFormat.Tif, width, height, tags.GetValueOrDefault(OrientationTag));
    }

    private static (ImageFormat, uint, uint) ReadJpeg(Reader reader)
    {
        uint orientation = 0;
        long position = 2;
        while (true)
        {
            // Segments can be preceded by any number of fill bytes.
            if (reader.ReadByte(position) != 0xFF) throw new InvalidDataException("The JPEG image is damaged.");
            var marker = reader.ReadByte(position + 1);
            if (marker == 0xFF)
            {
                position++;
                continue;
            }

            var content = position + 4;
            switch (marker)
            {
                case 0xC4 or 0xC8 or 0xCC: // tables, which have numbers between those of the frames
                    break;
                case >= 0xC0 and <= 0xCF:
                    return Orient(ImageFormat.Jpg, reader.ReadUInt16(content + 3), reader.ReadUInt16(content + 1), orientation);
                case 0xD9 or 0xDA:
                    throw new InvalidDataException("The JPEG image has no size.");
                case 0xE1 when orientation == 0 && reader.ReadAscii(content, 6) == "Exif\0\0":
                    orientation = TryReadOrientation(reader, content + 6);
                    break;
            }

            position += 2 + reader.ReadUInt16(position + 2);
        }
    }

    // A photo with damaged metadata is still shown by viewers.
    private static uint TryReadOrientation(Reader reader, long start)
    {
        try
        {
            return ReadTags(reader, start).GetValueOrDefault(OrientationTag);
        }
        catch (EndOfStreamException)
        {
            return 0;
        }
    }

    /// <summary>Reads the numbers in the first directory of a TIFF structure, which Exif uses too.</summary>
    private static Dictionary<int, uint> ReadTags(Reader reader, long start)
    {
        var littleEndian = reader.ReadAscii(start, 2) == "II";
        var directory = start + reader.ReadUInt32(start + 4, littleEndian);
        var count = reader.ReadUInt16(directory, littleEndian);
        var tags = new Dictionary<int, uint>();
        for (var i = 0; i < count; i++)
        {
            var entry = directory + 2 + i * 12L;
            var type = reader.ReadUInt16(entry + 2, littleEndian);
            if (type is 3 or 4) tags[reader.ReadUInt16(entry, littleEndian)] = type == 3 ? reader.ReadUInt16(entry + 8, littleEndian) : reader.ReadUInt32(entry + 8, littleEndian);
        }

        return tags;
    }

    // Phones store portrait photos lying on their side. Browsers turn them, and the canvas has to fit what they show.
    private static (ImageFormat, uint, uint) Orient(ImageFormat format, uint width, uint height, uint orientation)
    {
        return orientation is >= 5 and <= 8 ? (format, height, width) : (format, width, height);
    }

    /// <summary>Reads numbers at positions relative to the start of the file, big-endian unless stated otherwise.</summary>
    private sealed class Reader(Stream file, long start)
    {
        public byte ReadByte(long position)
        {
            return Read(position, 1)[0];
        }

        public ushort ReadUInt16(long position, bool littleEndian = false)
        {
            var bytes = Read(position, 2);
            return (ushort)(littleEndian ? bytes[0] | (bytes[1] << 8) : (bytes[0] << 8) | bytes[1]);
        }

        public uint ReadUInt32(long position, bool littleEndian = false)
        {
            var first = (uint)ReadUInt16(position, littleEndian);
            var second = (uint)ReadUInt16(position + 2, littleEndian);
            return littleEndian ? first | (second << 16) : (first << 16) | second;
        }

        public string ReadAscii(long position, int length)
        {
            return string.Concat(Read(position, length).Select(x => (char)x));
        }

        private byte[] Read(long position, int length)
        {
            var bytes = new byte[length];
            file.Position = start + position;
            for (var count = 0; count < length;)
            {
                var read = file.Read(bytes, count, length - count);
                if (read == 0) throw new EndOfStreamException();
                count += read;
            }

            return bytes;
        }
    }
}
