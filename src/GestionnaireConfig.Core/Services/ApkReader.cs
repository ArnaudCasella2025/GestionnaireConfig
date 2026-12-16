using System.IO.Compression;
using System.Text;

namespace GestionnaireConfig.Core.Services;

/// <summary>
/// Lit le nom de package d'un APK sans outil externe (aapt) : parse le
/// AndroidManifest.xml binaire (format AXML) contenu dans l'archive.
/// </summary>
public static class ApkReader
{
    private const ushort ResStringPoolType = 0x0001;
    private const ushort ResXmlType = 0x0003;
    private const ushort ResXmlStartElementType = 0x0102;
    private const uint Utf8Flag = 0x100;
    private const byte TypeString = 0x03;

    public static string ReadPackageName(string apkPath)
    {
        if (!File.Exists(apkPath)) throw new FileNotFoundException($"APK introuvable : {apkPath}");
        using var zip = ZipFile.OpenRead(apkPath);
        var entry = zip.GetEntry("AndroidManifest.xml")
                    ?? throw new InvalidDataException("AndroidManifest.xml absent de l'APK.");
        using var s = entry.Open();
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ReadPackageNameFromManifest(ms.ToArray());
    }

    public static string ReadPackageNameFromManifest(byte[] data)
    {
        if (data.Length < 8 || BitConverter.ToUInt16(data, 0) != ResXmlType)
            throw new InvalidDataException("Manifeste binaire invalide.");

        int pos = BitConverter.ToUInt16(data, 2); // taille de l'en-tête XML
        string[] strings = [];
        while (pos + 8 <= data.Length)
        {
            var type = BitConverter.ToUInt16(data, pos);
            var chunkSize = (int)BitConverter.ToUInt32(data, pos + 4);
            if (chunkSize <= 0) break;

            if (type == ResStringPoolType)
                strings = ReadStringPool(data, pos);
            else if (type == ResXmlStartElementType)
            {
                var headerSize = BitConverter.ToUInt16(data, pos + 2);
                var ext = pos + headerSize;
                var nameIdx = BitConverter.ToInt32(data, ext + 4);
                var attrStart = BitConverter.ToUInt16(data, ext + 8);
                var attrSize = BitConverter.ToUInt16(data, ext + 10);
                var attrCount = BitConverter.ToUInt16(data, ext + 12);
                if (Str(strings, nameIdx) == "manifest")
                {
                    for (var i = 0; i < attrCount; i++)
                    {
                        var a = ext + attrStart + i * attrSize;
                        var attrName = Str(strings, BitConverter.ToInt32(data, a + 4));
                        if (attrName != "package") continue;
                        var raw = BitConverter.ToInt32(data, a + 8);
                        var dataType = data[a + 15];
                        var value = BitConverter.ToInt32(data, a + 16);
                        var result = raw >= 0 ? Str(strings, raw) : dataType == TypeString ? Str(strings, value) : null;
                        if (!string.IsNullOrWhiteSpace(result)) return result;
                    }
                    throw new InvalidDataException("Attribut 'package' introuvable dans le manifeste.");
                }
            }
            pos += chunkSize;
        }
        throw new InvalidDataException("Élément <manifest> introuvable.");
    }

    private static string? Str(string[] pool, int idx) => idx >= 0 && idx < pool.Length ? pool[idx] : null;

    private static string[] ReadStringPool(byte[] d, int chunk)
    {
        var headerSize = BitConverter.ToUInt16(d, chunk + 2);
        var count = (int)BitConverter.ToUInt32(d, chunk + 8);
        var flags = BitConverter.ToUInt32(d, chunk + 16);
        var stringsStart = (int)BitConverter.ToUInt32(d, chunk + 20);
        var utf8 = (flags & Utf8Flag) != 0;
        var result = new string[count];
        for (var i = 0; i < count; i++)
        {
            var off = chunk + stringsStart + (int)BitConverter.ToUInt32(d, chunk + headerSize + i * 4);
            if (utf8)
            {
                off += (d[off] & 0x80) != 0 ? 2 : 1;               // longueur UTF-16 (ignorée)
                int len = d[off];
                if ((len & 0x80) != 0) { len = ((len & 0x7F) << 8) | d[off + 1]; off += 2; } else off += 1;
                result[i] = Encoding.UTF8.GetString(d, off, len);
            }
            else
            {
                int len = BitConverter.ToUInt16(d, off);
                if ((len & 0x8000) != 0) { len = ((len & 0x7FFF) << 16) | BitConverter.ToUInt16(d, off + 2); off += 4; } else off += 2;
                result[i] = Encoding.Unicode.GetString(d, off, len * 2);
            }
        }
        return result;
    }
}
