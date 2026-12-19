using Server.Game;

namespace Server.Tests;

public class DerangementTests
{
    private const int Runs = 500;

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(10)]
    public void Result_is_a_permutation_without_fixed_points(int count)
    {
        var names = Enumerable.Range(0, count).Select(i => $"n{i}").ToArray();
        for (var run = 0; run < Runs; run++)
        {
            var order = Derangement.Create(names);

            Assert.Equal(Enumerable.Range(0, count), order.Order());
            Assert.All(order.Index(), x => Assert.NotEqual(x.Index, x.Item));
        }
    }

    [Fact]
    public void Every_derangement_can_occur()
    {
        // 4 個項目共有 9 種錯排。
        var seen = Enumerable.Range(0, Runs)
            .Select(_ => string.Join(",", Derangement.Create(["a", "b", "c", "d"])))
            .ToHashSet();

        Assert.Equal(9, seen.Count);
    }

    [Fact]
    public void Duplicate_names_are_not_given_back_to_their_authors()
    {
        string[] names = ["Amy", "amy", "Bob", "Cat"];
        for (var run = 0; run < Runs; run++)
        {
            var order = Derangement.Create(names);

            Assert.All(order.Index(), x =>
                Assert.NotEqual(names[x.Index], names[x.Item], StringComparer.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void Unavoidable_duplicates_still_never_return_ones_own_submission()
    {
        for (var run = 0; run < Runs; run++)
        {
            Assert.All(Derangement.Create(["Amy", "Amy", "Bob"]).Index(),
                x => Assert.NotEqual(x.Index, x.Item));
        }
    }

    [Fact]
    public void Fewer_than_two_names_is_rejected() =>
        Assert.Throws<ArgumentException>(() => Derangement.Create(["Amy"]));

    [Fact]
    public void Names_differing_only_in_case_spaces_or_punctuation_count_as_the_same_name()
    {
        // 「Jay Chou」與「jay-chou」是同一人，出題的兩人不能互相抽到對方的題目。
        string[] names = ["Jay Chou", "jay-chou", "孔子", "孟子"];
        for (var run = 0; run < Runs; run++)
        {
            var order = Derangement.Create(names);

            Assert.NotEqual(1, order[0]);
            Assert.NotEqual(0, order[1]);
        }
    }
}
