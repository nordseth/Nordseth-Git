namespace Nordseth.Git.Test;

[TestClass]
public class ObjectTests
{
    private static PackedScenario _scenario = null!;

    [ClassInitialize]
    public static void Init(TestContext context)
    {
        _scenario = PackedScenario.Create();
    }

    [ClassCleanup]
    public static void Cleanup()
    {
        _scenario.Dispose();
    }

    [TestMethod]
    public void Objects_Read_UnpackedObject()
    {
        var head = _scenario.Commits[4];
        var objs = new ObjectReader(_scenario.Fake.GitDir);

        var (type, stream) = objs.GetUnpackedObject(head);

        Assert.AreEqual(ObjectType.commit, type);
        Assert.IsNotNull(stream);
        Assert.AreEqual(head, FakeRepoGit.HashObject("commit", stream.ReadAllBytes()));
    }

    [TestMethod]
    public void Objects_Read_UnpackedObject_NotLoose()
    {
        var objs = new ObjectReader(_scenario.Fake.GitDir);

        var (_, stream) = objs.GetUnpackedObject(_scenario.Commits[0]);

        Assert.IsNull(stream);
    }

    [TestMethod]
    public void Objects_AllObjects_RoundTrip()
    {
        var s = _scenario;
        var objs = new ObjectReader(s.Fake.GitDir);

        var expected = s.AllPacked.Select(p => (p.obj.Id, (string?)p.obj.Type))
            .Concat(s.LooseObjects.Select(id => (id, (string?)null)));

        var failures = new List<string>();
        foreach (var (id, expectedType) in expected)
        {
            var (type, stream) = objs.GetObject(id);
            if (stream == null)
            {
                failures.Add($"{id}: not found");
                continue;
            }

            var actual = FakeRepoGit.HashObject(type.ToString(), stream.ReadAllBytes());
            if (actual != id || (expectedType != null && expectedType != type.ToString()))
            {
                failures.Add($"{id}: read as {type} {actual}, expected {expectedType}");
            }
        }

        Assert.AreEqual(0, failures.Count, string.Join(Environment.NewLine, failures));
    }

    [TestMethod]
    public void PackIndex_Read_Indices()
    {
        var s = _scenario;
        var objs = new ObjectReader(s.Fake.GitDir);
        objs.LoadIndex();

        var indices = objs.PackIndex.OrderBy(i => i.Name == s.PackA ? 0 : 1).ToList();

        Assert.AreSequenceEqual(new[] { s.PackA, s.PackB }, indices.Select(i => i.Name).ToList());
        Assert.IsTrue(indices.All(i => i.Version == 2));
        Assert.AreEqual(s.VerifyA.Count, indices[0].Objects);
        Assert.AreEqual(s.VerifyB.Count, indices[1].Objects);
    }

    [TestMethod]
    public void PackIndex_Find_ObjectId()
    {
        var objs = new ObjectReader(_scenario.Fake.GitDir);

        foreach (var (pack, obj) in _scenario.AllPacked)
        {
            var (foundPack, offset) = objs.FindPackObject(obj.Id);

            Assert.AreEqual(pack, foundPack, obj.Id);
            Assert.AreEqual(obj.Offset, offset, obj.Id);
        }
    }

    [TestMethod]
    public void PackIndex_Find_ObjectId_SharedPrefix()
    {
        static byte[] Id(byte first, byte last)
        {
            var id = new byte[20];
            id[0] = first;
            id[^1] = last;
            return id;
        }

        // The last fan-out range starts at a non-zero index and only the final byte varies.
        byte[][] ids = [Id(0, 1), Id(255, 1), Id(255, 127), Id(255, 128), Id(255, 254)];
        int[] offsets = [80, 40, 120, 100, 20];
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(new byte[] { 255, 116, 79, 99, 0, 0, 0, 2 });
        for (int b = 0; b < 256; b++)
        {
            writer.Write(System.Net.IPAddress.HostToNetworkOrder(ids.Count(id => id[0] <= b)));
        }
        foreach (var id in ids)
        {
            writer.Write(id);
        }
        writer.Write(new byte[ids.Length * 4]); // CRCs
        foreach (var offset in offsets)
        {
            writer.Write(System.Net.IPAddress.HostToNetworkOrder(offset));
        }

        stream.Position = 0;
        var index = new PackIndex("test", stream);
        for (int i = 0; i < ids.Length; i++)
        {
            Assert.AreEqual(offsets[i], index.FindObject(ids[i]));
        }
        Assert.IsNull(index.FindObject(Id(1, 1)));
        Assert.IsNull(index.FindObject(Id(255, 0)));
        Assert.IsNull(index.FindObject(Id(255, 129)));
        Assert.IsNull(index.FindObject(Id(255, 255)));
    }

    [TestMethod]
    public void PackIndex_Find_ObjectId_Missing()
    {
        var objs = new ObjectReader(_scenario.Fake.GitDir);

        var (pack, offset) = objs.FindPackObject(new string('c', 40));

        Assert.IsNull(pack);
        Assert.AreEqual(-1, offset);
    }
}
