using System.Runtime.InteropServices;
using System.Text;
using static BbModsManager.Core.Formats.Bytes;

namespace BbModsManager.Core.Formats;

/// <summary>A list of game texts by ID. A text can be missing (null), which is not the same as empty.</summary>
public sealed record Fmg(SortedDictionary<int, string?> Texts)
{
    private const int HeaderSize = 0x28;
    private const int GroupSize = 16;
    private const int OffsetSize = 8;
    private const uint Version = 0x00020000;
    private const uint UnicodeTexts = 1;
    private const uint UnknownValue = 0xFF; // the same in every Bloodborne file

    // refuse invalid text instead of silently replacing it
    private static readonly UnicodeEncoding TextEncoding = new(false, false, throwOnInvalidBytes: true);

    public static Fmg Read(byte[] fmg)
    {
        if (fmg.Length < HeaderSize
            || UInt32At(fmg, 0x00) != Version
            || UInt32At(fmg, 0x04) != fmg.Length
            || UInt32At(fmg, 0x08) != UnicodeTexts
            || UInt32At(fmg, 0x14) != UnknownValue
            || UInt64At(fmg, 0x20) != 0)
            throw new GameFormatException("FMG: the header is not the expected one.");

        uint groupCount = UInt32At(fmg, 0x0C);
        uint textCount = UInt32At(fmg, 0x10);
        long offsetsStart = HeaderSize + (long)groupCount * GroupSize;
        long textsStart = offsetsStart + (long)textCount * OffsetSize;
        if (UInt64At(fmg, 0x18) != (ulong)offsetsStart || textsStart > fmg.Length)
            throw new GameFormatException("FMG: the list of texts does not fit in the file.");

        var texts = new SortedDictionary<int, string?>();
        long previousId = long.MinValue;
        for (int i = 0; i < groupCount; i++)
        {
            // a group is a run of consecutive IDs
            int group = HeaderSize + i * GroupSize;
            long firstId = (int)UInt32At(fmg, group + 0x04);
            long lastId = (int)UInt32At(fmg, group + 0x08);
            if (UInt32At(fmg, group) != texts.Count
                || UInt32At(fmg, group + 0x0C) != 0
                || firstId <= previousId
                || lastId < firstId
                || texts.Count + lastId - firstId + 1 > textCount)
                throw new GameFormatException($"FMG: group {i} of text IDs is not the expected one.");

            for (long id = firstId; id <= lastId; id++)
            {
                ulong offset = UInt64At(fmg, (int)offsetsStart + texts.Count * OffsetSize);
                texts.Add((int)id, ReadText(fmg, offset, textsStart));
            }
            previousId = lastId;
        }

        if (texts.Count != textCount)
            throw new GameFormatException($"FMG: the header gives {textCount} texts, but the IDs give {texts.Count}.");
        return new Fmg(texts);
    }

    public byte[] Write()
    {
        var groups = new List<(int FirstId, int LastId)>();
        foreach (int id in Texts.Keys)
            if (groups.Count > 0 && groups[^1].LastId == id - 1L)
                groups[^1] = (groups[^1].FirstId, id);
            else
                groups.Add((id, id));

        byte[]?[] texts = Texts.Values
            .Select(text => text is null ? null : TextEncoding.GetBytes(text + '\0')).ToArray();
        int offsetsStart = HeaderSize + groups.Count * GroupSize;
        int textsStart = offsetsStart + texts.Length * OffsetSize;
        byte[] fmg = new byte[checked(textsStart + texts.Sum(text => text?.Length ?? 0))];

        SetUInt32(fmg, 0x00, Version);
        SetUInt32(fmg, 0x04, (uint)fmg.Length);
        SetUInt32(fmg, 0x08, UnicodeTexts);
        SetUInt32(fmg, 0x0C, (uint)groups.Count);
        SetUInt32(fmg, 0x10, (uint)texts.Length);
        SetUInt32(fmg, 0x14, UnknownValue);
        SetUInt64(fmg, 0x18, (ulong)offsetsStart);

        int firstIndex = 0;
        for (int i = 0; i < groups.Count; i++)
        {
            int group = HeaderSize + i * GroupSize;
            SetUInt32(fmg, group, (uint)firstIndex);
            SetUInt32(fmg, group + 0x04, (uint)groups[i].FirstId);
            SetUInt32(fmg, group + 0x08, (uint)groups[i].LastId);
            firstIndex += groups[i].LastId - groups[i].FirstId + 1;
        }

        int textOffset = textsStart;
        for (int i = 0; i < texts.Length; i++)
            if (texts[i] is byte[] text)
            {
                SetUInt64(fmg, offsetsStart + i * OffsetSize, (ulong)textOffset);
                text.CopyTo(fmg, textOffset);
                textOffset += text.Length;
            }
        return fmg;
    }

    private static string? ReadText(byte[] fmg, ulong offset, long textsStart)
    {
        if (offset == 0)
            return null;
        if (offset < (ulong)textsStart || offset >= (ulong)fmg.Length)
            throw new GameFormatException($"FMG: the text at 0x{offset:X} is outside the file.");

        int length = MemoryMarshal.Cast<byte, char>(fmg.AsSpan((int)offset)).IndexOf('\0');
        if (length < 0)
            throw new GameFormatException($"FMG: the text at 0x{offset:X} has no end.");
        try
        {
            return TextEncoding.GetString(fmg, (int)offset, length * sizeof(char));
        }
        catch (DecoderFallbackException e)
        {
            throw new GameFormatException($"FMG: the text at 0x{offset:X} is not valid.", e);
        }
    }
}
