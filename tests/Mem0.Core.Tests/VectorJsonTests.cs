using Mem0.VectorStores;

namespace Mem0.Core.Tests;

public class VectorJsonTests
{
    [Fact]
    public void Serialize_ProducesSqlServerVectorLiteral()
    {
        Assert.Equal("[0.5,-0.25,1]", VectorJson.Serialize(new[] { 0.5f, -0.25f, 1f }));
    }

    [Fact]
    public void RoundTrip_PreservesValues()
    {
        var original = new[] { 0.1f, 0.2f, 0.3f, -0.9f, 123.456f };
        var round = VectorJson.Deserialize(VectorJson.Serialize(original));
        Assert.Equal(original, round);
    }

    [Fact]
    public void Deserialize_EmptyString_ReturnsEmpty()
    {
        Assert.Empty(VectorJson.Deserialize(""));
    }
}
