using Penzy.Api.Domain;

namespace Penzy.Api.Tests;

public class UrgeParserTests
{
    [Theory]
    [InlineData("I have the urge to buy a jacket, it's two thousand dollars", "Jacket", 200_000)]
    [InlineData("I want to buy new headphones for $349.99", "Headphones", 34_999)]
    [InlineData("buy a PS5 for 650 dollars", "PS5", 65_000)]
    [InlineData("I want to get some sneakers, fifty bucks", "Sneakers", 5_000)]
    [InlineData("urge to buy a couch, about 1,200 dollars", "Couch", 120_000)]
    [InlineData("order a standing desk for 2k", "Standing desk", 200_000)]
    [InlineData("I want to buy a watch that costs three grand", "Watch", 300_000)]
    [InlineData("buy a lamp for a hundred and twenty dollars", "Lamp", 12_000)]
    [InlineData("I'd like to purchase concert tickets at $180", "Concert tickets", 18_000)]
    [InlineData("buy a bike for twenty-five hundred dollars", "Bike", 250_000)]
    [InlineData("jacket 200", "Jacket", 20_000)]
    public void Finds_item_and_price(string transcript, string item, long cents)
    {
        var (parsedItem, parsedCents) = UrgeParser.Parse(transcript);
        Assert.Equal(item, parsedItem);
        Assert.Equal(cents, parsedCents);
    }

    [Theory]
    [InlineData("I want to buy a jacket", "Jacket")]
    [InlineData("buy the blue sweater", "Blue sweater")]
    [InlineData("new phone", "New phone")]
    public void No_price_gives_null(string transcript, string item)
    {
        var (parsedItem, parsedCents) = UrgeParser.Parse(transcript);
        Assert.Equal(item, parsedItem);
        Assert.Null(parsedCents);
    }

    [Fact]
    public void Item_is_capped_at_120_characters()
    {
        var (item, _) = UrgeParser.Parse("buy " + new string('x', 300));
        Assert.Equal(UrgeParser.MaxItemLength, item.Length);
    }
}
