using Server.Game;

namespace Server.Tests;

public class PersonNameComparerTests
{
    [Theory]
    [InlineData("Albert Einstein", "albert einstein")]
    [InlineData("Albert Einstein", "AlbertEinstein")]
    [InlineData("Albert Einstein", "albert-einstein")]
    [InlineData("Albert Einstein", " ALBERT.EINSTEIN! ")]
    [InlineData("Albert Einstein", "ＡＬＢＥＲＴ　ＥＩＮＳＴＥＩＮ")]
    [InlineData("Martin Luther King Jr.", "martin luther king jr")]
    [InlineData("O'Neal", "oneal")]
    [InlineData("麥可·傑克森", "麥可傑克森")]
    [InlineData("周杰倫", "周 杰倫")]
    [InlineData("孔子", "「孔子」")]
    [InlineData("BTS", "B.T.S.")]
    [InlineData("2Pac", "2 pac")]
    [InlineData("!!!", " !!! ")]
    public void Same_person(string answer, string guess) =>
        Assert.True(PersonNameComparer.Instance.Equals(answer, guess));

    [Theory]
    [InlineData("孔子", "孟子")]
    [InlineData("Albert Einstein", "Albert")]
    [InlineData("Jay Chou", "Jay Cho")]
    [InlineData("周杰倫", "周杰伦")]
    [InlineData("!!!", "???")]
    public void Different_person(string answer, string guess) =>
        Assert.False(PersonNameComparer.Instance.Equals(answer, guess));

    [Fact]
    public void Equal_names_have_the_same_hash_code() =>
        Assert.Equal(
            PersonNameComparer.Instance.GetHashCode("Albert Einstein"),
            PersonNameComparer.Instance.GetHashCode("albert-einstein"));
}
