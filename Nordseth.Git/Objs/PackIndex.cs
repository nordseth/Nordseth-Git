namespace Nordseth.Git;

public class PackIndex
{
    private static byte[] _v2Header = new byte[] { 255, 116, 79, 99, 0, 0, 0, 2 };
    private readonly int[] _fanOutTable;
    private readonly byte[] _objectIds;
    private readonly int[] _offsets;

    public PackIndex(string name, Stream stream)
    {
        Name = name;

        var header = new byte[8];
        stream.ReadExactly(header);

        Version = header.AsSpan().SequenceEqual(_v2Header) ? 2 : 1;
        if (Version != 2)
        {
            throw new NotSupportedException("Pack index version 1 is not supported");
        }

        _fanOutTable = ReadFanoutTable(stream);
        _objectIds = ReadObjectIds(stream, _fanOutTable[255]);
        // skip crc
        stream.Seek(_fanOutTable[255] * 4, SeekOrigin.Current);
        _offsets = ReadOffsets(stream, _fanOutTable[255]);
        // 8 byte offers not supported
    }

    public string Name { get; }
    public int Version { get; }
    public int Objects => _fanOutTable[255];

    public int? FindObject(byte[] objectId)
    {
        if (objectId.Length != 20)
        {
            throw new InvalidOperationException($"invalid objectId {objectId}");
        }

        byte firstByte = objectId[0];
        int start = firstByte == 0 ? 0 : _fanOutTable[firstByte - 1];
        return SearchRange(objectId, start, _fanOutTable[firstByte]);
    }

    public byte[]? FindObjectId(int offset)
    {
        for (int i = 0; i < _fanOutTable[255]; i++)
        {
            if (_offsets[i] == offset)
            {
                var result = new byte[20];
                Array.Copy(_objectIds, i * 20, result, 0, 20);
                return result;
            }
        }

        return null;
    }

    private int? SearchRange(byte[] objectId, int start, int end)
    {
        // The v2 index stores object IDs in lexicographic order in [start, end).
        while (start < end)
        {
            int mid = start + (end - start) / 2;
            int comparison = _objectIds.AsSpan(mid * 20, 20).SequenceCompareTo(objectId);
            if (comparison == 0)
            {
                return _offsets[mid];
            }

            if (comparison < 0)
            {
                start = mid + 1;
            }
            else
            {
                end = mid;
            }
        }

        return null;
    }

    private static int[] ReadOffsets(Stream stream, int objects)
    {
        var buffer = new byte[objects * 4];
        stream.ReadExactly(buffer, 0, buffer.Length);

        var offsets = new int[objects];
        for (int i = 0; i < objects; i++)
        {
            int int32 = BitConverter.ToInt32(buffer, i * 4);
            offsets[i] = System.Net.IPAddress.NetworkToHostOrder(int32);
        }
        return offsets;
    }

    private static byte[] ReadObjectIds(Stream stream, int objects)
    {
        var objectIds = new byte[20 * objects];
        stream.ReadExactly(objectIds, 0, objectIds.Length);
        return objectIds;
    }

    private static int[] ReadFanoutTable(Stream stream)
    {
        var buffer = new byte[256 * 4];
        stream.ReadExactly(buffer, 0, buffer.Length);

        var fanOutTable = new int[256];
        for (int i = 0; i < 256; i++)
        {
            int int32 = BitConverter.ToInt32(buffer, i * 4);
            fanOutTable[i] = System.Net.IPAddress.NetworkToHostOrder(int32);
        }
        return fanOutTable;
    }
}
