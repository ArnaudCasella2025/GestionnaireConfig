using System.IO.Compression;
using System.Text;

namespace GestionnaireConfig.Core.Services;

public sealed record ApkInfo(string Package, string? VersionName, long? VersionCode)
{
    public string VersionLabel => VersionName is null && VersionCode is null ? "version inconnue"
        : $"{VersionName ?? "?"}{(VersionCode is null ? "" : $" (code {VersionCode})")}";
}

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

    public static string ReadPackageName(string apkPath) => ReadInfo(apkPath).Package;

    /// <summary>Package, versionName et versionCode lus dans le manifeste de l'APK.</summary>
    public static ApkInfo ReadInfo(string apkPath)
    {
        if (!File.Exists(apkPath)) throw new FileNotFoundException($"APK introuvable : {apkPath}");
        using var zip = ZipFile.OpenRead(apkPath);
        var entry = zip.GetEntry("AndroidManifest.xml")
                    ?? throw new InvalidDataException("AndroidManifest.xml absent de l'APK.");
        using var s = entry.Open();
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ReadInfoFromManifest(ms.ToArray());
    }

    public static string ReadPackageNameFromManifest(byte[] data) => ReadInfoFromManifest(data).Package;

    private const ushort ResXmlResourceMapType = 0x0180;
    private const byte TypeIntDec = 0x10;
    private const byte TypeIntHex = 0x11;
    private const int AttrVersionCode = 0x0101021b;
    private const int AttrVersionName = 0x0101021c;

    public static ApkInfo ReadInfoFromManifest(byte[] data)
    {
        if (data.Length < 8 || BitConverter.ToUInt16(data, 0) != ResXmlType)
            throw new InvalidDataException("Manifeste binaire invalide.");

        int pos = BitConverter.ToUInt16(data, 2); // taille de l'en-tête XML
        string[] strings = [];
        int[] resIds = [];
        while (pos + 8 <= data.Length)
        {
            var type = BitConverter.ToUInt16(data, pos);
            var chunkSize = (int)BitConverter.ToUInt32(data, pos + 4);
            if (chunkSize <= 0) break;

            if (type == ResStringPoolType)
                strings = ReadStringPool(data, pos);
            else if (type == ResXmlResourceMapType)
            {
                var hs = BitConverter.ToUInt16(data, pos + 2);
                resIds = new int[(chunkSize - hs) / 4];
                for (var i = 0; i < resIds.Length; i++) resIds[i] = BitConverter.ToInt32(data, pos + hs + i * 4);
            }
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
                    string? package = null, versionName = null;
                    long? versionCode = null;
                    for (var i = 0; i < attrCount; i++)
                    {
                        var a = ext + attrStart + i * attrSize;
                        var nIdx = BitConverter.ToInt32(data, a + 4);
                        var attrName = Str(strings, nIdx);
                        var resId = nIdx >= 0 && nIdx < resIds.Length ? resIds[nIdx] : 0;
                        var raw = BitConverter.ToInt32(data, a + 8);
                        var dataType = data[a + 15];
                        var value = BitConverter.ToInt32(data, a + 16);
                        var text = raw >= 0 ? Str(strings, raw) : dataType == TypeString ? Str(strings, value) : null;

                        if (attrName == "package") package = text;
                        else if (attrName == "versionCode" || resId == AttrVersionCode)
                            versionCode = dataType is TypeIntDec or TypeIntHex ? (uint)value : long.TryParse(text, out var c) ? c : null;
                        else if (attrName == "versionName" || resId == AttrVersionName)
                            versionName = text;   // null si c'est une référence @string (non résolue)
                    }
                    if (string.IsNullOrWhiteSpace(package))
                        throw new InvalidDataException("Attribut 'package' introuvable dans le manifeste.");
                    return new ApkInfo(package, versionName, versionCode);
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
