using System.Text.Json;
using Baari.Domain;

namespace Baari.Domain.Tests;

public class DrawAlgorithmTests
{
    private static Guid[] People(int count) => [.. Enumerable.Range(1, count).Select(i => new Guid(i, 0, 0, new byte[8]))];

    [Fact]
    public void Same_inputs_always_give_the_same_order()
    {
        var people = People(12);
        var drawId = Guid.NewGuid();
        var marks = new[] { new DrawTicketMark(people[0], "aa"), new DrawTicketMark(people[1], "bb") };
        var first = DrawAlgorithm.Shuffle(DrawAlgorithm.Mix(drawId, "secret", people, marks), people);
        var again = DrawAlgorithm.Shuffle(DrawAlgorithm.Mix(drawId, "secret", people, marks.Reverse()), people);

        Assert.Equal(first, again);
        Assert.Equal(people.Order(), first.Order());
    }

    [Fact]
    public void One_different_mark_changes_the_mix()
    {
        var people = People(5);
        var drawId = Guid.NewGuid();
        var a = DrawAlgorithm.Mix(drawId, "secret", people, [new DrawTicketMark(people[0], "aa")]);
        var b = DrawAlgorithm.Mix(drawId, "secret", people, [new DrawTicketMark(people[0], "ab")]);
        Assert.NotEqual(a, b);
    }

    /// <summary>
    /// Chi-square test over 50,000 draws of 10 people: every person must be equally likely to get every
    /// turn. The inputs are fixed, so this can't fail by chance. With 81 degrees of freedom a fair
    /// shuffle stays under 125.8 in 99.9% of cases.
    /// </summary>
    [Fact]
    public void Nobody_is_favoured()
    {
        const int size = 10, draws = 50_000;
        var people = People(size);
        var counts = new int[size, size];
        for (var draw = 0; draw < draws; draw++)
        {
            var order = DrawAlgorithm.Shuffle(Hashing.Sha256Hex($"fairness {draw}"), people);
            for (var turn = 0; turn < size; turn++) counts[Array.IndexOf(people, order[turn]), turn]++;
        }

        const double expected = (double)draws / size;
        var chiSquare = 0.0;
        foreach (var count in counts) chiSquare += Math.Pow(count - expected, 2) / expected;
        Assert.InRange(chiSquare, 40, 125.8);
    }

    /// <summary>The same file is checked by the web app's tests, so the two copies of the algorithm can't drift apart.</summary>
    [Fact]
    public void Matches_the_vectors_shared_with_the_web_app()
    {
        var vectors = JsonSerializer.Deserialize<List<Vector>>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "draw-vectors.json")), JsonSerializerOptions.Web)!;
        Assert.NotEmpty(vectors);
        foreach (var vector in vectors)
        {
            var mix = DrawAlgorithm.Mix(vector.DrawId, vector.Secret, vector.Entrants,
                vector.Marks.Select(m => new DrawTicketMark(m.MemberId, m.Value)));
            Assert.Equal(vector.Seal, DrawAlgorithm.Seal(vector.Secret));
            Assert.Equal(vector.Mix, mix);
            Assert.Equal(vector.Order, DrawAlgorithm.Shuffle(mix, vector.Entrants));
        }
    }

    private sealed record Vector(Guid DrawId, string Secret, string Seal, Guid[] Entrants, Mark[] Marks, string Mix, Guid[] Order);

    private sealed record Mark(Guid MemberId, string Value);
}
