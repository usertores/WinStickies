using WinStickies.Core.Services;
using Xunit;

namespace WinStickies.Core.Tests;

public class StableOrderTests
{
    [Fact]
    public void Keep_FirstTime_PreservesGivenOrderAndRemembersIt()
    {
        var order = new List<string>();

        var result = StableOrder.Keep(["b", "a"], id => id, order);

        Assert.Equal(["b", "a"], result);
        Assert.Equal(["b", "a"], order);
    }

    [Fact]
    public void Keep_ResortedInput_StaysInRememberedOrder()
    {
        var order = new List<string> { "a", "b", "c" };

        var result = StableOrder.Keep(["c", "a", "b"], id => id, order);

        Assert.Equal(["a", "b", "c"], result);
    }

    [Fact]
    public void Keep_NewItemsGoFirstAndRemovedItemsAreForgotten()
    {
        var order = new List<string> { "a", "b", "c" };

        var result = StableOrder.Keep(["new2", "c", "new1", "a"], id => id, order);

        Assert.Equal(["new2", "new1", "a", "c"], result);
        Assert.Equal(result, order);
    }
}
