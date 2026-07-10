using Mem0.Embeddings;
using Mem0.VectorStores;

namespace Mem0.Core.Tests;

public class HashEmbedderTests
{
    [Fact]
    public async Task Embeddings_AreDeterministic()
    {
        var e = new HashEmbedder(128);
        var a = await e.EmbedAsync("the cat sat on the mat");
        var b = await e.EmbedAsync("the cat sat on the mat");
        Assert.Equal(a, b);
        Assert.Equal(128, a.Length);
    }

    [Fact]
    public async Task Vectors_AreL2Normalized()
    {
        var e = new HashEmbedder(64);
        var v = await e.EmbedAsync("hello world");
        var norm = Math.Sqrt(v.Sum(x => (double)x * x));
        Assert.Equal(1.0, norm, 5);
    }

    [Fact]
    public async Task SimilarText_IsCloserThanUnrelatedText()
    {
        var e = new HashEmbedder(512);
        var query = await e.EmbedAsync("I love playing tennis on weekends");
        var similar = await e.EmbedAsync("I love playing tennis every weekend");
        var unrelated = await e.EmbedAsync("quarterly financial report deadlines");

        var simScore = VectorMath.CosineSimilarity(query, similar);
        var unrelatedScore = VectorMath.CosineSimilarity(query, unrelated);

        Assert.True(simScore > unrelatedScore,
            $"expected similar ({simScore:F3}) > unrelated ({unrelatedScore:F3})");
    }
}
